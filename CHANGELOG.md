# Changelog

## v1.3.0 / v2.3.0 (in testing): 2026-12-03 (ring colours, Left/Right, no red arm)

Backup of the previous version: release / tags **v1.2.0** and **v2.2.0**.

### Changed (both add-ins)
- **The arm is never coloured any more**; only the status ring shows the state (it is red from the start).
- The ring placement is also remembered **per robot model** in the user settings, so a station without a saved ring
  still gets the ring automatically (red at start). *Remove Ring* also forgets that default.

### Added
- **Ring Colors** ribbon group: *Locked Color...* / *Released Color...* open the Windows colour palette; *Reset
  Colors*. Saved per user (`RingLockedColor` / `RingReleasedColor` in `settings.ini`).
- Ring **Left / Right** and **Forward / Back** (±5 mm across the ring axis) next to Up / Down; *Turn* now keeps the
  ring's centre in place.
- `SettingsFile.cs`: one shared per-user settings store (VR distances, ring colours, default ring per robot model).
  Rings saved by v1.2 / v2.2 still load.

## v1.2.0 / v2.2.0 (in testing): 2026-12-03 (no manual moves while locked, status ring)

### Added (both add-ins)
- **Locked = no manual moves**: `JogGuard` records each robot's joints when the lock is confirmed (red), and any
  jog (Freehand, Jog dialogs, FlexPendant, VR grab) is reverted immediately, including the virtual controller
  (`SetJointValues(held, true)`). Released before any motion is allowed again.
- **Status ring** (`StatusRing.cs`, ribbon group *Status Ring*): a ring the user places on the robot (click → centre on
  that robot part), red = locked, green = released, orange = lock in progress. Adjustable: Bigger/Smaller (radius),
  Thicker/Thinner, Turn (X/Y/Z axis of the part), Move Up/Down; follows the robot; saved in the station; visible in VR.
- While a ring exists, the arm keeps its normal colour (fallback: colour the arm when no ring is placed).

## v1.1.0 / v2.1.0 (in testing): 2026-12-03 (VR buttons)

### Added (both add-ins)
- Press the robot domes with the **VR controllers** while RobotStudio VR runs (ABB Education Tools *Activate VR*,
  Meta Quest 3): **touch + GRIP** (pointer tip within 5 cm; the dome lights yellow and the controller ticks) or
  **laser + GRIP/TRIGGER** (laser hit within 3.5 cm). Haptic feedback, 0.6 s debounce, press consumed so other VR
  modes ignore it. See [docs/VR.md](docs/VR.md).
- Uses RobotStudio's built-in VR API (`RobotStudio.API.Internal`, as ABB Education Tools does); if it's missing,
  only VR buttons are disabled.
- New project reference: `RobotStudio 2025\Bin\RobotStudio.Services.Graphics.dll` (`VrPicker`).
- **Adjustable VR distances**: ribbon **VR** group with *Touch distance* (default 5 cm) and *Laser distance* (default
  3.5 cm) dropdowns. They apply immediately and are saved per user in `%APPDATA%\RobotControlAddin\settings.ini`
  (hand-editable, 0.5–50 cm, shared by v1 and v2).
- Confirmed working in a Meta Quest 3 by the user (2026-12-03).

## v2.0.0 (in testing): 2026-12-01 (Robot Pause/Resume, separate add-in)

New add-in in `RobotStudio_PauseResume/`; v1 is unchanged. See [docs/PAUSE_RESUME.md](docs/PAUSE_RESUME.md).

### Added
- **Lock (Pause)**: pauses the simulation (`Simulator.PauseAsync`) so the robot holds exactly where it is; RAPID started
  outside the simulation is stopped with its program pointer kept. Remembers joint values and shows the program pointer.
- **Release (Continue)**: resumes the simulation (`Simulator.ResumeAsync`) or continues RAPID
  (`Rapid.Start(Regain, Continuous)` with mastership) from where Lock held it.
- Resuming the simulation from RobotStudio while locked is paused again; Play stays refused while locked.
- "Moved while locked" warning if the robot was jogged during the lock.
- Same default lock, colors and robot domes as v1 (dome positions shared with v1).
- `tools/Install-Addin.ps1 -Addin ReleaseBTM|PauseResume` switches between v1 and v2 (only one installed at a time).

## v1.0.0: 2026-12-01 (Robot Control: Lock / Release)

First complete version, confirmed working by the user in RobotStudio 2025.5 (station `test_v3`, GoFa CRB 15000).

### Added
- **Locked by default**: at add-in load and every time a station opens.
- **Simulation gate**: Play is refused while locked (`Simulator.Starting` cancel).
- **Lock** stops the simulation (`Simulator.StopAsync`) and confirms RAPID stopped before turning the robot red;
  **orange** = lock not confirmed (reason in the Output window).
- **RAPID watchdog**: RAPID started outside the simulation while locked is stopped again.
- **Robot Buttons**: clickable red (Lock) / green (Release) domes placed on the robot itself (e.g. the gray buttons on
  the GoFa wrist), following the robot and saved in the station.
- `tools/Install-Addin.ps1` to install or remove the add-in manifest.
- Documentation: SETUP, USER_GUIDE, TESTING, DESIGN, DEVLOG.

### Fixed (compared to the original ChatGPT version)
- RobotStudio froze and showed `C0040403: No response from controller. Timeout` when locking during a simulation:
  blocking PC SDK calls on the GUI thread. Now all controller calls run in the background.
- The robot was not locked at startup (no station-lifecycle handling).
- Lock was only a one-time stop; Play still worked afterwards.
- The robot's color could show "locked" without the stop being confirmed.

## v0: original (tag `original-chatgpt-version`)
- Ribbon tab with Lock Robot / Release Robot, red highlight, synchronous RAPID stop via `NetworkScanner`.
