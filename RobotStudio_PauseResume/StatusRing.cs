using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using ABB.Robotics.Math;
using ABB.Robotics.RobotStudio;
using ABB.Robotics.RobotStudio.Stations;
using ABB.Robotics.RobotStudio.Stations.Forms;

namespace RobotStudio_PauseResume
{
    /// <summary>
    /// The ring on the robot that shows the lock state. The arm itself is never coloured.
    ///   Locked   → locked colour   (default RED,   changeable: "Locked Color")
    ///   Released → released colour (default GREEN, changeable: "Released Color")
    ///   Lock in progress / not confirmed → ORANGE
    ///
    /// The user places it by clicking the robot (RobotButtons handles that click and calls <see cref="Place"/>):
    /// the clicked point becomes the ring centre, stored in the clicked link's frame so the ring moves with the robot.
    /// Ribbon adjustments: Bigger / Smaller (radius), Thicker / Thinner, Turn (which axis of the link the ring goes
    /// around: X, Y, Z), Move Up / Down (along that axis), Left / Right and Forward / Back (across it).
    ///
    /// Saved in the station (attribute) and, per robot model, in the user's settings.ini, so the ring also appears in a
    /// station that was never saved with one. Colours are saved per user.
    ///
    /// Drawn as a temporary graphic tube (DrawCable along a circle) in every 3D view, like the robot domes.
    /// GUI thread only.
    /// </summary>
    internal sealed class StatusRing
    {
        private const string AttributeKey = "RobotControl.StatusRing";
        private const string DefaultPlacementKeyPrefix = "StatusRing.";
        private const string LockedColorKey = "RingLockedColor";
        private const string ReleasedColorKey = "RingReleasedColor";
        private const int Segments = 72;

        public const double DefaultRadiusCm = 6.0;
        public const double DefaultThicknessMm = 6.0;
        private const double RadiusStepCm = 0.5, MinRadiusCm = 1.0, MaxRadiusCm = 40.0;
        private const double ThicknessStepMm = 1.0, MinThicknessMm = 1.0, MaxThicknessMm = 30.0;
        private const double MoveStepMm = 5.0, MaxOffsetMm = 300.0;

        private static readonly Color DefaultLockedColor = Color.Red;
        private static readonly Color DefaultReleasedColor = Color.LimeGreen;
        private static readonly Color BusyColor = Color.Orange;

        private readonly Dictionary<GraphicControl, TemporaryGraphic> _rings = new Dictionary<GraphicControl, TemporaryGraphic>();
        private readonly HashSet<GraphicControl> _controls = new HashSet<GraphicControl>();

        private Station _station;
        private Mechanism _robot;
        private GraphicComponent _link;
        private Vector3 _localCenter;                 // clicked point, link frame (metres)
        private int _axis = 2;                        // 0 = X, 1 = Y, 2 = Z of the link frame
        private double _radiusCm = DefaultRadiusCm;
        private double _thicknessMm = DefaultThicknessMm;
        private double[] _offsetMm = new double[3];   // extra offset along the link's X, Y, Z (mm)
        private LockState _state = LockState.Locking;
        private Color _lockedColor = DefaultLockedColor;
        private Color _releasedColor = DefaultReleasedColor;

        /// <summary>Raised when a ring is placed, loaded or removed (MotionLock then pushes the current state).</summary>
        public event Action Changed;

        public bool HasRing { get { return _link != null; } }
        public bool HasStation { get { return _station != null; } }

        public void Initialize()
        {
            _lockedColor = ReadColor(LockedColorKey, DefaultLockedColor);
            _releasedColor = ReadColor(ReleasedColorKey, DefaultReleasedColor);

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
            _offsetMm = new double[3];
            WatchRobot();
            Redraw();
            Save();
            AddinUtil.Log("Status ring placed on '" + robot.Name + "' (" + link.Name + "), radius " + Fmt(_radiusCm) +
                          " cm. Fit it with Bigger / Smaller / Turn / Up / Down / Left / Right / Forward / Back, " +
                          "then save the station.");
            RaiseChanged();
        }

        public void Bigger() { Adjust(() => _radiusCm = Clamp(_radiusCm + RadiusStepCm, MinRadiusCm, MaxRadiusCm)); }
        public void Smaller() { Adjust(() => _radiusCm = Clamp(_radiusCm - RadiusStepCm, MinRadiusCm, MaxRadiusCm)); }
        public void Thicker() { Adjust(() => _thicknessMm = Clamp(_thicknessMm + ThicknessStepMm, MinThicknessMm, MaxThicknessMm)); }
        public void Thinner() { Adjust(() => _thicknessMm = Clamp(_thicknessMm - ThicknessStepMm, MinThicknessMm, MaxThicknessMm)); }
        public void Turn() { Adjust(() => _axis = (_axis + 1) % 3); } // the centre stays where it is

