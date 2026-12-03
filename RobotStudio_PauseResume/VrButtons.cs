using System;
using System.Runtime.CompilerServices;
using ABB.Robotics.Math;
using ABB.Robotics.RobotStudio;
using RobotStudio.API.Internal;         // RobotStudio's built-in VR (public but undocumented; ABB Education Tools uses it too)
using RobotStudio.Services.Graphics.VR; // VrPicker: RobotStudio's VR laser picking (Bin\RobotStudio.Services.Graphics.dll)

namespace RobotStudio_PauseResume
{
    /// <summary>
    /// Lets the VR controllers press the robot domes (see RobotButtons) while RobotStudio VR is running,
    /// for example after "Activate VR" in ABB Education Tools with a Meta Quest 3 through Quest Link.
    ///
    /// When a VR session starts, a <see cref="DomeVrHandler"/> is added to the session's update handlers.
    /// It runs every VR frame:
    ///   - Touch: a controller's pointer tip within the touch distance (default 5 cm) of a dome lights it yellow
    ///            and ticks the controller; squeezing GRIP presses it.
    ///   - Laser: squeezing GRIP or pulling the TRIGGER while the laser hits within the laser distance
    ///            (default 3.5 cm) of a dome presses it.
    /// Both distances are adjustable in the ribbon (VrSettings).
    /// A press calls the same Lock / Release as the ribbon (strong haptic pulse, 0.6 s debounce).
    ///
    /// The VR API is not part of the official SDK. Initialize is called inside try/catch, so on a RobotStudio
    /// version without this API only the VR buttons are disabled; everything else keeps working.
    /// </summary>
    internal static class VrButtons
    {
        private static RobotButtons _buttons;
        private static VrSession _session;
        private static DomeVrHandler _handler;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Initialize(RobotButtons buttons)
        {
            _buttons = buttons;
            VrEnvironment.SessionStarted += OnSessionStarted;
            VrEnvironment.SessionEnded += OnSessionEnded;
            if (VrEnvironment.Session != null) Attach(VrEnvironment.Session);
        }

        private static void OnSessionStarted(object sender, EventArgs e)
        {
            AddinUtil.RunOnMain(() => Attach(VrEnvironment.Session));
        }

        private static void OnSessionEnded(object sender, EventArgs e)
        {
            AddinUtil.RunOnMain(() =>
            {
                if (_session == null) return;
                Detach();
                AddinUtil.Log("VR session ended.");
            });
        }

        private static void Attach(VrSession session)
        {
            if (session == null || ReferenceEquals(session, _session)) return;

            Detach();
            _session = session;
            _handler = new DomeVrHandler(_buttons);
            session.UpdateHandlers.Add(_handler);
            _buttons.RefreshViews(); // draw the domes in the VR view as well

            AddinUtil.Log("VR session started: the robot buttons work in VR. Touch a dome with the controller (within " +
                          VrSettings.Format(VrSettings.TouchCm) + " cm) and squeeze GRIP, or aim the laser at it (within " +
                          VrSettings.Format(VrSettings.LaserCm) + " cm) and squeeze GRIP / pull the TRIGGER.");
            if (_buttons.DomeSnapshot.Length == 0)
                AddinUtil.Log("No robot buttons placed yet: use 'Set Lock Button' / 'Set Release Button' on the desktop first.",
                    LogMessageSeverity.Warning);
        }

        private static void Detach()
        {
            if (_handler != null)
            {
                _handler.ClearHover();
                try
                {
                    if (_session != null) _session.UpdateHandlers.Remove(_handler);
                }
                catch
                {
                    // the session is already gone
                }
            }

            _handler = null;
            _session = null;
        }
    }

    /// <summary>Per-frame VR logic for the robot domes. Called by RobotStudio's VR loop.</summary>
    internal sealed class DomeVrHandler : VrUpdateHandler
    {
        // Touch / laser thresholds are adjustable: see VrSettings (ribbon "VR" group, read every frame).
        private const double HintRadius = 0.5;      // metres: grip pressed this close to a dome → "come closer" hint
        private const int TickStrength = 1;         // haptic strengths as used by ABB Education Tools (1..4)
        private const int PressStrength = 3;
        private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(600);
        private static readonly TimeSpan MessageInterval = TimeSpan.FromSeconds(3);

        private readonly RobotButtons _buttons;
        private readonly VrPicker _picker = new VrPicker();
        private RobotButtonKind? _hoverLeft;
        private RobotButtonKind? _hoverRight;
        private bool _lockLit;
        private bool _releaseLit;
        private DateTime _lastPress = DateTime.MinValue;
        private DateTime _lastHint = DateTime.MinValue;
        private DateTime _lastError = DateTime.MinValue;

