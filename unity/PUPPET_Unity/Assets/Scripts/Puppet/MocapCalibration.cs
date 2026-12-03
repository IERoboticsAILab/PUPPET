using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Puppet
{
    // Places the scene from where things are relative to TIAGo, without trusting how the rigid
    // bodies were made in Motive (recreating one gives it new axes). Runs once when the app starts
    // and again whenever the left X button is held for 1 s (F3 in the editor).
    //
    // The lab layout it expects: TIAGo facing the table; the table's markers on two diagonal corners
    // of its top, so the rigid body's pivot is the centre of the top; the puck on the table; the
    // shelf beside TIAGo (its markers on the four column tops, pivot in the middle).
    //   - TIAGo: forward points at the table's centre (robotFacesTable; otherwise robotYawOffset), then
    //     the scene is re-anchored on TIAGo's current pose. TIAGo keeps following its rigid body.
    //   - Table and shelf: at their pivots; the table's long side perpendicular to TIAGo's forward,
    //     the shelf's parallel to it; then fixed: losing their rigid bodies later changes nothing.
    //     Checked against the 2026-11-30 bag: both within 2.3 deg of the hand-tuned headings; the
    //     table-centre rule put TIAGo 6.6 deg off (it stood a little off the table's centre line).
    //   - Puck: its marker height above the table top becomes puckMarkerHeight. It keeps following.
    public class MocapCalibration : MonoBehaviour
    {
        const float Fresh = 1f;          // s: a pose older than this counts as lost
        const float StartTimeout = 8f;   // s after TIAGo's first pose to wait for the table at start

        InputAction action;
        bool startDone;
        float robotSeenAt = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (FindObjectOfType<MocapFrame>() == null || FindObjectOfType<MocapCalibration>() != null)
                return;
            new GameObject("PUPPET Mocap Calibration").AddComponent<MocapCalibration>();
        }

        void Start()
        {
            action = new InputAction("PUPPET mocap calibration", InputActionType.Button, interactions: "hold(duration=1)");
            action.AddBinding("<XRController>{LeftHand}/primaryButton");
            action.AddBinding("<Keyboard>/f3");
            action.Enable();
        }

        void OnDestroy() => action?.Dispose();

        static bool IsFresh(float t) => t >= 0f && Time.time - t < Fresh;

        void Update()
        {
            if (action != null && action.WasPerformedThisFrame())
            {
                Calibrate("X held");
                startDone = true;
                return;
            }
            if (startDone)
                return;
            var settings = PuppetStatus.Settings;
            if (settings != null && !settings.calibrateOnStart)
            {
                startDone = true;
                return;
            }
            var robot = FindObjectOfType<TiagoMocapFollower>();
            if (robot == null || !robot.HasPose)
                return;
            if (robotSeenAt < 0f)
                robotSeenAt = Time.time;
            var table = Furniture("/table/");
            bool tableReady = table != null && IsFresh(table.LastPoseTime);
            if (tableReady || Time.time - robotSeenAt > StartTimeout)
            {
                // Give the other bodies a moment after TIAGo's first pose.
                if (Time.time - robotSeenAt < 1f)
                    return;
                Calibrate("app start");
                startDone = true;
            }
        }

        static TrackedFurniture Furniture(string key) =>
            FindObjectsOfType<TrackedFurniture>().FirstOrDefault(f => f.topicName.Contains(key));

        static float Heading(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;

        public void Calibrate(string why)
        {
            var s = PuppetStatus.Settings ?? new PuppetSettings();
            var robot = FindObjectOfType<TiagoMocapFollower>();
            if (robot == null || !robot.HasPose || !IsFresh(robot.LastPoseTime))
            {
                Report("Calibration: no TIAGo pose from OptiTrack (rigid body tracked? central mocap on ROS1?)", true);
                return;
            }
            var table = Furniture("/table/");
            var shelf = Furniture("/shelf/");
            var puck = FindObjectOfType<PuckMocapFollower>();
            bool tableOk = table != null && IsFresh(table.LastPoseTime);
            bool shelfOk = shelf != null && IsFresh(shelf.LastPoseTime);
            bool puckOk = puck != null && puck.HasPose && IsFresh(puck.LastPoseTime);
            var r = robot.MappedPosition;
            var parts = new System.Collections.Generic.List<string>();

            // TIAGo's heading: towards the table's centre.
            if (s.robotFacesTable && tableOk)
            {
                var d = table.LastMappedPosition - r;
                d.y = 0f;
                if (d.magnitude > 0.3f)
                {
                    robot.modelYawOffset = Mathf.DeltaAngle(0f, Heading(d) - robot.BodyHeading);
                    parts.Add($"TIAGo faces the table ({d.magnitude:F2} m)");
                }
            }
            else if (s.robotFacesTable)
                parts.Add("no table: TIAGo heading from the last calibration");
            robot.Reanchor();
            float forward = robot.BodyHeading + robot.modelYawOffset;   // TIAGo's heading, frame-local

            // Table across TIAGo's forward, shelf along it; then fixed.
            if (tableOk) { PlaceAligned(table, forward + 90f); parts.Add("table placed"); }
            else parts.Add("table not seen");
            if (shelfOk) { PlaceAligned(shelf, forward); parts.Add("shelf placed"); }
            else parts.Add("shelf not seen");

            // Puck height from resting on the table.
            if (puckOk && tableOk)
            {
                var p = puck.MappedPosition;
                var c = table.LastMappedPosition;
                float h = p.y - s.tableTopHeight;
                if (new Vector2(p.x - c.x, p.z - c.z).magnitude < 0.9f && h > 0.02f && h < 0.3f)
                {
                    puck.markerAboveBottom = h;
                    parts.Add($"puck marker {h:F2} m");
                }
                else
                    parts.Add("puck not on the table: height unchanged");
            }
            else if (!puckOk)
                parts.Add("puck not seen");
            if (puck != null)
                puck.Snap();

            Report($"Calibrated ({why}): " + string.Join(", ", parts), !tableOk);
            Debug.Log($"[PUPPET] Calibration: robot yaw offset {robot.modelYawOffset:F1} (body heading {robot.BodyHeading:F1}), " +
                      $"TIAGo {r:F2}, table {(tableOk ? table.LastMappedPosition.ToString("F2") : "-")}, " +
                      $"shelf {(shelfOk ? shelf.LastMappedPosition.ToString("F2") : "-")}, puck {(puckOk ? puck.MappedPosition.ToString("F2") : "-")}");
        }

        // At its pivot, the model's long side (its x) along longSideHeading (frame-local degrees).
        static void PlaceAligned(TrackedFurniture f, float longSideHeading)
        {
            var model = f.Model;
            var longLocal = model != null ? model.localRotation * Vector3.right : Vector3.right;
            f.PlaceFixed(f.LastMappedPosition, longSideHeading - Heading(longLocal));
        }

        // Debug.Log, not LogWarning: the status panel keeps warnings as lasting problems.
        static void Report(string line, bool warn)
        {
            PuppetStatus.ReportNotice((warn ? "! " : "") + line, 10f);
            Debug.Log("[PUPPET] " + line);
        }
    }
}
