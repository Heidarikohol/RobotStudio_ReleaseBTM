# Design: default-locked motion authorization add-in

Target: ABB RobotStudio 2025.5 (build 25.5.11605.0), RobotStudio SDK 2025, .NET Framework 4.8,
virtual controller only (station `test_v3`, GoFa CRB 15000 on `Controller1`).

Every API named below was checked against the installed SDK
(`C:\Program Files (x86)\ABB\SDK\RobotStudio 2025 SDK`): its XML documentation, plus
reflection over the actual DLLs. Nothing is taken from newer RobotStudio versions.

---

## 1. Findings on the original code

| # | Problem | Cause |
|---|---------|-------|
| 0 | RobotStudio has not been running the current code | `bin\Debug\RobotStudio_ReleaseBTM.dll` was built at 12:03, but `Class1.cs` was last edited at 14:02, so the DLL is out of date. |
| A | Robot not locked at startup | `AddinMain()` runs before a station exists. `Station.ActiveStation` is `null` at that point, and nothing re-checks later. |
| B | `C0040403: No response from controller. Timeout` and the UI freezes | See section 2. |
| C | "Stop" is not "lock" | `isLocked` is a C# field that nothing inside RobotStudio ever reads, so Play simply starts the simulation again. |
| D | Color does not match the real state | The color is changed after the RAPID stop call without checking that execution actually stopped, and "Release" changes the color without any check. |

Smaller issues:
- `Controller.Connect(info, ConnectionType.RobotStudio, true)`: the 3rd argument is
  *"Validate the SSL certificate when connecting to a 7.x controller"*. It does not control logon.
  (That is correct for add-ins: the SDK docs say *"RobotStudio addins may not manually log on or off."*)
- A full `NetworkScanner.Scan()` and a new connection on every click is slow. The add-in can get the
  controller from the station itself (`Station.Irc5Controllers` → `RsIrc5Controller.SystemId`).
  That also guarantees the add-in only ever talks to **station virtual controllers**.
- The `ABB.Robotics.Controllers.PC` reference uses a fragile relative `..\..\..\..\..\Program Files (x86)`
  HintPath, while every other ABB reference uses `$(MSBuildProgramFiles32)`.

## 2. Why "Lock" froze RobotStudio (Problem B)

The ribbon click handler runs on **RobotStudio's main (GUI) thread** and makes three blocking calls in a row:

1. `NetworkScanner.Scan()`, a network discovery
2. `Controller.Connect(...)`
3. `controller.Rapid.Stop(StopMode.Immediate)`, which waits for the controller to acknowledge

During a simulation, the virtual controller runs in **simulated time**: it advances only as RobotStudio
steps the simulation, and the main thread drives that stepping. While the main thread is blocked in
`Rapid.Stop`, the simulation can't advance, so the controller can't finish the stop. The PC SDK call
waits until it times out (`C0040403`), and the UI stays frozen the whole time.

This is the most likely cause rather than a measured one, but the SDK itself warns about it in the
documentation for `Simulator.WaitForState`: *"Do not call Wait() on this task (may deadlock), await it instead."*

**Rule adopted:** the add-in never blocks the main thread on the controller or the simulator.
- Stop the simulation with the RobotStudio API `Simulator.StopAsync()` (awaited, not waited on).
- Make all PC SDK calls (connect, status, stop) on background threads, with timeouts.
- Send UI work (highlight, Output messages) back with `RobotStudioAPI.RunOnMainThread(...)`.

## 3. Why a single `WaitDI` is not a lock

`WaitDI diMotionPermission, 1;` at the top of `main` only gates execution that **passes that line**:

- Restarting after a stop continues from the program pointer and skips the check.
- "PP to Routine", "PP to Cursor", or a call from another routine also skips it.
- Clearing the signal while the robot is moving does **not** stop it.
- Writing a digital *input* from the add-in in Auto mode also needs the signal configured with
  `Access Level = All`, which is an EIO configuration change plus a controller restart.

A RAPID-level lock that holds up needs an interrupt (`ISignalDI` + `StopMove`/`StartMove`) connected from
START/RESTART event routines. That is invasive (EIO + SYS configuration + RAPID + restart), and it still
does not block jogging. **It is not required for this design**; see section 6.

## 4. Supported mechanisms found in the 2025 SDK

| Need | API (verified in the installed SDK) |
|------|--------------------------------|
| Block the Play button | `Simulator.Starting` is a `CancelEventHandler`: *"Raised before the simulation starts, giving clients a chance to abort the start"*. Set `e.Cancel = true`. |
| Stop a running simulation without blocking | `Simulator.StopAsync()`, `Simulator.State`, `Simulator.StateChanged` |
| Know when a station opens or closes | `Project.ActiveProjectChanged` (static), `Project.ActiveProject is Station` |
| Find the station's virtual controllers | `Station.Irc5Controllers` → `RsIrc5Controller` (`SystemId`, `Name`) |
| Know when a virtual controller is running | `RsIrc5Controller.SystemState` (`Starting/Connecting/Started/Stopping/Stopped/Restarting`) + `SystemStateChanged` |
| Connect to it from inside RobotStudio | `Controller.Connect(Guid systemId, ConnectionType.RobotStudio, bool)`. *"RobotStudio.exe must be the host … RobotStudio must already be connected"*, which is true once `SystemState == Started`. |
| Detect RAPID starting outside the simulation | `Rapid.ExecutionStatusChanged` (`ExecutionStatus.Running/Stopped`) |
| Stop RAPID | `Rapid.Stop(StopMode.Immediate)` (unlike `Rapid.Start`, the docs list no mastership requirement) |
| Back to the GUI thread | `RobotStudioAPI.RunOnMainThread(Action)` |
| Enable/disable ribbon buttons | `CommandBarButton.UpdateCommandUI` → `UpdateCommandUIEventArgs.Enabled` |

