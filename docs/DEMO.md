# PUPPET demo runbook (TIAGo on Gallium, ROS 1)

Two people: the **operator** (archimedes keyboard, then the headset) and the **safety person**
(beside TIAGo, hand near the red e-stop, the whole time the motors are on). Any unexpected
motion: **press the e-stop**. Never try to catch the arm.

## Before the demo (15 min)

1. **TIAGo**: area around the arm and base clear. Power on, wait 2 minutes. Red e-stop released,
   then press the **blinking green button** so the motors get power.
2. **Motive on gaia**: running, streaming on, both rigid bodies tracked: `umh_tiago_base` (robot)
   and `umh_object_mahika` (puck).
   **Central mocap on ROS1**: Home Assistant, Lab map → OptiTrack → ROS1. PUPPET takes the poses
   from hydra (`MOCAP_SOURCE=hydra`) and does not connect to Motive, so nothing else in the lab
   loses tracking. Don't start a NatNet driver on archimedes.
3. **Where the operator stands**: behind TIAGo, facing the way TIAGo faces. The arm takes its
   directions from the Quest's own axes, not from where you look (see "In the headset").
4. **Quest**: charged, on the lab WiFi. Don't open the app yet.
5. **archimedes** (user `rsagastegui`, which has no home folder): open a terminal and run
   `source /var/tmp/rsagastegui/env.sh`. It sets HOME, puts tmux and the ssh wrapper on the
   PATH, and cd's into the checkout `/var/tmp/rsagastegui/PUPPET` (branch `lab-demo`). Do this in
   every new terminal.

## Start

To place TIAGo first (arm in, floor clear): `./puppet drive`. Hold `w`/`s` to drive
forward/back, `a`/`d` to turn. TIAGo stops 0.6 s after you let go. `q` quits. It refuses while
the e-stop is pressed. Speeds: `DRIVE_SPEED` (0.2 m/s) and `DRIVE_TURN` (0.4 rad/s) in the
environment. It also works while PUPPET is up: a held key overrides the headset's thumbsticks, PAL's
joystick overrides both (twist_mux priorities 98, 90 and 100), and the headset gets the base back
0.5 s after you let go. That needs an APK that sends the base command through twist_mux
(`/key_vel`); with an older one `./puppet drive` says so and how to fix it without a rebuild.

```
./puppet up
```

It checks everything first (network, SSH, e-stop, ROS master, hydra). Then it asks three
questions, answered by looking at the robot: physical preflight done? arm may move to its start
pose (`extend`) now? arm reached it cleanly? **It waits at each question**: nothing on TIAGo
starts (no video, A does nothing) until all three are answered. After that it starts telepresence
and ends in the **status view**: one line per part, refreshed every 2 s. Every line should say
`ok`. Only `Quest: wait` is expected.

