using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using ABB.Robotics.RobotStudio;
using ABB.Robotics.RobotStudio.Environment;
using ABB.Robotics.RobotStudio.Stations;

namespace RobotStudio_ReleaseBTM
{
    internal enum LockState
    {
        /// <summary>Programmed motion permitted. No highlight.</summary>
        Released,

        /// <summary>Lock requested, stop not yet confirmed. Gate closed. Orange.</summary>
        Locking,

        /// <summary>Simulation and RAPID confirmed stopped. Gate closed. Red.</summary>
        Locked,

        /// <summary>Gate closed, but the stop could not be confirmed. Orange.</summary>
        LockUnconfirmed,
    }

    /// <summary>
    /// Default-locked motion authorization for the active station.
    ///
    /// Layer 1 (simulation gate): Simulator.Starting is cancelled while locked, so Play is refused.
    /// Layer 2 (RAPID watchdog):  see <see cref="ControllerLink"/>; RAPID started outside the
    ///                            simulation is stopped again while locked.
    /// The robot is shown red only after the stop has been confirmed.
    ///
    /// All members run on the GUI thread, except IsMotionAllowed, which any thread may read.
    /// </summary>
    internal sealed class MotionLock
    {
        private static readonly TimeSpan SimulationStopTimeout = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan RapidStopTimeout = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan ConfirmTimeout = TimeSpan.FromSeconds(25);

        private readonly List<ControllerLink> _links = new List<ControllerLink>();
        private readonly JogGuard _jogGuard = new JogGuard(); // blocks manual moves while Locked
        private Station _station;

        /// <summary>Raised on every state change (the status ring recolours itself).</summary>
        public event Action<LockState> StateChanged;

        /// <summary>When this returns true, the status ring shows the state and the robot keeps its normal colour.</summary>
        public Func<bool> HasStatusRing { get; set; }
        private volatile bool _motionAllowed;   // false = locked; this is the default
        private volatile bool _busy;
        private LockState _state = LockState.Locking;
        private int _operation;                 // bumped to invalidate an in-flight lock sequence

        public bool IsMotionAllowed { get { return _motionAllowed; } }
        public bool IsBusy { get { return _busy; } }
        public bool HasStation { get { return _station != null; } }
        public LockState State { get { return _state; } }

        public void Initialize()
        {
            Simulator.Starting += OnSimulationStarting;
            Simulator.StateChanged += OnSimulationStateChanged;
            Project.ActiveProjectChanged += OnActiveProjectChanged;

            AddinUtil.Log("Robot Control add-in loaded. Programmed motion is LOCKED by default.");

            Station station = Station.ActiveStation;
            if (station != null) AttachStation(station);
            else AddinUtil.Log("Waiting for a station to open...");
        }

        // ------------------------------------------------------------------ buttons

        public async void RequestLock()
        {
            try
            {
                if (_busy)
                {
                    AddinUtil.Log("Busy: wait for the current lock operation to finish.");
                    return;
                }

                await LockAsync("Lock Robot pressed");
            }
            catch (Exception ex)
            {
                AddinUtil.Log("LOCK FAILED: " + ex.Message, LogMessageSeverity.Error);
            }
        }

        public void RequestRelease()
        {
            if (_busy)
            {
                AddinUtil.Log("Busy: wait for the current lock operation to finish.");
                return;
            }

            if (_station == null)
            {
                AddinUtil.Log("No active station: nothing to release.");
                return;
            }

            if (_state == LockState.Released)
            {
                AddinUtil.Log("The robot is already released.");
                return;
            }

            // Releasing only opens the gate. It never starts the simulation or RAPID.
            _operation++;
            _motionAllowed = true;
            SetState(LockState.Released);
            AddinUtil.Log("Robot RELEASED: programmed motion is permitted. Nothing starts automatically; " +
                          "press Play to run the simulation.");
        }

        // ------------------------------------------------------------------ lock sequence

        private async Task LockAsync(string reason)
        {
            int op = ++_operation;
            _busy = true;
            _motionAllowed = false; // close the gate first: Play is refused from this moment on
            SetState(LockState.Locking);

            var confirmed = new List<string>();
            var problems = new List<string>();
            try
            {
                SyncControllerLinks();

                // 1) Stop the simulation with RobotStudio's own API. Awaited, never Wait()ed:
                //    blocking the GUI thread here is what froze RobotStudio before.
                if (IsSimulationActive)
                {
                    AddinUtil.Log("Lock: stopping the simulation...");
                    Task stop = Simulator.StopAsync();
                    Task first = await Task.WhenAny(stop, Task.Delay(SimulationStopTimeout));
                    await AddinUtil.SwitchToMain();
                    if (op != _operation) return;

                    if (first == stop && stop.IsFaulted)
                        problems.Add("simulation stop failed: " + stop.Exception.GetBaseException().Message);
                }

                if (IsSimulationActive) problems.Add("simulation is still " + Simulator.State);
                else confirmed.Add("simulation stopped");

                // 2) Confirm RAPID is stopped on every station virtual controller (background threads).
                Task<StopCheck[]> checks = Task.WhenAll(_links.Select(l => l.ConfirmRapidStoppedAsync(RapidStopTimeout)));
                bool inTime = await Task.WhenAny(checks, Task.Delay(ConfirmTimeout)) == checks;
                await AddinUtil.SwitchToMain();
                if (op != _operation) return;

                if (!inTime) problems.Add("controller confirmation timed out");
                else if (checks.IsFaulted) problems.Add(checks.Exception.GetBaseException().Message);
                else foreach (StopCheck check in checks.Result) (check.Confirmed ? confirmed : problems).Add(check.Detail);

                if (_links.Count == 0) confirmed.Add("no virtual controller in the station");

                // 3) Only now does the color change to red.
                if (problems.Count == 0)
                {
                    SetState(LockState.Locked);
                    AddinUtil.Log("Robot LOCKED (" + reason + "). Confirmed: " + string.Join("; ", confirmed) + ".");
                }
                else
                {
                    SetState(LockState.LockUnconfirmed);
                    AddinUtil.Log("Lock NOT confirmed (" + reason + "): " + string.Join("; ", problems) +
                                  ". Programmed motion stays blocked; press 'Lock Robot' to retry.",
                                  LogMessageSeverity.Warning);
                }
            }
            catch (Exception ex)
            {
                await AddinUtil.SwitchToMain();
                if (op == _operation)
                {
                    SetState(LockState.LockUnconfirmed);
                    AddinUtil.Log("Lock NOT confirmed (" + reason + "): " + ex.Message +
                                  ". Programmed motion stays blocked.", LogMessageSeverity.Error);
                }
            }
            finally
            {
                if (op == _operation) _busy = false;
            }
        }