        public DomeVrHandler(RobotButtons buttons)
        {
            _buttons = buttons;
            AlwaysUpdate = true; // also run while another VR mode (e.g. Education Tools) is the active one
            Priority = -1000;    // RobotStudio runs handlers lowest Priority first: see presses before other modes
        }

        public override void Update(VrUpdateArgs args)
        {
            try
            {
                DomeInfo[] domes = _buttons.DomeSnapshot;
                HandleController(args, args.Left, domes, ref _hoverLeft);
                HandleController(args, args.Right, domes, ref _hoverRight);
                UpdateHighlights();
            }
            catch (Exception ex)
            {
                if (DateTime.UtcNow - _lastError > TimeSpan.FromSeconds(10))
                {
                    _lastError = DateTime.UtcNow;
                    AddinUtil.Log("VR robot buttons: " + ex.Message, LogMessageSeverity.Warning);
                }
            }
        }

        public void ClearHover()
        {
            _hoverLeft = null;
            _hoverRight = null;
            UpdateHighlights();
        }

        private void HandleController(VrUpdateArgs args, VrControllerUpdateArgs side, DomeInfo[] domes,
                                      ref RobotButtonKind? hover)
        {
            VrHandController controller = side == null ? null : side.Controller;
            if (controller == null || !controller.Available || domes.Length == 0)
            {
                hover = null;
                return;
            }

            // Touch: where is the controller's pointer tip (station coordinates)?
            double touchDistance;
            DomeInfo nearest = Nearest(domes, controller.PointerTransform.Translation, out touchDistance);
            RobotButtonKind? touching = nearest != null && touchDistance <= VrSettings.TouchRadius ? nearest.Kind : (RobotButtonKind?)null;
            if (touching.HasValue && touching != hover) controller.HapticFeedback(TickStrength);
            hover = touching;

            bool grip = side.PressEvent(VrHandControllerButton.Grip) == VrPressEvent.Pressed;
            bool trigger = side.PressEvent(VrHandControllerButton.Trigger) == VrPressEvent.Pressed;
            if (!grip && !trigger) return;

            DomeInfo target = null;
            string how = null;
            if (grip && touching.HasValue)
            {
                target = nearest;
                how = "touch + grip";
            }
            else
            {
                // Laser: let RobotStudio work out where this controller's pointer hits the station.
                PickData pick = _picker.PickNearest(Session, controller);
                if (pick.selectedObject != null)
                {
                    double laserDistance;
                    DomeInfo aimed = Nearest(domes, pick.rawPos, out laserDistance);
                    if (aimed != null && laserDistance <= VrSettings.LaserRadius)
                    {
                        target = aimed;
                        how = "laser + " + (grip ? "grip" : "trigger");
                    }
                }
            }

            if (target == null)
            {
                if (grip) HintIfClose(nearest, touchDistance);
                return;
            }

            args.Handled = true; // consume the press so other VR modes don't act on it as well
            if (DateTime.UtcNow - _lastPress < Debounce) return;

            _lastPress = DateTime.UtcNow;
            controller.HapticFeedback(PressStrength);
            _buttons.Press(target.Kind, "VR " + how + ", " + (controller.IsLeft ? "left" : "right") + " controller");
        }

        private void HintIfClose(DomeInfo nearest, double distance)
        {
            if (nearest == null || distance > Math.Max(HintRadius, 3 * VrSettings.TouchRadius) ||
                DateTime.UtcNow - _lastHint < MessageInterval) return;

            _lastHint = DateTime.UtcNow;
            AddinUtil.Log("VR: grip squeezed " + VrSettings.Format(Math.Round(distance * 100, 1)) + " cm from the " +
                          (nearest.Kind == RobotButtonKind.Lock ? "LOCK" : "RELEASE") +
                          " button. Touch it (within " + VrSettings.Format(VrSettings.TouchCm) +
                          " cm) or aim the laser at it. The distance can be changed in Robot Pause/Resume > VR.");
        }

        private void UpdateHighlights()
        {
            bool lockLit = _hoverLeft == RobotButtonKind.Lock || _hoverRight == RobotButtonKind.Lock;
            bool releaseLit = _hoverLeft == RobotButtonKind.Release || _hoverRight == RobotButtonKind.Release;

            if (lockLit != _lockLit) _buttons.SetHover(RobotButtonKind.Lock, lockLit);
            if (releaseLit != _releaseLit) _buttons.SetHover(RobotButtonKind.Release, releaseLit);
            _lockLit = lockLit;
            _releaseLit = releaseLit;
        }

        private static DomeInfo Nearest(DomeInfo[] domes, Vector3 point, out double distance)
        {
            DomeInfo best = null;
            distance = double.MaxValue;
            foreach (DomeInfo dome in domes)
            {
                double d = dome.Position.Distance(point);
                if (d < distance)
                {
                    distance = d;
                    best = dome;
                }
            }

            return best;
        }
    }
}
