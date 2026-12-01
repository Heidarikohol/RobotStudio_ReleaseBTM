# RobotStudio_ReleaseBTM: Robot Control add-in

An ABB RobotStudio 2025 add-in that keeps a **virtual** robot **locked by default**. It adds a
**Robot Control** ribbon tab with **Lock Robot** and **Release Robot** buttons. While the robot is
locked, programmed motion is blocked: the simulation's Play button is refused, and RAPID started any
other way is stopped. The robot is shown in red.

> Virtual simulation only. This is not a safety function and never connects to a physical robot.

- Design, root-cause analysis and limitations: [docs/DESIGN.md](docs/DESIGN.md)
- Step-by-step work log: [docs/DEVLOG.md](docs/DEVLOG.md)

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
| 8 | Implement default-locked state machine + station lifecycle (Problem A) | ⬜ |
| 9 | Implement simulation gate `Simulator.Starting` cancel (Problem C) | ⬜ |
| 10 | Implement non-blocking controller link + RAPID watchdog (Problems B, C) | ⬜ |
| 11 | Implement confirmed color states red / orange / none (Problem D) | ⬜ |
| 12 | Compile and fix errors | ⬜ |
| 13 | Verify add-in manifest and DLL configuration | ⬜ |
| 14 | Write manual test checklist | ⬜ |
| 15 | Test in RobotStudio | 🙋 |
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