## 5. Architecture (implemented without changing the station)

```
            ┌─────────────────────── RobotStudio main thread ───────────────────────┐
 Ribbon ───►│ MotionLock (state machine)                                             │
 buttons    │   state: Released | Locking | Locked | LockUnconfirmed                 │
            │   gate : motionAllowed = (state == Released)  ← default false          │
            │                                                                        │
 Play ─────►│ Simulator.Starting  → if !motionAllowed: e.Cancel = true  (layer 1)    │
            │ Simulator.StateChanged → Running while locked? StopAsync (backstop)    │
            │ Project.ActiveProjectChanged → attach station → lock by default        │
            │ Highlight: Released = none, Locking/Unconfirmed = orange, Locked = red │
            └───────────────┬────────────────────────────────────────────────────────┘
                            │ Task.Run (never blocks the GUI thread)
            ┌───────────────▼────────── background threads ─────────────────────────┐
            │ ControllerLink (one per station virtual controller)                    │
            │   connects once when SystemState == Started; disposed on stop/close    │
            │   ExecutionStatusChanged → Running while locked → Rapid.Stop (layer 2) │
            │   ConfirmRapidStopped(timeout) → used before turning the robot red      │
            └────────────────────────────────────────────────────────────────────────┘
```

### State rules
- **Default = locked.** The gate is closed from `AddinMain()` on, and every time a station is opened.
- **Lock** closes the gate *immediately* (fail-safe), then:
  1. if the simulation is running or paused → `await Simulator.StopAsync()` (with a timeout);
  2. on a background thread, confirm RAPID `ExecutionStatus == Stopped` on every running station
     controller, issuing `Rapid.Stop(Immediate)` first if needed;
  3. **red** only when both are confirmed; otherwise **orange** = *LockUnconfirmed*, with the reason
     written to the Output window. The gate stays closed either way.
- **Release** opens the gate and removes the highlight. It never calls `Start`, so nothing moves until
  you press Play.
- While an operation is in progress, both buttons are disabled (no re-entrancy).

## 6. Known limitations (stated plainly)
- ~~Jogging is not blocked.~~ **Since v1.2 / v2.2 it is**: `JogGuard` records the robots' joints when the lock is
  confirmed and, on `Mechanism.JointValuesChanged`, puts them straight back with `SetJointValues(held, true)`
  (also moving the virtual controller back). It is reactive: a jog attempt can flicker for one frame. Moving the
  robot's base in the layout is not blocked.
- **Layer 2 reacts after the fact.** If RAPID is started from the Controller tab or the virtual
  FlexPendant while locked, the add-in stops it as soon as the status-change event arrives. The robot
  may move for a fraction of a second first.
- Controllers added to the station *after* it was opened are picked up on the next Lock/Release
  click or Play attempt.
- This is a simulation convenience, **not a safety function**. It does not touch, replace, or bypass
  SafeMove or any certified safety configuration, and it refuses to connect to any controller that is
  not a station virtual controller.

## 7. Clickable buttons on the robot (RobotButtons.cs)

Goal: use the gray buttons on the GoFa wrist in the 3D view as Lock / Release buttons.

| Need | API (verified in the installed SDK) |
|------|--------------------------------|
| Know where the user clicked in 3D | `GraphicPicker.GraphicPick`, a **static** event: `GraphicPickEventArgs.PickedObject`, `PickedPosition` (world, metres), `PickedTemporaryGraphic`, `CancelSelection` |
| Find the clicked robot link | Picking at `SelectionModes.Part` (set only while placing, then restored) → the link part; fallback: smallest link whose `GetBoundingBox(true)` contains the point |
| Keep the spot on the link while the robot moves | Store the point in the link frame: `link.Transform.GlobalMatrix.Inverse().MultiplyPoint(p)`; world = `GlobalMatrix.MultiplyPoint(local)`, recomputed on `Mechanism.JointValuesChanged` |
| Show a clickable dome | `GraphicControl.TemporaryGraphics.DrawSphere(...)` with `Pickable = true` and `Tag = Lock/Release`; red = Lock, green = Release |
| Keep the spots after closing the station | `Station.Attributes` keys `RobotControl.LockButton` / `RobotControl.ReleaseButton` = `robot;link;x;y;z` (saved with the station file) |

A click on a dome, or on the robot surface within 12 mm of it, calls the same `MotionLock.RequestLock()` /
`RequestRelease()` as the ribbon, and cancels the normal robot selection for that click.

The exact location of the gray buttons depends on the robot model. Instead of hard-coding coordinates,
the user clicks each button once (*Set Lock Button* / *Set Release Button*). That works for any robot.

## 8. Optional layer 3 (not implemented; needs your approval because it changes the station)
A virtual input `diMotionPermission` (Access Level `All`) written by the add-in, plus a RAPID system
module with an interrupt-based gate (`ISignalDI` → `StopMove`, connected from START/RESTART event
routines). It would enforce the lock inside the controller even if the add-in is not loaded. It needs
EIO and SYS configuration changes and a controller restart, and it still does not block jogging.