        // Up / Down: along the ring's axis. Left / Right and Forward / Back: the two directions across it.
        public void MoveUp() { Nudge(_axis, +MoveStepMm); }
        public void MoveDown() { Nudge(_axis, -MoveStepMm); }
        public void MoveRight() { Nudge((_axis + 1) % 3, +MoveStepMm); }
        public void MoveLeft() { Nudge((_axis + 1) % 3, -MoveStepMm); }
        public void MoveForward() { Nudge((_axis + 2) % 3, +MoveStepMm); }
        public void MoveBack() { Nudge((_axis + 2) % 3, -MoveStepMm); }

        public void Remove()
        {
            if (!HasRing) return;

            string model = ModelKey(_robot);
            DeleteRings();
            UnwatchRobot();
            _robot = null;
            _link = null;
            try
            {
                if (_station != null && _station.Attributes.ContainsAttributeKey(AttributeKey))
                    _station.Attributes.Remove(AttributeKey);
                SettingsFile.Set(DefaultPlacementKeyPrefix + model, null); // don't bring it back automatically
            }
            catch (Exception ex)
            {
                AddinUtil.Log("Could not remove the stored ring: " + ex.Message, LogMessageSeverity.Warning);
            }

            AddinUtil.Log("Status ring removed. Place a new one with 'Place Ring' to see the lock state. " +
                          "Save the station to keep this.");
            RaiseChanged();
        }

        // ------------------------------------------------------------------ colours (ribbon)

        public void ChooseLockedColor()
        {
            Color? color = PickColor(_lockedColor);
            if (!color.HasValue) return;

            _lockedColor = color.Value;
            SettingsFile.Set(LockedColorKey, ToHex(_lockedColor));
            ShowState(_state);
            AddinUtil.Log("Locked colour set to " + ToHex(_lockedColor) + ".");
        }

        public void ChooseReleasedColor()
        {
            Color? color = PickColor(_releasedColor);
            if (!color.HasValue) return;

            _releasedColor = color.Value;
            SettingsFile.Set(ReleasedColorKey, ToHex(_releasedColor));
            ShowState(_state);
            AddinUtil.Log("Released colour set to " + ToHex(_releasedColor) + ".");
        }

        public void ResetColors()
        {
            _lockedColor = DefaultLockedColor;
            _releasedColor = DefaultReleasedColor;
            SettingsFile.Set(LockedColorKey, null);
            SettingsFile.Set(ReleasedColorKey, null);
            ShowState(_state);
            AddinUtil.Log("Ring colours reset: locked = red, released = green.");
        }

        /// <summary>The standard Windows colour palette (basic colours + custom colours).</summary>
        private static Color? PickColor(Color current)
        {
            using (var dialog = new ColorDialog { Color = current, FullOpen = true, AnyColor = true })
            {
                return dialog.ShowDialog() == DialogResult.OK ? dialog.Color : (Color?)null;
            }
        }

        private Color ColorOf(LockState state)
        {
            if (state == LockState.Locked) return _lockedColor;
            if (state == LockState.Released) return _releasedColor;
            return BusyColor;
        }

        // ------------------------------------------------------------------ adjustments

        private void Nudge(int component, double deltaMm)
        {
            Adjust(() => _offsetMm[component] = Clamp(_offsetMm[component] + deltaMm, -MaxOffsetMm, MaxOffsetMm));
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
                          "XYZ"[_axis] + " axis, offset X " + Fmt(_offsetMm[0]) + " / Y " + Fmt(_offsetMm[1]) + " / Z " +
                          Fmt(_offsetMm[2]) + " mm.");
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
            if (!HasRing)
                AddinUtil.Log("No status ring yet: Robot Pause/Resume > Status Ring > 'Place Ring' shows the lock state on the robot.");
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

