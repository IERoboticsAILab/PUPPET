#!/usr/bin/env python

import argparse
import rospy
import actionlib

from play_motion_msgs.msg import PlayMotionAction, PlayMotionGoal, PlayMotionResult
from controller_manager_msgs.srv import ListControllers, SwitchController, SwitchControllerRequest
from tiago_telepresence_controllers.srv import ArmMotion, ArmMotionResponse

parser = argparse.ArgumentParser()
parser.add_argument("--arm", type=str, default=None)
parser.add_argument("--motion", type=str, default=None)

MOTION_TIMEOUT = 30.0  # [s] longest PlayMotion goal, approach planning included

def tp_controller_names(cs):
  # Looked up on every switch, not once at startup: tp_arm_motion starts in the same launch
  # file as the spawner, so at startup the *_tp_controller list is often still empty, and
  # every switch then did nothing (PlayMotion failed with "No controller was found for joint").
  return [c.name for c in cs if c.name.endswith("_tp_controller")]

def pre_switch_controllers():
  cs = list_controllers().controller
  tp_controllers = tp_controller_names(cs)
  start_controllers = [c.name for c in cs if c.name.replace("_controller", "_tp_controller") in tp_controllers and c.state == "stopped"]
  stop_controllers = [c.name for c in cs if c.name in tp_controllers and c.state == "running"]

  rospy.loginfo("Switching controllers (pre)...")
  rospy.loginfo("Start: %s" % start_controllers)
  rospy.loginfo("Stop: %s" % stop_controllers)

  response = switch_controller(start_controllers=start_controllers,
                               stop_controllers=stop_controllers,
                               strictness=SwitchControllerRequest.STRICT)

  if not response.ok:
    rospy.logfatal("Failed to switch controllers (pre)")

def post_switch_controllers():
  cs = list_controllers().controller
  tp_controllers = tp_controller_names(cs)
  start_controllers = [c.name for c in cs if c.name in tp_controllers and c.state == "stopped"]
  stop_controllers = [c.name for c in cs if c.name.replace("_controller", "_tp_controller") in tp_controllers and c.state == "running"]

  rospy.loginfo("Switching controllers (post)...")
  rospy.loginfo("Start: %s" % start_controllers)
  rospy.loginfo("Stop: %s" % stop_controllers)

  response = switch_controller(start_controllers=start_controllers,
                               stop_controllers=stop_controllers,
                               strictness=SwitchControllerRequest.STRICT)

  if not response.ok:
    rospy.logfatal("Failed to switch controllers (post)")

def execute_arm_motion(command):
  global current_state

  if command == current_state:
    rospy.loginfo("Motion '%s' already completed." % command)
    return True, None

  # The Quest app asks for "offer". ~offer_motion (default "offer") names the PlayMotion motion
  # played for it: arm following only maps hand motion 1:1 from some start poses, and PAL's
  # offer is not one of them (up/down and left/right mirrored, wrist rolled 90 degrees).
  motion = rospy.get_param("~offer_motion", "offer") if command == "offer" else command
  if motion != command:
    rospy.loginfo("Executing motion: %s (plays '%s')", command, motion)
  else:
    rospy.loginfo("Executing motion: %s", command)

  goal = PlayMotionGoal()
  goal.motion_name = motion
  goal.skip_planning = False

  pre_switch_controllers()
  rospy.sleep(3.0) # important

  client.send_goal(goal)
  # home after offer takes about 13 s. A wait that times out returns no result (None), which
  # used to count as success: the controllers were switched back mid-motion and Unity was told
  # the motion was done.
  finished = client.wait_for_result(rospy.Duration(MOTION_TIMEOUT))
  action_res = client.get_result()
  success, err_str = False, None

  if not finished:
    client.cancel_goal()
    err_str = "Motion '%s' did not finish within %.0f s" % (command, MOTION_TIMEOUT)
    rospy.logerr(err_str)
  # for some reason, action_res is sometimes None
  elif action_res is None or action_res.error_code == PlayMotionResult.SUCCEEDED:
    rospy.loginfo("Motion '%s' completed." % command)
    current_state = command
    success = True
  else:
    rospy.logerr(action_res.error_string)
    err_str = action_res.error_string

  post_switch_controllers()
  return success, err_str

def arm_motion_callback(req):
  success, err_str = execute_arm_motion(req.command)

  if success:
    return ArmMotionResponse(success=True)
  else:
    return ArmMotionResponse(success=False, message=err_str)

if __name__ == "__main__":
  rospy.init_node("tp_arm_motion")

  args, unknown = parser.parse_known_args()

  if args.arm is not None: # TIAGo++
    if args.arm not in ["left", "right"]:
      rospy.logfatal("Invalid argument for --arm: %s" % args.arm)
      exit(1)

    current_state = "home_" + args.arm
  else: # TIAGo
    current_state = "home"

  rospy.loginfo("Waiting for play_motion...")

  client = actionlib.SimpleActionClient("/play_motion", PlayMotionAction)
  client.wait_for_server()
  rospy.loginfo("...connected.")

  rospy.wait_for_service("/controller_manager/list_controllers")
  rospy.wait_for_service("/controller_manager/switch_controller")

  list_controllers = rospy.ServiceProxy("/controller_manager/list_controllers", ListControllers)
  switch_controller = rospy.ServiceProxy("/controller_manager/switch_controller", SwitchController)

  if args.motion:
    execute_arm_motion(args.motion)

  s = rospy.Service("/tp_arm_motion/command", ArmMotion, arm_motion_callback)

  rospy.spin()
