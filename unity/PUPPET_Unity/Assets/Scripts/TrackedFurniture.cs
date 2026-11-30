using UnityEngine;
using Unity.Robotics.ROSTCPConnector;
using RosMessageTypes.Geometry;

// Moves a piece of lab furniture (table, shelf) with its OptiTrack rigid body.
//
// The pose comes straight from natnet_ros (/natnet_ros/<Motive name>/pose) and is placed through
// the shared MocapFrame, like TIAGo and the puck, so they line up with each other. This object is
// the rigid body's pivot (the centroid of its markers); the furniture model is a child placed at
// its measured offset (docs/LAB_MEASUREMENTS.md). Height is Motive's (floor at z = 0): the frame
// sits on the scene floor.
public class TrackedFurniture : MonoBehaviour
{
    [Header("ROS")]
    public string topicName = "/natnet_ros/table/pose";

    [Header("Frame")]
    [Tooltip("Shared OptiTrack frame. Found in the scene when empty.")]
    public MocapFrame frame;

    [Header("Rotation")]
    [Tooltip("Keep only the heading; the furniture is level, so this hides marker jitter.")]
    public bool yawOnly = true;
    [Tooltip("Extra yaw (degrees, Unity) on top of the rigid body's. Set from puppet_settings.json.")]
    public float yawOffset = 0f;

    [Header("Smoothing")]
    public float smoothing = 10f;

    private ROSConnection ros;
    private Vector3 mappedPos;
    private Quaternion mappedRot;
    private bool havePose;
    private bool placed;
    private float firstPoseTime;

    void Start()
    {
        if (frame == null)
            frame = MocapFrame.Find();
        if (frame == null)
        {
            Debug.LogError($"[TrackedFurniture] No MocapFrame in the scene; {name} will not follow mocap.");
            enabled = false;
            return;
        }
        ros = ROSConnection.GetOrCreateInstance();
        ros.Subscribe<PoseStampedMsg>(topicName, PoseCallback);
    }

    void PoseCallback(PoseStampedMsg msg)
    {
        mappedPos = MocapFrame.MapPosition(msg.pose.position);
        mappedRot = MocapFrame.MapRotation(msg.pose.orientation);
        if (yawOnly)
            mappedRot = MocapFrame.YawOnly(mappedRot);
        mappedRot *= Quaternion.Euler(0f, yawOffset, 0f);
        if (!havePose)
            firstPoseTime = Time.time;
        havePose = true;
    }

    void Update()
    {
        if (!havePose || !frame.ReadyFor(firstPoseTime))
            return;

        var targetPos = frame.ToScene(mappedPos);
        var targetRot = frame.ToScene(mappedRot);
        if (!placed || smoothing <= 0f)
        {
            transform.SetPositionAndRotation(targetPos, targetRot);
            placed = true;
        }
        else
        {
            float t = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
            transform.SetPositionAndRotation(
                Vector3.Lerp(transform.position, targetPos, t),
                Quaternion.Slerp(transform.rotation, targetRot, t));
        }
    }

    void OnDestroy()
    {
        if (ros != null)
            ros.Unsubscribe(topicName);
    }
}
