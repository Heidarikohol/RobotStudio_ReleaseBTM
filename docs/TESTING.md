# Manual test checklist (RobotStudio 2025.5, station `test_v3`)

All add-in messages appear in RobotStudio's **Output** window under the category **Robot Control**.
If a step fails, copy the Output lines into the issue or chat; they include the reason.

## 0. Deploy the new build
1. In RobotStudio, **save the station**, then close RobotStudio completely. It locks the add-in DLL.
2. Build (Visual Studio → Build, or the MSBuild command in the README). The output goes to `bin\Debug`, which is
   where the installed manifest (`Common Files\ABB\RobotStudio\Addins\RobotStudio_ReleaseBTM.rsaddin`) points.
3. Start RobotStudio **normally** (not with F5 from Visual Studio; see note below) and open `test_v3`.

> **Note on F5 debugging:** the project's debug settings start RobotStudio with `/addin:bin\Debug\RobotStudio_ReleaseBTM.rsaddin`,
> while the installed manifest (`autoLoad="true"`) also loads the same add-in. Both have the same `ApplicationId`,
> which can load it twice. Use one or the other.

## 1. Tests

| # | Action | Expected |
|---|--------|----------|
| T1 | Open the station | Output: `Robot Control add-in loaded…`, `Station 'test_v3' is active: robot LOCKED by default…`, then `Robot LOCKED (station opened). Confirmed: …`. The robot turns **red** (briefly orange first). When the controller is up: `Connected to virtual controller 'Controller1' (RAPID Stopped).` **Release Robot** is enabled. |
| T2 | Press **Play** (Simulation tab) while locked | The simulation does **not** start. Warning: `Simulation start BLOCKED: the robot is locked…` |
| T3 | Press **Release Robot** | The robot returns to its normal color. Output: `Robot RELEASED…`. **Nothing moves.** **Release Robot** becomes disabled. |
| T4 | Press **Play** | The simulation runs normally. |
| T5 | While the robot is moving, press **Lock Robot** | RobotStudio stays responsive (no freeze, no `C0040403`). The robot turns orange, the simulation stops, then the robot turns **red**. Output: `Robot LOCKED (Lock Robot pressed). Confirmed: simulation stopped; 'Controller1': RAPID stopped…` |
| T6 | Press **Play** again | Blocked, as in T2. |
| T7 | While locked, start RAPID **outside** the simulation (Controller tab → RAPID → Start, or the virtual FlexPendant) | RAPID is stopped again almost immediately. Warning: `RAPID start detected on 'Controller1' while the robot is LOCKED; RAPID was stopped…` |
| T8 | Close the station and reopen it | Locked and red again (T1). |
| T9 | Release, Play, then Lock and Release several times quickly | Buttons disable while an operation runs. Color always matches the last confirmed state. |
| T10 | *(Expected limitation)* Jog the robot (Freehand or Jog joint) while locked | **Jogging still works**: it is not programmed motion. See DESIGN.md §6. |

### Robot buttons (clickable domes on the wrist)

| # | Action | Expected |
|---|--------|----------|
| T11 | **Set Lock Button**, then click a gray button on the wrist | The ribbon button shows pressed while waiting. A **red dome** appears at the click. Output: `LOCK button placed on '…' (…)`. The robot is **not** selected by that click. |
| T12 | **Set Release Button**, then click the other gray button | A **green dome** appears there. |
| T13 | Release with the ribbon, Play, and watch the domes | The domes **move with the wrist** during the simulation. |
| T14 | Click the **red dome** while the robot moves | Same as **Lock Robot** (T5): the simulation stops and the robot turns red. Click the **green dome**: same as **Release Robot** (T3). |
| T15 | Save the station, close it and reopen it | Output: `Robot buttons restored: LOCK, RELEASE.` Both domes are back in the same places. |

### Color legend
- **Red**: locked, and the stop has been confirmed.
- **Orange**: lock requested; the stop is not (yet) confirmed. Motion is still blocked. The Output window says why.
- **Normal color**: released; programmed motion is permitted.
