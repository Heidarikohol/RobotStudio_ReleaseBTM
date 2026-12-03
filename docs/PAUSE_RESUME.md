# v2: Robot Pause/Resume add-in

**Lock pauses the robot exactly where it is and remembers it. Release continues the rest of the program from there.**

v2 is a separate add-in (folder `RobotStudio_PauseResume/`). The original Lock/Release add-in (v1, repository
root) is unchanged and backed up as release **v1.0.0**.

## v1 vs v2

| | v1 Robot Control (Lock / Release) | v2 Robot Pause/Resume |
|---|---|---|
| Ribbon tab | **Robot Control** | **Robot Pause/Resume** |
| Lock during a simulation | **Stops** the simulation | **Pauses** the simulation: the robot holds mid-move, and RAPID keeps its place |
| Lock with RAPID running outside the simulation | Stops RAPID | Stops RAPID immediately, **keeping the program pointer** |
| Release | Allows motion; **nothing starts** | Allows motion and **continues the rest** of the program |
| Play while locked | Refused | Refused; a resume from RobotStudio itself is **paused again** |
| Remembers the position | – | Joint values + program pointer, shown in the Output window |
| Locked when a station opens | Yes | Yes |
| Robot colors (red / orange / normal) | Yes | Yes |
| Clickable domes on the robot | Yes | Yes (same saved positions, so domes placed in v1 also appear in v2) |

## Switching between v1 and v2

Only **one** add-in should be installed at a time. Close RobotStudio, open **PowerShell as Administrator** in the
repository folder, and run one of:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\tools\Install-Addin.ps1 -Addin PauseResume   # use v2 (removes v1)
.\tools\Install-Addin.ps1 -Addin ReleaseBTM    # back to v1 (removes v2)
```

Then start RobotStudio. You should see the tab **Robot Pause/Resume** (v2) or **Robot Control** (v1).

## Using v2

1. Open the station. The robot is **red** (locked by default; nothing to continue yet).
2. **Release (Continue)**, then **Play**. The program runs.
3. While the robot moves, click **Lock (Pause)** (or the red dome). The simulation **pauses**, and the robot stays
   exactly where it was and turns red. Output:
   ```
   Robot LOCKED (Lock pressed). Confirmed: simulation paused. Remembered position: CRB15000_5_95__02 [J1 12.3 deg, ...]. 'Release (Continue)' continues from here.
   Program will continue from: 'Controller1': T_ROB1 at Module1/Path_10 line 23.
   ```
4. Click **Release (Continue)** (or the green dome). The simulation **continues** from that point and the robot
   completes the rest of the path. Output: `Robot RELEASED: the simulation continues from the remembered position.`

### Behaviour in each situation

| Situation when you press Lock | Lock does | Release then does |
|-------------------------------|-----------|-------------------|
| Simulation running | `Simulator.PauseAsync()` | `Simulator.ResumeAsync()`: continues |
| Simulation already paused | Keeps it paused | Resumes |
| RAPID running outside the simulation (Controller tab / virtual FlexPendant) | `Rapid.Stop(Immediate)`; program pointer kept | `Rapid.Start(Regain, Continuous)` with mastership: continues from the program pointer |
| Nothing running | Blocks motion only | Allows motion; nothing starts (press Play) |
| You press RobotStudio's **Play/Resume** while locked | Paused again immediately (Output warning) | – |
| You press RobotStudio's **Stop** while locked | The simulation can no longer be continued (Output warning) | Allows motion; press Play to start again |

## Tests (v2)

| # | Action | Expected |
|---|--------|----------|
| R1 | Open the station | Red, `Robot LOCKED (station opened)… Nothing was running…` |
| R2 | **Play** while locked | Refused: `Simulation start BLOCKED…` |
| R3 | **Release (Continue)** | Normal color, `nothing was interrupted, so nothing continues by itself` |
| R4 | **Play**, then **Lock (Pause)** mid-path | The robot freezes in place (no return to home), turns red; Output shows remembered joints and `Program will continue from …` |
| R5 | **Release (Continue)** | The robot continues from the same spot and finishes the path |
| R6 | Lock, then RobotStudio's **Play** | It is paused again: `Simulation resumed while the robot is LOCKED; pausing it again` |
| R7 | Lock, jog the robot, Release | Warning `… was moved while locked …`; the program continues |
| R8 | Red dome / green dome | Same as Lock (Pause) / Release (Continue) |
| R9 | RAPID started from the Controller tab, Lock, Release | RAPID stops (pointer kept), then continues with `RAPID continues from where it was stopped` |

## How it works (verified in the installed RobotStudio 2025 SDK)

- `Simulator.PauseAsync()` / `Simulator.ResumeAsync()` / `Simulator.State`: pause and continue the simulation (awaited, never blocking the GUI thread).
- `Simulator.Starting` (cancel) and `Simulator.StateChanged`: refuse Play, and pause again if the simulation resumes while locked.
- `Rapid.Stop(StopMode.Immediate)` keeps the program pointer; `Mastership.Request(controller)` +
  `Rapid.Start(RegainMode.Regain, ExecutionMode.Continuous)` continues from it.
- `Task.ProgramPointer` (module / routine / row) for the "Program will continue from" message.
- `Mechanism.GetJointValues()` for the remembered position and the "moved while locked" check.
- While the simulation is **paused**, the RAPID watchdog deliberately leaves RAPID alone: the paused simulation
  *is* the hold, and stopping RAPID would make continuing impossible.

## Limitations
- Since v2.2 **jogging is blocked while locked** (the robot snaps back to the remembered position). If it was
  moved anyway (e.g. before the lock was confirmed), the program still continues from where it was
  held, and the controller first moves the robot back onto its path.
- If the simulation is **stopped** (not paused) while locked, it cannot be continued; Release then only allows motion.
- Simulation convenience only, **not a safety function**; virtual controllers only.
