using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using ABB.Robotics.Math;
using ABB.Robotics.RobotStudio;
using ABB.Robotics.RobotStudio.Stations;
using ABB.Robotics.RobotStudio.Stations.Forms;

namespace RobotStudio_PauseResume
{
    /// <summary>
    /// A ring on the robot that shows the lock state: RED = locked, GREEN = released, ORANGE = lock in progress or
    /// not confirmed. While a ring exists, the robot itself keeps its normal colour (MotionLock checks HasRing).
    ///
    /// The user places it by clicking the robot (RobotButtons handles that click and calls <see cref="Place"/>):
    /// the clicked point becomes the ring centre, stored in the clicked link's frame so the ring moves with the robot.
    /// Then it can be adjusted from the ribbon: bigger / smaller (radius), thicker / thinner, turn (which axis of the
    /// link the ring goes around: X, Y or Z), move up / down along that axis. Everything is saved in the station.
    ///
    /// Drawn as a temporary graphic tube (DrawCable along a circle) in every 3D view, like the robot domes.
    /// GUI thread only.
    /// </summary>
    internal sealed class StatusRing
    {
        private const string AttributeKey = "RobotControl.StatusRing";
        private const int Segments = 72;

        public const double DefaultRadiusCm = 6.0;
        public const double DefaultThicknessMm = 6.0;
        private const double RadiusStepCm = 0.5, MinRadiusCm = 1.0, MaxRadiusCm = 40.0;
        private const double ThicknessStepMm = 1.0, MinThicknessMm = 1.0, MaxThicknessMm = 30.0;
        private const double OffsetStepMm = 5.0, MaxOffsetMm = 300.0;

        private readonly Dictionary<GraphicControl, TemporaryGraphic> _rings = new Dictionary<GraphicControl, TemporaryGraphic>();
        private readonly HashSet<GraphicControl> _controls = new HashSet<GraphicControl>();

        private Station _station;
        private Mechanism _robot;
        private GraphicComponent _link;
        private Vector3 _localCenter;
        private int _axis = 2;                        // 0 = X, 1 = Y, 2 = Z of the link frame
        private double _radiusCm = DefaultRadiusCm;
        private double _thicknessMm = DefaultThicknessMm;
        private double _offsetMm;                     // along the ring axis
        private LockState _state = LockState.Locking;

        /// <summary>Raised when a ring is placed or removed (MotionLock then re-applies the robot colouring).</summary>
        public event Action Changed;

        public bool HasRing { get { return _link != null; } }
        public bool HasStation { get { return _station != null; } }

        public void Initialize()
        {
            GraphicControl.ActiveGraphicControlChanged += (s, e) => AddinUtil.RunOnMain(HookGraphicControls);
            Project.ActiveProjectChanged += OnActiveProjectChanged;

            Station station = Station.ActiveStation;
            if (station != null) AttachStation(station);
        }

        /// <summary>Called by MotionLock whenever the lock state changes.</summary>
        public void ShowState(LockState state)
        {
            _state = state;
            Color color = ColorOf(state);
            foreach (KeyValuePair<GraphicControl, TemporaryGraphic> pair in _rings)
            {
                if (pair.Value.IsDeleted) continue;
                pair.Value.Color = color;
                if (!pair.Key.IsDisposed) pair.Key.Invalidate();
            }
        }

        // ------------------------------------------------------------------ placement and adjustments (ribbon)

        public void Place(Mechanism robot, GraphicComponent link, Vector3 localCenter)
        {
            UnwatchRobot();
            _robot = robot;
            _link = link;
            _localCenter = localCenter;
            _offsetMm = 0;
            WatchRobot();
            Redraw();
            Save();
            AddinUtil.Log("Status ring placed on '" + robot.Name + "' (" + link.Name + "), radius " + Fmt(_radiusCm) +
                          " cm. Use Bigger / Smaller / Turn / Up / Down to fit it, then save the station.");
            RaiseChanged();
        }

        public void Bigger() { Adjust(() => _radiusCm = Clamp(_radiusCm + RadiusStepCm, MinRadiusCm, MaxRadiusCm)); }
        public void Smaller() { Adjust(() => _radiusCm = Clamp(_radiusCm - RadiusStepCm, MinRadiusCm, MaxRadiusCm)); }
        public void Thicker() { Adjust(() => _thicknessMm = Clamp(_thicknessMm + ThicknessStepMm, MinThicknessMm, MaxThicknessMm)); }
        public void Thinner() { Adjust(() => _thicknessMm = Clamp(_thicknessMm - ThicknessStepMm, MinThicknessMm, MaxThicknessMm)); }
        public void MoveUp() { Adjust(() => _offsetMm = Clamp(_offsetMm + OffsetStepMm, -MaxOffsetMm, MaxOffsetMm)); }
        public void MoveDown() { Adjust(() => _offsetMm = Clamp(_offsetMm - OffsetStepMm, -MaxOffsetMm, MaxOffsetMm)); }
        public void Turn() { Adjust(() => _axis = (_axis + 1) % 3); }

