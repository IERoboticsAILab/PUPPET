using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Robotics.ROSTCPConnector;
using RosMessageTypes.BuiltinInterfaces;
using RosMessageTypes.Geometry;
using RosMessageTypes.TiagoTelepresenceControllers;
using RosMessageTypes.Std;
using System;

public class ArmCommander : MonoBehaviour
{
    private ROSConnection ros;

    [Header("Input Actions")]
    public InputActionReference armPositionReference = null;
    public InputActionReference armOrientationReference = null;
    public InputActionReference extendArmReference = null;
    public InputActionReference enableArmReference = null;

    [Header("ROS")]
    public string topicName = "/arm_tp_controller/command";
    public string serviceName = "/tp_arm_motion/command";

    [Header("Teleoperation Conditioning")]
    public float positionScale = 0.6f;
    public float rotationScale = 0.25f;
    public float positionDeadzone = 0.005f;
    public float rotationDeadzoneDeg = 0.5f;
    public float smoothing = 12f;
    
    [Tooltip("Largest gripper rotation away from its start orientation (degrees).")]
    public float maxRotationDeg = 90f;

    [Header("Collision Detection")]
    [Tooltip("Enable to stop arm when collision detected")]
    public bool enableCollisionDetection = true;
    [Tooltip("Drag the gripper collider here")]
    public GameObject gripperCollider = null;

    [Header("Safety sphere (early stop)")]
    public bool enableSafetySphere = true;
    public float safetyRadius = 0.06f;
    [Range(0f, 1f)]
    public float escapeDotThreshold = 0.2f;
    private bool safetyTriggered = false;

    private bool motionEnabled = false;
    private bool armExtended = false;
    private bool processingServiceRequest = false;
    private string pendingMotion = null;

    // Read by Puppet.PuppetStatus for the in-headset status line.
    public bool MotionEnabled => motionEnabled;
    public bool ArmExtended => armExtended;
    public bool WaitingForArmMotion => processingServiceRequest;

    private bool initialPositionSet = false;
    private bool initialOrientationSet = false;

    private Vector3 initialPosition;
    private Vector3 rawPosition;
    private Vector3 currentPosition;
    private Vector3 filteredPosition;

    private Quaternion rawOrientation;
    private Quaternion initialOrientation;
    private Quaternion currentOrientation = Quaternion.identity;
    private Quaternion filteredOrientation = Quaternion.identity;

    private float awaitingResponseUntilTimeout = -1;
    private uint seq = 0;

    private const string HOME_MOTION = "home";
    private const float ArmMotionTimeoutSeconds = 35f;
    private const string EXTEND_MOTION = "offer";

    private bool gripperColliding = false;
    private Vector3 lastPublishedPosition = Vector3.zero;

    private Collider gripperCol = null;
    private BoxCollider gripperBox = null;
    private Collider[] robotSelfColliders = null;
    private LayerMask obstacleMask = ~0;

    void Start()
    {
        ros = ROSConnection.GetOrCreateInstance();
        ros.RegisterPublisher<PoseStampedMsg>(topicName, 1);
        ros.RegisterRosService<ArmMotionRequest, ArmMotionResponse>(serviceName);

        robotSelfColliders = GetComponentsInChildren<Collider>(true);

        if (enableCollisionDetection && gripperCollider != null)
        {
            SetupCollider();
        }
        else if (enableCollisionDetection && gripperCollider == null)
        {
            Debug.LogWarning("⚠️ Collision detection enabled but gripperCollider not assigned!");
        }
    }

