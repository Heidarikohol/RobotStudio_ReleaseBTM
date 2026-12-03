# VR plan: press the Lock / Release domes with a VR controller

Status (2026-12-03): **research done, implementing.** Headset: **Meta Quest 3** (Touch Plus controllers, through
Quest Link). The findings below replace the guesses in the original plan.

## Findings (2026-12-03): how RobotStudio VR works

ABB Education Tools (`RsEducationTools.dll`, inspected read-only) contains **no** OpenVR code of its own. It drives
**RobotStudio's built-in VR**, through a public-but-undocumented API in `ABB.Robotics.RobotStudio.Stations.dll`
(namespace `RobotStudio.API.Internal`). Our add-ins already reference that DLL.

| Need | API found (RobotStudio 2025.5) |
|------|--------------------------------|
| Know when VR starts or stops | `VrEnvironment` (static): `Session`, events `SessionStarted` / `SessionEnded` |
| Get a callback every VR frame | Subclass `VrUpdateHandler` (abstract, protected ctor), override `Update(VrUpdateArgs)`, add it to `session.UpdateHandlers`. Set `AlwaysUpdate = true` (as Education Tools does) so it runs alongside other VR modes. |
| Handler order | `VrSession.OnTrackingDataUpdated` calls handlers `OrderBy(Priority)` (**lowest first**) and checks `args.Handled`. A low priority runs before Education Tools; set `Handled = true` when a dome consumes the press. |
| Controllers | `session.LeftController` / `RightController` → `VrHandController`: `PointerTransform` (station coordinates; Education Tools moves objects with it), `Available`, `IsLeft/IsRight`, `HapticFeedback(strength)` (Education Tools uses 1–4) |
| Buttons | `args.Left` / `args.Right` (`VrControllerUpdateArgs`): `PressEvent(VrHandControllerButton.Grip)` → `Pressed/Released`, `IsPressed(...)`. Buttons: `Trigger, Grip, TouchPad, Joystick, Button1, Button2, Menu`. Controller type `OculusTouchV2` = Quest Touch. |
| Laser pointer hit point | `RobotStudio.Services.Graphics.VR.VrPicker.PickNearest(session, controller)` → `PickData.rawPos` / `selectedObject` (RobotStudio does the ray math). Lives in RobotStudio's `Bin\RobotStudio.Services.Graphics.dll`, which Education Tools also references. |

**Design chosen:**
- **Touch + grip**: controller pointer tip within **5 cm** of a dome → light haptic tick and the dome highlights; squeeze **grip** → press.
- **Laser + grip or trigger**: laser hit point within **3.5 cm** of a dome → squeeze **grip** or pull the **trigger** → press.
- A press calls the same Lock / Release as the ribbon (both add-ins), with a strong haptic pulse and a 0.6 s debounce.
- The internal API might not exist in another RobotStudio version. All VR code is isolated, so if it fails to load,
  the add-in still works on the desktop and just logs that VR buttons are unavailable.

---

## Original plan (2026-12-01)

## Goal (user's words)
"I have a plugin that turns my robot into VR and I want to press that button in VR with the VR controller …
either be able to click the button, or when the pointer of the VR controller is close enough to the point and then
I press the **grip** button on the VR controller, it clicks that button."

So we want two ways to trigger the red (Lock) / green (Release) domes on the robot wrist, and either is enough:
- **A. Click**: point the VR controller's laser/pointer at a dome and click.
- **B. Proximity + grip**: when the controller (pointer tip) is within a small distance of a dome, pressing **grip** triggers it.

Must work with whichever add-in is installed (v1 Lock/Release or v2 Pause/Resume), because both share
`RobotButtons.cs`.

## What we know (from `Screenshots/`)
- `Screenshots/ABB.RobotStudio.Edu-1.1.7.rspak` is the **ABB Education Tools** add-in (RobotStudio package). Its
  **Education** panel has a *Virtual Reality* section (*Station Backcolor, Change Background Color, Hide Floor, Hide UCS Grid*)
  and an **Activate VR** button.
- `Screenshots/Education Tools Notebook.pdf` is the documentation for that add-in. **Read it first next time.**
- The screenshot `Screenshot 2026-12-01 120837.png` shows:
  - VR runs through **SteamVR** (Output: "Motion Smoothing is enabled in SteamVR…"), so OpenVR is the runtime.
  - Our red and green domes are visible on the GoFa wrist in the RobotStudio 3D view.
  - A **VR controller model** (Vive/Index-style) is rendered **inside the RobotStudio 3D view**, right next to the
    domes. So RobotStudio knows the controller's pose in station coordinates, which is exactly what proximity needs.
  - The robot was in *Safety guard stop* / *Motors OFF* states at the time (Event Log), which is unrelated to VR.

## Options, cheapest first

| # | Approach | How | Effort | Risk |
|---|----------|-----|--------|------|
| 1 | **VR laser click may already work** | If the VR pointer's trigger generates a normal RobotStudio pick, our existing `GraphicPicker.GraphicPick` handler fires and the domes already work. Test by adding a debug log of every pick. | Very small | It may not raise GraphicPick |
| 2 | **Use RobotStudio / Edu VR APIs** | Find the controller pose and button events in the RobotStudio 2025 SDK (search the XML docs for `VR`, `Vive`, `OpenVR`, `Stereo`, `HeadMounted`, `Controller`) or in the Edu add-in DLLs (unzip the `.rspak`, reflect over its DLLs). If the controller is a station object or a `TemporaryGraphic`, read its `GlobalMatrix` each tick. | Small–medium | The APIs may be internal |
| 3 | **Read the controller directly from SteamVR (OpenVR)** | Reference `openvr_api.dll` (Valve's C# binding `openvr_api.cs`) and poll `GetControllerStateWithPose` for the **grip** button (`k_EButton_Grip`) and the pose. Convert tracking space → station coordinates with the same transform the VR add-in uses (or calibrate once: hold the controller on a dome and press grip). | Medium | Calibration and coordinate mapping |

**Proximity rule (B):** each tick (e.g. `Simulator.Tick` or a 30 Hz UI timer), compute the distance from the controller
tip to each dome's `WorldPoint` (already available in `RobotButtons.Hotspot`). Within **~3 cm**, highlight the dome
(e.g. make it brighter or bigger) as feedback. On the **grip-down edge**, call `RequestLock()` / `RequestRelease()`
(debounce: ignore repeats within 500 ms).

## Next session: step by step
1. Read `Screenshots/Education Tools Notebook.pdf` (VR section: how controllers interact with the station).
2. Unzip a copy of the `.rspak` into a scratch folder and list its DLLs; reflect over their public types (VR controller,
   pointer, button events, station objects it creates).
3. Search the installed RobotStudio 2025 SDK XML docs for VR-related APIs.
4. **Quick test (option 1):** temporarily log every `GraphicPick` (object, position) in the Output window, put on the
   headset, point at a dome and pull the trigger. If it logs, clicking already works.
5. Implement the proximity + grip path (option 2 if an API exists, otherwise option 3) in `RobotButtons.cs`, in **both**
   v1 and v2 (shared logic). Keep it non-blocking (no waits on the GUI thread).
6. Document (this page → user guide), update TESTING with VR tests, commit and push.

## Questions to settle with the user
- Headset/controllers: Vive, Index or Quest (through SteamVR)? This decides which button is "grip".
- Distance threshold: is 3 cm OK? Should the dome light up when the controller is close enough?
- Should it work in both add-ins (v1 and v2) or only v2?
- Is it OK to keep the Education Tools `.rspak` in this private repo (it's ABB's package, ~3 MB)?
