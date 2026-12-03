# Setup guide: new computer, connecting to RobotStudio, and programming

This page takes you from a fresh Windows PC to a working **Robot Control** add-in in RobotStudio, then
explains how the add-in connects to RobotStudio and how to program both the add-in and the robot.

Contents
1. [What you need](#1-what-you-need)
2. [Install the software](#2-install-the-software)
3. [Get the code](#3-get-the-code)
4. [Build the add-in](#4-build-the-add-in)
5. [Install the add-in into RobotStudio](#5-install-the-add-in-into-robotstudio)
6. [First run: create or open a station](#6-first-run-create-or-open-a-station)
7. [Put the Lock / Release buttons on the robot](#7-put-the-lock--release-buttons-on-the-robot)
8. [How the add-in connects to RobotStudio](#8-how-the-add-in-connects-to-robotstudio)
9. [Programming the robot in RobotStudio (with the lock)](#9-programming-the-robot-in-robotstudio-with-the-lock)
10. [Programming the add-in (developer workflow)](#10-programming-the-add-in-developer-workflow)
11. [Troubleshooting](#11-troubleshooting)

---

## 1. What you need

| Item | Version used by this project | Notes |
|------|------------------------------|-------|
| Windows | 10 or 11, 64-bit | |
| ABB RobotStudio | **2025.5** (build 25.5.11605.0) | Premium license (the school license works) |
| RobotStudio SDK | **2025** | Separate installer from ABB; must match the RobotStudio year |
| Visual Studio | 2022 Community (17.x) | Workload **.NET desktop development** |
| .NET Framework | 4.8 | Included with Windows 10/11 and that VS workload |
| Git | any recent version | `winget install Git.Git` |
| GitHub CLI (optional) | any | `winget install GitHub.cli`, makes signing in to the private repo easy |

> The project targets **RobotStudio 2025**. If the new PC has a different RobotStudio year, install the
> SDK of the **same** year and update the SDK paths in the `.csproj` (see §4).

## 2. Install the software

1. **RobotStudio 2025.5**: install from ABB's RobotStudio download page and activate the license
   (RobotStudio → *File → Help → Manage licenses*).
2. **RobotStudio SDK 2025**: download *RobotStudio SDK* from ABB (RobotStudio downloads / Developer Center)
   and install it. Check that this folder now exists:
   ```
   C:\Program Files (x86)\ABB\SDK\RobotStudio 2025 SDK\
   ```
   It must contain `ABB.Robotics.RobotStudio.dll`, `ABB.Robotics.Controllers.PC.dll`, and so on.
3. **Visual Studio 2022 Community**: in the Visual Studio Installer, tick **.NET desktop development**.
4. **Git** (and optionally the **GitHub CLI**).

## 3. Get the code

The repository is **private**, so sign in to GitHub first with an account that has access.

```powershell
gh auth login                      # once per PC (or use Git Credential Manager when prompted)
cd $HOME\source\repos
git clone https://github.com/nheida1/RobotStudio_ReleaseBTM.git
cd RobotStudio_ReleaseBTM
```

Useful tags and branches:
- `main`: the current version.
- `original-chatgpt-version`: the code exactly as it was before the redesign (`git checkout original-chatgpt-version` to look at it).

## 4. Build the add-in

**Close RobotStudio first.** While the add-in is loaded, RobotStudio locks the DLL and the build fails with
"file is being used by another process".

Option A: Visual Studio
1. Open `RobotStudio_ReleaseBTM.sln`.
2. Choose **Debug** and **Any CPU** in the toolbar.
3. **Build → Build Solution** (Ctrl+Shift+B). This builds both add-ins:
   `bin\Debug\RobotStudio_ReleaseBTM.dll` (v1) and `RobotStudio_PauseResume\bin\Debug\RobotStudio_PauseResume.dll` (v2).

Option B: command line
```powershell
& "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe" `
  .\RobotStudio_ReleaseBTM.csproj /p:Configuration=Debug
```

If the build cannot find the `ABB.Robotics.*` references, the SDK is installed elsewhere or is a different
year. Open `RobotStudio_ReleaseBTM.csproj` and fix every `<HintPath>` that reads
`$(MSBuildProgramFiles32)\ABB\SDK\RobotStudio 2025 SDK\...`.

## 5. Install the add-in into RobotStudio

RobotStudio loads every add-in manifest (`.rsaddin`) it finds in its shared add-in folder at startup:
```
C:\Program Files (x86)\Common Files\ABB\RobotStudio\Addins\
```

**Easiest:** open **PowerShell as Administrator** in the repository folder and run:
```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\tools\Install-Addin.ps1                       # v1 Robot Control (Lock / Release), points at bin\Debug
# .\tools\Install-Addin.ps1 -Addin PauseResume  # v2 Pause/Resume instead (removes v1), see PAUSE_RESUME.md
# .\tools\Install-Addin.ps1 -Configuration Release
# .\tools\Install-Addin.ps1 -Uninstall          # remove both
```
Only one of the two add-ins is installed at a time; the script removes the other one automatically.
The script writes `RobotStudio_ReleaseBTM.rsaddin` with `autoLoad="true"` and a `<Path>` pointing to this
clone's `bin\Debug` folder (the script validates against the SDK's `RobotStudioAddin.xsd`).

**Manually (same result):** copy `RobotStudio_ReleaseBTM.rsaddin` from the repo into that folder, then
edit it as Administrator:
- `autoLoad="true"`
- inside `<Assembly>`, add `<Path>C:\...\RobotStudio_ReleaseBTM\bin\Debug</Path>` (your clone's path)

> Because the manifest points to `bin\Debug`, you only install once. After that, rebuilding updates the add-in.

## 6. First run: create or open a station

1. Start RobotStudio normally (Start menu).
2. A **Robot Control** tab appears in the ribbon with two groups:
   - **Motion Control**: *Lock Robot*, *Release Robot*
   - **Robot Buttons**: *Set Lock Button*, *Set Release Button*, *Remove Buttons*
3. Open your station (e.g. `test_v3`), or create one:
   - *File → New → Empty Station*
   - *Home → ABB Library →* **CRB 15000 (GoFa)**
   - *Home → Virtual Controller → From Layout…* → Next → Finish (wait until the controller status is green)
4. The robot turns **red**: it is **locked by default**. The **Output** window (category *Robot Control*) shows:
   ```
   Robot Control add-in loaded. Programmed motion is LOCKED by default.
   Station 'test_v3' is active: robot LOCKED by default (1 virtual controller(s)).
   Robot LOCKED (station opened). Confirmed: simulation stopped; ...
   Connected to virtual controller 'Controller1' (RAPID Stopped).
   ```
5. **Release Robot** removes the red highlight; then **Play** (Simulation tab) runs the program.
   **Lock Robot** stops the simulation and turns the robot red again. Play is refused while the robot is locked.

## 7. Put the Lock / Release buttons on the robot

You do this once per station; it is saved inside the station file.

1. **Robot Control → Set Lock Button.** The button stays pressed while it waits for your click.
2. In the 3D view, **click the gray button on the robot's wrist** that should be the Lock button.
   A small **red** dome appears there. Output: `LOCK button placed on 'CRB15000_...' (...)`.
3. **Set Release Button**, then click the other gray button. A **green** dome appears.
4. **Save the station** (Ctrl+S) so the positions are kept.

From now on, click the **red dome to lock** and the **green dome to release**. They move with the robot, so
you can click them during a simulation too. *Remove Buttons* deletes both (save the station afterwards).
To move a button, run *Set … Button* again. To cancel placing, press the same ribbon button again.

## 8. How the add-in connects to RobotStudio

You don't need to configure anything: there are no IP addresses, ports or passwords.

```
RobotStudio.exe
 ├─ loads the add-in at startup  (manifest in Common Files\ABB\RobotStudio\Addins → bin\Debug\*.dll)
 ├─ RobotStudio SDK  → station, robot graphics, simulation (Play/Stop), ribbon, Output window
 └─ PC SDK (ConnectionType.RobotStudio) → the station's *virtual* controller (RAPID status, stop)
```

- The add-in runs **inside** the RobotStudio process. RobotStudio calls `Class1.AddinMain()` when it loads.
- When a station opens, the add-in finds the station's virtual controllers (`Station.Irc5Controllers`) and,
  once RobotStudio reports a controller as *Started*, connects to it with the **PC SDK** using
  `ConnectionType.RobotStudio`. RobotStudio handles that connection and its logon.
- It only ever connects to the station's **virtual** controllers, and refuses any controller that reports
  `IsVirtual == false`. It never talks to a physical robot.

## 9. Programming the robot in RobotStudio (with the lock)

The add-in does not change how you program; it only decides **when** programmed motion may run.

1. **Create targets**: *Home → Target → Teach Target* (jog the robot first) or *Create Target*.
2. **Create a path**: *Home → Path → Empty Path*; drag targets into it (or right-click target → *Add to Path*).
   Set the move type, speed and zone in the instruction template at the bottom of the window.
3. **Fix configurations**: right-click the path → *Auto Configuration*.
4. **Send it to the controller**: *Home → Synchronize → Synchronize to RAPID…*. This writes a RAPID module
   (e.g. `Module1` with `PROC Path_10()`).
5. **Call it from `main`**: *Controller → RAPID → T_ROB1 → Module1*, then make `main` call the path:
   ```rapid
   PROC main()
       Path_10;
   ENDPROC
   ```
   Click **Apply** (RAPID tab) to load the change into the virtual controller.
6. **Choose what runs**: *Simulation → Simulation Setup* → entry point `main`.
7. **Run it**: **Release Robot** → **Play**. To stop and keep the robot from moving: **Lock Robot** (or the
   red dome on the robot).

Notes:
- While locked, **Play is refused**. RAPID started from the *Controller* tab or the virtual FlexPendant is
  stopped again straight away (see the Output window).
- While locked (red), the robot also **cannot be moved by hand** (Freehand, Jog joint, FlexPendant, VR): it
  snaps back. To set up targets by jogging, **Release** first.
- This is a simulation convenience, **not a safety function**.

## 10. Programming the add-in (developer workflow)

### Every change
1. Save the station and **close RobotStudio**.
2. Edit the code in Visual Studio, then **Build**.
3. Start RobotStudio and test (checklist: [TESTING.md](TESTING.md)).
4. Commit and push:
   ```powershell
   git add -A
   git commit -m "Describe the change"
   git push
   ```

### Debugging with breakpoints
- **Attach** (recommended): start RobotStudio normally → Visual Studio *Debug → Attach to Process…* →
  `RobotStudio.exe`, code type **Managed (.NET Framework 4.x)** → set breakpoints.
- **F5** also works (the project starts RobotStudio with `/addin:bin\Debug\RobotStudio_ReleaseBTM.rsaddin`), but the
  installed manifest loads the add-in as well, so it can load twice. Uninstall the manifest while using F5,
  or use Attach.

### Where things are
| File | What to change there |
|------|----------------------|
| `Class1.cs` | Ribbon tab, groups, buttons (`CommandBarButton`) |
| `MotionLock.cs` | Lock/Release logic, simulation gate, robot colors, timeouts |
| `ControllerLink.cs` | Virtual-controller connection and RAPID watchdog |
| `RobotButtons.cs` | Clickable buttons on the robot in the 3D view |
| `AddinUtil.cs` | Output-window logging and GUI-thread helpers |

### Adding a ribbon button (example)
```csharp
// in Class1.CreateRibbon()
CommandBarButton hello = new CommandBarButton("ReleaseBTM.Hello", "Say Hello"); // id must be unique
hello.DefaultEnabled = true;
group.Controls.Add(hello);
group.SetControlLayout(hello, RibbonControlLayout.Large);
hello.ExecuteCommand += (sender, e) => AddinUtil.Log("Hello from Robot Control!");
```

### Rules that keep RobotStudio responsive
1. **Never block the GUI thread on the controller.** Run PC SDK calls (`Controller.*`, `Rapid.*`) with
   `Task.Run(...)`, never directly in a button handler. Blocking was the cause of the original
   `C0040403 No response from controller` freeze (see [DESIGN.md](DESIGN.md) §2).
2. **Only touch RobotStudio objects** (station, graphics, simulator, Output) **on the GUI thread.** From a
   background thread, use `AddinUtil.RunOnMain(...)` or `await AddinUtil.SwitchToMain();`.
3. **Await RobotStudio's async APIs** (`Simulator.StopAsync()`, …); never call `.Wait()` or `.Result` on them.
4. Don't call `Logon`/`Logoff` on a `ConnectionType.RobotStudio` connection; RobotStudio owns it.
5. Check APIs against the installed SDK: XML docs are next to the DLLs in
   `C:\Program Files (x86)\ABB\SDK\RobotStudio 2025 SDK\*.xml`.

## 11. Troubleshooting

| Symptom | Fix |
|---------|-----|
| No **Robot Control** tab | Manifest missing or wrong `<Path>`: re-run `tools\Install-Addin.ps1` as Administrator; check *Add-Ins* tab → the add-in is listed and loaded. |
| Build error "file is being used by another process" | RobotStudio is running: save, close it, rebuild. |
| Build error "could not find ABB.Robotics…" | SDK not installed or a different year: see §2 and §4. |
| Robot stays **orange** | The lock could not be confirmed; the Output window says why (e.g. controller still starting). Press **Lock Robot** again. |
| `Could not connect to virtual controller` | Wait until the controller status is green, then press **Lock Robot**. Restarting the controller (*Controller → Restart*) also reconnects. |
| Domes on the robot not shown after reopening | The station wasn't saved after placing them: place them again and save. |
| Add-in loaded twice / duplicate tab | Started with F5 while the manifest is installed: use Attach instead (§10). |