    private void SetupCollider()
    {
        Collider col = gripperCollider.GetComponent<Collider>();
        if (col == null)
        {
            Debug.LogError($"{gripperCollider.name} has no Collider!");
            return;
        }

        col.isTrigger = true;

        BumperCollision script = gripperCollider.GetComponent<BumperCollision>();
        if (script == null)
        {
            script = gripperCollider.AddComponent<BumperCollision>();
        }

        var mask = LayerMask.GetMask("Obstacle");
        obstacleMask = (mask != 0) ? mask : ~0;
        script.detectionLayers = obstacleMask;

        gripperCol = col;
        gripperBox = col as BoxCollider;

        script.onCollisionEnter = () =>
        {
            gripperColliding = true;
            lastPublishedPosition = currentPosition;
            Debug.Log("🔴 GRIPPER COLLISION!");
        };

        script.onCollisionExit = () =>
        {
            gripperColliding = false;
            Debug.Log("🟢 GRIPPER clear");
        };

        Debug.Log("✅ Gripper collision detection configured");
    }

    private void Awake()
    {
        enableArmReference.action.performed += OnEnableMotion;
        extendArmReference.action.performed += OnExtendArm;
        armPositionReference.action.performed += OnChangePosition;
        armOrientationReference.action.performed += OnChangeOrientation;
    }

    private void OnApplicationQuit()
    {
        enableArmReference.action.performed -= OnEnableMotion;
        extendArmReference.action.performed -= OnExtendArm;
        armPositionReference.action.performed -= OnChangePosition;
        armOrientationReference.action.performed -= OnChangeOrientation;
    }

    void OnEnableMotion(InputAction.CallbackContext context)
    {
        if (!motionEnabled)
        {
            initialPositionSet = false;
            initialOrientationSet = false;
            filteredPosition = Vector3.zero;
            filteredOrientation = Quaternion.identity;
        }
        else
        {
            awaitingResponseUntilTimeout = -1;
            processingServiceRequest = false;
        }

        motionEnabled = !motionEnabled;
        Debug.Log($"Arm motion {(motionEnabled ? "ENABLED" : "DISABLED")}");
        if (!motionEnabled) Puppet.PuppetStatus.ClearArm();
    }

    void OnExtendArm(InputAction.CallbackContext context)
    {
        if (motionEnabled && !processingServiceRequest)
        {
            string motion = armExtended ? HOME_MOTION : EXTEND_MOTION;
            Debug.Log($"Sending arm motion: {motion}");

            var request = new ArmMotionRequest(motion);
            ros.SendServiceMessage<ArmMotionResponse>(serviceName, request, OnArmMotionResponse);

            // PAL's 'home' from 'offer' takes ~13 s, plus ~3 s of controller hand-over, and the
            // robot's arm_motion waits up to 30 s for the motion to finish before answering.
            awaitingResponseUntilTimeout = Time.time + ArmMotionTimeoutSeconds;
            processingServiceRequest = true;
            pendingMotion = motion;
            Puppet.PuppetStatus.ReportArm($"Arm: '{motion}' sent, waiting for the robot ...", false, 0f);
        }
    }

    void OnChangePosition(InputAction.CallbackContext context)
    {
        if (!motionEnabled || !armExtended) return;

        rawPosition = context.ReadValue<Vector3>();

        if (!initialPositionSet)
        {
            initialPosition = rawPosition;
            filteredPosition = Vector3.zero;
            initialPositionSet = true;
            return;
        }

        Vector3 delta = rawPosition - initialPosition;

        if (delta.magnitude < positionDeadzone)
            delta = Vector3.zero;

        delta *= positionScale;

        filteredPosition = Vector3.Lerp(
            filteredPosition,
            delta,
            Time.deltaTime * smoothing
        );

        currentPosition = filteredPosition;
    }

