using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using ABB.Robotics.RobotStudio;
using ABB.Robotics.RobotStudio.Environment;
using ABB.Robotics.RobotStudio.Stations;

namespace RobotStudio_PauseResume
{
    internal enum LockState
    {
        /// <summary>Programmed motion permitted. No highlight.</summary>
        Released,

        /// <summary>Lock requested, not yet confirmed. Gate closed. Orange.</summary>
        Locking,

        /// <summary>Robot confirmed held (simulation paused / RAPID stopped). Gate closed. Red.</summary>
        Locked,

        /// <summary>Gate closed, but the hold could not be confirmed. Orange.</summary>
        LockUnconfirmed,
    }

    /// <summary>
    /// Pause/Resume motion lock (v2).
    ///
    /// Lock    = hold the robot exactly where it is and remember it:
    ///           - simulation running  → Simulator.PauseAsync() (robot stays mid-move, RAPID keeps its place);
    ///           - RAPID running outside the simulation → Rapid.Stop(Immediate) (program pointer kept).
    /// Release = continue the rest of the program from there:
    ///           - Simulator.ResumeAsync(), or Rapid.Start(Regain, Continuous) for RAPID stopped by Lock.
    /// While locked, Play is refused, and a resume started from RobotStudio itself is paused again.
    /// The robot is red only once the hold is confirmed. Locked by default when a station opens.
    ///
    /// All members run on the GUI thread, except the volatile flags read by ControllerLink.
    /// </summary>
    internal sealed class MotionLock
    {
        private static readonly TimeSpan SimulationTimeout = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan RapidStopTimeout = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan ConfirmTimeout = TimeSpan.FromSeconds(25);
        private const double MovedTolerance = 0.001; // radians

        private readonly List<ControllerLink> _links = new List<ControllerLink>();
        private readonly List<ControllerLink> _rapidToContinue = new List<ControllerLink>();
        private readonly Dictionary<Mechanism, double[]> _rememberedJoints = new Dictionary<Mechanism, double[]>();
        private readonly JogGuard _jogGuard = new JogGuard(); // blocks manual moves while Locked

        /// <summary>Raised on every state change (the status ring recolours itself).</summary>
        public event Action<LockState> StateChanged;

        /// <summary>When this returns true, the status ring shows the state and the robot keeps its normal colour.</summary>
        public Func<bool> HasStatusRing { get; set; }

        private Station _station;
        private volatile bool _motionAllowed;     // false = locked; this is the default
        private volatile bool _busy;
        private volatile bool _simulationActive;  // simulation running or paused
        private bool _continueSimulation;         // Lock paused the simulation → Release resumes it
        private LockState _state = LockState.Locking;
        private int _operation;                   // bumped to invalidate an in-flight sequence

        public bool IsMotionAllowed { get { return _motionAllowed; } }
        public bool IsBusy { get { return _busy; } }
        public bool HasStation { get { return _station != null; } }
        public LockState State { get { return _state; } }

        public void Initialize()
        {
            Simulator.Starting += OnSimulationStarting;
            Simulator.StateChanged += OnSimulationStateChanged;
            Project.ActiveProjectChanged += OnActiveProjectChanged;
            UpdateSimulationFlag(Simulator.State);

            AddinUtil.Log("Robot Pause/Resume add-in loaded. Programmed motion is LOCKED by default. " +
                          "Lock pauses the robot where it is; Release continues the program.");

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
                    AddinUtil.Log("Busy: wait for the current operation to finish.");
                    return;
                }

