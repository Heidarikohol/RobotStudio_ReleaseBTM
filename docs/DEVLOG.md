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
