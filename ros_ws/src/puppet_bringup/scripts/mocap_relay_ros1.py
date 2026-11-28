#!/usr/bin/env python3
"""Relay /natnet_ros/<body>/pose from hydra's ROS1 master to the master your machine uses.

For machines that must keep their own roscore. Run it with your usual ROS_MASTER_URI and a
ROS_IP that hydra can reach; it needs no change on hydra. Works while ROS1 is the active
mocap server (`mocap ros1`); bodies that appear later are picked up automatically.

    rosrun puppet_bringup mocap_relay_ros1.py                     # every body
    rosrun puppet_bringup mocap_relay_ros1.py MyRobot GAME_Ball   # only these

Copy of central-mocap's clients/mocap_relay_ros1.py, changed to run under roslaunch
(roslaunch's name:=value arguments are ignored here and kept away from the hydra side).

One ROS1 process can only talk to one master, so a child process subscribes on hydra and
hands the raw messages to this process, which publishes them on your master. Stamps stay
hydra's (lab time from zeus 10.205.10.1).
"""
import argparse
import multiprocessing as mp
import os
import re
import sys

HYDRA = "http://10.205.10.254:11311"
POSE = re.compile(r"^/natnet_ros/([^/]+)/pose$")


def subscribe_on_hydra(master, bodies, conn):
    """Child process: subscribe on hydra's master and send (topic, raw bytes) to the parent."""
    os.environ["ROS_MASTER_URI"] = master  # before rospy is imported in this process
    sys.argv = sys.argv[:1]  # roslaunch's __name:=mocap_relay would rename this node too
    import rospy

    rospy.init_node("mocap_relay_in", anonymous=True, disable_signals=True)
    subs = {}

    def forward(msg, topic):
        try:
            conn.send((topic, msg._buff))
        except (BrokenPipeError, EOFError, OSError):
            rospy.signal_shutdown("relay parent gone")

    while not rospy.is_shutdown():
        try:
            topics = rospy.get_published_topics("/natnet_ros")
        except Exception as e:  # hydra unreachable: keep trying
            rospy.logwarn_throttle(30, f"cannot list topics on {master}: {e}")
            topics = []
        for topic, kind in topics:
            m = POSE.match(topic)
            if m and kind == "geometry_msgs/PoseStamped" and topic not in subs \
                    and (not bodies or m.group(1) in bodies):
                subs[topic] = rospy.Subscriber(topic, rospy.AnyMsg, forward, topic,
                                               queue_size=1, tcp_nodelay=True)
                rospy.loginfo(f"relaying {topic}")
        rospy.sleep(2.0)


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("bodies", nargs="*", help="rigid body names (default: all)")
    ap.add_argument("--hydra", default=HYDRA, help=f"hydra's master (default {HYDRA})")
    args = ap.parse_args([a for a in sys.argv[1:] if ":=" not in a])

    ctx = mp.get_context("spawn")  # a fresh interpreter, so the child's rospy sees hydra's master
    conn, child_conn = ctx.Pipe(duplex=False)
    child = ctx.Process(target=subscribe_on_hydra, args=(args.hydra, set(args.bodies), child_conn),
                        daemon=True)
    child.start()
    child_conn.close()

    import rospy
    from geometry_msgs.msg import PoseStamped

    rospy.init_node("mocap_relay")
    rospy.loginfo(f"relaying mocap poses from {args.hydra} to {os.environ.get('ROS_MASTER_URI')}")
    pubs = {}
    while not rospy.is_shutdown():
        if not conn.poll(0.5):
            if not child.is_alive():
                rospy.logerr("hydra side stopped")
                sys.exit(1)
            continue
        try:
            topic, buff = conn.recv()
        except EOFError:
            rospy.logerr("hydra side stopped")
            sys.exit(1)
        if topic not in pubs:
            pubs[topic] = rospy.Publisher(topic, PoseStamped, queue_size=1, tcp_nodelay=True)
        pubs[topic].publish(PoseStamped().deserialize(buff))


if __name__ == "__main__":
    main()
