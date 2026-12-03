#!/usr/bin/env python3
"""Measure the PUPPET ROS1 app's mocap settings for the current OptiTrack rigid bodies.

Recreating a rigid body in Motive gives it new axes (aligned with the room at the moment it is
created), so the yaw offsets in the Quest's puppet_settings.json stop matching. Read-only: this
only listens to /natnet_ros/<body>/pose (from hydra or TIAGo's master) and prints settings.

  mocap_calibrate.py check
      rate, frozen ("stuck") bodies, pivot drift since the reference bag
  mocap_calibrate.py furniture [--bag BAG]
      tableYawOffset, shelfYawOffset (furniture not moved since the bag), puckMarkerHeight
  mocap_calibrate.py robot [--secs 20]
      robotYawOffset: start it, then drive TIAGo straight FORWARD (./puppet drive, hold w) ~30 cm
  mocap_calibrate.py robot --bag BAG [--start S --end E]
      the same from a recorded drive (forward/back told apart by /mobile_base_controller/cmd_vel)

The app's convention (MocapFrame.cs): Motive (x, y, z) -> Unity (x, z, y); rotation (x, y, z, w)
-> (-x, -z, -y, w); objects use the heading of that rotation (YawOnly) plus their yaw offset.
"""
import argparse
import math
import sys
import time

BAG = "/var/tmp/rsagastegui/bags/test-20261130-200849_2026-11-30-20-08-49.bag"
BODIES = ["umh_tiago_base", "umh_object_mahika", "table", "shelf"]
# Values that were right with the 2026-11-30 bodies (Rodrigo: "everything else good").
OLD = {"table": -25.3, "shelf": -14.5, "robot": -3.0}
TABLE_TOP = 0.75  # m, LAB_MEASUREMENTS.md


def topic(b):
    return "/natnet_ros/%s/pose" % b


def qrot(q, v):
    """Rotate v by the unit quaternion q = (x, y, z, w)."""
    x, y, z, w = q
    vx, vy, vz = v
    tx, ty, tz = 2 * (y * vz - z * vy), 2 * (z * vx - x * vz), 2 * (x * vy - y * vx)
    return (vx + w * tx + (y * tz - z * ty), vy + w * ty + (z * tx - x * tz), vz + w * tz + (x * ty - y * tx))


def unity_yaw(o):
    """Heading (deg) the app gives a body with ROS orientation o, before its yaw offset."""
    n = math.sqrt(o.x ** 2 + o.y ** 2 + o.z ** 2 + o.w ** 2)
    f = qrot((-o.x / n, -o.z / n, -o.y / n, o.w / n), (0.0, 0.0, 1.0))
    return math.degrees(math.atan2(f[0], f[2]))


def wrap(a):
    return (a + 180.0) % 360.0 - 180.0


def circ_mean(angles):
    s = sum(math.sin(math.radians(a)) for a in angles)
    c = sum(math.cos(math.radians(a)) for a in angles)
    return math.degrees(math.atan2(s, c))


