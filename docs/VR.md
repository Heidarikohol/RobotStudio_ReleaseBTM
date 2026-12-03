# VR: press the robot buttons with the VR controllers

Works in **both** add-ins (v1 Robot Control and v2 Pause/Resume) while RobotStudio VR is running, e.g. after
**Education → Activate VR** (ABB Education Tools) with a **Meta Quest 3** through Quest Link.

## Before you put the headset on
1. Place the buttons on the desktop once: **Set Lock Button** / **Set Release Button**, click the gray buttons on the
   wrist, then save the station (see [SETUP.md §7](SETUP.md#7-put-the-lock--release-buttons-on-the-robot)).
2. Start VR (**Activate VR**). The Output window shows:
   `VR session started: the robot buttons work in VR. Touch a dome with the controller and squeeze GRIP, or aim the laser at it ...`

## Pressing a button in VR

| Way | What you do | Feedback |
|-----|-------------|----------|
| **Touch** | Bring the controller's tip (where the laser starts) to the dome, within the **touch distance** (default 5 cm), then **squeeze GRIP** (the side button under your middle finger on the Quest Touch controller) | The dome turns **yellow** and the controller **ticks** when you are close enough; a stronger **buzz** when pressed |
| **Laser** | Aim the laser at the dome (the hit point within the **laser distance**, default 3.5 cm), then **squeeze GRIP** or **pull the TRIGGER** | Buzz when pressed |

Both distances can be changed: see [Adjusting the distances](#adjusting-the-distances-thresholds).

**Red dome = Lock**, **green dome = Release**, exactly like the ribbon buttons (in v2: Lock pauses and Release continues).
Each press is written to the Output window, e.g. `LOCK button on the robot pressed (VR touch + grip, right controller).`
Presses closer together than 0.6 s count once.

If you squeeze grip near a dome but not close enough, the Output window gives a hint:
`VR: grip squeezed 12 cm from the LOCK button. Touch it (within 5 cm) or aim the laser at it.`

## Adjusting the distances (thresholds)

The **Robot Control** tab (v2: **Robot Pause/Resume**) has a **VR** group with two dropdowns:

| Setting | Meaning | Default | Choices |
|---------|---------|---------|---------|
| **Touch distance** | How close the controller tip must be to a dome to light it yellow, so GRIP presses it | **5 cm** | 1, 2, 3, 4, 5, 6, 8, 10, 15, 20 cm |
| **Laser distance** | How close the laser hit point must be to a dome for GRIP / TRIGGER to press it | **3.5 cm** | 1, 2, 3, 3.5, 5, 8, 10, 15 cm |

- Changes apply **immediately**, even while you're in VR (the Output window confirms: `VR touch distance set to 3 cm.`).
- They're saved for your Windows user in `%APPDATA%\RobotControlAddin\settings.ini` and are shared by v1 and v2:
  ```ini
  # Robot Control add-in settings (distances in centimetres, 0.5 to 50)
  VrTouchDistanceCm=5
  VrLaserDistanceCm=3.5
  ```
  For a value that isn't in the list (e.g. `2.7`), close RobotStudio, edit the file, and start RobotStudio again; the
  value then appears in the dropdown. Values are limited to 0.5–50 cm.
- **Tuning tip:** if a press doesn't count, the Output hint shows how far away you were
  (`VR: grip squeezed 7.3 cm from the LOCK button…`). Pick a touch distance a bit larger than that. If presses
  happen by accident, choose a smaller one.

## Notes
- The press is **consumed** when it hits a dome, so Education Tools' own VR modes don't also act on that grip or
  trigger press. Away from the domes, grip and trigger behave exactly as before.
- The domes are drawn in every RobotStudio 3D view; if they don't show inside the headset, touching or aiming at the
  gray buttons on the wrist still works, because the positions are known.
- **Technical:** this uses RobotStudio's built-in VR API (`RobotStudio.API.Internal`: `VrEnvironment`,
  `VrUpdateHandler`, `VrHandController`, plus `VrPicker` from `RobotStudio.Services.Graphics.dll`). It is the
  same API ABB Education Tools uses, but it is **not part of the official SDK** and may change in another RobotStudio
  version. In that case the add-in logs `VR robot buttons are not available in this RobotStudio version` and
  everything else keeps working. Research notes: [VR_PLAN.md](VR_PLAN.md).

## Tests (VR)

| # | Action | Expected |
|---|--------|----------|
| V1 | Activate VR | Output: `VR session started: the robot buttons work in VR…` |
| V2 | Move a controller tip to the red dome | The dome turns yellow, small tick in the controller |
| V3 | Squeeze GRIP there | Buzz, `LOCK button on the robot pressed (VR touch + grip, …)`, robot locks (red) |
| V4 | Aim the laser at the green dome, pull TRIGGER | Buzz, `RELEASE button … (VR laser + trigger, …)`, robot released |
| V5 | Squeeze GRIP ~10–40 cm away from a dome | No press; hint `VR: grip squeezed … cm from the … button` |
| V6 | Grip / trigger away from the domes | Education Tools behaves as before (jog / move / menus) |
| V7 | Close VR | Output: `VR session ended.` Desktop clicks on the domes still work |

**Please report:** which of V1–V7 work, and the Output lines (category **Robot Control** or **Robot Pause/Resume**).
If touch never triggers but the laser works (or the other way round), the hint message's distance tells us how to tune it.
