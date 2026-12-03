using UnityEngine;
using Unity.Robotics.ROSTCPConnector;
using RosMessageTypes.Geometry;

// Places the puck from its OptiTrack rigid body, through the shared MocapFrame (like TIAGo, the
// table and the shelf), so it sits where it really is relative to them. While TIAGo holds it, it
// follows the gripper instead.
public class PuckMocapFollower : MonoBehaviour
{
    [Header("ROS")]
    [SerializeField]
    private string topicName = "/natnet_ros/umh_object_mahika/pose";

    [Header("Frame")]
    [Tooltip("Shared OptiTrack frame. Found in the scene when empty.")]
    [SerializeField]
    private MocapFrame frame;

    [Header("Gripper")]
    [Tooltip("Transform at the CENTER between TIAGo's gripper fingers.")]
    [SerializeField]
    private Transform gripperHoldPoint;

    [Header("Tracking")]
    [SerializeField]
    private bool followPosition = true;

    [SerializeField]
    private bool followRotation = true;

    [Header("Smoothing")]
    [SerializeField]
    private float positionSmoothSpeed = 10f;

    [SerializeField]
    private float rotationSmoothSpeed = 10f;

    [Header("Mocap adjustment")]
    [Tooltip("Offset from the rigid body's pivot to the centre of the object, in the rigid body's frame (Unity axes).")]
    [SerializeField]
    private Vector3 positionOffset = Vector3.zero;

    [SerializeField]
    private Vector3 rotationOffset = Vector3.zero;

    [Tooltip("Height of the rigid body's marker above the bottom of the puck (m). Set from puppet_settings.json.")]
    public float markerAboveBottom = 0.12f;

    [Tooltip("Extra offset in the scene (m): x right, y up, z forward, as seen from TIAGo's start heading. Set from puppet_settings.json.")]
    public Vector3 sceneOffset = Vector3.zero;


    private ROSConnection ros;

    private Vector3 mappedPos;
    private Quaternion mappedRot;
    private bool havePose = false;
    private bool placed = false;
    private float firstPoseTime;

    public bool HasPose => havePose;
    public float LastPoseTime { get; private set; } = -1f;
    public Vector3 MappedPosition => mappedPos;   // frame-local; y is the marker's height above the floor
    public void Snap() => placed = false;

    // TRUE while TIAGo is holding the object
    private bool isHeld = false;


    private void Start()
    {
        if (frame == null)
            frame = MocapFrame.Find();
        if (frame == null)
        {
            Debug.LogError("[PuckMocapFollower] No MocapFrame in the scene; the puck will not follow mocap.");
            enabled = false;
            return;
        }

        ros = ROSConnection.GetOrCreateInstance();
        ros.Subscribe<PoseStampedMsg>(topicName, ReceivePuckPose);

        Debug.Log("Puck subscribed to: " + topicName);
    }


    private void Update()
    {
        // Held: do NOT use OptiTrack; the virtual puck follows the virtual gripper.
        if (isHeld)
        {
            if (gripperHoldPoint != null)
                transform.position = gripperHoldPoint.position;
            return;
        }

        // Free: follow OptiTrack.
        if (!havePose || !frame.ReadyFor(firstPoseTime))
            return;

        var targetRotation = frame.ToScene(mappedRot) * Quaternion.Euler(rotationOffset);
        // The model is a box centred on its transform: put its bottom markerAboveBottom below the marker.
        float halfHeight = transform.lossyScale.y * 0.5f;
        var targetPosition = frame.ToScene(mappedPos + mappedRot * positionOffset)
            + sceneOffset + Vector3.up * (halfHeight - markerAboveBottom);

        if (!placed)
        {
            if (followPosition) transform.position = targetPosition;
            if (followRotation) transform.rotation = targetRotation;
            placed = true;
            return;
        }

        if (followPosition)
        {
            float k = 1f - Mathf.Exp(-positionSmoothSpeed * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, targetPosition, k);
        }

        if (followRotation)
        {
            float k = 1f - Mathf.Exp(-rotationSmoothSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, k);
        }
    }


    private void ReceivePuckPose(PoseStampedMsg msg)
    {
        mappedPos = MocapFrame.MapPosition(msg.pose.position);
        mappedRot = MocapFrame.MapRotation(msg.pose.orientation);
        if (!havePose)
            firstPoseTime = Time.time;
        havePose = true;
        LastPoseTime = Time.time;
    }


    // CALL THIS WHEN THE GRIPPER CLOSES ON THE PUCK
    public void GrabObject()
    {
        if (isHeld)
            return;

        isHeld = true;

        Debug.Log("PUCK GRABBED - following gripper");
    }


    // CALL THIS WHEN THE GRIPPER OPENS
    public void ReleaseObject()
    {
        if (!isHeld)
            return;

        // The real puck is where the real gripper let go, so mocap is right again: glide back to it.
        isHeld = false;

        Debug.Log("PUCK RELEASED - following mocap again");
    }


    private void OnDestroy()
    {
        if (ros != null)
        {
            ros.Unsubscribe(topicName);
        }
    }
}