def median(xs):
    xs = sorted(xs)
    return xs[len(xs) // 2] if xs else float("nan")


def summary(poses):
    """Median position and circular-mean app heading of a list of geometry_msgs/Pose."""
    return (median([p.position.x for p in poses]), median([p.position.y for p in poses]),
            median([p.position.z for p in poses]), circ_mean([unity_yaw(p.orientation) for p in poses]))


def from_bag(path, bodies, n=200):
    import rosbag
    out = {b: [] for b in bodies}
    with rosbag.Bag(path) as bag:
        for t, m, _ in bag.read_messages(topics=[topic(b) for b in bodies]):
            b = t.split("/")[2]
            if len(out[b]) < n:
                out[b].append(m.pose)
            if all(len(v) >= n for v in out.values()):
                break
    return out


def listen(bodies, secs):
    import rospy
    from geometry_msgs.msg import PoseStamped
    rospy.init_node("mocap_calibrate", anonymous=True, disable_signals=True)
    out = {b: [] for b in bodies}
    stamps = {b: [] for b in bodies}
    subs = [rospy.Subscriber(topic(b), PoseStamped,
                             lambda m, b=b: (out[b].append(m.pose), stamps[b].append(time.time())))
            for b in bodies]
    time.sleep(secs)
    for s in subs:
        s.unregister()
    return out, stamps


def frozen(poses):
    """True when a body streams but its pose never changes (Motive keeps sending a lost body)."""
    if len(poses) < 20:
        return False
    keys = {(p.position.x, p.position.y, p.position.z, p.orientation.z, p.orientation.w) for p in poses}
    return len(keys) == 1


def cmd_check(a):
    live, stamps = listen(BODIES, a.secs)
    ref = from_bag(a.bag, BODIES, 50) if a.bag else {}
    for b in BODIES:
        p = live[b]
        if not p:
            print("  FAIL  %-18s silent" % b)
            continue
        rate = len(p) / a.secs
        x, y, z, h = summary(p)
        state = "FAIL  " if frozen(p) else "ok    "
        line = "  %s%-18s %5.0f Hz  pos %.2f %.2f %.2f  app heading %6.1f" % (state, b, rate, x, y, z, h)
        if frozen(p):
            line += "  FROZEN: same pose every message (body lost or stuck in Motive)"
        if ref.get(b):
            rx, ry, rz, rh = summary(ref[b])
            line += "  | vs bag: moved %.2f m, heading %+.1f" % (math.hypot(x - rx, y - ry), wrap(h - rh))
        print(line)


def cmd_furniture(a):
    live, _ = listen(BODIES, a.secs)
    ref = from_bag(a.bag, BODIES)
    print("Assumes the table and shelf have NOT moved since %s." % a.bag.split("/")[-1])
    print("A pivot that moved more than ~3 cm means the furniture moved or other markers were used:"
          " then this offset is not trustworthy.\n")
    out = {}
    for b in ("table", "shelf"):
        if not live[b] or not ref[b]:
            print("  %-6s no data (live %d, bag %d)" % (b, len(live[b]), len(ref[b])))
            continue
        x, y, z, h = summary(live[b])
        rx, ry, rz, rh = summary(ref[b])
        off = wrap(OLD[b] + rh - h)
        moved = math.hypot(x - rx, y - ry)
        out[b] = off
        print("  %-6s pivot moved %.3f m (height %+.3f)  heading bag %.1f now %.1f  ->  %sYawOffset %.1f%s"
              % (b, moved, z - rz, rh, h, b, off, "" if moved < 0.03 else "   (CHECK: pivot moved)"))
    puck = live["umh_object_mahika"]
    if puck:
        pz = summary(puck)[2]
        print("  puck   marker at %.3f m: if the puck sits on the table, puckMarkerHeight %.2f" % (pz, pz - TABLE_TOP))
    if out:
        print("\nputs in puppet_settings.json: " + ", ".join('"%sYawOffset": %.1f' % (k, v) for k, v in out.items()))


def straight_segments(poses, times, signs, min_step=0.05):
    """Heading offsets from straight stretches: robot forward = direction of travel (x sign)."""
    offs = []
    i = 0
    for j in range(len(poses)):
        p, q = poses[i], poses[j]
        dx, dy = q.position.x - p.position.x, q.position.y - p.position.y
        if signs[j] != signs[i] or times[j] - times[i] > 3.0:
            i = j  # direction changed, or too slow to be a drive: start a new stretch
            continue
        if math.hypot(dx, dy) < min_step:
            continue
        dyaw = abs(wrap(unity_yaw(q.orientation) - unity_yaw(p.orientation)))
        if dyaw < 3.0 and signs[j] != 0:
            travel = math.degrees(math.atan2(dx, dy))  # Unity heading of Motive (dx, dy)
            if signs[j] < 0:
                travel = wrap(travel + 180.0)
            offs.append(wrap(travel - circ_mean([unity_yaw(p.orientation), unity_yaw(q.orientation)])))
        i = j
    return offs


def cmd_robot(a):
    b = "umh_tiago_base"
    if a.bag:
        import rosbag
        poses, times, signs, last = [], [], [], 0
        with rosbag.Bag(a.bag) as bag:
            t0 = bag.get_start_time()
            for t, m, ts in bag.read_messages(topics=[topic(b), "/mobile_base_controller/cmd_vel"],
                                              start_time=None):
                s = ts.to_sec() - t0
                if s < a.start or (a.end and s > a.end):
                    continue
                if t.endswith("cmd_vel"):
                    last = 0 if abs(m.linear.x) < 1e-3 or abs(m.angular.z) > 0.05 else (1 if m.linear.x > 0 else -1)
                else:
                    poses.append(m.pose)
                    times.append(ts.to_sec())
                    signs.append(last)
    else:
        print("Listening %d s: drive TIAGo straight FORWARD now (./puppet drive, hold w, ~30 cm)." % a.secs)
        live, stamps = listen([b], a.secs)
        poses, times = live[b], stamps[b]
        signs = [1] * len(poses)
    offs = straight_segments(poses, times, signs)
    if len(offs) < 3:
        print("not enough straight driving found (%d stretches of 5 cm): drive forward ~30 cm and rerun" % len(offs))
        return 1
    off = circ_mean(offs)
    spread = max(abs(wrap(o - off)) for o in offs)
    print("robotYawOffset %.1f   (%d stretches, spread +-%.1f deg; 2026-11-30 value %.1f)"
          % (wrap(off), len(offs), spread, OLD["robot"]))
    return 0


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("what", choices=["check", "furniture", "robot"])
    ap.add_argument("--bag", default=None)
    ap.add_argument("--secs", type=float, default=None)
    ap.add_argument("--start", type=float, default=0.0, help="bag seconds from its start")
    ap.add_argument("--end", type=float, default=0.0)
    a = ap.parse_args()
    if a.what == "furniture" and not a.bag:
        a.bag = BAG
    if a.secs is None:
        a.secs = 20.0 if a.what == "robot" else 3.0
    return {"check": cmd_check, "furniture": cmd_furniture, "robot": cmd_robot}[a.what](a) or 0


if __name__ == "__main__":
    sys.exit(main())
