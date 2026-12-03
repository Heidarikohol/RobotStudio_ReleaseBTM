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
    internal enum RobotButtonKind
    {
        Lock,
        Release,
    }

    /// <summary>Immutable dome position (station coordinates, metres), safe to share across threads.</summary>
    internal sealed class DomeInfo
    {
        public DomeInfo(RobotButtonKind kind, Vector3 position)
        {
            Kind = kind;
            Position = position;
        }

        public RobotButtonKind Kind { get; private set; }
        public Vector3 Position { get; private set; }
    }

    /// <summary>
    /// Clickable Lock / Release buttons on the robot itself, in the 3D view.
    ///
    /// Placement: the user presses "Set Lock Button" / "Set Release Button" and clicks a spot on the
    /// robot (e.g. the gray buttons on the GoFa wrist). The point is stored in the clicked link's own
    /// coordinate frame, so it moves with the robot, and saved as a station attribute so it survives
    /// closing and reopening the station.
    ///
    /// Display: a small pickable sphere (red = Lock, green = Release) drawn as a RobotStudio temporary
    /// graphic, repositioned whenever the robot's joint values change.
    ///
    /// Use: clicking the sphere (or the robot surface within ClickTolerance of it) calls the same
    /// MotionLock.RequestLock / RequestRelease as the ribbon buttons.
    ///
    /// GUI thread only.
    /// </summary>
    internal sealed class RobotButtons
    {
        private const double MarkerRadius = 0.007;    // metres (RobotStudio API units)
        private const double ClickTolerance = 0.012;  // metres; clicks this close to a button count as a hit
        private const double BoxTolerance = 0.003;    // metres; slack for the bounding-box link search
        private const string AttributePrefix = "RobotControl.";

        private readonly MotionLock _motionLock;
        private readonly Dictionary<RobotButtonKind, Hotspot> _hotspots = new Dictionary<RobotButtonKind, Hotspot>();
        private readonly HashSet<GraphicControl> _controls = new HashSet<GraphicControl>();
        private readonly Dictionary<GraphicControl, SelectionModes> _savedSelectionModes =
            new Dictionary<GraphicControl, SelectionModes>();
        private readonly HashSet<Mechanism> _watchedRobots = new HashSet<Mechanism>();

        private readonly StatusRing _ring;

        private Station _station;
        private RobotButtonKind? _placing;
        private bool _placingRing;
        private volatile DomeInfo[] _snapshot = new DomeInfo[0]; // read by the VR handler on any thread

        public RobotButtons(MotionLock motionLock, StatusRing ring)
        {
            _motionLock = motionLock;
            _ring = ring;
        }

        public RobotButtonKind? Placing { get { return _placing; } }
        public bool PlacingRing { get { return _placingRing; } }

        /// <summary>Starts (or cancels) placing the status ring: the next click on the robot sets its centre.</summary>
        public void BeginRingPlacement()
        {
            if (_station == null)
            {
                AddinUtil.Log("Open a station first.");
                return;
            }

            if (_placingRing)
            {
                EndPlacement();
                AddinUtil.Log("Ring placement cancelled.");
                return;
            }

            EndPlacement();
            _placingRing = true;
            HookGraphicControls();
            foreach (GraphicControl control in _controls) EnterPartSelection(control);
            AddinUtil.Log("Click the robot where the status ring's centre should be (e.g. the middle of the top of the head). " +
                          "Press 'Place Ring' again to cancel.");
        }
        public bool HasStation { get { return _station != null; } }
        public bool HasButtons { get { return _hotspots.Count > 0; } }

        /// <summary>Thread-safe snapshot of the dome positions (station coordinates, metres), used by VR.</summary>
        public DomeInfo[] DomeSnapshot { get { return _snapshot; } }

        /// <summary>Presses a robot button (3D click or VR controller). Safe to call from any thread.</summary>
        public void Press(RobotButtonKind kind, string source)
        {
            AddinUtil.RunOnMain(() =>
            {
                AddinUtil.Log(Text(kind) + " button on the robot pressed (" + source + ").");
                if (kind == RobotButtonKind.Lock) _motionLock.RequestLock();
                else _motionLock.RequestRelease();
            });
        }

        /// <summary>Highlights a dome while a VR controller touches it. Safe to call from any thread.</summary>
        public void SetHover(RobotButtonKind kind, bool hover)
        {
            AddinUtil.RunOnMain(() =>
            {
                Hotspot hotspot;
                if (!_hotspots.TryGetValue(kind, out hotspot)) return;
                foreach (TemporaryGraphic marker in hotspot.Markers.Values)
                {
                    if (!marker.IsDeleted) marker.Highlight(hover, Color.Yellow);
                }
            });
        }

        /// <summary>Draws the domes in 3D views opened after start-up (e.g. the VR view).</summary>
        public void RefreshViews()
        {
            AddinUtil.RunOnMain(HookGraphicControls);
        }

        public void Initialize()
        {
            GraphicPicker.GraphicPick += OnGraphicPick; // static: raised for clicks in every 3D view
            GraphicControl.ActiveGraphicControlChanged += OnActiveGraphicControlChanged;
            Project.ActiveProjectChanged += OnActiveProjectChanged;

            Station station = Station.ActiveStation;
            if (station != null) AttachStation(station);
        }

        // ------------------------------------------------------------------ ribbon commands

        /// <summary>Starts (or, if already active, cancels) placing a button by clicking on the robot.</summary>
        public void BeginPlacement(RobotButtonKind kind)
        {
            if (_station == null)
            {
                AddinUtil.Log("Open a station first.");
                return;
            }

            if (_placing == kind)
            {
                EndPlacement();
                AddinUtil.Log("Button placement cancelled.");
                return;
            }

            EndPlacement();
            _placing = kind;
            HookGraphicControls();
            foreach (GraphicControl control in _controls) EnterPartSelection(control);

            AddinUtil.Log("Click the spot on the robot (e.g. a gray button on the wrist) that should become the " +
                          Text(kind) + " button. Press 'Set " + kind + " Button' again to cancel.");
        }

        public void RemoveAll()
        {
            EndPlacement();
            foreach (Hotspot hotspot in _hotspots.Values.ToList())
            {
                RemoveMarkers(hotspot);
                RemoveAttribute(hotspot.Kind);
            }

            _hotspots.Clear();
            UnwatchRobots();
            RefreshSnapshot();
            AddinUtil.Log("Robot buttons removed. Save the station to keep this change.");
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
            LoadHotspots();
        }

        private void DetachStation()
        {
            if (_station == null) return;

            EndPlacement();
            foreach (Hotspot hotspot in _hotspots.Values) RemoveMarkers(hotspot);
            _hotspots.Clear();
            UnwatchRobots();
            RefreshSnapshot();
            _station = null;
        }

        // ------------------------------------------------------------------ 3D views

        private void OnActiveGraphicControlChanged(object sender, EventArgs e)
        {
            AddinUtil.RunOnMain(HookGraphicControls);
        }

        private void HookGraphicControls()
        {
            foreach (GraphicControl control in GraphicControl.GetAllGraphicControls())
            {
                if (control == null || control.IsDisposed || control.Picker == null || _controls.Contains(control))
                    continue;

                _controls.Add(control);
                control.Disposed += OnControlDisposed;

                foreach (Hotspot hotspot in _hotspots.Values) DrawMarker(hotspot, control);
                if (_placing.HasValue) EnterPartSelection(control);
            }
        }

        private void OnControlDisposed(object sender, EventArgs e)
        {
            GraphicControl control = sender as GraphicControl;
            if (control == null) return;

            _controls.Remove(control);
            _savedSelectionModes.Remove(control);
            foreach (Hotspot hotspot in _hotspots.Values) hotspot.Markers.Remove(control);
        }

        // ------------------------------------------------------------------ clicks

        private void OnGraphicPick(object sender, GraphicPickEventArgs e)
        {
            try
            {
                if (_placingRing)
                {
                    PlaceRing(e);
                    return;
                }

                if (_placing.HasValue)
                {
                    PlaceButton(_placing.Value, e);
                    return;
                }

                RobotButtonKind? hit = HitTest(e);
                if (!hit.HasValue) return;

                e.CancelSelection = true; // don't also select the robot
                Press(hit.Value, "3D view click");
            }
            catch (Exception ex)
            {
                AddinUtil.Log("Robot button error: " + ex.Message, LogMessageSeverity.Error);
            }
        }

        private RobotButtonKind? HitTest(GraphicPickEventArgs e)
        {
            TemporaryGraphic picked = e.PickedTemporaryGraphic;
            if (picked != null && picked.Tag is RobotButtonKind)
                return (RobotButtonKind)picked.Tag;

            if (e.PickedObject == null || _hotspots.Count == 0) return null;

            Mechanism robot = FindMechanism(e.PickedObject);
            if (robot == null) return null;

            RobotButtonKind? best = null;
            double bestDistance = ClickTolerance;
            foreach (Hotspot hotspot in _hotspots.Values)
            {
                if (!ReferenceEquals(hotspot.Robot, robot)) continue;

                double distance = hotspot.WorldPoint.Distance(e.PickedPosition);
                if (distance <= bestDistance)
                {
                    best = hotspot.Kind;
                    bestDistance = distance;
                }
            }

            return best;
        }

        private void PlaceButton(RobotButtonKind kind, GraphicPickEventArgs e)
        {
            e.CancelSelection = true;

            Mechanism robot = e.PickedObject != null ? FindMechanism(e.PickedObject) : null;
            if (robot == null)
            {
                AddinUtil.Log("That is not part of a robot. Click the spot on the robot where the " + Text(kind) +
                              " button should be.", LogMessageSeverity.Warning);
                return;
            }

            GraphicComponent link = FindLink(robot, e.PickedObject, e.PickedPosition);
            if (link == null)
            {
                AddinUtil.Log("Could not tell which part of the robot was clicked. Try again.", LogMessageSeverity.Warning);
                return;
            }

            Vector3 local = link.Transform.GlobalMatrix.Inverse().MultiplyPoint(e.PickedPosition);

            Hotspot previous;
            if (_hotspots.TryGetValue(kind, out previous)) RemoveMarkers(previous);

            Hotspot hotspot = new Hotspot(kind, robot, link, local);
            _hotspots[kind] = hotspot;
            WatchRobot(robot);
            foreach (GraphicControl control in _controls) DrawMarker(hotspot, control);

            RefreshSnapshot();
            bool saved = SaveAttribute(hotspot);
            EndPlacement();

            AddinUtil.Log(Text(kind) + " button placed on '" + robot.Name + "' (" + link.Name + ")." +
                          (saved ? " Save the station to keep it." : " It works until the station is closed."));
        }

        // ------------------------------------------------------------------ placement helpers

        private void EnterPartSelection(GraphicControl control)
        {
            if (_savedSelectionModes.ContainsKey(control)) return;

            // Part-level picking reports the clicked link instead of the whole robot.
            _savedSelectionModes[control] = control.Picker.SelectionMode;
            control.Picker.SelectionMode = SelectionModes.Part;
        }

        private void PlaceRing(GraphicPickEventArgs e)
        {
            e.CancelSelection = true;

            Mechanism robot = e.PickedObject != null ? FindMechanism(e.PickedObject) : null;
            if (robot == null)
            {
                AddinUtil.Log("That is not part of a robot. Click the spot on the robot where the ring should be.",
                    LogMessageSeverity.Warning);
                return;
            }

            GraphicComponent link = FindLink(robot, e.PickedObject, e.PickedPosition);
            if (link == null)
            {
                AddinUtil.Log("Could not tell which part of the robot was clicked. Try again.", LogMessageSeverity.Warning);
                return;
            }

            Vector3 local = link.Transform.GlobalMatrix.Inverse().MultiplyPoint(e.PickedPosition);
            EndPlacement();
            _ring.Place(robot, link, local);
        }

        private void EndPlacement()
        {
            _placing = null;
            _placingRing = false;
            foreach (KeyValuePair<GraphicControl, SelectionModes> saved in _savedSelectionModes)
            {
                try
                {
                    if (!saved.Key.IsDisposed) saved.Key.Picker.SelectionMode = saved.Value;
                }
                catch
                {
                    // view is going away; nothing to restore
                }
            }

            _savedSelectionModes.Clear();
        }

        internal static Mechanism FindMechanism(ProjectObject picked)
        {
            for (ProjectObject current = picked; current != null; current = current.Parent)
            {
                Mechanism mechanism = current as Mechanism;
                if (mechanism != null) return mechanism;
            }

            return null;
        }

        /// <summary>
        /// The rigid robot link that was clicked: the picked part itself when picking at Part level,
        /// otherwise the smallest link whose bounding box contains the picked point.
        /// </summary>
        internal static GraphicComponent FindLink(Mechanism robot, ProjectObject picked, Vector3 position)
        {
            for (ProjectObject current = picked; current != null && !ReferenceEquals(current, robot); current = current.Parent)
            {
                GraphicComponent component = current as GraphicComponent;
                if (component != null) return component;
            }

            GraphicComponent best = null;
            double bestVolume = double.MaxValue;
            foreach (GraphicComponent candidate in Descendants(robot))
            {
                BoundingBox box = candidate.GetBoundingBox(true);
                if (!box.IsValid() || !box.Expand(BoxTolerance).Contains(position))
                    continue;

                double volume = box.Volume();
                if (volume < bestVolume)
                {
                    best = candidate;
                    bestVolume = volume;
                }
            }

            return best;
        }

        internal static IEnumerable<GraphicComponent> Descendants(ProjectObject root)
        {
            foreach (ProjectObject child in root.Children)
            {
                GraphicComponent component = child as GraphicComponent;
                if (component == null) continue;

                yield return component;
                foreach (GraphicComponent nested in Descendants(component)) yield return nested;
            }
        }

        // ------------------------------------------------------------------ markers

        private void DrawMarker(Hotspot hotspot, GraphicControl control)
        {
            if (control.TemporaryGraphics == null) return;

            TemporaryGraphic old;
            if (hotspot.Markers.TryGetValue(control, out old) && !old.IsDeleted) old.Delete();

            Color color = hotspot.Kind == RobotButtonKind.Lock ? Color.Red : Color.LimeGreen;
            TemporaryGraphic marker = control.TemporaryGraphics.DrawSphere(Vector3.ZeroVector, MarkerRadius, color);
            marker.Pickable = true;
            marker.Tag = hotspot.Kind;
            marker.Matrix = new Matrix4(hotspot.WorldPoint);
            hotspot.Markers[control] = marker;
            control.Invalidate();
        }

        private static void RemoveMarkers(Hotspot hotspot)
        {
            foreach (KeyValuePair<GraphicControl, TemporaryGraphic> pair in hotspot.Markers)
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

            hotspot.Markers.Clear();
        }

        private void WatchRobot(Mechanism robot)
        {
            if (_watchedRobots.Add(robot)) robot.JointValuesChanged += OnJointValuesChanged;
        }

        private void UnwatchRobots()
        {
            foreach (Mechanism robot in _watchedRobots) robot.JointValuesChanged -= OnJointValuesChanged;
            _watchedRobots.Clear();
        }

        private void OnJointValuesChanged(object sender, EventArgs e)
        {
            if (AddinUtil.IsMainThread) UpdateMarkers();
            else AddinUtil.RunOnMain(UpdateMarkers);
        }

        /// <summary>Keeps the spheres on their links while the robot moves.</summary>
        private void UpdateMarkers()
        {
            foreach (Hotspot hotspot in _hotspots.Values)
            {
                Matrix4 pose = new Matrix4(hotspot.WorldPoint);
                foreach (TemporaryGraphic marker in hotspot.Markers.Values)
                {
                    if (!marker.IsDeleted) marker.Matrix = pose;
                }
            }

            RefreshSnapshot();
        }

        /// <summary>Publishes the current dome positions for the VR handler (GUI thread).</summary>
        private void RefreshSnapshot()
        {
            _snapshot = _hotspots.Values.Select(h => new DomeInfo(h.Kind, h.WorldPoint)).ToArray();
        }

        // ------------------------------------------------------------------ persistence (station attributes)

        private static string Key(RobotButtonKind kind)
        {
            return AttributePrefix + kind + "Button";
        }

        private bool SaveAttribute(Hotspot hotspot)
        {
            try
            {
                string key = Key(hotspot.Kind);
                string value = string.Join(";", new[]
                {
                    hotspot.Robot.Name,
                    hotspot.Link.Name,
                    hotspot.LocalPoint.x.ToString("R", CultureInfo.InvariantCulture),
                    hotspot.LocalPoint.y.ToString("R", CultureInfo.InvariantCulture),
                    hotspot.LocalPoint.z.ToString("R", CultureInfo.InvariantCulture),
                });

                if (_station.Attributes.ContainsAttributeKey(key)) _station.Attributes.Remove(key);
                _station.Attributes.Add(key, value);
                return true;
            }
            catch (Exception ex)
            {
                AddinUtil.Log("Could not store the button position in the station: " + ex.Message,
                    LogMessageSeverity.Warning);
                return false;
            }
        }

        private void RemoveAttribute(RobotButtonKind kind)
        {
            try
            {
                string key = Key(kind);
                if (_station != null && _station.Attributes.ContainsAttributeKey(key)) _station.Attributes.Remove(key);
            }
            catch (Exception ex)
            {
                AddinUtil.Log("Could not remove the stored button position: " + ex.Message, LogMessageSeverity.Warning);
            }
        }

        private void LoadHotspots()
        {
            foreach (RobotButtonKind kind in new[] { RobotButtonKind.Lock, RobotButtonKind.Release })
            {
                object raw;
                if (!_station.Attributes.TryGetValue(Key(kind), out raw)) continue;

                string[] parts = (raw as string ?? string.Empty).Split(';');
                double x, y, z;
                if (parts.Length != 5 ||
                    !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out x) ||
                    !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out y) ||
                    !double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out z))
                {
                    AddinUtil.Log("Stored " + Text(kind) + " button position is unreadable; place it again.",
                        LogMessageSeverity.Warning);
                    continue;
                }

                Mechanism robot = Descendants(_station).OfType<Mechanism>().FirstOrDefault(m => m.Name == parts[0]);
                GraphicComponent link = robot == null ? null : Descendants(robot).FirstOrDefault(c => c.Name == parts[1]);
                if (link == null)
                {
                    AddinUtil.Log("Robot or link for the " + Text(kind) + " button ('" + parts[0] + "' / '" + parts[1] +
                                  "') is no longer in the station; place it again.", LogMessageSeverity.Warning);
                    continue;
                }

                Hotspot hotspot = new Hotspot(kind, robot, link, new Vector3(x, y, z));
                _hotspots[kind] = hotspot;
                WatchRobot(robot);
                foreach (GraphicControl control in _controls) DrawMarker(hotspot, control);
            }

            RefreshSnapshot();
            if (_hotspots.Count > 0)
                AddinUtil.Log("Robot buttons restored: " + string.Join(", ", _hotspots.Keys.Select(Text)) + ".");
        }

        private static string Text(RobotButtonKind kind)
        {
            return kind == RobotButtonKind.Lock ? "LOCK" : "RELEASE";
        }

        // ------------------------------------------------------------------ data

        private sealed class Hotspot
        {
            public Hotspot(RobotButtonKind kind, Mechanism robot, GraphicComponent link, Vector3 localPoint)
            {
                Kind = kind;
                Robot = robot;
                Link = link;
                LocalPoint = localPoint;
                Markers = new Dictionary<GraphicControl, TemporaryGraphic>();
            }

            public RobotButtonKind Kind { get; private set; }
            public Mechanism Robot { get; private set; }
            public GraphicComponent Link { get; private set; }
            public Vector3 LocalPoint { get; private set; }
            public Dictionary<GraphicControl, TemporaryGraphic> Markers { get; private set; }

            public Vector3 WorldPoint
            {
                get { return Link.Transform.GlobalMatrix.MultiplyPoint(LocalPoint); }
            }
        }
    }
}