        public void Remove()
        {
            if (!HasRing) return;

            DeleteRings();
            UnwatchRobot();
            _robot = null;
            _link = null;
            try
            {
                if (_station != null && _station.Attributes.ContainsAttributeKey(AttributeKey))
                    _station.Attributes.Remove(AttributeKey);
            }
            catch (Exception ex)
            {
                AddinUtil.Log("Could not remove the stored ring: " + ex.Message, LogMessageSeverity.Warning);
            }

            AddinUtil.Log("Status ring removed (the robot itself shows the lock colour again). Save the station to keep this.");
            RaiseChanged();
        }

        private void Adjust(Action change)
        {
            if (!HasRing)
            {
                AddinUtil.Log("Place the status ring first ('Place Ring').");
                return;
            }

            change();
            Redraw();
            Save();
            AddinUtil.Log("Status ring: radius " + Fmt(_radiusCm) + " cm, thickness " + Fmt(_thicknessMm) + " mm, around link " +
                          "XYZ"[_axis] + " axis, offset " + Fmt(_offsetMm) + " mm.");
        }

        // ------------------------------------------------------------------ station lifecycle

        private void OnActiveProjectChanged(object sender, EventArgs e)
        {
            AddinUtil.RunOnMain(() =>
            {
                Station station = Project.ActiveProject as Station;
                if (station != null && ReferenceEquals(station, _station)) return;

                DetachStation();
                if (station != null) AttachStation(station);
            });
        }

        private void AttachStation(Station station)
        {
            _station = station;
            HookGraphicControls();
            Load();
        }

        private void DetachStation()
        {
            DeleteRings();
            UnwatchRobot();
            _robot = null;
            _link = null;
            _station = null;
        }

        private void HookGraphicControls()
        {
            foreach (GraphicControl control in GraphicControl.GetAllGraphicControls())
            {
                if (control == null || control.IsDisposed || _controls.Contains(control)) continue;

                _controls.Add(control);
                control.Disposed += (s, e) =>
                {
                    _controls.Remove(control);
                    _rings.Remove(control);
                };
                Draw(control);
            }
        }

        // ------------------------------------------------------------------ drawing

        private void Redraw()
        {
            foreach (GraphicControl control in _controls.ToList()) Draw(control);
        }

        private void Draw(GraphicControl control)
        {
            TemporaryGraphic old;
            if (_rings.TryGetValue(control, out old))
            {
                if (!old.IsDeleted) old.Delete();
                _rings.Remove(control);
            }

            if (!HasRing || control.IsDisposed || control.TemporaryGraphics == null) return;

            TemporaryGraphic ring = control.TemporaryGraphics.DrawCable(WorldPose(), _thicknessMm / 2000.0, CirclePoints(), ColorOf(_state));
            ring.Pickable = false; // clicks go to the robot / domes underneath
            _rings[control] = ring;
            control.Invalidate();
        }

        private void DeleteRings()
        {
            foreach (KeyValuePair<GraphicControl, TemporaryGraphic> pair in _rings)
            {
                try
                {
                    if (!pair.Value.IsDeleted) pair.Value.Delete();
                    if (!pair.Key.IsDisposed) pair.Key.Invalidate();
                }
                catch
                {
                    // view already gone
                }
            }

            _rings.Clear();
        }

        /// <summary>Ring frame in station coordinates: centre on the link, Z = the chosen link axis.</summary>
        private Matrix4 WorldPose()
        {
            Vector3 axis = _axis == 0 ? new Vector3(1, 0, 0) : _axis == 1 ? new Vector3(0, 1, 0) : new Vector3(0, 0, 1);
            Vector3 center = _localCenter.Add(axis.Multiply(_offsetMm / 1000.0));
            Matrix4 local = Matrix4.FromAxis(Axis.Z, axis, center);
            return _link.Transform.GlobalMatrix.Multiply(local);
        }

