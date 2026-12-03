using System;
using System.Collections.Generic;
using ABB.Robotics.RobotStudio;
using ABB.Robotics.RobotStudio.Stations;

namespace RobotStudio_PauseResume
{
    /// <summary>
    /// While the robot is LOCKED, keeps every robot in the station exactly where it was locked: if anything moves a
    /// joint (Freehand jog joint / linear / reorient, the Jog dialogs, the virtual FlexPendant, grabbing the robot in
    /// VR, ...), the joints are immediately put back, including the virtual controller (SetJointValues(..., true)).
    ///
    /// Engaged by MotionLock only once the lock is confirmed (red), and released before any motion is allowed again.
    /// GUI thread.
    /// </summary>
    internal sealed class JogGuard
    {
        private const double Tolerance = 1e-4;   // radians (or metres for linear joints)
        private static readonly TimeSpan MessageInterval = TimeSpan.FromSeconds(3);

        private readonly Dictionary<Mechanism, double[]> _held = new Dictionary<Mechanism, double[]>();
        private readonly Dictionary<Mechanism, EventHandler> _handlers = new Dictionary<Mechanism, EventHandler>();
        private bool _restoring;
        private DateTime _lastMessage = DateTime.MinValue;

        public bool Engaged { get { return _held.Count > 0; } }

        /// <summary>Records the current joints of every robot in the station and starts holding them.</summary>
        public void Engage(Station station)
        {
            Disengage();
            if (station == null) return;

            foreach (GraphicComponent component in station.GraphicComponents)
            {
                Mechanism robot = component as Mechanism;
                if (robot == null || robot.MechanismType != MechanismType.Robot) continue;

                double[] joints;
                try { joints = robot.GetJointValues(); }
                catch { continue; }

                Mechanism captured = robot;
                EventHandler handler = (sender, e) => OnJointValuesChanged(captured);
                _held[robot] = joints;
                _handlers[robot] = handler;
                robot.JointValuesChanged += handler;
            }
        }

        public void Disengage()
        {
            foreach (KeyValuePair<Mechanism, EventHandler> pair in _handlers)
            {
                try { pair.Key.JointValuesChanged -= pair.Value; }
                catch { /* robot already removed */ }
            }

            _handlers.Clear();
            _held.Clear();
        }

        private void OnJointValuesChanged(Mechanism robot)
        {
            if (_restoring) return; // our own restore
            if (!AddinUtil.IsMainThread)
            {
                AddinUtil.RunOnMain(() => OnJointValuesChanged(robot));
                return;
            }

            double[] held;
            if (!_held.TryGetValue(robot, out held)) return;

            double[] now;
            try { now = robot.GetJointValues(); }
            catch { return; }
            if (!Moved(now, held)) return;

            _restoring = true;
            try
            {
                // Put the robot back, and the virtual controller with it; graphics only if the VC refuses.
                bool ok = false;
                try { ok = robot.SetJointValues(held, true); }
                catch { /* fall through */ }
                if (!ok) robot.SetJointValues(held, false);
            }
            catch (Exception ex)
            {
                AddinUtil.Log("Could not hold the robot in place: " + ex.Message, LogMessageSeverity.Warning);
            }
            finally
            {
                _restoring = false;
            }

            if (DateTime.UtcNow - _lastMessage > MessageInterval)
            {
                _lastMessage = DateTime.UtcNow;
                AddinUtil.Log("The robot is LOCKED: moving it by hand (jogging) is blocked. Release it first.",
                    LogMessageSeverity.Warning);
            }
        }

        private static bool Moved(double[] now, double[] held)
        {
            if (now.Length != held.Length) return true;
            for (int i = 0; i < now.Length; i++)
            {
                if (Math.Abs(now[i] - held[i]) > Tolerance) return true;
            }

            return false;
        }
    }
}
