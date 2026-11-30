using UnityEngine;
using Unity.Robotics.ROSTCPConnector;
using RosMessageTypes.Geometry;

// Places TIAGo (this base_link) from its OptiTrack rigid body, through the shared MocapFrame.
//
// The rigid body's x axis is the robot's forward. ROS x maps to Unity x, but the robot model faces
// Unity +z, so the model is turned by modelYawOffset (90): a Motive yaw psi is a Unity yaw of
// 90 - psi in the frame. The marker is about 1.2 m up; the model keeps its scene height, on the floor.
public class TiagoMocapFollower : MonoBehaviour
{
    [Header("ROS")]
    public string topicName = "/natnet_ros/umh_tiago_base/pose";

    [Header("Frame")]
    [Tooltip("Shared OptiTrack frame. Found in the scene when empty.")]
    public MocapFrame frame;
    [Tooltip("Model forward is Unity +z; ROS forward x maps to Unity x.")]
    public float modelYawOffset = 90f;

    [Header("Smoothing")]
    public float smoothing = 10f;

    private ROSConnection ros;
    private Vector3 mappedPos;
    private Quaternion mappedRot;
    private bool havePose;
    private bool placed;
    private float firstPoseTime;
    private float sceneHeight;

    void Start()
    {
        sceneHeight = transform.position.y;
        if (frame == null)
            frame = MocapFrame.Find();
        if (frame == null)
        {
            Debug.LogError("[TiagoMocapFollower] No MocapFrame in the scene; TIAGo will not follow mocap.");
            enabled = false;
            return;
        }
        ros = ROSConnection.GetOrCreateInstance();
        ros.Subscribe<PoseStampedMsg>(topicName, PoseCallback);
    }

    void PoseCallback(PoseStampedMsg msg)
    {
        mappedPos = MocapFrame.MapPosition(msg.pose.position);
        mappedRot = MocapFrame.YawOnly(
            MocapFrame.MapRotation(msg.pose.orientation) * Quaternion.Euler(0f, modelYawOffset, 0f));
        if (!havePose)
            firstPoseTime = Time.time;
        havePose = true;
    }

    void Update()
    {
        if (!havePose)
            return;
        if (!frame.Ready)
            frame.AnchorOnRobot(transform, mappedPos, mappedRot);

        var targetPos = frame.ToScene(mappedPos);
        targetPos.y = sceneHeight;
        var targetRot = frame.ToScene(mappedRot);

        if (!placed || smoothing <= 0f)
        {
            transform.SetPositionAndRotation(targetPos, targetRot);
            placed = true;
            return;
        }
        float t = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
        transform.SetPositionAndRotation(
            Vector3.Lerp(transform.position, targetPos, t),
            Quaternion.Slerp(transform.rotation, targetRot, t));
    }

    void OnDrawGizmos()
    {
        Gizmos.color = Color.blue;
        Gizmos.DrawRay(transform.position, transform.forward * 0.5f);
        Gizmos.color = Color.red;
        Gizmos.DrawRay(transform.position, transform.right * 0.5f);
    }

    void OnDestroy()
    {
        if (ros != null)
            ros.Unsubscribe(topicName);
    }
}