        /// <summary>Ring frame in station coordinates: centre on the link (+ offset), Z = the chosen link axis.</summary>
        private Matrix4 WorldPose()
        {
            Vector3 axis = _axis == 0 ? new Vector3(1, 0, 0) : _axis == 1 ? new Vector3(0, 1, 0) : new Vector3(0, 0, 1);
            Vector3 center = _localCenter.Add(new Vector3(_offsetMm[0], _offsetMm[1], _offsetMm[2]).Multiply(0.001));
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

        // ------------------------------------------------------------------ persistence

        /// <summary>Saves to the station and, per robot model, to the user's settings (used when a station has none).</summary>
        private void Save()
        {
            if (_station == null || !HasRing) return;

            string placement = PlacementString();
            try
            {
                if (_station.Attributes.ContainsAttributeKey(AttributeKey)) _station.Attributes.Remove(AttributeKey);
                _station.Attributes.Add(AttributeKey, _robot.Name + ";" + placement);
            }
            catch (Exception ex)
            {
                AddinUtil.Log("Could not store the status ring in the station: " + ex.Message, LogMessageSeverity.Warning);
            }

            SettingsFile.Set(DefaultPlacementKeyPrefix + ModelKey(_robot), placement);
        }

        /// <summary>link;cx;cy;cz;axis;radiusCm;thicknessMm;offsetXmm;offsetYmm;offsetZmm</summary>
        private string PlacementString()
        {
            return string.Join(";", new[]
            {
                _link.Name,
                Num(_localCenter.x), Num(_localCenter.y), Num(_localCenter.z),
                _axis.ToString(CultureInfo.InvariantCulture), Num(_radiusCm), Num(_thicknessMm),
                Num(_offsetMm[0]), Num(_offsetMm[1]), Num(_offsetMm[2]),
            });
        }

        private void Load()
        {
            // 1) The station's own ring.
            object raw;
            if (_station.Attributes.TryGetValue(AttributeKey, out raw))
            {
                string[] p = (raw as string ?? string.Empty).Split(';');
                Mechanism robot = p.Length > 1 ? FindRobot(m => m.Name == p[0]) : null;
                if (robot != null && TryApply(robot, p.Skip(1).ToArray()))
                {
                    AddinUtil.Log("Status ring restored (radius " + Fmt(_radiusCm) + " cm).");
                    RaiseChanged();
                    return;
                }

                AddinUtil.Log("The status ring stored in this station could not be restored; place it again.",
                    LogMessageSeverity.Warning);
            }

            // 2) Otherwise: the user's saved ring for a robot model that is in this station.
            foreach (Mechanism robot in RobotButtons.Descendants(_station).OfType<Mechanism>()
                         .Where(m => m.MechanismType == MechanismType.Robot))
            {
                string saved = SettingsFile.Get(DefaultPlacementKeyPrefix + ModelKey(robot));
                if (saved != null && TryApply(robot, saved.Split(';')))
                {
                    AddinUtil.Log("Status ring placed from your saved ring for '" + ModelKey(robot) + "' (radius " +
                                  Fmt(_radiusCm) + " cm).");
                    RaiseChanged();
                    return;
                }
            }
        }

        /// <summary>
        /// Applies "link;cx;cy;cz;axis;radius;thickness[;offset]" (v1.2: one offset along the axis) or
        /// "link;cx;cy;cz;axis;radius;thickness;ox;oy;oz" (v1.3+).
        /// </summary>
        private bool TryApply(Mechanism robot, string[] p)
        {
            double x, y, z, radius, thickness;
            int axis;
            if (p.Length < 7 || !TryNum(p[1], out x) || !TryNum(p[2], out y) || !TryNum(p[3], out z) ||
                !int.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out axis) ||
                !TryNum(p[5], out radius) || !TryNum(p[6], out thickness))
                return false;

            GraphicComponent link = RobotButtons.Descendants(robot).FirstOrDefault(c => c.Name == p[0]);
            if (link == null) return false;

            axis = Math.Max(0, Math.Min(2, axis));
            var offset = new double[3];
            double value;
            if (p.Length == 8 && TryNum(p[7], out value)) offset[axis] = value;    // old single offset
            for (int i = 0; i < 3 && p.Length == 10; i++)
                if (TryNum(p[7 + i], out value)) offset[i] = value;

            UnwatchRobot();
            _robot = robot;
            _link = link;
            _localCenter = new Vector3(x, y, z);
            _axis = axis;
            _radiusCm = Clamp(radius, MinRadiusCm, MaxRadiusCm);
            _thicknessMm = Clamp(thickness, MinThicknessMm, MaxThicknessMm);
            _offsetMm = offset.Select(o => Clamp(o, -MaxOffsetMm, MaxOffsetMm)).ToArray();
            WatchRobot();
            Redraw();
            return true;
        }

        private Mechanism FindRobot(Func<Mechanism, bool> match)
        {
            return RobotButtons.Descendants(_station).OfType<Mechanism>().FirstOrDefault(match);
        }

        private void RaiseChanged()
        {
            Action handler = Changed;
            if (handler != null) handler();
        }

        // ------------------------------------------------------------------ helpers

        private static string ModelKey(Mechanism robot)
        {
            string model = string.IsNullOrEmpty(robot.ModelName) ? robot.Name : robot.ModelName;
            return model.Replace('=', '_').Replace(';', '_');
        }

        private static Color ReadColor(string key, Color fallback)
        {
            string raw = SettingsFile.Get(key);
            if (string.IsNullOrEmpty(raw)) return fallback;
            try { return ColorTranslator.FromHtml(raw); }
            catch { return fallback; }
        }

        private static string ToHex(Color color)
        {
            return "#" + color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2");
        }

        private static double Clamp(double value, double min, double max) { return Math.Max(min, Math.Min(max, value)); }
        private static string Fmt(double value) { return value.ToString("0.##", CultureInfo.InvariantCulture); }
        private static string Num(double value) { return value.ToString("R", CultureInfo.InvariantCulture); }
        private static bool TryNum(string s, out double value) { return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value); }
    }
}
