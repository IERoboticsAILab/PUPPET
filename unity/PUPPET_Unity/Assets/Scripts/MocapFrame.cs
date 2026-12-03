using UnityEngine;
using RosMessageTypes.Geometry;

// The OptiTrack (Motive) origin in the scene. TIAGo, the puck, the table and the shelf are all
// placed from their /natnet_ros/<name>/pose through this one frame, so they sit right relative to
// each other. No object anchors itself.
//
// natnet_ros passes Motive's Z-up stream through unchanged: Motive (x, y, z) is Unity local
// (x, z, y), and the rotation (x, y, z, w) is (-x, -z, -y, w) (the same swap, plus the handedness
// flip). This object sits on the scene floor (Motive z = 0).
//
// With anchorOnRobot, the frame is moved once, on TIAGo's first pose, so that TIAGo appears where
// and facing the way it stands in the scene. The operator's view of the robot then starts as
// before, wherever the robot is in the lab. Without a TIAGo pose (rigid body not tracked) the frame
// stays where it is in the scene.
public class MocapFrame : MonoBehaviour
{
    [Tooltip("Move this frame on TIAGo's first pose so TIAGo starts at its scene position and heading.")]
    public bool anchorOnRobot = true;

    [Tooltip("Seconds an object waits for TIAGo's first pose before using the frame as it is.")]
    public float robotWaitSeconds = 3f;

    public bool Ready { get; private set; }

    static MocapFrame instance;

    public static MocapFrame Find()
    {
        if (instance == null)
            instance = FindObjectOfType<MocapFrame>();
        return instance;
    }

    public static Vector3 MapPosition(PointMsg p) => new Vector3((float)p.x, (float)p.z, (float)p.y);

    public static Quaternion MapRotation(QuaternionMsg q) =>
        Quaternion.Normalize(new Quaternion(-(float)q.x, -(float)q.z, -(float)q.y, (float)q.w));

    // Heading only: hides marker tilt and jitter on things that stand level on the floor.
    public static Quaternion YawOnly(Quaternion r)
    {
        var f = r * Vector3.forward;
        f.y = 0f;
        return f.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(f, Vector3.up) : r;
    }

    public Vector3 ToScene(Vector3 mapped) => transform.TransformPoint(mapped);
    public Quaternion ToScene(Quaternion mapped) => transform.rotation * mapped;

    // An object that got its first pose at firstPoseTime asks whether it may place itself yet.
    public bool ReadyFor(float firstPoseTime)
    {
        if (!Ready && Time.time - firstPoseTime >= robotWaitSeconds)
        {
            Debug.LogWarning("[MocapFrame] No TIAGo pose yet; using the mocap frame as placed in the scene.");
            Ready = true;
        }
        return Ready;
    }

    // Called by TiagoMocapFollower with TIAGo's first pose (frame-local), before it moves the robot.
    public void AnchorOnRobot(Transform robot, Vector3 mappedPos, Quaternion mappedRot)
    {
        if (Ready)
            return;
        if (anchorOnRobot)
            Anchor(robot.position, robot.rotation, mappedPos, mappedRot);
        Ready = true;
    }

    // Moves the frame so that a robot at mappedPos/mappedRot (frame-local) stands at spotPos/spotRot
    // in the scene. Also used by MocapCalibration to re-anchor on TIAGo's current pose.
    public void Anchor(Vector3 spotPos, Quaternion spotRot, Vector3 mappedPos, Quaternion mappedRot)
    {
        float yaw = YawOnly(spotRot).eulerAngles.y - YawOnly(mappedRot).eulerAngles.y;
        var rot = Quaternion.Euler(0f, yaw, 0f);
        var pos = spotPos - rot * mappedPos;
        pos.y = transform.position.y;
        transform.SetPositionAndRotation(pos, rot);
        Ready = true;
        Debug.Log($"[MocapFrame] Anchored on TIAGo: frame at {pos:F2}, yaw {yaw:F1}");
    }
}
