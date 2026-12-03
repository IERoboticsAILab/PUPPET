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
    [Tooltip("Where the robot's centre is from the rigid body's pivot (m): x right, z forward, in the robot's heading. Set from puppet_settings.json.")]
    public Vector3 pivotOffset = Vector3.zero;

    [Header("Smoothing")]
    public float smoothing = 10f;

    private ROSConnection ros;
    private Vector3 mappedPos;       // the robot's centre (the pivot moved by pivotOffset), frame-local
    private Vector3 pivotPos;        // the rigid body's pivot, frame-local
    private Quaternion mappedRot;
    private Quaternion bodyRot;      // the rigid body's rotation, mapped, without modelYawOffset
    private Vector3 spotPos;         // where TIAGo stands in the scene before mocap moves it
    private Quaternion spotRot;
    private bool havePose;

    public bool HasPose => havePose;
    public float LastPoseTime { get; private set; } = -1f;
    public Vector3 MappedPosition => mappedPos;
    // Heading (Unity degrees, frame-local) of the rigid body alone; the model's is this + modelYawOffset.
    public float BodyHeading => MocapFrame.YawOnly(bodyRot).eulerAngles.y;
    private bool placed;
    private float firstPoseTime;
    private float sceneHeight;
    private Vector3 smoothPos;
    private Quaternion smoothRot;
    private UnityEngine.ArticulationBody root;

    void Start()
    {
        sceneHeight = transform.position.y;
        spotPos = transform.position;
        spotRot = transform.rotation;
        if (TryGetComponent<UnityEngine.ArticulationBody>(out var body) && body.isRoot)
            root = body;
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
        pivotPos = MocapFrame.MapPosition(msg.pose.position);
        bodyRot = MocapFrame.MapRotation(msg.pose.orientation);
        UpdateMapped();
        if (!havePose)
            firstPoseTime = Time.time;
        havePose = true;
        LastPoseTime = Time.time;
    }

    void UpdateMapped()
    {
        mappedRot = MocapFrame.YawOnly(bodyRot * Quaternion.Euler(0f, modelYawOffset, 0f));
        mappedPos = pivotPos + mappedRot * pivotOffset;
    }

    // Puts TIAGo back on its scene spot with its current pose (and current modelYawOffset), moving
    // the shared frame and so everything placed through it.
    public void Reanchor()
    {
        if (!havePose || frame == null)
            return;
        UpdateMapped();
        frame.Anchor(spotPos, spotRot, mappedPos, mappedRot);
        placed = false;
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

        // Smooth our own pose, never the one read back from the transform: base_link is the root
        // of a 112-body articulation, and physics also writes its transform, so reading it back
        // made the script and physics fight (the model shook).
        if (!placed || smoothing <= 0f)
        {
            smoothPos = targetPos;
            smoothRot = targetRot;
            placed = true;
        }
        else
        {
            float t = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
            smoothPos = Vector3.Lerp(smoothPos, targetPos, t);
            smoothRot = Quaternion.Slerp(smoothRot, targetRot, t);
        }

        if (root != null)
            root.TeleportRoot(smoothPos, smoothRot);
        else
            transform.SetPositionAndRotation(smoothPos, smoothRot);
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
