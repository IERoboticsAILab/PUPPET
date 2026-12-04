using System;
using System.IO;
using UnityEngine;

namespace Puppet
{
    [Serializable]
    public class TopicRemap
    {
        public string from;
        public string to;
    }

    // Runtime settings, read from puppet_settings.json in the app's files folder:
    //   Quest: /sdcard/Android/data/<app id>/files/puppet_settings.json
    // The app writes a default file on first start. Edit it with unity/quest.sh (set-ip, pull, push)
    // or pick an address in the headset (left controller menu button), which also saves it here.
    [Serializable]
    public class PuppetSettings
    {
        public string robotIp = "";
        public int robotPort = 10000;
        public string[] ipPresets = { "10.205.3.26", "10.68.0.1" };
        // Changes topic and service names in the scene before anything subscribes or publishes,
        // e.g. {"from": "/mobile_base_controller/cmd_vel", "to": "/cmd_vel"}. Applies to public string
        // fields named like topicName, serviceName or ...Topic on every script in the scene.
        public TopicRemap[] topicRemaps = new TopicRemap[0];
        public bool showStatus = true;
        // Robot audio (AudioRecorder / AudioPlayer). Off: TIAGo has no audio_common_msgs, so the
        // endpoint rejects the audio topics, and ./puppet runs telepresence with audio:=false.
        public bool audio = false;
        // Turns the robot model relative to its OptiTrack rigid body (Unity yaw = offset - body yaw).
        // The model faces Unity +z, so 90 would mean the body's x axis is the robot's forward.
        // 0: the rigid body recreated on 2026-12-03, measured with the puck in the gripper (the
        // gripper's position from TF against the puck's from mocap). The 2026-11-30 body was -3.
        public float robotYawOffset = 0f;
        // Where TIAGo's centre (base_footprint) is from its rigid body's pivot, in metres along the
        // robot's heading. Motive puts a new body's pivot at its markers' centre; the 2026-12-03
        // body's is 0.08 m behind the robot's centre (same measurement).
        public float robotOffsetForward = 0.08f;
        public float robotOffsetRight = 0f;
        // Extra yaw for the table and shelf models (Unity degrees; +turns clockwise seen from above).
        // Measured 2026-11-30: with these, the table's long side is perpendicular to TIAGo's forward
        // and the shelf's parallel to it, as in the lab.
        public float tableYawOffset = -25.3f;
        public float shelfYawOffset = -14.5f;
        // Where the operator stands in VR (the XR Origin), in metres from TIAGo's start pose, along
        // its heading. Static in the room: it doesn't follow the robot. Mahika's scene had it 0.86 m
        // to the left and 0.18 m ahead; the back wall is about 1.3 m behind TIAGo.
        public float viewLeft = 0.4f;
        public float viewBack = 0.6f;
        public float viewUp = 0f;
        // Puck: its marker is 0.12 m above the surface it rests on (measured on the table and the
        // shelf, 2026-11-30). The offset is in metres, as seen from TIAGo's start heading.
        public float puckMarkerHeight = 0.12f;
        public float puckOffsetRight = -0.02f;
        public float puckOffsetUp = 0f;
        public float puckOffsetForward = 0f;
        // Gripper rotation per hand rotation (tilt, turn and twist), from where following started.
        // The scene had 0.25 (and lost most of it; see ArmCommander). Position stays at 0.6.
        public float armRotationScale = 1f;
        // TIAGo's head looks this many degrees down when the operator looks straight ahead.
        public float headPitchDown = 10f;
        // Mocap calibration (MocapCalibration.cs): once when the app starts, and again when the left
        // X button is held for 1 s. Expects the lab layout: TIAGo facing the table (markers on two
        // diagonal corners of the top), the puck on the table, the shelf beside TIAGo. It places
        // the table and shelf from their marker centres, long sides facing TIAGo, and keeps them
        // there (they may be lost afterwards); TIAGo and the puck keep following mocap.
        public bool calibrateOnStart = true;
        // TIAGo's forward points at the table's centre (replaces robotYawOffset at calibration).
        // Off: TIAGo rarely stands on the table's centre line (6 deg off on 2026-11-30 and on
        // 2026-12-03); a measured robotYawOffset is better. Use it when the rigid body is new.
        public bool robotFacesTable = false;
        public float tableTopHeight = 0.75f;

        public const string FileName = "puppet_settings.json";
        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static PuppetSettings Load(out string problem)
        {
            problem = null;
            var path = FilePath;
            try
            {
                if (File.Exists(path))
                {
                    var s = JsonUtility.FromJson<PuppetSettings>(File.ReadAllText(path));
                    if (s != null)
                    {
                        s.ipPresets ??= new string[0];
                        s.topicRemaps ??= new TopicRemap[0];
                        return s;
                    }
                    problem = $"{FileName} is empty or not valid JSON; using defaults";
                }
            }
            catch (Exception e)
            {
                problem = $"Could not read {FileName}: {e.Message}; using defaults";
            }
            return new PuppetSettings();
        }

        public void Save()
        {
            try
            {
                File.WriteAllText(FilePath, JsonUtility.ToJson(this, true));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PUPPET] Could not save {FilePath}: {e.Message}");
            }
        }
    }
}
