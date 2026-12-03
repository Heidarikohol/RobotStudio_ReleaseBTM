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
| T10 | Jog the robot (Freehand jog joint / linear, Jog dialog) while **locked (red)** | The arm **snaps back** to where it was locked. Output (at most every 3 s): `The robot is LOCKED: moving it by hand (jogging) is blocked. Release it first.` After **Release**, jogging works normally. |

### Robot buttons (clickable domes on the wrist)

| # | Action | Expected |
|---|--------|----------|
| T11 | **Set Lock Button**, then click a gray button on the wrist | The ribbon button shows pressed while waiting. A **red dome** appears at the click. Output: `LOCK button placed on '…' (…)`. The robot is **not** selected by that click. |
| T12 | **Set Release Button**, then click the other gray button | A **green dome** appears there. |
| T13 | Release with the ribbon, Play, and watch the domes | The domes **move with the wrist** during the simulation. |
| T14 | Click the **red dome** while the robot moves | Same as **Lock Robot** (T5): the simulation stops and the robot turns red. Click the **green dome**: same as **Release Robot** (T3). |
| T15 | Save the station, close it and reopen it | Output: `Robot buttons restored: LOCK, RELEASE.` Both domes are back in the same places. |

### Status ring (v1.2 / v2.2)

| # | Action | Expected |
|---|--------|----------|
| T16 | **Place Ring**, click the middle of the top of the robot's head | A ring appears there; the **arm returns to its normal colour**; the ring is red (locked) or green (released). Output: `Status ring placed on '…' (…), radius 6 cm…` |
| T17 | **Turn** a few times | The ring switches between the three axes of the clicked part; pick the one that goes around the head |
| T18 | **Bigger / Smaller**, **Thicker / Thinner**, **Move Up / Down** | The ring resizes / moves; Output shows the new radius, thickness, axis and offset |
| T19 | **Release** → ring **green**; **Lock** → ring **orange** briefly, then **red** | The arm itself is never coloured while the ring exists |
| T20 | Play, then watch the ring | It moves with the robot's head |
| T21 | Save, close and reopen the station | Output: `Status ring restored (radius … cm).` Same place and size |
| T22 | **Remove Ring** | The ring disappears; the whole arm shows the lock colour again (red when locked) |
| T23 | VR: activate VR while locked | The ring is visible in the headset (red), and grabbing / jogging the robot in VR is blocked (it snaps back) |

### v1.3 / v2.3: colours, Left/Right, no red arm

| # | Action | Expected |
|---|--------|----------|
| T24 | Open the station (ring placed before) | Only the **ring** is red; the **arm is never red** (not even while locking: then the ring is orange) |
| T25 | Open a *different* station with the same robot model that has no ring saved | The ring appears automatically: `Status ring placed from your saved ring for '…'`, red |
| T26 | **Left / Right / Forward / Back** | The ring slides sideways (5 mm per click); **Turn** keeps the centre in place |
| T27 | **Locked Color...**, pick e.g. blue → OK | The Windows colour palette opens; the ring turns blue while locked; Output `Locked colour set to #0000FF.` |
| T28 | **Released Color...**, pick e.g. white; then Release | The ring is white while released |
| T29 | Restart RobotStudio | The chosen colours are kept |
| T30 | **Reset Colors** | Back to red / green |

### Color legend
(Shown by the **status ring** when one is placed; otherwise by the whole arm.)
- **Red**: locked, and the stop has been confirmed. The robot can't be moved by hand.
- **Green** (ring only): released.
- **Orange**: lock requested; the stop is not (yet) confirmed. Motion is still blocked. The Output window says why.
- **Normal color**: released; programmed motion is permitted.
