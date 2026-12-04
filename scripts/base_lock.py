#!/usr/bin/env python3
"""Print whether TIAGo's twist_mux lets base commands through, and the charger state.

One line: pause=locked|free|unknown joystick=locked|free|unknown plugged=.. charging=.. docked=..
(True / False / unknown). twist_mux's own diagnostics are the truth for the locks: the latched
/pause_navigation can show an old value. PAL's charging_monitor holds the pause lock while the
robot charges, and has been seen keeping it after the cable was unplugged (2026-12-04): every
base command, the joystick's too, is then dropped. Used by ./puppet drive, doctor, unlock-base.
"""
import threading

import rospy
from diagnostic_msgs.msg import DiagnosticArray
from std_msgs.msg import Bool

TIMEOUT = 6.0  # [s] twist_mux publishes its diagnostics about once a second

locks = {}
power = {}
done = threading.Event()


def on_diagnostics(msg):
    for status in msg.status:
        if status.name.startswith("twist_mux"):
            for kv in status.values:
                if kv.key in ("lock pause", "lock joystick"):
                    locks[kv.key.split()[1]] = kv.value.split()[0]
            if locks:
                done.set()


def on_power(name):
    def cb(msg):
        power[name] = str(msg.data)
    return cb


def main():
    rospy.init_node("puppet_base_lock", anonymous=True, disable_signals=True)
    rospy.Subscriber("/diagnostics", DiagnosticArray, on_diagnostics)
    for name in ("plugged", "charging", "docked"):
        rospy.Subscriber("/power/is_" + name, Bool, on_power(name))
    done.wait(TIMEOUT)
    rospy.sleep(0.5)  # the power topics are latched: they arrive right after connecting
    print(" ".join(["pause=" + locks.get("pause", "unknown"), "joystick=" + locks.get("joystick", "unknown")]
                   + ["%s=%s" % (n, power.get(n, "unknown")) for n in ("plugged", "charging", "docked")]))


if __name__ == "__main__":
    main()