Now on the Quest: **Library > Unknown Sources > PUPPET ROS1** (the demo app since 2026-11-30;
Mahika's **pxspatial** stays installed as the fallback). Open only one of them, and only now: an
app opened before telepresence started never connects, so quit and reopen it. The status view
switches to `Quest connected from ...`.

PUPPET ROS1 (built from `unity-ros1-demo`, PR #7) places TIAGo, the puck, the table and the shelf
from their OptiTrack poses, so they sit where they really are around the robot. pxspatial pins
the robot and puck to fixed scene spots, with mirrored wrist turns. PUPPET ROS1's tunables live on
the Quest in `puppet_settings.json` and change without a rebuild (`unity/quest.sh edit`):
`robotYawOffset` -3, `tableYawOffset` -25.3, `shelfYawOffset` -14.5, `viewLeft` 0.4,
`viewBack` 0.6, `viewUp` 0, `puckMarkerHeight` 0.12, `puckOffsetRight` -0.02, `headPitchDown`
10, `audio` false (TIAGo has no `audio_common`, so audio never worked in the lab).

Ctrl+C closes the status view; the demo keeps running. `./puppet status` opens it again (not
`./puppet attach`: in the attached windows a Ctrl+C or `exit` stops that process).

**Showing the headset view** (screen share, or a TV by HDMI/AirPlay mirroring), on the Mac the
Quest is connected to: `./puppet cast` (= `quest-cast` = `scripts/quest_cast.sh`). It opens a window with the
middle of the left eye and reconnects by itself. USB cable, or once per Quest reboot
`quest-cast wifi-setup` with the cable in, then it works over the lab WiFi. `quest-cast --wide`
shows more, with more lens distortion. Meta's own casting needs a Meta account on the TV.

## In the headset

| Control | Does |
|---|---|
| Right **A** | head and arm following on/off (the background goes black while on) |
| Right **B** | arm to its start pose (`extend`, a few seconds). **The arm follows your right hand only after this.** B again: arm `home` (about 16 s) |
| Triggers, grip buttons | gripper open/close on one hand, torso up/down on the other |
| Thumbsticks | **drive the base**: only with the floor around TIAGo clear |
| Left X / Y | speaker / microphone |

Sequence:
1. Face the way TIAGo faces and **hold the Meta button** on the right controller until the view
   recenters. The arm maps your hand along the Quest's axes, and recentering points the Quest's
   forward where you face. Without it, the forward is wherever you faced when the app started.
   Facing the other way flips forward/back and left/right.
2. A, wait for the head to follow.
3. B, wait until the arm stops at `extend`.
4. Move the right hand slowly, keep facing the same way. TIAGo's hand moves 0.6× as far as yours.

A again stops following: arm and head hold where they are.

The app asks for PAL's `offer` pose on B. TIAGo plays Mahika's `extend` instead
(`ARM_OFFER_MOTION=extend` in `config/puppet.env`): from `offer` the hand came out mirrored
(hand up, gripper down) with the wrist rolled 90°. From `extend` it maps 1:1 with the gripper
level. Not yet confirmed on the robot: see the checklist.

> **Known limitations**
> - **Arm directions depend on the pose when following starts.** The controller applies your
>   hand motion in the gripper's frame at that moment. From `extend` (where B puts it) the
>   result is 1:1 (offline, with the real controller code). Turn following on (A) and press B
>   with the arm at `extend`. If you restart following elsewhere, the directions change.
> - **Jump after a pause.** The command restarts from the current pose after any pause longer
>   than 0.25 s (WiFi hiccup, B press). The arm can then jump by the offset your hand has built
>   up since following started (offline, from `extend`: a 0.6 s pause halfway through a 5 cm
>   forward move left the hand about 10 cm off, mostly upwards). Keep hand movements small and
>   slow, close to where you started, and the Quest near the WiFi access point. After a jump:
>   A off, then `./puppet reset-arm`.
> - **Arm directions also depend on which way you face.** The app sends the hand's offset in the
>   Quest's tracking axes. Recenter (hold the Meta button) facing the way TIAGo faces, then don't
>   turn around while following.
> - **Wrist turns are mirrored.** The app converts rotations with two axes flipped: twisting or
>   turning the hand left turns the gripper right. Tilting up and down is right. Keep the wrist
>   still during the demo.
> - **The robot model in the app may drive the wrong way.** Two scripts move it at the same time,
>   one from mocap and one from wheel odometry, with different axis conventions. Neither is right
>   for every start pose, and turning TIAGo before `up` doesn't fix it. Drive by the video, not
>   by the model. Fixing it needs an app change.
> - If the arm ends up somewhere awkward: A off, then `./puppet reset-arm` on archimedes.
>
> The real fixes (in `arm_tp_controller`, `pose_to_odom.py` and the app) wait until after the
> demo: `docs/SETUP_IMPROVEMENTS.md`, "Open: arm mapping depends on the start pose".

## Stop

1. In the headset: B to `home` if the arm is out, then A to stop following. Take the headset off.
2. `./puppet down`: stops telepresence first (PAL's controllers take the arm back), then mocap.
3. Power down (ReadMe Section 15): arm in `home`, long-press the green button, press the red e-stop.

## When something fails

The status view names the broken part and the fix. The common ones:

| Status line | Fix |
|---|---|
| `TIAGo ... does not answer` | TIAGo on? archimedes and TIAGo on the lab network? |
| `ROS master ... not answering` | TIAGo still booting: wait 2 min after power-on. Never start a `roscore` on archimedes. |
| `E-stop PRESSED` | Twist the red button to release it, then press the blinking green button. |
| TIAGo doesn't drive (keyboard, headset, joystick), and `./puppet drive` says the base is locked | Charging: PAL locks the base while the cable is in or it is docked. Unplug. If it stays locked with no charger (PAL's charging_monitor got stuck, seen 2026-12-04), `./puppet drive` offers to restart that PAL app (no motion); or `./puppet unlock-base`; or reboot TIAGo. |
| `Joint states silent` | Motors off: press the blinking green button. |
| `Controllers: ...` | `./puppet reset-arm` (arm back to its start pose, telepresence again). |
| `Controllers: PlayMotion has the arm` | Normal for up to 30 s after B. Longer: `./puppet reset-arm`. |
| `OptiTrack ... silent` | Home Assistant: OptiTrack on **ROS1**? Motive streaming, rigid body tracked and named as above? The line lists the names that *are* published. If hydra lists the bodies late, switch central mocap off and back to ROS1: hydra learns body names only when it starts. |
| `Quest not connected` | Quest on the lab WiFi? Quit and reopen pxspatial. Only one client can connect at a time. |
| `B button ... missing` | `./puppet logs arm_motion`, then `./puppet reset-arm`. |
| `Process NAME exited` | Shows its last log line. `./puppet logs NAME` for more. Then `./puppet down` and `./puppet up`. |

Not in the status view:
- **B does nothing**: following must be on (A) first. A motion that fails or takes over 30 s is
  reported as failed, and the arm stays where it is. Press B again.
- **The arm doesn't follow**: was B's motion finished? The app only sends arm commands after it.
- **No video, A does nothing**: `./puppet up` is still waiting at a question in its terminal, or
  the app was opened before telepresence started (quit and reopen it).
- **The arm moves backwards or mirrored**: A off, face the way TIAGo faces, hold the Meta button
  to recenter, A on. Still wrong: see the known limitations above.

Logs: `./puppet logs` (last lines of every process), `./puppet attach` (all of them in tmux,
leave with Ctrl+B then D).

## Check on the real robot before the demo

Checked on TIAGo on 2026-11-28: `doctor` reads the e-stop; `up` reaches the status view with
every line `ok`; the Quest connects; mocap from hydra at 120 Hz; head and video follow (A).
Still to check, with the safety person at the e-stop:

- [ ] B: the arm goes to `extend` (not `offer`), the status line `B button` shows it. B again:
      `home` finishes (about 16 s) instead of stopping halfway.
- [ ] After recentering facing the way TIAGo faces: from `extend`, small hand moves (5 cm):
      forward, up, left. Expected: the same directions, about 3 cm, gripper level. If forward
      and left are swapped but up is right, recenter again. If up is wrong, set
      `ARM_OFFER_MOTION=offer` in `config/puppet.local.env` to get the old behaviour back, and
      note what you saw.
- [ ] Driving: which way the model in the app moves when TIAGo drives forward (note it; the fix
      is in the app).
- [ ] Which hand's trigger moves the torso, which the gripper (fix the controls table).
- [ ] `./puppet down` hands the arm back to PAL's controllers (the arm holds, no drop).
