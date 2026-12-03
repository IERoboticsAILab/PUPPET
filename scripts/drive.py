#!/usr/bin/env python3
"""Drive TIAGo's base from the keyboard (./puppet drive).

Hold w / s to drive forward / back, a / d to turn. TIAGo moves only while a key is held: it
stops HOLD seconds after the last key press (the terminal's key repeat keeps it going). Space
stops, q or Ctrl+C stops and quits. h stops and asks to move the arm to 'home' (./puppet home).
Not an emergency stop: keep the e-stop within reach.

Works while PUPPET is up. The keys go into TIAGo's twist_mux on /phone_vel (priority 98), above
the headset's /key_vel (90) and below PAL's joystick (100): while a key is held the keyboard
wins; after letting go it sends a few stops and then goes quiet, so twist_mux hands the base
back to the headset 0.5 s later. Before ROS-1 APKs remapped the headset onto /key_vel, the app
drove /mobile_base_controller/cmd_vel directly, bypassing twist_mux: ./puppet drive warns then.
"""
import os
import fcntl
import select
import subprocess
import sys
import termios
import time
import tty

import rospy
from geometry_msgs.msg import Twist

# A twist_mux input above the headset's /key_vel (90), below the joystick (100); nothing else uses it.
TOPIC = os.environ.get("DRIVE_TOPIC", "/phone_vel")
SPEED = float(os.environ.get("DRIVE_SPEED", "0.2"))  # [m/s] forward; backwards at half speed
TURN = float(os.environ.get("DRIVE_TURN", "0.4"))  # [rad/s]
HOLD = 0.6  # [s] longer than the terminal's key-repeat delay, so a held key drives smoothly
RATE = 10.0  # [Hz]
STOPS = 3  # stop messages sent after letting go, before going quiet
KEYS = {"w": (SPEED, 0.0), "s": (-SPEED / 2, 0.0), "a": (0.0, TURN), "d": (0.0, -TURN)}


def twist(v, w):
    t = Twist()
    t.linear.x, t.angular.z = v, w
    return t


def main():
    rospy.init_node("puppet_drive", anonymous=True, disable_signals=True)
    pub = rospy.Publisher(TOPIC, Twist, queue_size=1)
    deadline = time.time() + 5  # so the first key press is not lost
    while pub.get_num_connections() == 0 and time.time() < deadline:
        time.sleep(0.05)
    if pub.get_num_connections() == 0:
        print("warning: nothing subscribes to %s (is twist_mux running on TIAGo?)" % TOPIC)
    tty_in = sys.stdin.isatty()
    old = termios.tcgetattr(sys.stdin) if tty_in else None
    if tty_in:
        termios.tcflush(sys.stdin, termios.TCIFLUSH)  # drop keys typed while starting up
        tty.setcbreak(sys.stdin)
    print("Hold w/s to drive forward/back, a/d to turn (%.2f m/s, %.2f rad/s)." % (SPEED, TURN))
    print("Let go to stop. Space stops, h: arm home, q quits. Not an e-stop: keep the red button within reach.")
    cmd, last = (0.0, 0.0), 0.0
    shown = None
    stops = STOPS  # quiet at start: the headset keeps the base until a key is pressed
    try:
        while not rospy.is_shutdown():
            r, _, _ = select.select([sys.stdin], [], [], 1.0 / RATE)
            if r:
                # os.read, not sys.stdin.read: no read-ahead, so ./puppet home gets its own answer
                k = os.read(sys.stdin.fileno(), 1).decode(errors="ignore")
                if k in ("q", ""):  # "" = end of input
                    break
                if k.lower() == "h":
                    pub.publish(twist(0.0, 0.0))
                    if tty_in:
                        termios.tcsetattr(sys.stdin, termios.TCSADRAIN, old)
                    print("\r  stopped  ")
                    fd = sys.stdin.fileno()  # the y/N prompt needs a blocking stdin
                    fcntl.fcntl(fd, fcntl.F_SETFL, fcntl.fcntl(fd, fcntl.F_GETFL) & ~os.O_NONBLOCK)
                    subprocess.call([os.path.join(os.environ.get("PUPPET_ROOT", "."), "puppet"), "home"])
                    if tty_in:
                        termios.tcflush(sys.stdin, termios.TCIFLUSH)
                        tty.setcbreak(sys.stdin)
                    print("Driving again: w/s/a/d, h: arm home, q quits.")
                    cmd, last, shown, stops = (0.0, 0.0), 0.0, None, STOPS
                    continue
                cmd, last = KEYS.get(k.lower(), (0.0, 0.0)), time.time()
            if time.time() - last > HOLD:
                cmd = (0.0, 0.0)
            # Quiet once stopped: holding /phone_vel with zeros would lock the headset out.
            if cmd != (0.0, 0.0):
                stops = 0
                pub.publish(twist(*cmd))
            elif stops < STOPS:
                stops += 1
                pub.publish(twist(0.0, 0.0))
            if cmd != shown:
                print("\r  %-8s" % {(0.0, 0.0): "stopped"}.get(cmd, "forward" if cmd[0] > 0 else "back" if cmd[0] < 0 else "left" if cmd[1] > 0 else "right"), end="", flush=True)
                shown = cmd
    except KeyboardInterrupt:
        pass
    finally:
        for _ in range(3):  # make sure the stop arrives
            pub.publish(twist(0.0, 0.0))
            time.sleep(0.05)
        if tty_in:
            termios.tcsetattr(sys.stdin, termios.TCSADRAIN, old)
        print("\nstopped")


if __name__ == "__main__":
    main()