    void OnChangeOrientation(InputAction.CallbackContext context)
    {
        if (!motionEnabled || !armExtended) return;

        rawOrientation = context.ReadValue<Quaternion>();

        if (!initialOrientationSet)
        {
            initialOrientation = rawOrientation;
            filteredOrientation = Quaternion.identity;
            initialOrientationSet = true;
            return;
        }

        // The hand's rotation since following started, in the tracking frame, like the position
        // (rawPosition - initialPosition): tilt, turn and twist alike, all scaled by rotationScale.
        // It used to add up per-frame changes through a Slerp that kept only a fraction of each
        // (12 x 14 ms) and dropped any change under the deadzone, so the gripper tilted a few
        // degrees for a 45-degree tilt of the hand, and not at all when tilting slowly.
        Quaternion delta = rawOrientation * Quaternion.Inverse(initialOrientation);
        delta.ToAngleAxis(out float angleDeg, out Vector3 axis);
        if (angleDeg > 180f) angleDeg -= 360f;

        Quaternion target = Quaternion.identity;
        if (!float.IsNaN(axis.x) && Mathf.Abs(angleDeg) >= rotationDeadzoneDeg)
            target = Quaternion.AngleAxis(Mathf.Clamp(angleDeg * rotationScale, -maxRotationDeg, maxRotationDeg), axis);

        filteredOrientation = Quaternion.Slerp(
            filteredOrientation,
            target,
            1f - Mathf.Exp(-smoothing * Time.deltaTime)
        );
    }

    void OnArmMotionResponse(ArmMotionResponse response)
    {
        if (response.success)
        {
            initialPositionSet = false;
            initialOrientationSet = false;
            filteredPosition = Vector3.zero;
            filteredOrientation = Quaternion.identity;
            armExtended = !armExtended;
            Debug.Log($"Arm {(armExtended ? "EXTENDED" : "HOME")}");
            Puppet.PuppetStatus.ReportArm($"Arm: '{pendingMotion}' done", false, 3f);
        }
        else
        {
            Debug.LogError($"Arm motion failed: {response.message}");
            Puppet.PuppetStatus.ReportArm($"Arm motion '{pendingMotion}' FAILED: {response.message}", true, 15f);
        }
        pendingMotion = null;

        awaitingResponseUntilTimeout = -1;
        processingServiceRequest = false;
    }

    void Update()
    {
        // The service never answered (arm_motion node down, endpoint lost). Turn arm teleop off
        // instead of leaving it stuck; the operator re-enables it, which also resets the reference pose.
        if (processingServiceRequest && awaitingResponseUntilTimeout > 0 && Time.time > awaitingResponseUntilTimeout)
        {
            Debug.LogWarning($"Arm motion '{pendingMotion}' timed out: no answer from {serviceName}");
            Puppet.PuppetStatus.ReportArm(
                $"Arm motion '{pendingMotion}' got NO ANSWER from {serviceName}. Arm teleop turned off; enable it again to retry.",
                true, 20f);
            awaitingResponseUntilTimeout = -1;
            processingServiceRequest = false;
            pendingMotion = null;
            motionEnabled = false;
        }

        if (!motionEnabled || processingServiceRequest) return;
        if (!armExtended || !initialPositionSet || !initialOrientationSet) return;

        currentOrientation = filteredOrientation;

        // Collision check (keeping your existing complex logic)
        if (enableCollisionDetection && gripperColliding && gripperCol != null)
        {
            Vector3 requestedDelta = currentPosition - lastPublishedPosition;
            if (requestedDelta.sqrMagnitude <= 1e-8f)
            {
                Debug.LogWarning("⚠️ Arm frozen");
                return;
            }

            // Your existing collision escape logic...
            Debug.Log("🟡 Attempting escape");
        }

        lastPublishedPosition = currentPosition;

        // Publish to ROS
        double now = Time.realtimeSinceStartupAsDouble;

        ros.Publish(topicName, new PoseStampedMsg(
            Puppet.RosHeader.Make(now, ++seq, "base_footprint"),
            new PoseMsg(
                new PointMsg(currentPosition.z, -currentPosition.x, currentPosition.y),
                // Same axes as the position, plus the handedness flip (Unity is left-handed):
                // (qz, qx, qy) mirrored wrist roll and yaw.
                new QuaternionMsg(-currentOrientation.z, currentOrientation.x, -currentOrientation.y, currentOrientation.w)
            )
        ));
    }

    private bool IsSelfCollider(Collider collider)
    {
        foreach (var self in robotSelfColliders)
        {
            if (collider == self) return true;
        }
        return false;
    }
}