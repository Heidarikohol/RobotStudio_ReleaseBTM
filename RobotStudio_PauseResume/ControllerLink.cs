using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using ABB.Robotics.RobotStudio;
using ABB.Robotics.RobotStudio.Stations;
using ConnectionType = ABB.Robotics.Controllers.ConnectionType;
using ControllerInfo = ABB.Robotics.Controllers.ControllerInfo;
using ExecutionMode = ABB.Robotics.Controllers.RapidDomain.ExecutionMode;
using ExecutionStatus = ABB.Robotics.Controllers.RapidDomain.ExecutionStatus;
using ExecutionStatusChangedEventArgs = ABB.Robotics.Controllers.RapidDomain.ExecutionStatusChangedEventArgs;
using Mastership = ABB.Robotics.Controllers.Mastership;
using NetworkScanner = ABB.Robotics.Controllers.Discovery.NetworkScanner;
using PcController = ABB.Robotics.Controllers.Controller;
using ProgramPosition = ABB.Robotics.Controllers.RapidDomain.ProgramPosition;
using RapidTask = ABB.Robotics.Controllers.RapidDomain.Task;
using RegainMode = ABB.Robotics.Controllers.RapidDomain.RegainMode;
using RsSystemState = ABB.Robotics.RobotStudio.Stations.SystemState;
using StartResult = ABB.Robotics.Controllers.RapidDomain.StartResult;
using StopMode = ABB.Robotics.Controllers.RapidDomain.StopMode;

namespace RobotStudio_PauseResume
{
    /// <summary>Result of a stop or resume operation on one controller.</summary>
    internal sealed class StopCheck
    {
        public StopCheck(bool confirmed, string detail, bool wasRunning = false)
        {
            Confirmed = confirmed;
            Detail = detail;
            WasRunning = wasRunning;
        }

        public bool Confirmed { get; private set; }
        public string Detail { get; private set; }

        /// <summary>True if RAPID was running and this operation stopped it (so Release should continue it).</summary>
        public bool WasRunning { get; private set; }
    }

    /// <summary>
    /// One long-lived PC SDK connection to one *station* virtual controller (same as v1), plus:
    /// - remembers whether Lock stopped running RAPID, and can continue it (<see cref="ResumeRapidAsync"/>);
    /// - reports the program pointer, so the Output window shows where the program will continue;
    /// - the watchdog leaves RAPID alone while the simulation is paused (that pause *is* the lock).
    /// Every PC SDK call runs on a background thread; the GUI thread is never blocked.
    /// </summary>
    internal sealed class ControllerLink : IDisposable
    {
        private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(15);

        private readonly RsIrc5Controller _station;
        private readonly Func<bool> _isMotionAllowed;
        private readonly Func<bool> _isSimulationActive;
        private readonly object _sync = new object();

        private PcController _controller;                 // guarded by _sync
        private int _generation;                          // guarded by _sync
        private string _lastError;                        // guarded by _sync
        private Task _connectTask = Task.FromResult(0);   // GUI thread only
        private int _stopInFlight;                        // Interlocked flag for the watchdog
        private volatile bool _disposed;

        /// <summary>Create on the GUI thread.</summary>
        public ControllerLink(RsIrc5Controller stationController, Func<bool> isMotionAllowed, Func<bool> isSimulationActive)
        {
            _station = stationController;
            _isMotionAllowed = isMotionAllowed;
            _isSimulationActive = isSimulationActive;
            Name = stationController.Name;

            _station.SystemStateChanged += OnSystemStateChanged;
            if (_station.SystemState == RsSystemState.Started)
                BeginConnect();
        }

        public string Name { get; private set; }

        public RsIrc5Controller StationController
        {
            get { return _station; }
        }

        // ------------------------------------------------------------------ lifetime (GUI thread)

        private void OnSystemStateChanged(object sender, EventArgs e)
        {
            AddinUtil.RunOnMain(() =>
            {
                if (_disposed) return;

                RsSystemState state = _station.SystemState;
                if (state == RsSystemState.Started)
                {
                    AddinUtil.Log("Virtual controller '" + Name + "' started; connecting...");
                    BeginConnect();
                }
                else if (state == RsSystemState.Stopping ||
                         state == RsSystemState.Stopped ||
                         state == RsSystemState.Restarting)
                {
                    Disconnect("controller " + state);
                }
            });
        }

        private void BeginConnect()
        {
            string systemId = _station.SystemId;
            int generation;
            PcController previous;
            lock (_sync)
            {
                generation = ++_generation;
                previous = _controller;
                _controller = null;
            }

            ReleaseInBackground(previous);
            _connectTask = Task.Run(() => Connect(systemId, generation));
        }