        private static bool IsSimulationActive
        {
            get
            {
                SimulationState state = Simulator.State;
                return state == SimulationState.Running || state == SimulationState.Paused;
            }
        }

        // ------------------------------------------------------------------ simulation gate

        /// <summary>Layer 1: refuse to start the simulation while locked.</summary>
        private void OnSimulationStarting(object sender, CancelEventArgs e)
        {
            if (_motionAllowed) return;

            e.Cancel = true;
            AddinUtil.Log("Simulation start BLOCKED: the robot is locked. Press 'Release Robot' first.",
                LogMessageSeverity.Warning);
        }

        /// <summary>Backstop: if a simulation is running while locked anyway, stop it.</summary>
        private void OnSimulationStateChanged(object sender, EventArgs e)
        {
            AddinUtil.RunOnMain(() =>
            {
                if (_motionAllowed || _busy || Simulator.State != SimulationState.Running) return;

                AddinUtil.Log("Simulation is running while the robot is LOCKED; stopping it.", LogMessageSeverity.Warning);
                Task.Run(async () =>
                {
                    await AddinUtil.SwitchToMain(); // run outside this event handler
                    try { await Simulator.StopAsync(); }
                    catch (Exception ex) { AddinUtil.Log("Could not stop the simulation: " + ex.Message, LogMessageSeverity.Error); }
                });
            });
        }

        // ------------------------------------------------------------------ station lifecycle

        private void OnActiveProjectChanged(object sender, EventArgs e)
        {
            AddinUtil.RunOnMain(() =>
            {
                Station station = Project.ActiveProject as Station;
                if (station != null && ReferenceEquals(station, _station)) return; // same station: keep state

                DetachStation();
                if (station != null) AttachStation(station);
            });
        }

        private void AttachStation(Station station)
        {
            _station = station;
            _motionAllowed = false; // every station opens locked
            SyncControllerLinks();
            AddinUtil.Log("Station '" + station.Name + "' is active: robot LOCKED by default (" +
                          _links.Count + " virtual controller(s)).");
            Task ignored = LockAsync("station opened");
        }

        private void DetachStation()
        {
            if (_station == null) return;

            _jogGuard.Disengage();
            foreach (ControllerLink link in _links) link.Dispose();
            _links.Clear();
            _station = null;
            _operation++;
            _busy = false;
            _motionAllowed = false;
            _state = LockState.Locking;
        }

        /// <summary>Picks up controllers added to the station after it was opened.</summary>
        private void SyncControllerLinks()
        {
            if (_station == null) return;

            foreach (RsIrc5Controller controller in _station.Irc5Controllers)
            {
                if (!_links.Any(l => ReferenceEquals(l.StationController, controller)))
                    _links.Add(new ControllerLink(controller, () => _motionAllowed));
            }
        }

        // ------------------------------------------------------------------ appearance

        private void SetState(LockState state)
        {
            _state = state;

            // Manual moves are blocked only once the robot is confirmed still (red), and freed before any motion.
            if (state == LockState.Locked) _jogGuard.Engage(_station);
            else _jogGuard.Disengage();

            ApplyHighlight(state);
            Action<LockState> handler = StateChanged;
            if (handler != null) handler(state);
            UIEnvironment.UpdateUI();
        }

        /// <summary>Re-applies the colours, e.g. after the status ring was placed or removed.</summary>
        public void RefreshIndicator()
        {
            ApplyHighlight(_state);
            Action<LockState> handler = StateChanged;
            if (handler != null) handler(_state);
        }

        private void ApplyHighlight(LockState state)
        {
            Station station = _station;
            if (station == null) return;

            // With a status ring, the ring shows the state and the arm keeps its normal colour.
            bool ring = HasStatusRing != null && HasStatusRing();

            Color? color = null;
            if (ring) color = null;
            else if (state == LockState.Locked) color = Color.Red;
            else if (state == LockState.Locking || state == LockState.LockUnconfirmed) color = Color.Orange;

            try
            {
                foreach (GraphicComponent component in station.GraphicComponents)
                {
                    Mechanism robot = component as Mechanism;
                    if (robot == null) continue;

                    robot.Highlight(false, Color.Red); // restore original color (as tested)
                    if (color.HasValue) robot.Highlight(true, color.Value);
                }
            }
            catch (Exception ex)
            {
                AddinUtil.Log("Could not update the robot color: " + ex.Message, LogMessageSeverity.Error);
            }
        }
    }
}
