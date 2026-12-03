# User guide: Robot Control add-in (v1, Lock / Release)

How to use the add-in day to day. For installation see [SETUP.md](SETUP.md).

## The ribbon

**Robot Control** tab:

| Group | Button | What it does | Enabled when |
|-------|--------|--------------|--------------|
| Motion Control | **Lock Robot** | Blocks programmed motion and manual moves. If the simulation is running, it is **stopped**. The status ring turns red once the stop is confirmed. | Always, except while a lock is in progress |
| Motion Control | **Release Robot** | Allows motion again; the ring turns green. **Nothing starts by itself**; press Play when you are ready. | A station is open and the robot is locked |
| Robot Buttons | **Set Lock Button** | Next click on the robot places the red Lock dome there | A station is open |
| Robot Buttons | **Set Release Button** | Next click on the robot places the green Release dome there | A station is open |
| Robot Buttons | **Remove Buttons** | Deletes both domes (save the station afterwards) | Domes exist |
| Status Ring | **Place Ring** | Next click on the robot puts the status ring's centre there (e.g. the middle of the top of the head) | A station is open |
| Status Ring | **Bigger / Smaller** | Ring radius ±0.5 cm (1–40 cm) | A ring exists |
| Status Ring | **Thicker / Thinner** | Ring thickness ±1 mm (1–30 mm) | A ring exists |
| Status Ring | **Turn** | Which axis of the clicked robot part the ring goes around (X → Y → Z) | A ring exists |
| Status Ring | **Move Up / Move Down** | Slides the ring ±5 mm along its axis | A ring exists |
| Status Ring | **Left / Right**, **Forward / Back** | Slides the ring ±5 mm across its axis (the two other directions of the part) | A ring exists |
| Status Ring | **Remove Ring** | Deletes the ring (also from your saved default for that robot model) | A ring exists |
| Ring Colors | **Locked Color...** | Opens the Windows colour palette to choose the ring colour when **locked** (default red) | Always |
| Ring Colors | **Released Color...** | Same for **released** (default green) | Always |
| Ring Colors | **Reset Colors** | Back to red / green | Always |
| VR | **Touch distance** (dropdown) | How close a VR controller must be to a dome to press it with GRIP ([VR.md](VR.md)) | Always |
| VR | **Laser distance** (dropdown) | How close the VR laser dot must be to a dome to press it with GRIP / TRIGGER | Always |

The domes on the robot work exactly like the two Motion Control buttons: **red dome = Lock**,
**green dome = Release**. They follow the robot, so you can click them while it moves.

## Status ring and colors

The lock state is shown by a **status ring** on the robot. You place it yourself:

1. **Place Ring**, then click the robot where the ring's centre should be: for a ring around the head, click the
   middle of the top (end face) of the head.
2. **Turn** until the ring lies the way you want (it cycles through the X, Y and Z axes of the part you clicked).
3. **Bigger / Smaller** until it fits around the head; **Thicker / Thinner**, **Move Up / Down**,
   **Left / Right** and **Forward / Back** to finish.
4. **Save the station**: the ring is stored in it.

Your ring is **also remembered per robot model** (in your user settings). Any station with the same robot (e.g. the
GoFa) gets the ring automatically, **red from the start**, even if that station was never saved with a ring.
The ring follows the robot when it moves. **The arm itself is never coloured.**

| Ring color | Meaning |
|------------|---------|
| **Locked color** (default red) | Locked. The simulation and RAPID are confirmed stopped; Play is refused; the robot cannot be moved by hand. |
| **Orange** | Lock requested but not (yet) confirmed. Motion is **still blocked**; the Output window says why. Press Lock Robot again to retry. |
| **Released color** (default green) | Released. Motion is allowed. |

**Changing the colours:** *Ring Colors → Locked Color... / Released Color...* opens the Windows colour palette (basic
colours plus custom colours). The choice applies immediately and is saved for your Windows user (shared by both
add-ins). *Reset Colors* returns to red / green.

## Typical session

1. Open the station. The status ring is **red** (locked by default).
2. Program or check your path (see SETUP.md §9).
3. **Release Robot** (or the green dome), then **Play**.
4. Need it to stop? **Lock Robot** (or the red dome). It stops and turns red, and Play stays blocked.
5. **Release Robot**, then **Play**, to run again.

## What the lock blocks, and what it does not

| Blocked while locked (red) | Not blocked |
|----------------------------|-------------|
| Simulation **Play** (refused before it starts) | Moving the whole robot (its base) in the station layout |
| RAPID started from the **Controller** tab or the **virtual FlexPendant** (stopped again immediately) | Moving other objects in the station |
| **Moving the arm by hand**: Freehand jog joint / linear / reorient, the Jog dialogs, FlexPendant jogging, grabbing the robot in VR. Every joint snaps straight back to where it was locked, including the virtual controller (Output: `The robot is LOCKED: moving it by hand (jogging) is blocked.`) | A physical robot (the add-in never connects to one) |

This is a simulation convenience, **not a safety function**.

## Output messages

All messages are in the **Output** window, category **Robot Control**.

| Message | Meaning / what to do |
|---------|----------------------|
| `Robot Control add-in loaded. Programmed motion is LOCKED by default.` | The add-in started with RobotStudio. |
| `Station '…' is active: robot LOCKED by default (n virtual controller(s)).` | A station was opened and locked automatically. |
| `Robot LOCKED (…). Confirmed: …` | Lock succeeded; the details list what was checked. |
| `Lock NOT confirmed (…): …` | Robot is orange. Motion is blocked, but a stop could not be confirmed (reason given). Press Lock Robot again. |
| `Robot RELEASED: programmed motion is permitted…` | Released; press Play to run. |
| `Simulation start BLOCKED: the robot is locked…` | You pressed Play while locked. Release first. |
| `RAPID start detected on '…' while the robot is LOCKED; RAPID was stopped.` | RAPID was started outside the simulation and was stopped again. |
| `Connected to virtual controller '…' (RAPID …).` | The background connection to the virtual controller is ready. |
| `Could not connect to virtual controller '…': …` | Wait until the controller is green, then press Lock Robot (it retries). |
| `Virtual controller '…' started; connecting...` / `Disconnected from …` | The controller started, restarted or stopped; the add-in follows it automatically. |
| `Busy: wait for the current lock operation to finish.` | A lock is still being confirmed (at most ~25 s). |
| `LOCK/RELEASE button placed on '…' (…). Save the station to keep it.` | Dome placed; press Ctrl+S. |
| `Robot buttons restored: …` | Domes loaded from the station file. |
| `That is not part of a robot…` | While placing a dome you clicked something else; click the robot. |

## FAQ

**Does Release continue the program where Lock stopped it?** In v1, no: Lock *stops* the simulation, and
Release never starts anything. If you want Lock to **pause** and Release to **continue the rest**, use the
**Pause/Resume** add-in (v2): see [PAUSE_RESUME.md](PAUSE_RESUME.md).

**I placed the domes but they're gone after reopening.** The positions are stored in the station; save the
station (Ctrl+S) after placing them.

**Can I use the domes on a different robot model?** Yes. Click wherever you want the buttons; the
positions are stored relative to the robot link you clicked.
