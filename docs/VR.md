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
| **Touch** | Bring the controller's tip (where the laser starts) to the dome, within **5 cm**, then **squeeze GRIP** (the side button under your middle finger on the Quest Touch controller) | The dome turns **yellow** and the controller **ticks** when you are close enough; a stronger **buzz** when pressed |
| **Laser** | Aim the laser at the dome (the hit point within **3.5 cm** of it), then **squeeze GRIP** or **pull the TRIGGER** | Buzz when pressed |

**Red dome = Lock**, **green dome = Release**, exactly like the ribbon buttons (in v2: Lock pauses and Release continues).
Each press is written to the Output window, e.g. `LOCK button on the robot pressed (VR touch + grip, right controller).`
Presses closer together than 0.6 s count once.

If you squeeze grip near a dome but not close enough, the Output window gives a hint:
`VR: grip squeezed 12 cm from the LOCK button. Touch it (within 5 cm) or aim the laser at it.`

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