                await LockAsync("Lock pressed");
            }
            catch (Exception ex)
            {
                AddinUtil.Log("LOCK FAILED: " + ex.Message, LogMessageSeverity.Error);
            }
        }

        public async void RequestRelease()
        {
            try
            {
                if (_busy)
                {
                    AddinUtil.Log("Busy: wait for the current operation to finish.");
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

                await ReleaseAsync();
            }
            catch (Exception ex)
            {
                AddinUtil.Log("RELEASE FAILED: " + ex.Message, LogMessageSeverity.Error);
            }
        }

        // ------------------------------------------------------------------ lock: hold and remember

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

                // 1) Simulation running → PAUSE it (not stop), so Release can continue from exactly here.
                if (Simulator.State == SimulationState.Running)
                {
                    AddinUtil.Log("Lock: pausing the simulation...");
                    Task pause = Simulator.PauseAsync();
                    Task first = await Task.WhenAny(pause, Task.Delay(SimulationTimeout));
                    await AddinUtil.SwitchToMain();
                    if (op != _operation) return;

                    if (first == pause && pause.IsFaulted)
                        problems.Add("simulation pause failed: " + pause.Exception.GetBaseException().Message);
                }

                SimulationState simulation = Simulator.State;
                UpdateSimulationFlag(simulation);

                if (simulation == SimulationState.Paused)
                {
                    _continueSimulation = true;
                    confirmed.Add("simulation paused");
                }
                else if (simulation == SimulationState.Running)
                {
                    problems.Add("simulation is still running");
                }
                else
                {
                    _continueSimulation = false;
                    confirmed.Add("simulation not running");

                    // 2) No simulation: stop RAPID that runs on its own, remembering it to continue on Release.
                    List<ControllerLink> links = _links.ToList();
                    Task<StopCheck[]> checks = Task.WhenAll(links.Select(l => l.ConfirmRapidStoppedAsync(RapidStopTimeout)));
                    bool inTime = await Task.WhenAny(checks, Task.Delay(ConfirmTimeout)) == checks;
                    await AddinUtil.SwitchToMain();
                    if (op != _operation) return;

                    if (!inTime) problems.Add("controller confirmation timed out");
                    else if (checks.IsFaulted) problems.Add(checks.Exception.GetBaseException().Message);
                    else
                    {
                        for (int i = 0; i < links.Count; i++)
                        {
                            StopCheck check = checks.Result[i];
                            (check.Confirmed ? confirmed : problems).Add(check.Detail);
                            if (check.WasRunning && !_rapidToContinue.Contains(links[i])) _rapidToContinue.Add(links[i]);
                        }
                    }

                    if (links.Count == 0) confirmed.Add("no virtual controller in the station");
                }

                // 3) Remember where the robot is.
                RememberRobotPositions();
                bool willContinue = _continueSimulation || _rapidToContinue.Count > 0;

                if (problems.Count == 0)
                {
                    SetState(LockState.Locked);
                    AddinUtil.Log("Robot LOCKED (" + reason + "). Confirmed: " + string.Join("; ", confirmed) + ". " +
                                  (willContinue
                                      ? "Remembered position: " + DescribeRememberedPositions() +
                                        ". 'Release (Continue)' continues from here."
                                      : "Nothing was running, so there is nothing to continue."));
                    if (willContinue) LogProgramPointers(op);
                }
                else
                {
                    SetState(LockState.LockUnconfirmed);
                    AddinUtil.Log("Lock NOT confirmed (" + reason + "): " + string.Join("; ", problems) +
                                  ". Programmed motion stays blocked; press Lock again to retry.",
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

        // ------------------------------------------------------------------ release: continue

        private async Task ReleaseAsync()
        {
            int op = ++_operation;
            _busy = true;

            bool continueSimulation = _continueSimulation && Simulator.State == SimulationState.Paused;
            List<ControllerLink> continueRapid = _rapidToContinue.ToList();
            string moved = DescribeMovedRobots();
            ClearMemory();

            try
            {
                // Open the gate before resuming, so the "resumed while locked" backstop does not pause it again.
                _motionAllowed = true;
                SetState(LockState.Released);

                if (moved != null)
                {
                    AddinUtil.Log("Note: " + moved + " was moved while locked (e.g. jogged). The program continues " +
                                  "from where it was held; the robot first returns to its path.", LogMessageSeverity.Warning);
                }

                if (continueSimulation)
                {
                    AddinUtil.Log("Release: continuing the simulation from where it was locked...");
                    Task resume = Simulator.ResumeAsync();
                    Task first = await Task.WhenAny(resume, Task.Delay(SimulationTimeout));
                    await AddinUtil.SwitchToMain();
                    if (op != _operation) return;

                    if (first == resume && resume.IsFaulted)
                        AddinUtil.Log("Robot RELEASED, but the simulation could not continue: " +
                                      resume.Exception.GetBaseException().Message + ". Press Play to continue.",
                                      LogMessageSeverity.Warning);
                    else if (Simulator.State == SimulationState.Running)
                        AddinUtil.Log("Robot RELEASED: the simulation continues from the remembered position.");
                    else
                        AddinUtil.Log("Robot RELEASED, but the simulation is " + Simulator.State +
                                      ". Press Play to continue.", LogMessageSeverity.Warning);
                }
                else if (continueRapid.Count > 0)
                {
                    AddinUtil.Log("Release: continuing RAPID from where it was stopped...");
                    Task<StopCheck[]> starts = Task.WhenAll(continueRapid.Select(l => l.ResumeRapidAsync()));
                    bool inTime = await Task.WhenAny(starts, Task.Delay(ConfirmTimeout)) == starts;
                    await AddinUtil.SwitchToMain();
                    if (op != _operation) return;

                    if (!inTime)
                        AddinUtil.Log("Robot RELEASED, but continuing RAPID timed out. Start it manually.", LogMessageSeverity.Warning);
                    else if (starts.IsFaulted)
                        AddinUtil.Log("Robot RELEASED, but RAPID could not continue: " +
                                      starts.Exception.GetBaseException().Message, LogMessageSeverity.Warning);
                    else
                        foreach (StopCheck start in starts.Result)
                            AddinUtil.Log("Robot RELEASED: " + start.Detail + ".",
                                start.Confirmed ? LogMessageSeverity.Information : LogMessageSeverity.Warning);
                }
                else
                {
                    AddinUtil.Log("Robot RELEASED: nothing was interrupted, so nothing continues by itself. " +
                                  "Press Play to start.");
                }
            }
            finally
            {
                if (op == _operation) _busy = false;
            }
        }

        // ------------------------------------------------------------------ simulation gate

        /// <summary>Refuse to start the simulation while locked.</summary>
        private void OnSimulationStarting(object sender, CancelEventArgs e)
        {
            if (_motionAllowed) return;

            e.Cancel = true;
            AddinUtil.Log("Simulation start BLOCKED: the robot is locked. Press 'Release (Continue)' first.",
                LogMessageSeverity.Warning);
        }

        private void OnSimulationStateChanged(object sender, EventArgs e)
        {
            AddinUtil.RunOnMain(() =>
            {
                SimulationState state = Simulator.State;
                UpdateSimulationFlag(state);
                if (_motionAllowed || _busy) return;

                if (state == SimulationState.Running)
                {
                    // e.g. RobotStudio's Play/Resume pressed while locked: hold the robot again, keep the position.
                    _continueSimulation = true;
                    AddinUtil.Log("Simulation resumed while the robot is LOCKED; pausing it again. " +
                                  "Use 'Release (Continue)'.", LogMessageSeverity.Warning);
                    Task.Run(async () =>
                    {
                        await AddinUtil.SwitchToMain(); // run outside this event handler
                        try { await Simulator.PauseAsync(); }
                        catch (Exception ex) { AddinUtil.Log("Could not pause the simulation: " + ex.Message, LogMessageSeverity.Error); }
                    });
                }
                else if (state == SimulationState.Stopped && _continueSimulation)
                {
                    _continueSimulation = false;
                    AddinUtil.Log("The simulation was stopped while locked, so Release cannot continue it any more. " +
                                  "After releasing, press Play.", LogMessageSeverity.Warning);
                }
            });
        }

        private void UpdateSimulationFlag(SimulationState state)
        {
            _simulationActive = state == SimulationState.Running || state == SimulationState.Paused;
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
            ClearMemory();
            _station = null;
            _operation++;
            _busy = false;
            _motionAllowed = false;
            _state = LockState.Locking;
        }

        private void SyncControllerLinks()
        {
            if (_station == null) return;

            foreach (RsIrc5Controller controller in _station.Irc5Controllers)
            {
                if (!_links.Any(l => ReferenceEquals(l.StationController, controller)))
                    _links.Add(new ControllerLink(controller, () => _motionAllowed, () => _simulationActive));
            }
        }

        // ------------------------------------------------------------------ remembered position

        private void RememberRobotPositions()
        {
            _rememberedJoints.Clear();
            if (_station == null) return;

            foreach (GraphicComponent component in _station.GraphicComponents)
            {
                Mechanism robot = component as Mechanism;
                if (robot == null || robot.MechanismType != MechanismType.Robot) continue;

                try { _rememberedJoints[robot] = robot.GetJointValues(); }
                catch { /* robot without joint values: nothing to remember */ }
            }
        }

        private string DescribeRememberedPositions()
        {
            if (_rememberedJoints.Count == 0) return "n/a";

            return string.Join("; ", _rememberedJoints.Select(pair =>
                pair.Key.Name + " [" + string.Join(", ", pair.Value.Select((value, i) =>
                    "J" + (i + 1) + " " + (value * 180.0 / Math.PI).ToString("0.0", CultureInfo.InvariantCulture) + " deg")) + "]"));
        }

        /// <summary>Names of robots whose joints changed since Lock (e.g. jogged), or null.</summary>
        private string DescribeMovedRobots()
        {
            var moved = new List<string>();
            foreach (KeyValuePair<Mechanism, double[]> pair in _rememberedJoints)
            {
                double[] now;
                try { now = pair.Key.GetJointValues(); }
                catch { continue; }

                if (now.Length != pair.Value.Length) continue;
                for (int i = 0; i < now.Length; i++)
                {
                    if (Math.Abs(now[i] - pair.Value[i]) > MovedTolerance)
                    {
                        moved.Add("'" + pair.Key.Name + "'");
                        break;
                    }
                }
            }

            return moved.Count == 0 ? null : string.Join(", ", moved);
        }

        /// <summary>Best effort, after the lock is confirmed: where the RAPID program will continue.</summary>
        private async void LogProgramPointers(int op)
        {
            try
            {
                Task<string[]> all = Task.WhenAll(_links.Select(l => l.DescribeProgramPointerAsync()));
                if (await Task.WhenAny(all, Task.Delay(ConfirmTimeout)) != all || all.IsFaulted) return;

                await AddinUtil.SwitchToMain();
                if (op != _operation) return;

                string text = string.Join("; ", all.Result.Where(s => s != null));
                if (text.Length > 0) AddinUtil.Log("Program will continue from: " + text + ".");
            }
            catch
            {
                // purely informational
            }
        }

        private void ClearMemory()
        {
            _continueSimulation = false;
            _rapidToContinue.Clear();
            _rememberedJoints.Clear();
        }

        // ------------------------------------------------------------------ appearance

        private void SetState(LockState state)
        {
            _state = state;

            // Manual moves are blocked only once the robot is confirmed held (red), and freed before any motion.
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

                    robot.Highlight(false, Color.Red); // restore original color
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
