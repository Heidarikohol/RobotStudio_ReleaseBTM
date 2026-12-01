# RobotStudio_ReleaseBTM: Robot Control add-in

An ABB RobotStudio 2025 add-in that keeps a **virtual** robot **locked by default**. It adds a
**Robot Control** ribbon tab with **Lock Robot** and **Release Robot** buttons. While the robot is
locked, programmed motion is blocked: the simulation's Play button is refused, and RAPID started any
other way is stopped. The robot is shown in red.

> Virtual simulation only. This is not a safety function and never connects to a physical robot.

- Design, root-cause analysis and limitations: [docs/DESIGN.md](docs/DESIGN.md)
- Step-by-step work log: [docs/DEVLOG.md](docs/DEVLOG.md)
- Manual test checklist: [docs/TESTING.md](docs/TESTING.md)

## Source layout

| File | Role |
|------|------|
| `Class1.cs` | Entry point `AddinMain()`: the **Robot Control** ribbon tab (IDs and captions unchanged) |
| `MotionLock.cs` | Default-locked state machine, `Simulator.Starting` gate, station lifecycle, red/orange highlight |
| `ControllerLink.cs` | Long-lived, non-blocking PC SDK connection per station virtual controller + RAPID watchdog |
| `AddinUtil.cs` | GUI-thread helpers and Output-window logging |

## Progress

Legend: ✅ done · 🔄 in progress · ⬜ to do · 🙋 needs you (manual step in RobotStudio)

| # | Task | Status |
|---|------|--------|
| 1 | Inspect existing project, source, manifest and installed add-in | ✅ |
| 2 | Inspect installed RobotStudio 2025 SDK (XML docs + reflection on DLLs) | ✅ |
| 3 | Check whether RobotStudio and the virtual controller are running (not running) | ✅ |
| 4 | Root-cause analysis: startup lock, controller timeout, stop ≠ lock, color sync | ✅ |
| 5 | Back up original code (local copy + git tag `original-chatgpt-version`) | ✅ |
| 6 | Put project under git and push to a private GitHub repo | ✅ |
| 7 | Write the design / implementation plan | ✅ |
| 8 | Implement default-locked state machine + station lifecycle (Problem A) | ✅ |
| 9 | Implement simulation gate `Simulator.Starting` cancel (Problem C) | ✅ |
| 10 | Implement non-blocking controller link + RAPID watchdog (Problems B, C) | ✅ |
| 11 | Implement confirmed color states red / orange / none (Problem D) | ✅ |
| 12 | Compile and fix errors (0 warnings, 0 errors; test build to a scratch folder) | ✅ |
| 13 | Verify add-in manifest and DLL configuration | ✅ |
| 14 | Write manual test checklist: [docs/TESTING.md](docs/TESTING.md) | ✅ |
| 15a | Build into `bin\Debug` (done after RobotStudio was closed; new types verified in the DLL) | ✅ |
| 15b | Run the tests in [docs/TESTING.md](docs/TESTING.md) in RobotStudio | 🙋 |
| 16 | *(Optional, needs approval)* controller-level `diMotionPermission` + RAPID interrupt gate | ⬜ |

## Build

Requires Visual Studio 2022 and the RobotStudio 2025 SDK. **Close RobotStudio before building**,
because it locks the DLL while the add-in is loaded.

```powershell
& "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe" `
  RobotStudio_ReleaseBTM.csproj /p:Configuration=Debug
```

The installed manifest `C:\Program Files (x86)\Common Files\ABB\RobotStudio\Addins\RobotStudio_ReleaseBTM.rsaddin`
(`autoLoad="true"`) loads the DLL from `bin\Debug`.