        /// <summary>Closed circle in the ring frame's XY plane.</summary>
        private Vector3[] CirclePoints()
        {
            double r = _radiusCm / 100.0;
            var points = new Vector3[Segments + 1];
            for (int i = 0; i <= Segments; i++)
            {
                double t = 2 * Math.PI * i / Segments;
                points[i] = new Vector3(r * Math.Cos(t), r * Math.Sin(t), 0);
            }

            return points;
        }

        private static Color ColorOf(LockState state)
        {
            if (state == LockState.Locked) return Color.Red;
            if (state == LockState.Released) return Color.LimeGreen;
            return Color.Orange;
        }

        // ------------------------------------------------------------------ follow the robot

        private void WatchRobot()
        {
            if (_robot != null) _robot.JointValuesChanged += OnJointValuesChanged;
        }

        private void UnwatchRobot()
        {
            if (_robot != null)
            {
                try { _robot.JointValuesChanged -= OnJointValuesChanged; }
                catch { /* robot already removed */ }
            }
        }

        private void OnJointValuesChanged(object sender, EventArgs e)
        {
            if (AddinUtil.IsMainThread) FollowRobot();
            else AddinUtil.RunOnMain(FollowRobot);
        }

        private void FollowRobot()
        {
            if (!HasRing) return;

            Matrix4 pose = WorldPose();
            foreach (TemporaryGraphic ring in _rings.Values)
            {
                if (!ring.IsDeleted) ring.Matrix = pose;
            }
        }

        // ------------------------------------------------------------------ persistence (station attribute)

        private void Save()
        {
            if (_station == null || !HasRing) return;

            try
            {
                string value = string.Join(";", new[]
                {
                    _robot.Name, _link.Name,
                    Num(_localCenter.x), Num(_localCenter.y), Num(_localCenter.z),
                    _axis.ToString(CultureInfo.InvariantCulture), Num(_radiusCm), Num(_thicknessMm), Num(_offsetMm),
                });
                if (_station.Attributes.ContainsAttributeKey(AttributeKey)) _station.Attributes.Remove(AttributeKey);
                _station.Attributes.Add(AttributeKey, value);
            }
            catch (Exception ex)
            {
                AddinUtil.Log("Could not store the status ring in the station: " + ex.Message, LogMessageSeverity.Warning);
            }
        }

        private void Load()
        {
            object raw;
            if (_station == null || !_station.Attributes.TryGetValue(AttributeKey, out raw)) return;

            string[] p = (raw as string ?? string.Empty).Split(';');
            double x, y, z, radius, thickness, offset;
            int axis;
            if (p.Length != 9 || !TryNum(p[2], out x) || !TryNum(p[3], out y) || !TryNum(p[4], out z) ||
                !int.TryParse(p[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out axis) ||
                !TryNum(p[6], out radius) || !TryNum(p[7], out thickness) || !TryNum(p[8], out offset))
            {
                AddinUtil.Log("Stored status ring is unreadable; place it again.", LogMessageSeverity.Warning);
                return;
            }

            Mechanism robot = RobotButtons.Descendants(_station).OfType<Mechanism>().FirstOrDefault(m => m.Name == p[0]);
            GraphicComponent link = robot == null ? null : RobotButtons.Descendants(robot).FirstOrDefault(c => c.Name == p[1]);
            if (link == null)
            {
                AddinUtil.Log("Robot or link of the status ring ('" + p[0] + "' / '" + p[1] + "') is no longer in the station; " +
                              "place it again.", LogMessageSeverity.Warning);
                return;
            }

            _robot = robot;
            _link = link;
            _localCenter = new Vector3(x, y, z);
            _axis = Math.Max(0, Math.Min(2, axis));
            _radiusCm = Clamp(radius, MinRadiusCm, MaxRadiusCm);
            _thicknessMm = Clamp(thickness, MinThicknessMm, MaxThicknessMm);
            _offsetMm = Clamp(offset, -MaxOffsetMm, MaxOffsetMm);
            WatchRobot();
            Redraw();
            AddinUtil.Log("Status ring restored (radius " + Fmt(_radiusCm) + " cm).");
            RaiseChanged();
        }

        private void RaiseChanged()
        {
            Action handler = Changed;
            if (handler != null) handler();
        }

        private static double Clamp(double value, double min, double max) { return Math.Max(min, Math.Min(max, value)); }
        private static string Fmt(double value) { return value.ToString("0.##", CultureInfo.InvariantCulture); }
        private static string Num(double value) { return value.ToString("R", CultureInfo.InvariantCulture); }
        private static bool TryNum(string s, out double value) { return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value); }
    }
}
