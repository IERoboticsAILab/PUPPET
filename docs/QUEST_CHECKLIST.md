# Quest app: what was tested, and what to check with the robot

For the APKs built on 2026-11-26 from branch `unity-ros2`. Install and status messages: [QUEST_INSTALL.md](QUEST_INSTALL.md).

## Tested without the robot (2026-11-26)

- **Both APKs build** with `unity/build_quest.sh` from a clean checkout of this branch. The script checked that `PUPPET-ros2.apk` was compiled for ROS 2 and `PUPPET-ros1.apk` for ROS 1, and `aapt` shows separate app ids (`com.ProjectX.pxspatialversion.ros2` / `.ros1`) and labels (PUPPET ROS2 / PUPPET ROS1).
- **The ROS 2 names are built in only where they should be:** `/head_front_camera/rgb/image_raw` is in the ROS 2 APK and not in the ROS 1 APK; `/key_vel` is in both (the ROS 1 APK since keyboard-drive, so `./puppet drive` can override the headset).
- **The ROS 2 code compiles:** the Header/Time differences in `ArmCommander` and `HeadCommander` failed to compile before this branch (`seq` doesn't exist on ROS 2).
- **The status text, in Play mode** with the main scene, against `unity/tools/fake_endpoint.py` (a stand-in for ROS-TCP-Endpoint), recording the text and screenshots at 1 to 12 s:
  - No endpoint: red `cannot reach robot endpoint 127.0.0.1:10000 (retrying)`.
  - Endpoint speaks ROS 2, app is ROS 1: red `WRONG APP: the robot endpoint runs ROS 2, this app is ROS 1. Install PUPPET-ros2.apk`.
  - Endpoint speaks ROS 1 and publishes `/joint_states`: green `connected`, no joints line, yellow `Camera ... never received` after the grace period, grey `mocap: no data`.
  - Endpoint sends an error (`Service ... is not available`): shown as a yellow `Error:` line.
  - Endpoint stops: red `connection ... LOST (retrying)`.
  - Address list (menu button) and the arm-motion timeout message render and are readable over the bright lab scene.
- **ROS 2 end to end against the mock TIAGo** (`scripts/ros2/mock_robot.sh` on `ros2-port`: PAL's 25.01 image, PAL's play_motion2 motions, PUPPET's ROS 2 session and ROS-TCP-Endpoint `main-ros2`). This ran the main scene in Play mode compiled for ROS 2 (as in `PUPPET-ros2.apk`), connected to `127.0.0.1:10000`:
  - Connected over ROS 2. `/joint_states` was received for the whole 45 s, with no deserialization errors.
  - The 25.01 names were applied (`/key_vel`, `/head_front_camera/rgb/image_raw`). The camera showed `never received`, as expected: the mock has no camera.
  - Extend-arm button, pressed through `ArmCommander`'s own handlers: `'offer'` was answered after about 9 s (arm extended, `ARM TELEOP ON`). Then `'home'` was answered after about 16 s (`'home' done`, back to `arm at home`). The old 15 s timeout would have cut 'home' off; it's now 35 s.
  - Not checked here: whether the arm commands Unity published moved the mock's joints. That is puppet_ros2's `mock_test.sh`, which drives the same topics with a fake headset.
- **What Unity registers with the endpoint:** every topic, type and service the ROS 1 Play-mode run registered (fake endpoint log) is in the contract `docs/ROS2_INTERFACE.md` (branch `ros2-port`).

To repeat a test: close the Editor, run `python3 unity/tools/fake_endpoint.py --protocol ROS1 --joint-states`, then from `unity/PUPPET_Unity` run
`Unity -batchmode -projectPath . -executeMethod PuppetStatusPlayTest.Run -puppetTestOut /tmp/puppet_test -puppetTestIp 127.0.0.1`.
It writes `status.txt` and screenshots there. Unity sometimes crashes on exit after writing them; the results are still valid. Like any time Unity opens this checkout, it deletes `.meta` files whose image isn't in the repo; put them back with `git checkout -- '*.meta'`.

## Not tested (needs the robot or the headset)

- Anything on the Quest itself: no headset was connected. The menu-button binding (`<XRController>{LeftHand}/start` on the Oculus XR plugin) and the status text's size and position were checked only in the Editor. The address list was opened by a test hook, not by the button.
- The arm-motion timeout path in `ArmCommander` (it needs the B button); only its message was rendered.
- Real ROS 2 message traffic: serialization of every type against `ROS-TCP-Endpoint main-ros2`.
- The camera, odometry, mocap and audio topics on 25.01.

## Demo build, 2026-11-30 (PUPPET ROS1, branch `unity-ros1-demo`)

Fixes for what pxspatial showed on the robot that day. pxspatial stays installed as the fallback.

- **Robot, puck, table, shelf** are placed from `/natnet_ros/umh_tiago_base/pose`, `/natnet_ros/umh_object_mahika/pose`, `/natnet_ros/table/pose` and `/natnet_ros/shelf/pose` through one shared frame (`MocapFrame`). The frame anchors on TIAGo's first pose, so the robot starts where it stands in the scene, and the rest is placed relative to it. Wheel odometry no longer moves the model.
- **Wrist:** the orientation goes out as `(-qz, qx, -qy, w)`. This un-mirrors wrist roll and also yaw (turning the hand left or right about the vertical). Pitch is unchanged.
- **Tested in Play mode** with `fake_endpoint.py --mocap`, which publishes the poses measured that day: the robot stays at its scene spot. Relative to the robot, the table is 1.30 m to its left, and the shelf and puck are about 1.3 m behind it, as in Motive. Not tested on the robot.

**Second build, `ros1-6c2212d`**, after Rodrigo's first test on the robot:
- **Everything was white.** The project's images had never been committed after it moved into `unity/PUPPET_Unity`: 235 `.meta` files and 0 images. The 174 that are in git history are restored from LFS with the same GUIDs. The wall, shelf and floor textures come from Poly Haven via `unity/tools/fetch_textures.sh`, which `build_quest.sh` runs. The cola can and unused TextMesh Pro / Standard Assets examples are still missing.
- **The robot model shook.** The follower read back `base_link`'s transform, which physics also writes, because `base_link` is an articulation root. It now smooths its own pose and moves the root with `ArticulationBody.TeleportRoot`.
- **Audio is off** (`"audio": false` in `puppet_settings.json`, the default). TIAGo has no `audio_common_msgs`, so the endpoint rejected `/audio_out/audio` with "Unknown message class", and pxspatial got the same error. The mic permission prompt can still appear. Turning audio on needs `ros-noetic-audio-common` on TIAGo first.
- **The table, shelf and puck weren't visible.** They are placed correctly relative to the robot. But with `"robotYawOffset": 90` (the rigid body's x axis is the robot's forward), today's layout put the shelf and puck inside the virtual room's back wall, and the table on the operator's spot. Measured from that session's rosbag (16 straight drives on wheel odometry), TIAGo's forward is the rigid body's yaw + 93° (its +y axis), so the offset is 90 − 93 = **−3**. It was pushed to the Quest's `puppet_settings.json` the same evening, and it's the default from the next build. The setting needs no rebuild (`unity/quest.sh edit`).

**Third build, `ros1-22da186`**, after the second test (heading right, furniture slanted, view too close):
- **Table and shelf headings.** Computed from that evening's quaternions, so that the table's long side is perpendicular to TIAGo's forward and the shelf's is parallel to it (Rodrigo's description of the layout). The yaw from `LabFurnitureSetup` (from the Y-up marker layout) was off by 25.3° for the table and 14.5° for the shelf. Settings: `tableYawOffset` −25.3 and `shelfYawOffset` −14.5 (Unity degrees; positive turns clockwise seen from above).
- **Shelf** has URP Lit metal materials (`Assets/LabModels/Materials`, set by `LabFurnitureSetup.ShelfMaterials`).
- **Operator view.** `viewLeft` 0.86, `viewBack` 1.0 and `viewUp` 0 m from TIAGo's start pose. The view is placed once at start and stays static in the room. Mahika's spot was 0.86 m left and 0.18 m ahead. The virtual back wall is about 1.3 m behind TIAGo, so `viewBack` can't go much past 1.2.

All of these are in `puppet_settings.json` (`unity/quest.sh edit`) and need no rebuild.

**Fourth build, `ros1-5a690b2`**, after the third test (tracking, driving and model fine):
- **Puck.** The box's bottom sits `puckMarkerHeight` (0.12 m) below the marker. That was measured from the bag with the puck resting on the table (marker at 0.87, top at 0.75) and on the shelf (1.12, board at 0.99). `puckOffsetRight`, `puckOffsetUp` and `puckOffsetForward` (−0.02 / 0 / 0 m, as seen from TIAGo's start heading) adjust its position.
- **Head.** `headPitchDown` (10°): when the operator looks straight ahead, TIAGo looks 10° down. It is composed on the head's own side, so it adds to tilt only. Sign: `head_tp_controller` sends `head_2 = −γ` from a Z-Y-X decomposition, a positive Unity x rotation looks down, and the URDF's `head_2` axis is −y, so negative is down. The `head_2` lower limit is −60° (soft −56°), so the operator saturates about 10° earlier when looking down. It only applies while head motion is on (A).
- **View.** `viewLeft` 0.4, `viewBack` 0.6.
- **Table.** Off-white top, dark grey edge band.

Check in the headset, robot clear, e-stop in hand:
- [ ] The VR robot faces the same way as the real one relative to the table and shelf. If it's turned by a fixed angle, change `modelYawOffset` (90) on `base_link`'s `TiagoMocapFollower`. If the robot drives the wrong way, the rigid body's x axis isn't the robot's forward.
- [ ] The table, shelf and puck are where they really are around the robot. The table and shelf can look turned by 180°; that's expected, because both look the same either way.
- [ ] Wrist: rotate the hand clockwise (seen from behind your hand), and the gripper turns clockwise too. Then turn the hand left and right, and tilt it up and down: the gripper follows each the same way.

## Checklist for the robot session

Do these in order. Stop at the first one that fails and note what the headset says.

**Before you start**
- [ ] `adb devices` lists the Quest. Install with `unity/quest.sh install ros2` (and `install ros1` for the rollback).
- [ ] In the headset, App Library > Unknown Sources shows **PUPPET ROS2** (and **PUPPET ROS1**).

**Connection, robot not running PUPPET yet**
- [ ] Start PUPPET ROS2 with the endpoint not running. The headset shows red `ROS 2: cannot reach robot endpoint 10.205.3.26:10000 (retrying)`. If TIAGo's IP isn't 10.205.3.26, change it with the left menu button, or `unity/quest.sh set-ip <ip>`.
- [ ] Start the robot side (`./puppet up`). Within a few seconds the status turns green: `ROS 2: connected to ...`, and no restart is needed.
- [ ] Only if TIAGo is still on Gallium: PUPPET ROS2 shows `WRONG APP: the robot endpoint runs ROS 1 ...`. PUPPET ROS1 connects.

**Data from the robot (nothing moves yet)**
- [ ] No red `Robot joints` line. The VR robot model matches the real robot's pose (arm, head, torso, gripper).
- [ ] No yellow `Camera` line, and the camera image shows in VR. The ROS 2 app reads `/head_front_camera/rgb/image_raw/compressed`. If it says `never received`, check that topic on the robot (`ros2 topic hz`). If PAL named it differently, add a `topicRemaps` entry from `/head_front_camera/rgb/image_raw` with `unity/quest.sh edit`.
- [ ] No yellow `Base odometry` line.
- [ ] With NatNet running on archimedes: the grey `mocap: no data` note goes away, and the table and shelf models follow their markers.
- [ ] Pull the WiFi or stop the endpoint for a moment: red `connection ... LOST (retrying)`, then green again when it's back.

**Motion (robot clear, e-stop in hand)**
- [ ] Head: head tracking moves the robot head as on ROS 1.
- [ ] Torso and gripper commands work.
- [ ] Base: a small thumbstick push moves the base. The ROS 2 app publishes `geometry_msgs/Twist` on `/key_vel`, which goes into twist_mux. If the base doesn't move, check `ros2 topic echo /key_vel` on the robot, and that nothing with higher priority is active in twist_mux (the joystick wins at 100).
- [ ] Arm: enable arm motion. The yellow `arm enabled (arm at home)` appears. Press B: `Arm: 'offer' sent, waiting for the robot ...`, the arm moves to offer, then `Arm: 'offer' done` and `ARM TELEOP ON`.
- [ ] Arm teleop follows the controller as on ROS 1. Press B again: the arm goes home. That takes about 16 s, and the status shows `waiting for the robot ...` until the robot answers. That's normal, not a freeze.
- [ ] If B gives `got NO ANSWER` or `FAILED`, note the message: the problem is `/tp_arm_motion/command` on the robot. Teleop is off after a timeout until you enable it again; that is intended.

**Rollback (only if 25.01 is abandoned)**
- [ ] With TIAGo back on Gallium, PUPPET ROS1 connects and the same checks pass.
