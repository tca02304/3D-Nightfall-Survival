using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Tca.EditorTools
{
    /// <summary>
    /// Generic-rig (Avatar = None) animation pipeline for Player.prefab.
    /// Every keyed rotation is built as:  newLocal = inverse(P) * D * P * bindLocal
    /// where P is the parent's bind rotation in character space and D is a delta expressed in character space
    /// (up / forward / right measured from the real bind pose). No hard-coded Euler angles are ever written.
    /// </summary>
    public static class PlayerGenericRigSetup
    {
        private const string FbxPath = "Assets/Khoa/PlayerRagdoll_Fingers.fbx";
        private const string PlayerPrefabPath = "Assets/Tca/Player.prefab";
        private const string VisualPrefabPath = "Assets/NewPlayerVisual.prefab";
        private const string Dir = "Assets/Tca/Animations";
        private const string OldAvatarPath = Dir + "/PlayerHumanoidAvatar.asset";
        public const string MaskPath = Dir + "/PlayerUpperBody.mask";
        public const string ControllerPath = Dir + "/PlayerHumanoid.controller";

        private const string IdlePath = Dir + "/Player_Idle.anim";
        private const string WalkPath = Dir + "/Player_Walk.anim";
        private const string JumpPath = Dir + "/Player_Jump.anim";
        private const string AirbornePath = Dir + "/Player_Airborne.anim";
        private const string LandPath = Dir + "/Player_Land.anim";
        private const string AttackPath = Dir + "/Player_Attack.anim";
        private const string EatPath = Dir + "/Player_Eat.anim";

        private const string ArmatureRel = "GameObject/NewPlayerVisual/Armature";
        private const int Fps = 30;

        // ---- Tunable pose parameters (degrees / fractions). Adjusted by the verification loop if needed. ----
        private const float ArmOutward = 0.16f;      // sideways component of hanging arm target (0 = glued to body)
        private const float IdleElbowBend = 12f;
        private const float WalkThigh = 24f;
        private const float WalkKnee = 40f;
        private const float WalkArmSwing = 18f;

        private static readonly string[] BaseBones =
        {
            "Hips", "Torso 1", "Neck", "Head",
            "Shoulder.L", "Hand.L", "Hand.L_end",
            "Shoulder.R", "Hand.R", "Hand.R_end",
            "Leg.L", "Foot.L", "Foot.L_end",
            "Leg.R", "Foot.R", "Foot.R_end",
        };

        private static readonly string[] UpperBones =
        {
            "Torso 1", "Neck", "Head",
            "Shoulder.L", "Hand.L", "Hand.L_end",
            "Shoulder.R", "Hand.R", "Hand.R_end",
        };

        // =====================================================================
        // Rig model measured from the real bind pose of Player.prefab
        // =====================================================================
        private sealed class Rig
        {
            public GameObject root;
            public readonly Dictionary<string, Transform> bones = new();
            public readonly Dictionary<string, Quaternion> bindLocal = new();
            public readonly Dictionary<string, Quaternion> parentCharRot = new();
            public readonly Dictionary<string, string> path = new();
            public Vector3 hipsBindLocalPos;
            public Vector3 up, fwd, right;
            public Vector3 armDirL, armDirR, sideL, sideR, legDirL, legDirR, shinDirL, shinDirR;
            public float thighLen, shinLen, armLen;

            public Transform T(string n) => bones[n];
        }

        private static Rig BuildRig(GameObject instance)
        {
            var rig = new Rig { root = instance };
            Transform armature = instance.transform.Find(ArmatureRel);
            if (armature == null)
                throw new Exception($"[GenericRig] '{ArmatureRel}' not found under {instance.name}");

            foreach (string n in BaseBones)
            {
                Transform t = FindDeep(armature, n);
                if (t == null) throw new Exception($"[GenericRig] Bone '{n}' missing under {ArmatureRel}");
                rig.bones[n] = t;
                rig.bindLocal[n] = t.localRotation;
                rig.parentCharRot[n] = Quaternion.Inverse(instance.transform.rotation) * t.parent.rotation;
                rig.path[n] = AnimationUtility.CalculateTransformPath(t, instance.transform);
            }
            rig.hipsBindLocalPos = rig.T("Hips").localPosition;

            // Character axes from the real bind pose: up = Hips->Neck, forward = head->eyes
            rig.up = Vector3.up;
            Vector3 spine = (rig.T("Neck").position - rig.T("Hips").position).normalized;
            Transform head = rig.T("Head");
            Vector3 eyeSum = Vector3.zero; int eyeCount = 0;
            foreach (Transform c in head.GetComponentsInChildren<Transform>(true))
            {
                if (c != head && c.name.StartsWith("Eye", StringComparison.OrdinalIgnoreCase))
                { eyeSum += c.position; eyeCount++; }
            }
            Vector3 f = eyeCount > 0 ? Vector3.ProjectOnPlane(eyeSum / eyeCount - head.position, Vector3.up) : Vector3.zero;
            rig.fwd = f.sqrMagnitude > 1e-6f ? f.normalized : instance.transform.forward;
            rig.right = Vector3.Cross(rig.up, rig.fwd).normalized;

            rig.armDirL = (rig.T("Hand.L").position - rig.T("Shoulder.L").position).normalized;
            rig.armDirR = (rig.T("Hand.R").position - rig.T("Shoulder.R").position).normalized;
            rig.sideL = Vector3.ProjectOnPlane(rig.armDirL, Vector3.up).normalized;
            rig.sideR = Vector3.ProjectOnPlane(rig.armDirR, Vector3.up).normalized;
            rig.legDirL = (rig.T("Foot.L").position - rig.T("Leg.L").position).normalized;
            rig.legDirR = (rig.T("Foot.R").position - rig.T("Leg.R").position).normalized;
            rig.shinDirL = (rig.T("Foot.L_end").position - rig.T("Foot.L").position).normalized;
            rig.shinDirR = (rig.T("Foot.R_end").position - rig.T("Foot.R").position).normalized;
            rig.thighLen = Vector3.Distance(rig.T("Leg.L").position, rig.T("Foot.L").position);
            rig.shinLen = Vector3.Distance(rig.T("Foot.L").position, rig.T("Foot.L_end").position);
            rig.armLen = Vector3.Distance(rig.T("Shoulder.L").position, rig.T("Hand.L").position) +
                         Vector3.Distance(rig.T("Hand.L").position, rig.T("Hand.L_end").position);

            Debug.Log($"[GenericRig] Character axes: up={rig.up:F3} fwd={rig.fwd:F3} right={rig.right:F3} (eyes found={eyeCount}, rootFwd={instance.transform.forward:F3}), spineDir={spine:F3}");
            Debug.Log($"[GenericRig] Bind dirs: armL={rig.armDirL:F3} armR={rig.armDirR:F3} legL={rig.legDirL:F3} shinL={rig.shinDirL:F3} | thigh={rig.thighLen:F3} shin={rig.shinLen:F3} arm={rig.armLen:F3}");
            return rig;
        }

        private static Transform FindDeep(Transform p, string n)
        {
            if (p.name == n) return p;
            for (int i = 0; i < p.childCount; i++)
            {
                var r = FindDeep(p.GetChild(i), n);
                if (r != null) return r;
            }
            return null;
        }

        // =====================================================================
        // Pose = per-bone character-space deltas + hips offset
        // =====================================================================
        private sealed class Pose
        {
            public readonly Dictionary<string, Quaternion> d = new();
            public Vector3 hipsOffset; // character/world space
            public Quaternion this[string n]
            {
                get => d.TryGetValue(n, out var q) ? q : Quaternion.identity;
                set => d[n] = value;
            }
        }

        private static Quaternion Rot(float deg, Vector3 axis) =>
            axis.sqrMagnitude < 1e-8f ? Quaternion.identity : Quaternion.AngleAxis(deg, axis.normalized);

        // Rotation that turns `from` toward `to` by `deg`
        private static Quaternion Toward(Vector3 from, Vector3 to, float deg) => Rot(deg, Vector3.Cross(from, to));

        private static Quaternion ArmHang(Rig r, bool left, float extraOutward = 0f)
        {
            Vector3 bind = left ? r.armDirL : r.armDirR;
            Vector3 side = left ? r.sideL : r.sideR;
            Vector3 target = (Vector3.down + side * (ArmOutward + extraOutward)).normalized;
            return Quaternion.FromToRotation(bind, target);
        }

        // Arm swing forward (+) / backward (-) about the lateral axis, applied after hanging
        private static Quaternion ArmSwing(Rig r, float deg) => Toward(Vector3.down, r.fwd, deg);

        // Elbow bend expressed in the bind frame (forearm turns toward the front of the arm)
        private static Quaternion Elbow(Rig r, bool left, float deg) =>
            Toward(left ? r.armDirL : r.armDirR, r.fwd, deg);

        private static Quaternion Thigh(Rig r, bool left, float deg) => Toward(left ? r.legDirL : r.legDirR, r.fwd, deg);
        private static Quaternion Knee(Rig r, bool left, float deg) => Toward(left ? r.shinDirL : r.shinDirR, -r.fwd, deg);
        private static Quaternion Lean(Rig r, float deg) => Toward(Vector3.up, r.fwd, deg);
        private static Quaternion Yaw(float deg) => Rot(deg, Vector3.up);

        private static float LegHeightLoss(Rig r, float thighDeg, float kneeDeg)
        {
            float t = thighDeg * Mathf.Deg2Rad;
            float s = (thighDeg - kneeDeg) * Mathf.Deg2Rad;
            return r.thighLen + r.shinLen - (r.thighLen * Mathf.Cos(t) + r.shinLen * Mathf.Cos(s));
        }

        private static void SetLegs(Rig r, Pose p, float thighL, float kneeL, float thighR, float kneeR, bool plantFeet)
        {
            p["Leg.L"] = Thigh(r, true, thighL);
            p["Foot.L"] = Knee(r, true, kneeL);
            p["Leg.R"] = Thigh(r, false, thighR);
            p["Foot.R"] = Knee(r, false, kneeR);
            if (plantFeet)
            {
                float drop = Mathf.Min(LegHeightLoss(r, thighL, kneeL), LegHeightLoss(r, thighR, kneeR));
                p.hipsOffset += Vector3.down * drop;
            }
        }

        private static void SetArm(Rig r, Pose p, bool left, float swingDeg, float elbowDeg, float extraOutward = 0f)
        {
            p[left ? "Shoulder.L" : "Shoulder.R"] = ArmSwing(r, swingDeg) * ArmHang(r, left, extraOutward);
            p[left ? "Hand.L" : "Hand.R"] = Elbow(r, left, elbowDeg);
        }

        // ---------------- Individual clips ----------------
        private static Pose IdlePose(Rig r, float u)
        {
            var p = new Pose();
            float b = Mathf.Sin(u * Mathf.PI * 2f);
            p["Torso 1"] = Lean(r, 1.2f * b);
            p["Neck"] = Lean(r, -0.6f * b);
            p["Head"] = Lean(r, -0.6f * b);
            SetArm(r, p, true, 1.5f * b, IdleElbowBend + 2f * b);
            SetArm(r, p, false, 1.5f * b, IdleElbowBend + 2f * b);
            SetLegs(r, p, 0f, 0f, 0f, 0f, true);
            p.hipsOffset += Vector3.up * (0.004f * r.thighLen * b);
            return p;
        }

        private static Pose WalkPose(Rig r, float u)
        {
            var p = new Pose();
            float ph = u * Mathf.PI * 2f;
            float s = Mathf.Sin(ph);
            float kneeL = 6f + WalkKnee * Mathf.Pow(Mathf.Max(0f, Mathf.Cos(ph)), 2f);
            float kneeR = 6f + WalkKnee * Mathf.Pow(Mathf.Max(0f, -Mathf.Cos(ph)), 2f);
            SetLegs(r, p, WalkThigh * s, kneeL, -WalkThigh * s, kneeR, true);

            p["Hips"] = Yaw(4f * s);
            p["Torso 1"] = Yaw(-6f * s) * Lean(r, 3f);
            p["Neck"] = Yaw(1.5f * s);
            p["Head"] = Lean(r, -1.5f);

            // Arms swing opposite to the leg on the same side
            SetArm(r, p, true, -WalkArmSwing * s, 16f + 10f * Mathf.Max(0f, -s));
            SetArm(r, p, false, WalkArmSwing * s, 16f + 10f * Mathf.Max(0f, s));
            return p;
        }

        private static Pose JumpPose(Rig r, float u)
        {
            // 0..0.35 crouch, 0.35..1 push-off and tuck
            var p = new Pose();
            float crouch = u < 0.35f ? Smooth(u / 0.35f) : 1f - Smooth((u - 0.35f) / 0.65f) * 0.55f;
            float thigh = 30f * crouch;
            float knee = 52f * crouch;
            SetLegs(r, p, thigh, knee, thigh, knee, u < 0.35f);
            p["Torso 1"] = Lean(r, 12f * crouch);
            p["Head"] = Lean(r, -6f * crouch);
            float armSwing = u < 0.35f ? -22f * Smooth(u / 0.35f) : Mathf.Lerp(-22f, 38f, Smooth((u - 0.35f) / 0.65f));
            SetArm(r, p, true, armSwing, 22f, 0.12f * crouch);
            SetArm(r, p, false, armSwing, 22f, 0.12f * crouch);
            return p;
        }

        private static Pose AirbornePose(Rig r, float u)
        {
            var p = new Pose();
            float b = Mathf.Sin(u * Mathf.PI * 2f);
            SetLegs(r, p, 20f + 3f * b, 32f + 4f * b, 14f - 3f * b, 26f - 4f * b, false);
            p["Torso 1"] = Lean(r, 5f);
            SetArm(r, p, true, 16f + 3f * b, 24f, 0.42f);
            SetArm(r, p, false, 16f - 3f * b, 24f, 0.42f);
            return p;
        }

        private static Pose LandPose(Rig r, float u)
        {
            var p = new Pose();
            float k = u < 0.3f ? Smooth(u / 0.3f) : 1f - Smooth((u - 0.3f) / 0.7f);
            SetLegs(r, p, 28f * k, 50f * k, 28f * k, 50f * k, true);
            p["Torso 1"] = Lean(r, 12f * k);
            p["Head"] = Lean(r, -6f * k);
            SetArm(r, p, true, 24f * k, IdleElbowBend + 14f * k, 0.18f * k);
            SetArm(r, p, false, 24f * k, IdleElbowBend + 14f * k, 0.18f * k);
            return p;
        }

        private static Pose AttackPose(Rig r, float u)
        {
            // Phases: 0-0.26 wind-up, 0.26-0.50 slash, 0.50-0.68 follow-through, 0.68-1 recover to idle
            float sw, el, yaw, lean, lSwing;
            if (u < 0.26f)
            {
                float k = Smooth(u / 0.26f);
                sw = Mathf.Lerp(0f, 150f, k); el = Mathf.Lerp(IdleElbowBend, 75f, k);
                yaw = Mathf.Lerp(0f, 22f, k); lean = Mathf.Lerp(0f, -4f, k); lSwing = Mathf.Lerp(0f, 18f, k);
            }
            else if (u < 0.50f)
            {
                float k = Smooth((u - 0.26f) / 0.24f);
                sw = Mathf.Lerp(150f, 40f, k); el = Mathf.Lerp(75f, 12f, k);
                yaw = Mathf.Lerp(22f, -26f, k); lean = Mathf.Lerp(-4f, 10f, k); lSwing = Mathf.Lerp(18f, -16f, k);
            }
            else if (u < 0.68f)
            {
                float k = Smooth((u - 0.50f) / 0.18f);
                sw = Mathf.Lerp(40f, 28f, k); el = Mathf.Lerp(12f, 18f, k);
                yaw = Mathf.Lerp(-26f, -30f, k); lean = Mathf.Lerp(10f, 8f, k); lSwing = -16f;
            }
            else
            {
                float k = Smooth((u - 0.68f) / 0.32f);
                sw = Mathf.Lerp(28f, 0f, k); el = Mathf.Lerp(18f, IdleElbowBend, k);
                yaw = Mathf.Lerp(-30f, 0f, k); lean = Mathf.Lerp(8f, 0f, k); lSwing = Mathf.Lerp(-16f, 0f, k);
            }

            var p = new Pose();
            p["Torso 1"] = Yaw(yaw) * Lean(r, lean);
            p["Neck"] = Yaw(-yaw * 0.4f);
            p["Head"] = Yaw(-yaw * 0.3f) * Lean(r, -lean * 0.4f);
            SetArm(r, p, false, sw, el, 0.05f);
            SetArm(r, p, true, lSwing, IdleElbowBend + 10f, 0.04f);
            return p;
        }

        private static Pose EatPose(Rig r, float u)
        {
            var p = new Pose();
            float b = Mathf.Sin(u * Mathf.PI * 4f);
            p["Torso 1"] = Lean(r, 4f);
            p["Head"] = Lean(r, 6f + 3f * b);
            SetArm(r, p, false, 55f, 118f + 8f * b, -0.08f);
            SetArm(r, p, true, 4f, IdleElbowBend + 6f);
            return p;
        }

        private static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        // =====================================================================
        // Clip baking (quaternion multiplication from bind localRotation)
        // =====================================================================
        private static Quaternion LocalFromDelta(Rig r, string bone, Quaternion delta)
        {
            Quaternion P = r.parentCharRot[bone];
            return Quaternion.Inverse(P) * delta * P * r.bindLocal[bone];
        }

        private static AnimationClip BakeClip(Rig r, string name, float length, bool loop, Func<Rig, float, Pose> poseFn, string[] bones, bool writeHips)
        {
            int frames = Mathf.Max(2, Mathf.RoundToInt(length * Fps));
            var clip = new AnimationClip { name = name, frameRate = Fps };
            Transform hips = r.T("Hips");
            Transform hipsParent = hips.parent;

            var rotCurves = bones.ToDictionary(b => b, _ => new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve(), new AnimationCurve() });
            var prev = new Dictionary<string, Quaternion>();
            var posCurves = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };

            for (int f = 0; f <= frames; f++)
            {
                float u = (float)f / frames;
                float t = u * length;
                Pose pose = poseFn(r, loop && f == frames ? 0f : u);

                foreach (string b in bones)
                {
                    Quaternion q = LocalFromDelta(r, b, pose[b]);
                    if (prev.TryGetValue(b, out var pq) && Quaternion.Dot(pq, q) < 0f)
                        q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                    prev[b] = q;
                    var c = rotCurves[b];
                    c[0].AddKey(t, q.x); c[1].AddKey(t, q.y); c[2].AddKey(t, q.z); c[3].AddKey(t, q.w);
                }

                if (writeHips)
                {
                    Vector3 lp = r.hipsBindLocalPos + hipsParent.InverseTransformVector(pose.hipsOffset);
                    posCurves[0].AddKey(t, lp.x); posCurves[1].AddKey(t, lp.y); posCurves[2].AddKey(t, lp.z);
                }
            }

            foreach (string b in bones)
            {
                var c = rotCurves[b];
                string[] props = { "localRotation.x", "localRotation.y", "localRotation.z", "localRotation.w" };
                for (int i = 0; i < 4; i++)
                {
                    SmoothAll(c[i]);
                    clip.SetCurve(r.path[b], typeof(Transform), props[i], c[i]);
                }
            }
            if (writeHips)
            {
                string[] pp = { "localPosition.x", "localPosition.y", "localPosition.z" };
                for (int i = 0; i < 3; i++)
                {
                    SmoothAll(posCurves[i]);
                    clip.SetCurve(r.path["Hips"], typeof(Transform), pp[i], posCurves[i]);
                }
            }
            clip.EnsureQuaternionContinuity();

            var st = AnimationUtility.GetAnimationClipSettings(clip);
            st.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, st);
            return clip;
        }

        private static void SmoothAll(AnimationCurve c)
        {
            for (int i = 0; i < c.length; i++) c.SmoothTangents(i, 0f);
        }

        private static AnimationClip SaveClip(AnimationClip clip, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(clip, existing);
                existing.name = clip.name;
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(clip);
                return existing;
            }
            AssetDatabase.CreateAsset(clip, path);
            return clip;
        }

        // =====================================================================
        // Entry point
        // =====================================================================
        [MenuItem("Tools/Player Rig/Generic - Rebuild Clips, Controller & Verify")]
        public static void RunAll()
        {
            RevertFbxToGeneric();
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(OldAvatarPath) != null)
            {
                AssetDatabase.DeleteAsset(OldAvatarPath);
                Debug.Log("[GenericRig] Deleted old PlayerHumanoidAvatar.asset");
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var instAnim = inst.GetComponent<Animator>();
            if (instAnim != null) instAnim.enabled = false;

            try
            {
                Rig rig = BuildRig(inst);
                DumpBindPose(rig);

                var idle = SaveClip(BakeClip(rig, "Player_Idle", 3.0f, true, IdlePose, BaseBones, true), IdlePath);
                var walk = SaveClip(BakeClip(rig, "Player_Walk", 0.8f, true, WalkPose, BaseBones, true), WalkPath);
                var jump = SaveClip(BakeClip(rig, "Player_Jump", 0.4f, false, JumpPose, BaseBones, true), JumpPath);
                var air = SaveClip(BakeClip(rig, "Player_Airborne", 0.8f, true, AirbornePose, BaseBones, true), AirbornePath);
                var land = SaveClip(BakeClip(rig, "Player_Land", 0.4f, false, LandPose, BaseBones, true), LandPath);
                var attack = SaveClip(BakeClip(rig, "Player_Attack", 0.55f, false, AttackPose, UpperBones, false), AttackPath);
                var eat = SaveClip(BakeClip(rig, "Player_Eat", 1.0f, true, EatPose, UpperBones, false), EatPath);
                AssetDatabase.SaveAssets();
                Debug.Log("[GenericRig] Baked 7 Generic clips (quaternion deltas from bind localRotation).");

                AvatarMask mask = BuildTransformMask(inst, rig);
                AnimatorController ctrl = BuildController(mask, idle, walk, jump, air, land, attack, eat);
                ApplyToPrefabs(ctrl);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(inst);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Verify();
        }

        private static void RevertFbxToGeneric()
        {
            var imp = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
            if (imp == null) return;
            if (imp.animationType == ModelImporterAnimationType.Generic) return;
            var hd = imp.humanDescription;
            hd.human = Array.Empty<HumanBone>();
            imp.humanDescription = hd;
            imp.animationType = ModelImporterAnimationType.Generic;
            imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            imp.SaveAndReimport();
            Debug.Log("[GenericRig] Reverted PlayerRagdoll_Fingers.fbx to Generic rig.");
        }

        private static void DumpBindPose(Rig r)
        {
            var sb = new StringBuilder("[GenericRig] Bind pose (character space):\n");
            foreach (string n in BaseBones)
            {
                Transform t = r.T(n);
                Quaternion cr = Quaternion.Inverse(r.root.transform.rotation) * t.rotation;
                sb.AppendLine($"  {r.path[n]} | localRot={t.localRotation.ToString("F4")} | up={(cr * Vector3.up):F2} fwd={(cr * Vector3.forward):F2} right={(cr * Vector3.right):F2}");
            }
            Debug.Log(sb.ToString());
        }

        private static AvatarMask BuildTransformMask(GameObject inst, Rig rig)
        {
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(MaskPath) != null)
                AssetDatabase.DeleteAsset(MaskPath);

            var mask = new AvatarMask { name = "PlayerUpperBody" };
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);

            Transform upperRoot = rig.T("Torso 1");
            Transform visual = inst.transform.Find("GameObject/NewPlayerVisual");
            var entries = new List<(string path, bool active)>
            {
                ("GameObject", false),
                ("GameObject/NewPlayerVisual", false),
            };
            foreach (Transform t in visual.GetComponentsInChildren<Transform>(true))
            {
                if (t == visual) continue;
                bool active = t == upperRoot || t.IsChildOf(upperRoot);
                entries.Add((AnimationUtility.CalculateTransformPath(t, inst.transform), active));
            }

            mask.transformCount = entries.Count;
            for (int i = 0; i < entries.Count; i++)
            {
                mask.SetTransformPath(i, entries[i].path);
                mask.SetTransformActive(i, entries[i].active);
            }
            AssetDatabase.CreateAsset(mask, MaskPath);
            Debug.Log($"[GenericRig] Transform AvatarMask: {entries.Count(e => e.active)} active (Torso 1 subtree), {entries.Count(e => !e.active)} inactive (Hips/Legs/others).");
            return mask;
        }

        private static AnimatorController BuildController(AvatarMask mask, AnimationClip idle, AnimationClip walk, AnimationClip jump,
            AnimationClip air, AnimationClip land, AnimationClip attack, AnimationClip eat)
        {
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(ControllerPath) != null)
                AssetDatabase.DeleteAsset(ControllerPath);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter(new AnimatorControllerParameter { name = "Grounded", type = AnimatorControllerParameterType.Bool, defaultBool = true });
            ctrl.AddParameter("Jumping", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("FallSpeed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter(new AnimatorControllerParameter { name = "AnimationSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Eating", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Charging", AnimatorControllerParameterType.Bool);

            // ---------- Layer 0: Base Layer ----------
            var sm = ctrl.layers[0].stateMachine;
            var tree = new BlendTree { name = "Locomotion", blendType = BlendTreeType.Simple1D, blendParameter = "Speed", useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
            tree.AddChild(idle, 0f);
            tree.AddChild(walk, 1f);
            AssetDatabase.AddObjectToAsset(tree, ctrl);

            var sLoco = sm.AddState("Locomotion", new Vector3(260, 40, 0));
            sLoco.motion = tree; sLoco.speedParameterActive = true; sLoco.speedParameter = "AnimationSpeed";
            var sJump = sm.AddState("Jump", new Vector3(520, 40, 0)); sJump.motion = jump;
            var sAir = sm.AddState("Airborne", new Vector3(520, 160, 0)); sAir.motion = air;
            var sLand = sm.AddState("Land", new Vector3(260, 160, 0)); sLand.motion = land;
            foreach (var s in new[] { sLoco, sJump, sAir, sLand }) s.writeDefaultValues = false;
            sm.defaultState = sLoco;

            Trans(sLoco, sJump, false, 0f, 0.08f, (AnimatorConditionMode.IfNot, "Grounded"));
            Trans(sJump, sAir, true, 0.85f, 0.12f, (AnimatorConditionMode.IfNot, "Grounded"));
            Trans(sJump, sLand, false, 0f, 0.08f, (AnimatorConditionMode.If, "Grounded"));
            Trans(sAir, sLand, false, 0f, 0.08f, (AnimatorConditionMode.If, "Grounded"));
            Trans(sLand, sLoco, true, 0.75f, 0.15f, (AnimatorConditionMode.If, "Grounded"));
            Trans(sLand, sJump, false, 0f, 0.06f, (AnimatorConditionMode.IfNot, "Grounded"));

            // ---------- Layer 1: UpperBody (Override, Weight 1, Transform mask) ----------
            var usm = new AnimatorStateMachine { name = "UpperBody", hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(usm, ctrl);
            ctrl.AddLayer(new AnimatorControllerLayer
            {
                name = "UpperBody",
                stateMachine = usm,
                avatarMask = mask,
                blendingMode = AnimatorLayerBlendingMode.Override,
                defaultWeight = 1f,
                syncedLayerIndex = -1
            });

            // Empty state releases UpperBody weight to 0 so Base Layer passes through in exact phase sync;
            // Attack and Eat snap weight to 1 immediately while masking lower body via PlayerUpperBody.mask.
            var sEmpty = usm.AddState("Empty", new Vector3(260, 40, 0));
            var sAtk = usm.AddState("Attack", new Vector3(520, 40, 0)); sAtk.motion = attack;
            var sEat = usm.AddState("Eat", new Vector3(260, 160, 0)); sEat.motion = eat;
            foreach (var s in new[] { sEmpty, sAtk, sEat }) s.writeDefaultValues = false;
            var emptyBeh = sEmpty.AddStateMachineBehaviour<Tca.Animations.UpperBodyLayerWeightBehaviour>();
            emptyBeh.releaseWeight = true;
            var atkBeh = sAtk.AddStateMachineBehaviour<Tca.Animations.UpperBodyLayerWeightBehaviour>();
            atkBeh.releaseWeight = false;
            var eatBeh = sEat.AddStateMachineBehaviour<Tca.Animations.UpperBodyLayerWeightBehaviour>();
            eatBeh.releaseWeight = false;
            usm.defaultState = sEmpty;

            var any = usm.AddAnyStateTransition(sAtk);
            any.hasExitTime = false; any.duration = 0.04f; any.canTransitionToSelf = true;
            any.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            Trans(sAtk, sEmpty, true, 0.92f, 0.08f);
            Trans(sEmpty, sEat, false, 0f, 0.12f, (AnimatorConditionMode.If, "Eating"));
            Trans(sEat, sEmpty, false, 0f, 0.12f, (AnimatorConditionMode.IfNot, "Eating"));

            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(ControllerPath, ImportAssetOptions.ForceUpdate);
            ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            Debug.Log("[GenericRig] Built PlayerHumanoid.controller: Base Layer + UpperBody (Override, weight 1, transform mask).");
            return ctrl;
        }

        private static void Trans(AnimatorState from, AnimatorState to, bool exit, float exitTime, float dur,
            params (AnimatorConditionMode mode, string param)[] conds)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = exit; t.exitTime = exitTime; t.duration = dur; t.hasFixedDuration = true;
            foreach (var c in conds) t.AddCondition(c.mode, 0f, c.param);
        }

        private static void ApplyToPrefabs(AnimatorController ctrl)
        {
            using (var scope = new PrefabUtility.EditPrefabContentsScope(PlayerPrefabPath))
            {
                var root = scope.prefabContentsRoot;
                var a = root.GetComponent<Animator>() ?? root.AddComponent<Animator>();
                a.avatar = null;
                a.runtimeAnimatorController = ctrl;
                a.applyRootMotion = false;
                a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                foreach (var mb in root.GetComponents<MonoBehaviour>())
                    if (mb != null && mb.GetType().Name == "PlayerRigAttack") mb.enabled = false;
            }

            // Remove the Humanoid Animator that the previous pass added to NewPlayerVisual.prefab (restores original prefab).
            using (var scope = new PrefabUtility.EditPrefabContentsScope(VisualPrefabPath))
            {
                var a = scope.prefabContentsRoot.GetComponent<Animator>();
                if (a != null) UnityEngine.Object.DestroyImmediate(a);
            }
            Debug.Log("[GenericRig] Player.prefab Animator: Avatar=None, Controller=PlayerHumanoid.controller. NewPlayerVisual.prefab Animator removed.");
        }

        // =====================================================================
        // Verification
        // =====================================================================
        private sealed class Probe
        {
            public GameObject go; public Animator anim; public Rig rig;
            public void Dispose() { if (go != null) UnityEngine.Object.DestroyImmediate(go); }
        }

        private static Probe SpawnPlayer()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var p = new Probe { go = go, anim = go.GetComponent<Animator>() };
            p.rig = BuildRig(go);
            p.anim.Rebind();
            return p;
        }

        private struct IdleMetrics { public float spineTilt, neckTilt, handLy, handRy, hipY, kneeY, hipJointY, handLfwd, handRfwd, armLdown, armRdown; public bool ok; }

        private static IdleMetrics MeasureIdle(Rig r)
        {
            var m = new IdleMetrics();
            Vector3 spine = r.T("Neck").position - r.T("Torso 1").position;
            Vector3 lower = r.T("Torso 1").position - r.T("Hips").position;
            m.spineTilt = Mathf.Max(Vector3.Angle(spine, Vector3.up), Vector3.Angle(lower, Vector3.up));
            m.neckTilt = Vector3.Angle(r.T("Head").position - r.T("Neck").position, Vector3.up);
            m.handLy = r.T("Hand.L_end").position.y;
            m.handRy = r.T("Hand.R_end").position.y;
            m.hipY = r.T("Torso 1").position.y;
            m.hipJointY = Mathf.Max(r.T("Leg.L").position.y, r.T("Leg.R").position.y);
            m.kneeY = Mathf.Min(r.T("Foot.L").position.y, r.T("Foot.R").position.y);
            m.handLfwd = Vector3.Dot(r.T("Hand.L_end").position - r.T("Shoulder.L").position, r.fwd) / r.armLen;
            m.handRfwd = Vector3.Dot(r.T("Hand.R_end").position - r.T("Shoulder.R").position, r.fwd) / r.armLen;
            m.armLdown = Vector3.Angle(r.T("Hand.L").position - r.T("Shoulder.L").position, Vector3.down);
            m.armRdown = Vector3.Angle(r.T("Hand.R").position - r.T("Shoulder.R").position, Vector3.down);
            bool handsLow = m.handLy < m.hipY && m.handRy < m.hipY && m.handLy > m.kneeY && m.handRy > m.kneeY;
            m.ok = m.spineTilt < 8f && m.neckTilt < 12f && handsLow &&
                   Mathf.Abs(m.handLfwd) < 0.25f && Mathf.Abs(m.handRfwd) < 0.25f &&
                   m.armLdown < 25f && m.armRdown < 25f;
            return m;
        }

        private static string Fmt(IdleMetrics m) =>
            $"spineTilt={m.spineTilt:F1}deg neckTilt={m.neckTilt:F1}deg | handY L={m.handLy:F3} R={m.handRy:F3} (waist={m.hipY:F3}, hipJoint={m.hipJointY:F3}, knee={m.kneeY:F3}) | handFwd L={m.handLfwd:F2} R={m.handRfwd:F2} | armFromDown L={m.armLdown:F1} R={m.armRdown:F1}";

        private static readonly string[] LegBones = { "Hips", "Leg.L", "Foot.L", "Leg.R", "Foot.R" };

        [MenuItem("Tools/Player Rig/Generic - Verify Only")]
        public static void Verify()
        {
            bool all = true;
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            var idleClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(IdlePath);

            // V1: Generic setup
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
                var a = prefab.GetComponent<Animator>();
                var imp = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
                var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
                bool layersOk = ctrl != null && ctrl.layers.Length == 2 && ctrl.layers[1].name == "UpperBody" &&
                                ctrl.layers[1].blendingMode == AnimatorLayerBlendingMode.Override &&
                                Mathf.Approximately(ctrl.layers[1].defaultWeight, 1f) && ctrl.layers[1].avatarMask == mask;
                bool ok = a != null && a.avatar == null && a.runtimeAnimatorController == ctrl && !a.isHuman &&
                          imp != null && imp.animationType == ModelImporterAnimationType.Generic && layersOk &&
                          AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(OldAvatarPath) == null;
                Debug.Log($"[VERIFY 1] Generic setup: {(ok ? "PASS" : "FAIL")} (avatar={(a?.avatar == null ? "None" : a.avatar.name)}, isHuman={a?.isHuman}, fbx={imp?.animationType}, layers={ctrl?.layers.Length}, upperOverride/weight1/mask={layersOk})");
                all &= ok;
            }

            // V2: Clip bindings resolve to real bones
            {
                var probe = SpawnPlayer();
                try
                {
                    int missing = 0;
                    foreach (var path in new[] { IdlePath, WalkPath, JumpPath, AirbornePath, LandPath, AttackPath, EatPath })
                    {
                        var c = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                        foreach (var b in AnimationUtility.GetCurveBindings(c))
                            if (probe.go.transform.Find(b.path) == null) { missing++; Debug.LogWarning($"[VERIFY 2] Unbound path {b.path} in {c.name}"); }
                    }
                    Debug.Log($"[VERIFY 2] Clip paths bind to GameObject/NewPlayerVisual/Armature: {(missing == 0 ? "PASS" : "FAIL")} (missing={missing})");
                    all &= missing == 0;
                }
                finally { probe.Dispose(); }
            }

            // V3 (a): Sample Player_Idle directly at several times
            {
                var probe = SpawnPlayer();
                try
                {
                    bool ok = true; string worst = "";
                    foreach (float t in new[] { 0f, 0.75f, 1.5f, 2.25f })
                    {
                        idleClip.SampleAnimation(probe.go, t);
                        var m = MeasureIdle(probe.rig);
                        if (!m.ok || t == 0f) worst = $"t={t:F2}: {Fmt(m)}";
                        ok &= m.ok;
                    }
                    Debug.Log($"[VERIFY 3a] Player_Idle sampled: spine upright + hands at hip/thigh: {(ok ? "PASS" : "FAIL")} | {worst}");
                    all &= ok;
                }
                finally { probe.Dispose(); }
            }

            // V4 (a): Idle through the full Animator (UpperBody Empty must pass Base through)
            {
                var probe = SpawnPlayer();
                try
                {
                    var a = probe.anim;
                    a.SetFloat("Speed", 0f); a.SetBool("Grounded", true);
                    for (int i = 0; i < 20; i++) a.Update(0.05f);
                    var m = MeasureIdle(probe.rig);
                    bool upperEmpty = a.GetCurrentAnimatorStateInfo(1).IsName("Empty");
                    bool ok = m.ok && upperEmpty;
                    Debug.Log($"[VERIFY 4a] Animator Idle (UpperBody=Empty, weight 1): {(ok ? "PASS" : "FAIL")} | upperEmpty={upperEmpty} | {Fmt(m)}");
                    all &= ok;
                }
                finally { probe.Dispose(); }
            }

            // V5: Walk legs alternate & arms swing opposite
            {
                var probe = SpawnPlayer();
                try
                {
                    var a = probe.anim; var r = probe.rig;
                    a.SetFloat("Speed", 1f); a.SetBool("Grounded", true);
                    for (int i = 0; i < 10; i++) a.Update(0.05f);
                    float maxLegSpread = 0f, minArmLegProduct = 1f; int opposite = 0, samples = 0;
                    for (int i = 0; i < 24; i++)
                    {
                        a.Update(0.8f / 24f);
                        float legL = Vector3.Dot(r.T("Foot.L").position - r.T("Leg.L").position, r.fwd);
                        float legR = Vector3.Dot(r.T("Foot.R").position - r.T("Leg.R").position, r.fwd);
                        float armL = Vector3.Dot(r.T("Hand.L").position - r.T("Shoulder.L").position, r.fwd);
                        float armR = Vector3.Dot(r.T("Hand.R").position - r.T("Shoulder.R").position, r.fwd);
                        maxLegSpread = Mathf.Max(maxLegSpread, Mathf.Abs(legL - legR) / r.thighLen);
                        if (Mathf.Abs(legL - legR) > 0.2f * r.thighLen) { samples++; if (Mathf.Sign(armL - armR) == -Mathf.Sign(legL - legR)) opposite++; }
                    }
                    var m = MeasureIdle(r);
                    bool ok = maxLegSpread > 0.5f && samples > 0 && opposite >= samples * 0.9f && m.spineTilt < 10f && m.armLdown < 45f && m.armRdown < 45f;
                    Debug.Log($"[VERIFY 5] Walk: {(ok ? "PASS" : "FAIL")} | legSpread={maxLegSpread:F2} thigh, armsOppositeLegs={opposite}/{samples}, spineTilt={m.spineTilt:F1}");
                    all &= ok;
                }
                finally { probe.Dispose(); }
            }

            // V6 (b): Jump + Attack and Walk + Attack - legs from Base, right arm from UpperBody
            all &= VerifyLayered("Jump", 0f, false);
            all &= VerifyLayered("Walk", 1f, true);

            // V7: Lobby 4 slots (Avatar None, shared controller, idle arms down)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
                var host = new GameObject("TempLobbyVerify");
                try
                {
                    var stage = host.AddComponent<Nightfall.Multiplayer.LobbyPlayerPreviewStage>();
                    stage.SetPlayerPrefab(prefab);
                    stage.EnsureBuilt();
                    int good = 0; string detail = "";
                    for (int i = 0; i < Nightfall.Multiplayer.LobbyPlayerPreviewStage.MaxSlots; i++)
                    {
                        stage.SetSlotState(i, true, i);
                        var ch = stage.GetSlotCharacter(i);
                        var a = ch != null ? ch.GetComponent<Animator>() : null;
                        if (a == null) { detail += $" slot{i}:noAnimator"; continue; }
                        for (int k = 0; k < 12; k++) a.Update(0.05f);
                        var m = MeasureIdle(BuildRigQuiet(ch));
                        bool ok = a.avatar == null && a.runtimeAnimatorController == ctrl && m.ok;
                        if (ok) good++;
                        detail += $" slot{i}:{(ok ? "ok" : "bad")}(avatar={(a.avatar == null ? "None" : a.avatar.name)}, {Fmt(m)})";
                    }
                    bool pass = good == Nightfall.Multiplayer.LobbyPlayerPreviewStage.MaxSlots;
                    Debug.Log($"[VERIFY 7] Lobby 4 slots Idle arms down: {(pass ? "PASS" : "FAIL")} ({good}/4) |{detail}");
                    all &= pass;
                }
                finally { UnityEngine.Object.DestroyImmediate(host); }
            }

            Debug.Log($"[VERIFY SUMMARY] {(all ? "ALL PASS" : "SOME FAILED")}");
            if (!all) throw new Exception("PlayerGenericRigSetup verification failed - see [VERIFY] lines.");
        }

        private static Rig BuildRigQuiet(GameObject go)
        {
            var log = Debug.unityLogger.logEnabled;
            Debug.unityLogger.logEnabled = false;
            try { return BuildRig(go); } finally { Debug.unityLogger.logEnabled = log; }
        }

        private static bool VerifyLayered(string label, float speed, bool grounded)
        {
            var A = SpawnPlayer(); // attacks
            var B = SpawnPlayer(); // reference, no attack
            try
            {
                foreach (var p in new[] { A, B })
                {
                    p.anim.SetFloat("Speed", speed); p.anim.SetBool("Grounded", true);
                    for (int i = 0; i < 10; i++) p.anim.Update(0.05f);
                    if (!grounded) { p.anim.SetBool("Grounded", false); p.anim.SetBool("Jumping", true); }
                    for (int i = 0; i < 3; i++) p.anim.Update(0.03f);
                }
                A.anim.SetTrigger("Attack");

                float maxLegDiff = 0f, maxArmDiff = 0f, minFwdDot = 1f;
                bool sawBoth = false;
                Vector3 firstDir = Vector3.zero; float maxSweep = 0f;
                string baseName = grounded ? "Locomotion" : "Jump|Airborne";
                for (int i = 0; i < 16; i++)
                {
                    A.anim.Update(0.033f); B.anim.Update(0.033f);
                    var s0 = A.anim.GetCurrentAnimatorStateInfo(0);
                    var s1 = A.anim.GetCurrentAnimatorStateInfo(1);
                    bool baseOk = grounded ? s0.IsName("Locomotion") : (s0.IsName("Jump") || s0.IsName("Airborne"));
                    if (baseOk && s1.IsName("Attack")) sawBoth = true;

                    foreach (var b in LegBones)
                        maxLegDiff = Mathf.Max(maxLegDiff, Quaternion.Angle(A.rig.T(b).localRotation, B.rig.T(b).localRotation));
                    maxArmDiff = Mathf.Max(maxArmDiff, Quaternion.Angle(A.rig.T("Shoulder.R").localRotation, B.rig.T("Shoulder.R").localRotation));

                    Vector3 dir = (A.rig.T("Hand.R_end").position - A.rig.T("Shoulder.R").position).normalized;
                    if (i == 0) firstDir = dir;
                    maxSweep = Mathf.Max(maxSweep, Vector3.Angle(firstDir, dir));
                    minFwdDot = Mathf.Min(minFwdDot, Vector3.Dot(dir, A.rig.fwd));
                }

                // Let the attack finish: right arm must return to the Base Layer pose
                for (int i = 0; i < 20; i++) { A.anim.Update(0.05f); B.anim.Update(0.05f); }
                float settleDiff = Quaternion.Angle(A.rig.T("Shoulder.R").localRotation, B.rig.T("Shoulder.R").localRotation);
                bool backToEmpty = A.anim.GetCurrentAnimatorStateInfo(1).IsName("Empty");

                bool ok = sawBoth && maxLegDiff < 0.5f && maxArmDiff > 30f && minFwdDot > -0.35f && maxSweep < 170f && backToEmpty && settleDiff < 1f;
                Debug.Log($"[VERIFY 6 {label}+Attack] {(ok ? "PASS" : "FAIL")} | base({baseName})+Attack active together={sawBoth}, legs diff vs no-attack={maxLegDiff:F2}deg (must ~0), rightShoulder diff={maxArmDiff:F1}deg (UpperBody drives), swordArm sweep={maxSweep:F1}deg, minDot(fwd)={minFwdDot:F2}, returnedEmpty={backToEmpty}, settleDiff={settleDiff:F2}deg");
                return ok;
            }
            finally { A.Dispose(); B.Dispose(); }
        }
    }
}
