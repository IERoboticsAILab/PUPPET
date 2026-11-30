using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Puts TIAGo, the puck, the table and the shelf of MAIN PUPPET SCENE on one OptiTrack frame
// (MocapFrame). Safe to re-run:
//   Unity -batchmode -quit -projectPath . -executeMethod MocapFrameSetup.Apply
public static class MocapFrameSetup
{
    const string ScenePath = "Assets/MAIN PUPPET SCENE.unity";
    const string FrameName = "Mocap frame (OptiTrack origin)";

    // TIAGo's pose in Motive on 2026-11-30 (x, y, yaw). The frame's scene pose puts TIAGo there at
    // its scene position and heading. It's only used if TIAGo's own pose never arrives: at run time
    // the frame anchors on TIAGo's first pose.
    static readonly Vector2 RobotMotiveXY = new Vector2(1.30f, 2.85f);
    const float RobotMotiveYaw = -180f;

    static string PathOf(Transform t) => t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;

    public static void Apply()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath);

        var robot = Object.FindObjectsOfType<TiagoMocapFollower>(true)
            .Where(f => f.enabled && f.gameObject.activeInHierarchy).ToList();
        if (robot.Count != 1)
            throw new System.Exception($"Expected one enabled TiagoMocapFollower, found {robot.Count}");
        var tiago = robot[0];

        var frame = Object.FindObjectOfType<MocapFrame>(true);
        if (frame == null)
            frame = new GameObject(FrameName).AddComponent<MocapFrame>();
        frame.anchorOnRobot = true;

        var mapped = new Vector3(RobotMotiveXY.x, 0f, RobotMotiveXY.y);
        float mappedYaw = tiago.modelYawOffset - RobotMotiveYaw;
        float yaw = tiago.transform.eulerAngles.y - mappedYaw;
        var rot = Quaternion.Euler(0f, yaw, 0f);
        var pos = tiago.transform.position - rot * mapped;
        pos.y = 0f;  // scene floor = Motive z 0
        frame.transform.SetPositionAndRotation(pos, rot);
        Debug.Log($"[MocapFrame] '{PathOf(frame.transform)}' at {pos:F3} yaw {rot.eulerAngles.y:F1}");

        tiago.topicName = "/natnet_ros/umh_tiago_base/pose";
        tiago.frame = frame;
        EditorUtility.SetDirty(tiago);
        Debug.Log($"[MocapFrame] TIAGo follower on '{PathOf(tiago.transform)}': {tiago.topicName}");

        foreach (var puck in Object.FindObjectsOfType<PuckMocapFollower>(true))
        {
            var so = new SerializedObject(puck);
            so.FindProperty("topicName").stringValue = "/natnet_ros/umh_object_mahika/pose";
            so.FindProperty("frame").objectReferenceValue = frame;
            so.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log($"[MocapFrame] Puck follower on '{PathOf(puck.transform)}': /natnet_ros/umh_object_mahika/pose");
        }

        foreach (var f in Object.FindObjectsOfType<TrackedFurniture>(true))
        {
            f.frame = frame;
            EditorUtility.SetDirty(f);
            Debug.Log($"[MocapFrame] Furniture '{PathOf(f.transform)}': {f.topicName}");
        }

        // Wheel odometry also set base_link's pose (mirrored, anchored on its first message).
        // Mocap places the robot now.
        foreach (var o in Object.FindObjectsOfType<TiagoBaseOdomSubscriber>(true))
        {
            o.enabled = false;
            EditorUtility.SetDirty(o);
            Debug.Log($"[MocapFrame] Disabled TiagoBaseOdomSubscriber on '{PathOf(o.transform)}' (active={o.gameObject.activeInHierarchy})");
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[MocapFrame] Saved " + ScenePath);
    }
}