        private void Disconnect(string reason)
        {
            PcController previous;
            lock (_sync)
            {
                _generation++;
                previous = _controller;
                _controller = null;
            }

            if (previous != null)
            {
                AddinUtil.Log("Disconnected from virtual controller '" + Name + "' (" + reason + ").");
                ReleaseInBackground(previous);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _station.SystemStateChanged -= OnSystemStateChanged;
            Disconnect("station closed");
        }

        // ------------------------------------------------------------------ operations (call on GUI thread)

        /// <summary>
        /// Confirms RAPID is stopped (outside the simulation), stopping it if needed.
        /// <see cref="StopCheck.WasRunning"/> tells whether it had to be stopped. Never throws.
        /// </summary>
        public Task<StopCheck> ConfirmRapidStoppedAsync(TimeSpan rapidTimeout)
        {
            RsSystemState state = _station.SystemState;
            if (state != RsSystemState.Started)
            {
                return Task.FromResult(new StopCheck(true,
                    "'" + Name + "' is not running (" + state + "), so RAPID cannot execute"));
            }

            Task connecting = EnsureConnecting();
            return Task.Run(async () =>
            {
                if (!await WaitForConnection(connecting).ConfigureAwait(false))
                    return new StopCheck(false, "'" + Name + "': connection timed out");
                return EnsureStopped(rapidTimeout);
            });
        }

        /// <summary>
        /// Continues RAPID from its program pointer (regaining the path), after Lock stopped it outside the
        /// simulation. Needs Rapid mastership and Auto mode. Never throws.
        /// </summary>
        public Task<StopCheck> ResumeRapidAsync()
        {
            Task connecting = EnsureConnecting();
            return Task.Run(async () =>
            {
                if (!await WaitForConnection(connecting).ConfigureAwait(false))
                    return new StopCheck(false, "'" + Name + "': connection timed out");

                PcController controller = Current;
                if (controller == null) return new StopCheck(false, "'" + Name + "': not connected");

                try
                {
                    if (controller.Rapid.ExecutionStatus == ExecutionStatus.Running)
                        return new StopCheck(true, "'" + Name + "': RAPID is already running");

                    StartResult result;
                    using (Mastership.Request(controller)) // controller-level mastership (the non-obsolete overload)
                    {
                        result = controller.Rapid.Start(RegainMode.Regain, ExecutionMode.Continuous);
                    }

                    return result == StartResult.Ok
                        ? new StopCheck(true, "'" + Name + "': RAPID continues from where it was stopped")
                        : new StopCheck(false, "'" + Name + "': RAPID start returned " + result);
                }
                catch (Exception ex)
                {
                    return new StopCheck(false, "'" + Name + "': " + ex.Message);
                }
            });
        }

        /// <summary>
        /// Describes where each RAPID task's program pointer is (e.g. "T_ROB1 at Module1/Path_10 line 23").
        /// Best effort: returns null if it cannot be read. Never throws.
        /// </summary>
        public Task<string> DescribeProgramPointerAsync()
        {
            if (_station.SystemState != RsSystemState.Started) return Task.FromResult<string>(null);

            Task connecting = _connectTask;
            return Task.Run(async () =>
            {
                if (!await WaitForConnection(connecting).ConfigureAwait(false)) return null;

                PcController controller = Current;
                if (controller == null) return null;

                try
                {
                    var parts = new List<string>();
                    foreach (RapidTask task in controller.Rapid.GetTasks())
                    {
                        ProgramPosition position = task.ProgramPointer;
                        if (position == null || string.IsNullOrEmpty(position.Module)) continue;

                        string line = position.Range != null && position.Range.Begin.Row > 0
                            ? " line " + position.Range.Begin.Row
                            : string.Empty;
                        parts.Add(task.Name + " at " + position.Module + "/" + position.Routine + line);
                    }

                    return parts.Count == 0 ? null : "'" + Name + "': " + string.Join(", ", parts);
                }
                catch
                {
                    return null;
                }
            });
        }

        private Task EnsureConnecting()
        {
            bool reconnect;
            lock (_sync) reconnect = _controller == null && _connectTask.IsCompleted;
            if (reconnect && _station.SystemState == RsSystemState.Started) BeginConnect(); // retry after a failure
            return _connectTask;
        }

        private static async Task<bool> WaitForConnection(Task connecting)
        {
            Task first = await Task.WhenAny(connecting, Task.Delay(ConnectTimeout)).ConfigureAwait(false);
            return first == connecting;
        }

        // ------------------------------------------------------------------ background work

        private void Connect(string systemId, int generation)
        {
            PcController controller = null;
            try
            {
                controller = ConnectToStationController(systemId);

                if (!controller.IsVirtual)
                    throw new InvalidOperationException("the controller is not virtual; refusing to use it");

                controller.Rapid.ExecutionStatusChanged += OnExecutionStatusChanged;
                ExecutionStatus status = controller.Rapid.ExecutionStatus;

                bool installed;
                lock (_sync)
                {
                    installed = !_disposed && generation == _generation;
                    if (installed)
                    {
                        _controller = controller;
                        _lastError = null;
                    }
                }

                if (!installed)
                {
                    Release(controller);
                    return;
                }

                controller = null; // ownership handed to _controller
                AddinUtil.Log("Connected to virtual controller '" + Name + "' (RAPID " + status + ").");

                if (status == ExecutionStatus.Running && !_isMotionAllowed() && !_isSimulationActive())
                    StopBecauseLocked("RAPID was already running");
            }
            catch (Exception ex)
            {
                lock (_sync)
                {
                    if (generation == _generation) _lastError = ex.Message;
                }

                if (controller != null) Release(controller);
                AddinUtil.Log("Could not connect to virtual controller '" + Name + "': " + ex.Message,
                    LogMessageSeverity.Error);
            }
        }

        /// <summary>
        /// Connects by system id; falls back to network discovery restricted to virtual controllers.
        /// RobotStudio owns the connection and its logon: add-ins must not call Logon/Logoff.
        /// The third Connect argument means "validate the SSL certificate" (RobotWare 7).
        /// </summary>
        private PcController ConnectToStationController(string systemId)
        {
            Guid id;
            bool hasId = Guid.TryParse(systemId, out id);
            if (hasId)
            {
                try
                {
                    return PcController.Connect(id, ConnectionType.RobotStudio, true);
                }
                catch (Exception ex)
                {
                    AddinUtil.Log("Direct connection to '" + Name + "' failed (" + ex.Message +
                                  "); trying network discovery...", LogMessageSeverity.Warning);
                }
            }

            NetworkScanner scanner = new NetworkScanner();
            scanner.Scan();

            ControllerInfo match = null;
            foreach (ControllerInfo info in scanner.GetControllers())
            {
                if (!info.IsVirtual) continue;

                bool same = hasId
                    ? info.SystemId == id
                    : string.Equals(info.SystemName, Name, StringComparison.OrdinalIgnoreCase);
                if (!same) continue;

                if (match != null)
                    throw new InvalidOperationException("more than one virtual controller matches '" + Name + "'");
                match = info;
            }

            if (match == null)
                throw new InvalidOperationException("virtual controller not found by network discovery");

            return PcController.Connect(match, ConnectionType.RobotStudio, true);
        }

        /// <summary>
        /// PC SDK event thread: must return quickly. Only RAPID started *outside* the simulation is stopped;
        /// while the simulation is paused or running, the simulation gate owns the lock.
        /// </summary>
        private void OnExecutionStatusChanged(object sender, ExecutionStatusChangedEventArgs e)
        {
            if (e.Status == ExecutionStatus.Running && !_isMotionAllowed() && !_isSimulationActive())
                Task.Run(() => StopBecauseLocked("RAPID start detected"));
        }

        private void StopBecauseLocked(string reason)
        {
            if (Interlocked.Exchange(ref _stopInFlight, 1) == 1) return;
            try
            {
                PcController controller = Current;
                if (controller == null) return;

                controller.Rapid.Stop(StopMode.Immediate);
                AddinUtil.Log(reason + " on '" + Name + "' while the robot is LOCKED; RAPID was stopped. " +
                              "Press 'Release (Continue)' to allow motion.", LogMessageSeverity.Warning);
            }
            catch (Exception ex)
            {
                AddinUtil.Log("Could not stop RAPID on '" + Name + "': " + ex.Message, LogMessageSeverity.Error);
            }
            finally
            {
                Interlocked.Exchange(ref _stopInFlight, 0);
            }
        }

        private StopCheck EnsureStopped(TimeSpan timeout)
        {
            PcController controller = Current;
            if (controller == null)
            {
                string error;
                lock (_sync) error = _lastError;
                return new StopCheck(false, "'" + Name + "': not connected" + (error != null ? " (" + error + ")" : ""));
            }

            try
            {
                if (controller.Rapid.ExecutionStatus == ExecutionStatus.Stopped)
                    return new StopCheck(true, "'" + Name + "': RAPID stopped");

                // Immediate stop keeps the program pointer, so Release can continue from here.
                controller.Rapid.Stop(StopMode.Immediate);

                Stopwatch watch = Stopwatch.StartNew();
                while (watch.Elapsed < timeout)
                {
                    if (controller.Rapid.ExecutionStatus == ExecutionStatus.Stopped)
                        return new StopCheck(true, "'" + Name + "': RAPID stopped mid-program (will continue on release)", true);
                    Thread.Sleep(100);
                }

                return new StopCheck(false, "'" + Name + "': RAPID still " + controller.Rapid.ExecutionStatus +
                                            " after " + timeout.TotalSeconds + " s");
            }
            catch (Exception ex)
            {
                return new StopCheck(false, "'" + Name + "': " + ex.Message);
            }
        }

        private PcController Current
        {
            get { lock (_sync) return _controller; }
        }

        private void ReleaseInBackground(PcController controller)
        {
            if (controller != null)
                Task.Run(() => Release(controller));
        }

        private void Release(PcController controller)
        {
            try { controller.Rapid.ExecutionStatusChanged -= OnExecutionStatusChanged; } catch { }
            try { controller.Dispose(); } catch { }
        }
    }
}
