# Development log

Newest entries at the bottom. Each entry says what was done, what was found, and why.

---

## 2026-12-01: Session 1 (Claude Code)

### Step 1: Inspected the project
- Files: `Class1.cs`, `RobotStudio_ReleaseBTM.csproj` (old-style, .NET Framework 4.8),
  `RobotStudio_ReleaseBTM.rsaddin`, `Properties\AssemblyInfo.cs`, `.sln`.
- The installed manifest is in `C:\Program Files (x86)\Common Files\ABB\RobotStudio\Addins\` with
  `autoLoad="true"` and `<Path>` set to this project's `bin\Debug`. The project's own `.rsaddin` copy
  is the template version (`autoLoad="false"`, no `<Path>`); it is used only by the F5 debug launch (`/addin:`).
- **Found:** `bin\Debug\RobotStudio_ReleaseBTM.dll` (built 12:03) is older than `Class1.cs`
  (edited 14:02), so RobotStudio has been loading an older build than the source on disk.

### Step 2: Inspected the installed SDK
- RobotStudio 2025 runs on .NET Framework 4.8 (`RobotStudio.exe.config`), so the project's `v4.8` target is correct.
- Read the SDK XML docs and reflected over the real DLLs with Windows PowerShell 5.1.
  Key APIs confirmed: `Simulator.Starting` (CancelEventHandler), `Simulator.StopAsync`,
  `Simulator.StateChanged`, `Project.ActiveProjectChanged`, `Station.Irc5Controllers`,
  `RsIrc5Controller.SystemState/SystemStateChanged/SystemId`, `Controller.Connect(Guid, ConnectionType, bool)`,
  `Rapid.ExecutionStatusChanged`, `Rapid.Stop(StopMode)`, `RobotStudioAPI.RunOnMainThread`,
  `CommandBarButton.UpdateCommandUI`, `LogMessage(text, category, severity)`.
- `Controller.Connect`'s 3rd parameter is *SSL certificate validation*, not auto-logon.
- The SDK docs say add-ins must **not** call `Logon/Logoff` on a `ConnectionType.RobotStudio` connection.

### Step 3: Is RobotStudio running?
- No `RobotStudio` process was running, so no virtual controller was reachable (RobotWare 7
  virtual controllers only run while RobotStudio has the station open). The DLL is not locked, so rebuilding is safe.

### Step 4: Root-cause analysis
- See [DESIGN.md §1–3](DESIGN.md). Summary: blocking PC SDK calls on the GUI thread during a
  time-sliced simulation (timeout and freeze); no station-lifecycle hook (no startup lock);
  nothing enforces `isLocked` (Play still works).

### Step 5: Backup
- Full copy, including the last built DLL: `C:\Users\immer\source\repos\RobotStudio_ReleaseBTM_backup_2026-12-01`
  (hashes verified).
- Git: the original source is committed and tagged **`original-chatgpt-version`**.

### Step 6: Git and GitHub
- `git init`, `.gitignore` (bin/obj/.vs), repo-local identity using the GitHub no-reply address.
- Private repo `nheida1/RobotStudio_ReleaseBTM`.

### Step 7: Design
- Wrote [DESIGN.md](DESIGN.md): default-locked state machine, `Simulator.Starting` gate,
  background controller link with a RAPID watchdog, color only after confirmation.
  No station, EIO or RAPID changes are required.

### Step 8–11: Implementation
- `Class1.cs`: same ribbon tab, group, button IDs and captions. Buttons now call `MotionLock`, and
  `UpdateCommandUI` disables them while an operation runs (Release is also disabled when already released).
- `MotionLock.cs`:
  - The gate (`_motionAllowed`) is `false` from `AddinMain()` on, and again every time a station becomes active
    (`Project.ActiveProjectChanged`); this fixes **Problem A**.
  - `Simulator.Starting` → `e.Cancel = true` while locked: the **Play button is refused** (**Problem C**).
    Backstop: `Simulator.StateChanged` → `StopAsync()` if a simulation runs while locked anyway.
  - Lock sequence: close the gate → `await Simulator.StopAsync()` (10 s timeout) → confirm RAPID stopped on every
    station controller in the background (25 s overall timeout) → **red** only if everything is confirmed, otherwise
    **orange** plus the reason (**Problem D**). The GUI thread is never blocked (**Problem B**).
  - Release only opens the gate and removes the highlight; it never starts anything.
- `ControllerLink.cs`: one connection per station virtual controller, created when RobotStudio reports
  `SystemState.Started`, dropped on stop, restart or station close. Connects by `RsIrc5Controller.SystemId`
  (`ConnectionType.RobotStudio`) with a fallback to `NetworkScanner`, virtual controllers only, plus an `IsVirtual` guard.
  `Rapid.ExecutionStatusChanged` acts as a watchdog: RAPID started outside the simulation while locked is stopped again.
- `AddinUtil.cs`: `RobotStudioAPI.RunOnMainThread`-based helpers (`RunOnMain`, `await SwitchToMain()`) and
  Output logging under category **Robot Control**.
- Highlighting is unchanged: every `Mechanism` in the station, `Highlight(true, color)` / `Highlight(false, Color.Red)`.

### Step 12: Compile
- `csproj`: added the new files, added `System.Core` (LINQ), and fixed the `ABB.Robotics.Controllers.PC` HintPath to use
  `$(MSBuildProgramFiles32)` like the other ABB references.
- RobotStudio was **running** (opened while I was working; window "Gallery"), so the DLL in `bin\Debug` was locked.
  I did **not** close it. Instead I compiled into a scratch folder: **Build succeeded, 0 warnings, 0 errors**. All new
  types are present in the DLL.
- After review: added a guard so the same station being re-activated does not re-lock a released robot, and the
  `NetworkScanner` fallback for the connection.

### Step 13: Manifest / DLL check
- Installed manifest `C:\Program Files (x86)\Common Files\ABB\RobotStudio\Addins\RobotStudio_ReleaseBTM.rsaddin`:
  `autoLoad="true"`, `<FileName>RobotStudio_ReleaseBTM.dll</FileName>`, `<Path>` = this project's `bin\Debug`,
  `MinimumHostVersion 25.1` (host is 25.5 ✓), `Platform Any` (AnyCPU DLL in 64-bit RobotStudio ✓).
  The entry point is still the default `AddinMain()` in `Class1` ✓.
- Caveat: F5 in Visual Studio also passes `/addin:` with the project's own `.rsaddin`. With the same `ApplicationId`,
  it may load twice. Start RobotStudio normally for testing.

### Step 14: Test checklist
- [TESTING.md](TESTING.md): T1–T10, expected Output messages, and the color legend.

### Step 15a: Deployed build
- A background watcher waited for RobotStudio to exit (it was never force-closed). RobotStudio closed at 11:24.
  `bin\Debug\RobotStudio_ReleaseBTM.dll` (11:24:14, 28,672 bytes) was built: 0 warnings, 0 errors.
  Reflection confirms it contains `MotionLock`, `ControllerLink`, `AddinUtil`, `StopCheck` and `LockState`.
- The installed manifest in `Common Files\ABB\RobotStudio\Addins` is unchanged and points to this DLL.
- **Next:** manual tests T1–T10 in RobotStudio.

### Step 15b: User test
- User reported: **"it is working"** (default lock, Lock/Release, Play blocked).

---

## 2026-12-01: Session 1, part 2 (setup guide + robot buttons)

### Step 16: Setup guide
- New page [SETUP.md](SETUP.md): requirements, installing RobotStudio / SDK / Visual Studio, cloning the private repo,
  building, installing the manifest, first run, placing robot buttons, how the add-in connects to RobotStudio
  (in-process; PC SDK `ConnectionType.RobotStudio` to station virtual controllers only), programming the robot
  (targets → path → Synchronize to RAPID → Release → Play), the developer workflow (close RobotStudio → build → test →
  commit), debugging (Attach to Process), rules for staying responsive, and troubleshooting.

### Step 17: Portable install
- `tools/Install-Addin.ps1`: writes the manifest (`autoLoad="true"`, `<Path>` = this clone's `bin\<Configuration>`)
  to `Common Files\ABB\RobotStudio\Addins`, or removes it with `-Uninstall`. Tested against a scratch folder; the
  generated manifest **validates against the SDK's `RobotStudioAddin.xsd`**. The real installed manifest was not touched.
- `csproj`: F5 `StartArguments` now use `$(MSBuildProjectDirectory)` instead of a hard-coded `C:\Users\...` path.

### Step 18: Robot buttons (`RobotButtons.cs`)
- Request: make the two gray buttons on the GoFa wrist work as Lock and Release.
- APIs checked in the SDK: `GraphicPicker.GraphicPick` (static), `GraphicPickEventArgs`, `SelectionModes.Part`,
  `TemporaryGraphicCollection.DrawSphere`, `TemporaryGraphic.Pickable/Tag/Matrix`, `Mechanism.JointValuesChanged`,
  `ProjectObject.Attributes`, `Matrix4.Inverse/MultiplyPoint`, `BoundingBox.Expand/Contains/Volume`.
- Ribbon: new group **Robot Buttons** with *Set Lock Button*, *Set Release Button* (shown pressed while waiting for
  the click), and *Remove Buttons*. The **Motion Control** group is unchanged.
- First compile found 2 errors: `GraphicPick` is a **static** event (now subscribed once), and the `out` overload of
  `GetBoundingBox` is obsolete (now uses `BoundingBox`). Second compile: **0 warnings, 0 errors**.
- Added `System.Windows.Forms` reference (`GraphicControl` is a WinForms control).
- RobotStudio was open with `test_v3`, so the build went to a scratch folder. Deploying to `bin\Debug` waits for
  RobotStudio to close.

### Step 19: Deployed robot-button build
- RobotStudio was closed by the user. Built into `bin\Debug` (11:40, 44,544 bytes): 0 warnings, 0 errors.
  Reflection confirms `RobotButtons` and `RobotButtonKind` are in the DLL.
- **Next:** user tests T11–T15 (place the domes on the gray wrist buttons, save the station).

### Step 20: v1 approved, documented, backed up
- User: "I like this plugin now, save this". Robot buttons approved.
- Added [USER_GUIDE.md](USER_GUIDE.md) (ribbon, domes, colors, Output message reference, FAQ) and `CHANGELOG.md`.
- Backup: git tag **`v1.0.0`** and a GitHub **Release v1.0.0** with the built DLL/PDB/manifest attached.
  v1 sources in the repository root are frozen from here on; new work goes into the separate Pause/Resume add-in.

---

## 2026-12-01: Session 1, part 3 (v2 Pause/Resume add-in)

### Step 21: Requirement
- User: "make another one that when we press lock it remembers the location of the robot and when I release it
  continues the rest".

### Step 22: APIs checked in the installed SDK
- `Simulator.PauseAsync` / `ResumeAsync`; `Rapid.Start(RegainMode, ExecutionMode)` (needs mastership + Auto);
  `RegainMode.Regain`, `ExecutionMode.Continuous`, `StartResult.Ok`; `Mastership.Request(IMastershipResourceController)`
  (implemented by `Controller`; the `Request(Rapid)` overload is obsolete); `Task.ProgramPointer` → `ProgramPosition`
  (`Module`, `Routine`, `Range.Begin.Row`, where `Location` is a struct); `Mechanism.MechanismType`, `GetJointValues`.

### Step 23: Implementation (`RobotStudio_PauseResume/`)
- Separate project: own assembly name, namespace, ProjectGuid, assembly GUID, `ApplicationId`
  (`com.mycompany.RobotStudio_PauseResume`), ribbon tab **Robot Pause/Resume**, and command IDs prefixed `PauseResume.`.
- `AddinUtil.cs` and `RobotButtons.cs` copied from v1 (namespace changed; Output category "Robot Pause/Resume").
  Dome positions use the same station attribute keys, so domes placed with v1 appear in v2.
- `MotionLock.cs` (new logic): Lock **pauses** a running simulation, or stops RAPID outside the simulation and remembers
  which controllers to continue; it records joint values and logs the program pointer. Release opens the gate, then
  resumes the simulation or restarts RAPID with regain. If the simulation resumes while locked, it is paused again;
  if it is stopped while locked, the "continue" memory is cleared with a warning.
- `ControllerLink.cs`: `StopCheck.WasRunning`, `ResumeRapidAsync()`, `DescribeProgramPointerAsync()`. The watchdog
  ignores RAPID while the simulation is active (a paused simulation *is* the hold; stopping RAPID there would break
  continuing).
- First compile: 1 error (`Location` is a struct) and 1 warning (obsolete mastership overload). Both fixed;
  **0 warnings, 0 errors**. Built into `RobotStudio_PauseResume\bin\Debug`.
- Project added to `RobotStudio_ReleaseBTM.sln`.

### Step 24: Switching v1 ⇄ v2
- `tools/Install-Addin.ps1 -Addin ReleaseBTM|PauseResume`: installs one and removes the other (both active would
  both react to Play / Lock). Tested against a scratch folder (install v1 → switch to v2 → back to v1 → uninstall);
  the v2 manifest validates against the SDK schema. The real Addins folder was **not** changed: v1 stays active
  until the user switches.
- Docs: [PAUSE_RESUME.md](PAUSE_RESUME.md) (comparison, switching, behaviour table, tests R1–R9, APIs, limitations),
  CHANGELOG v2.0.0 (in testing), README, SETUP.

### Step 25: VR plan saved before shutdown
- [VR_PLAN.md](VR_PLAN.md) and the `Screenshots/` folder (Education Tools `.rspak`, its PDF, screenshot) were pushed.

---

## 2026-12-03: Session 2 (VR buttons)

### Step 26: Research
- Headset: **Meta Quest 3** (Quest Link; `OVRServer_x64` running). RobotStudio was running with v1 loaded.
- Extracted a copy of `ABB.RobotStudio.Edu-1.1.7.rspak` into a scratch folder (read-only inspection, nothing executed).
  `RsEducationTools.dll` has no OpenVR code: it uses **RobotStudio's built-in VR** via `RobotStudio.API.Internal` in
  `ABB.Robotics.RobotStudio.Stations.dll`.
- Wrote small read-only reflection / IL-scan tools (in the session scratchpad, not in the repo) because PowerShell's
  assembly-resolve handler overflows the stack. Found: `VrEnvironment` (static `Session`, `SessionStarted/Ended`),
  `VrUpdateHandler` (abstract; `Update`, `Priority` public, `AlwaysUpdate` protected), `VrUpdateArgs.Handled`,
  `VrControllerUpdateArgs.PressEvent(VrHandControllerButton.Grip)`, `VrHandController.PointerTransform` /
  `HapticFeedback`, `VrPicker.PickNearest(session, controller)` → `PickData.rawPos/selectedObject`.
- IL scan: `VrSession.OnTrackingDataUpdated` orders handlers with `OrderBy(Priority)` (lowest first) and checks
  `Handled` / `AlwaysUpdate`; Education Tools uses haptic strengths 1–4, grip = button 1, and moves objects with
  `PointerTransform` (so it is in station coordinates).

### Step 27: Implementation (both add-ins)
- `RobotButtons.cs`: thread-safe `DomeSnapshot` (refreshed whenever domes move or change), `Press(kind, source)`
  (also used by the 3D click now), `SetHover(kind, on)` (yellow highlight), `RefreshViews()`.
- New `VrButtons.cs`: hooks `VrEnvironment.SessionStarted/Ended`; adds `DomeVrHandler` (`AlwaysUpdate = true`,
  `Priority = -1000`). Per frame: touch distance → yellow hover + haptic tick; on GRIP press near a dome, or
  GRIP/TRIGGER press with the laser (`VrPicker`) hitting within 3.5 cm → `Press`, `Handled = true`, haptic 3,
  0.6 s debounce. Grip near (≤ 50 cm) but missed → rate-limited hint with the distance.
- `Class1.cs`: `StartVrSupport()` in try/catch, so a RobotStudio without this API only loses VR buttons.
- `.csproj`: reference `RobotStudio 2025\Bin\RobotStudio.Services.Graphics.dll` (Private=False) + `VrButtons.cs`.
- Builds: v1 → scratch folder (RobotStudio had v1 loaded), **0 warnings, 0 errors**; v2 → its `bin\Debug`,
  **0 warnings, 0 errors**. A background watcher rebuilds v1 into `bin\Debug` once RobotStudio closes.
- Docs: [VR.md](VR.md) (how to use, notes, tests V1–V7), VR_PLAN findings, CHANGELOG v1.1.0/v2.1.0, README.

### Step 28: Deployed
- RobotStudio was closed by the user at 11:25; v1 1.1.0 built into `bin\Debug` (0 warnings, 0 errors). `VrButtons` / `DomeVrHandler` verified in the DLL. v2 2.1.0 is in `RobotStudio_PauseResume\bin\Debug`.
- **Next:** user tests V1–V7 in the Quest 3 ([VR.md](VR.md)).

### Step 29: VR confirmed working; adjustable distances
- User: "awesome it is working, just make a threshold so I can fix the distance to the button later".
- New `VrSettings.cs` (both add-ins, no VR API dependency): touch distance (default 5 cm) and laser distance
  (default 3.5 cm), held in a volatile immutable object (the VR handler reads them every frame), clamped 0.5–50 cm,
  saved per user in `%APPDATA%\RobotControlAddin\settings.ini` (hand-editable; shared by v1 and v2).
- Ribbon: new **VR** group with two `CommandBarComboBox` dropdowns (*Touch distance*, *Laser distance*). The saved
  value is always one of the choices; changes apply immediately and are confirmed in the Output window. Checked
  `CommandBarCustomControl` (hosted WinForms control) as an alternative, but chose the native combo box because the
  ribbon can't be previewed here.
- `VrButtons.cs` uses the settings; the near-miss hint now shows one decimal and points to the VR group.
- Builds: v1 (scratch) and v2 (`bin\Debug`) **0 warnings, 0 errors**. A watcher deploys v1 once RobotStudio closes.
- Docs: [VR.md](VR.md) "Adjusting the distances", USER_GUIDE ribbon table, CHANGELOG, README.

### Step 30: Locked = no manual moves; status ring (v1.2.0 / v2.2.0)
- User: "when it is locked I should not be able to move different parts of the arm even manually, and instead of
  colouring the whole robot I need a ring around the head that is red or green; I can place it myself and increase or
  decrease its size".
- SDK checks: `GraphicPickEventArgs.PickedTangent` is an *edge tangent* (only in snap modes), **not** a surface
  normal, so the ring's orientation can't come from the click. Instead the user picks the axis (Turn: X/Y/Z of the
  clicked part). `TemporaryGraphicCollection.DrawCable` (a tube along points) draws the ring, `TemporaryGraphic.Color`
  recolours it, and `Mechanism.SetJointValues(values, updateController)` "updates joint values in the VC".
- `JogGuard.cs`: engaged by `MotionLock.SetState(Locked)`, released in every other state (so it never fights a
  simulation or a resume). It snapshots each robot's joints; on `JointValuesChanged` it restores them with
  `SetJointValues(held, true)` (falling back to graphics only), with a re-entrancy guard and an Output message at
  most every 3 s.
- `StatusRing.cs`: centre (clicked point in the clicked link's frame), axis, radius, thickness and offset; follows
  `JointValuesChanged`; colour by lock state; saved as station attribute `RobotControl.StatusRing`. Placement goes
  through `RobotButtons` (one click handler; `BeginRingPlacement`/`PlaceRing`); its helpers
  `FindMechanism/FindLink/Descendants` are now `internal static`.
- `MotionLock`: `StateChanged` event, `HasStatusRing` (arm not coloured while a ring exists), `RefreshIndicator()`.
- Ribbon: new **Status Ring** group (Place Ring, Bigger, Smaller, Turn, Thicker, Thinner, Remove Ring, Move Up, Move Down).
- RobotStudio was closed, so the whole solution was built and deployed: v1 1.2.0, v2 2.2.0, **0 warnings, 0 errors**;
  `JogGuard` and `StatusRing` verified in both DLLs.
- Docs: USER_GUIDE (ring section, ribbon, what the lock blocks), TESTING (T10 changed, T16–T23), DESIGN §6,
  SETUP §9, PAUSE_RESUME limitations, CHANGELOG, README.

### Step 31: Backup v1.2.0 / v2.2.0
- User confirmed the jog block and the ring work. Tags `v1.2.0` / `v2.2.0` and GitHub release **v1.2.0** with both
  built add-ins (DLL, PDB, manifest template, changelog).

### Step 32: Ring colours, Left/Right, no red arm (v1.3.0 / v2.3.0)
- Request: "make a simple colour palette to choose the colours for locked and normal; when we start the whole arm is
  red, I don't want that any more, I want the ring red; add right and left besides up and down".
- Why the arm was red at start: if the station had no ring stored (e.g. not saved after placing it), the add-in fell
  back to colouring the arm. Fix: `MotionLock.ApplyHighlight` never colours the arm (it only clears old highlights),
  `HasStatusRing` removed; the ring is additionally stored **per robot model** in the user settings
  (`StatusRing.<model>`) and applied to any station with that robot.
- `SettingsFile.cs`: one key=value store for all per-user settings; `VrSettings` now uses it (same keys).
- `StatusRing`: colours via `System.Windows.Forms.ColorDialog` (`FullOpen`, `AnyColor`), saved as `#RRGGBB`;
  offset is now a 3-D vector in the link frame (Up/Down = ring axis, Left/Right and Forward/Back = the other two
  link axes), so *Turn* keeps the centre; new format `link;cx;cy;cz;axis;radius;thickness;ox;oy;oz` and the old
  v1.2 format still loads.
- Ribbon: Left, Right, Forward, Back in *Status Ring*; new *Ring Colors* group (Locked Color..., Released Color...,
  Reset Colors).
- Builds: v1 compiled (scratch) and v2 2.3.0 built into `bin\Debug`, **0 warnings, 0 errors**. RobotStudio was open with
  v1, so a watcher deploys v1 1.3.0 once RobotStudio closes.

- Deployed: RobotStudio closed at 12:06; v1 1.3.0 built into `bin\Debug` (0 warnings, 0 errors). **Next:** user tests T24–T30.
