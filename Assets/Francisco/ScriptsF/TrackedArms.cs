using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Hands;

namespace VRPrototype
{
    public class TrackedArms : MonoBehaviour
    {
        public Transform head;
        public Vector3 shoulderOffset = new Vector3(0.18f, -0.22f, -0.06f);
        public Vector3 elbowDirection = new Vector3(0.6f, -1f, -0.5f);
        public float bodyTurnSpeed = 4f;
        public float forearmButtonHeight = 0.026f;
        public float trackingTimeout = 0.5f;
        public bool prostheticArm = true;   // false = human right arm (before the accident)
        public bool forearmFollowsHand = true; // forearm continues straight from the hand instead of guessing the elbow, so it lines up with the real arm
        public float swapDuration = 1f;     // tool switch: cuff opens, hand/tool goes in, next one comes out

        IHandFrameSource frameSource;
        HandTransformationController controller;
        GameObject model;
        readonly ArmRig[] rigs = new ArmRig[2];
        readonly bool[] armVisible = { true, true };
        readonly List<Renderer> hiddenRenderers = new List<Renderer>();
        Transform forearmAnchor;
        float nextHandScan;
        float bodyYaw;
        bool hasBodyYaw;
        float swap = 1f;
        ProstheticTool shownTool, fromTool;
        Transform toolAnchor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AddToScene();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AddToScene();

        static void AddToScene()
        {
            var source = FindSource();
            if (source != null && FindAnyObjectByType<TrackedArms>() == null)
                source.gameObject.AddComponent<TrackedArms>();
        }

        static MonoBehaviour FindSource() =>
            (MonoBehaviour)FindAnyObjectByType<XRHandsFrameSource>() ?? FindAnyObjectByType<WebcamHandFrameSource>();

        public void SetArmVisible(HandSide side, bool visible) => armVisible[(int)side] = visible;

        void Start()
        {
            if (!TryGetComponent(out frameSource))
                frameSource = FindSource() as IHandFrameSource;

            var prefab = Resources.Load<GameObject>("Arms");
            if (prefab == null)
            {
                Debug.LogError("TrackedArms: Resources/Arms.fbx not found");
                enabled = false;
                return;
            }

            model = Instantiate(prefab);
            model.name = "TrackedArms (runtime)";
            rigs[0] = ArmRig.Build(model.transform, HandSide.Left);
            rigs[1] = ArmRig.Build(model.transform, HandSide.Right);

            var controllers = FindObjectsByType<HandTransformationController>(FindObjectsSortMode.None);
            controller = Array.Find(controllers, c => c.HasCustomToolVisuals())
                      ?? Array.Find(controllers, c => c.gameObject == gameObject)
                      ?? (controllers.Length > 0 ? controllers[0] : null);
            if (controller == null) return;

            foreach (var other in controllers)
                if (other != controller && other.prostheticSide == controller.prostheticSide)
                    other.FollowController(controller);

            if (rigs[(int)controller.prostheticSide] != null)
            {
                forearmAnchor = new GameObject("ProstheticForearmAnchor").transform;
                forearmAnchor.SetParent(model.transform, false);
                controller.UseTrackedArm(forearmAnchor, forearmButtonHeight);
            }
            toolAnchor = controller.transform.Find("ProstheticWristAnchor");
            shownTool = controller.currentTool;
        }

        void OnDestroy()
        {
            if (model != null) Destroy(model);
            foreach (var r in hiddenRenderers)
                if (r != null) r.forceRenderingOff = false;
        }

        void LateUpdate()
        {
            if (Time.unscaledTime >= nextHandScan)
            {
                nextHandScan = Time.unscaledTime + 1f;
                HideDefaultHands();
            }

            if (head == null && Camera.main != null)
                head = Camera.main.transform;

            Quaternion body = Quaternion.identity;
            if (head != null)
            {
                float yaw = head.eulerAngles.y;
                bodyYaw = hasBodyYaw ? Mathf.LerpAngle(bodyYaw, yaw, 1f - Mathf.Exp(-bodyTurnSpeed * Time.deltaTime)) : yaw;
                hasBodyYaw = true;
                body = Quaternion.Euler(0f, bodyYaw, 0f);
            }

            AnimateToolSwap();
            foreach (var rig in rigs)
                if (rig != null) UpdateArm(rig, body);
        }

        // 0-15% cuff opens, 15-45% old hand/tool goes in, 55-85% new one comes out, 85-100% cuff closes
        void AnimateToolSwap()
        {
            if (controller == null || rigs[(int)controller.prostheticSide] == null) return;
            if (swap >= 1f && controller.currentTool != shownTool) { fromTool = shownTool; shownTool = controller.currentTool; swap = 0f; }
            swap = Mathf.MoveTowards(swap, 1f, Time.deltaTime / swapDuration);

            ProstheticTool tool = swap < 0.5f ? fromTool : shownTool;
            float outAmount = Mathf.Clamp01((Mathf.Abs(swap - 0.5f) - 0.05f) / 0.3f);
            var rig = rigs[(int)controller.prostheticSide];
            rig.CuffOpen = Mathf.Clamp01(Mathf.Min(swap, 1f - swap) / 0.15f);
            rig.HandIn = tool == ProstheticTool.None ? 1f - outAmount : 1f;

            GameObject[] visuals = { null, controller.scissorsVisual, controller.hammerVisual, controller.knifeVisual, controller.torchVisual };
            for (int i = 1; i < visuals.Length; i++)
                if (visuals[i] != null) visuals[i].SetActive(i == (int)tool);
            if (toolAnchor != null) toolAnchor.localScale = Vector3.one * Mathf.Max(outAmount, 0.0001f);
        }

        void UpdateArm(ArmRig rig, Quaternion body)
        {
            HandFrame frame = frameSource != null && frameSource.IsRunning ? frameSource.GetFrame(rig.Side) : null;
            bool visible = armVisible[(int)rig.Side] && frame != null && frame.IsTracked
                           && Time.realtimeSinceStartup - frame.SampleTime <= trackingTimeout;

            if (visible)
            {
                bool prosthetic = controller != null && controller.prostheticSide == rig.Side;
                rig.FitScaleToHand(frame, Time.deltaTime);

                float mirror = rig.Side == HandSide.Left ? -1f : 1f;
                Vector3 shoulder = Vector3.zero;
                Vector3 pole = Vector3.down;
                if (head != null)
                {
                    shoulder = head.position + body * Vector3.Scale(shoulderOffset, new Vector3(mirror, 1f, 1f));
                    pole = body * Vector3.Scale(elbowDirection, new Vector3(mirror, 1f, 1f));
                }

                visible = rig.Apply(frame, head != null, shoulder, pole, forearmFollowsHand);

                if (visible && prosthetic && forearmAnchor != null)
                    forearmAnchor.SetPositionAndRotation(rig.WristPosition, rig.ForearmRotation);
            }

            bool metal = prostheticArm && rig.Prosthetic != null && controller != null && controller.prostheticSide == rig.Side;
            rig.Renderer.enabled = visible && !metal;
            if (rig.Prosthetic != null) rig.Prosthetic.enabled = visible && metal;
        }

        void HideDefaultHands()
        {
            foreach (var driver in FindObjectsByType<XRHandSkeletonDriver>(FindObjectsSortMode.None))
                foreach (var r in driver.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.forceRenderingOff) continue;
                    r.forceRenderingOff = true;
                    hiddenRenderers.Add(r);
                }
        }
    }

    public class ArmRig
    {
        static readonly int[][] Chains =
        {
            new[] { 2, 3, 4, 5 },
            new[] { 6, 7, 8, 9, 10 },
            new[] { 11, 12, 13, 14, 15 },
            new[] { 16, 17, 18, 19, 20 },
            new[] { 21, 22, 23, 24, 25 }
        };
        const int W = (int)HandJoint.Wrist, I = (int)HandJoint.IndexProximal,
                  M = (int)HandJoint.MiddleProximal, L = (int)HandJoint.LittleProximal;

        public HandSide Side { get; private set; }
        public SkinnedMeshRenderer Renderer { get; private set; }
        public SkinnedMeshRenderer Prosthetic { get; private set; }
        public float HandIn, CuffOpen;   // 0..1, driven by the tool-switch animation
        Transform cuffTop, cuffBottom;
        Vector3 cuffTopRest, cuffBottomRest, cuffDir;
        public Vector3 WristPosition { get; private set; }
        public Quaternion ForearmRotation { get; private set; }

        Transform upperArm, forearm, armature;
        Vector3 armatureScale;
        readonly Transform[] bones = new Transform[HandFrame.JointCount];
        readonly Vector3[] restPos = new Vector3[HandFrame.JointCount];
        readonly Quaternion[] restRot = new Quaternion[HandFrame.JointCount];
        readonly Vector3[] restDir = new Vector3[HandFrame.JointCount];
        readonly Vector3[] restScale = new Vector3[HandFrame.JointCount];
        Quaternion restRotUpper, restRotFore, palmRestInv, foreRestInv;
        Vector3 restUpperDir;
        float upperLength, foreLength, handLength;
        float scale = 1f;
        bool hasFit;

        public static ArmRig Build(Transform root, HandSide side)
        {
            var byName = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                byName[t.name] = t;

            string prefix = side + "_";
            var rig = new ArmRig { Side = side };
            var missing = new List<string>();

            Transform Find(string name)
            {
                if (!byName.TryGetValue(prefix + name, out var t)) missing.Add(prefix + name);
                return t;
            }

            rig.upperArm = Find("UpperArm");
            rig.forearm = Find("Forearm");
            foreach (var chain in Chains)
                for (int k = 0; k < chain.Length - 1; k++)
                    rig.bones[chain[k]] = Find(((HandJoint)chain[k]).ToString());

            if (missing.Count > 0)
            {
                Debug.LogError("TrackedArms: arm model is missing bones: " + string.Join(", ", missing));
                return null;
            }

            foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (Array.IndexOf(r.bones, rig.forearm) >= 0)
                {
                    if (r.name.Contains("Prosthetic")) rig.Prosthetic = r; else rig.Renderer = r;
                    r.updateWhenOffscreen = true;
                    r.quality = SkinQuality.Bone4;
                    if (r.sharedMaterial != null && r.sharedMaterial.HasProperty("_Cull"))
                        r.material.SetFloat("_Cull", 0f);
                    r.enabled = false;
                }

            if (rig.Renderer == null)
            {
                Debug.LogError("TrackedArms: no skinned mesh is bound to " + prefix + "Forearm");
                return null;
            }

            // the two halves of the prosthetic's wrist cuff slide apart along the line between them
            if (byName.TryGetValue(prefix + "CuffTop", out rig.cuffTop) && byName.TryGetValue(prefix + "CuffBottom", out rig.cuffBottom))
            {
                rig.cuffTopRest = rig.cuffTop.localPosition;
                rig.cuffBottomRest = rig.cuffBottom.localPosition;
                rig.cuffDir = (rig.cuffTopRest - rig.cuffBottomRest) * 0.25f;   // fully open = each half moves 1/4 of the cuff's height
            }

            var animator = root.GetComponentInChildren<Animator>();
            if (animator != null) animator.enabled = false;

            rig.CaptureRestPose(root);
            return rig;
        }

        void CaptureRestPose(Transform space)
        {
            Quaternion spaceInv = Quaternion.Inverse(space.rotation);
            armature = upperArm.parent;
            armatureScale = armature.localScale;

            foreach (var chain in Chains)
            {
                int last = chain.Length - 1;
                for (int k = 0; k < last; k++)
                {
                    Transform bone = bones[chain[k]];
                    restPos[chain[k]] = space.InverseTransformPoint(bone.position);
                    restRot[chain[k]] = spaceInv * bone.rotation;
                    restScale[chain[k]] = bone.localScale;
                }

                Transform distal = bones[chain[last - 1]];
                restPos[chain[last]] = distal.childCount > 0
                    ? space.InverseTransformPoint(distal.GetChild(0).position)
                    : restPos[chain[last - 1]] + (restPos[chain[last - 1]] - restPos[chain[last - 2]]) * 0.8f;

                for (int k = 0; k < last; k++)
                    restDir[chain[k]] = (restPos[chain[k + 1]] - restPos[chain[k]]).normalized;
            }

            Vector3 wrist = restPos[(int)HandJoint.MiddleMetacarpal];
            Vector3 shoulder = space.InverseTransformPoint(upperArm.position);
            Vector3 elbow = space.InverseTransformPoint(forearm.position);
            restRotUpper = spaceInv * upperArm.rotation;
            restRotFore = spaceInv * forearm.rotation;
            restUpperDir = (elbow - shoulder).normalized;
            upperLength = Vector3.Distance(shoulder, elbow);
            foreLength = Vector3.Distance(elbow, wrist);

            palmRestInv = Quaternion.Inverse(PalmFrame(wrist, restPos[I], restPos[M], restPos[L]));
            foreRestInv = Quaternion.Inverse(ForearmFrame((wrist - elbow).normalized, restPos[L] - restPos[I]));

            var mid = Chains[2];
            for (int k = 0; k < mid.Length - 1; k++)
                handLength += Vector3.Distance(restPos[mid[k]], restPos[mid[k + 1]]);
        }

        static Quaternion PalmFrame(Vector3 wrist, Vector3 index, Vector3 middle, Vector3 little) =>
            Quaternion.LookRotation(middle - wrist, Vector3.Cross(index - wrist, little - wrist));

        static Quaternion ForearmFrame(Vector3 dir, Vector3 indexToLittle) =>
            Quaternion.LookRotation(dir, Vector3.Cross(dir, indexToLittle));

        public void FitScaleToHand(HandFrame frame, float dt)
        {
            if (!frame.Valid[W]) return;

            var mid = Chains[2];
            float length = 0f;
            int prev = W;
            for (int k = 1; k < mid.Length; k++)
            {
                if (!frame.Valid[mid[k]]) return;
                length += Vector3.Distance(frame.Positions[prev], frame.Positions[mid[k]]);
                prev = mid[k];
            }

            float target = Mathf.Clamp(length / handLength, 0.6f, 1.6f);
            scale = hasFit ? Mathf.Lerp(scale, target, 1f - Mathf.Exp(-2f * dt)) : target;
            hasFit = true;
        }

        // Returns false (and leaves the arm alone) if the palm joints aren't tracked.
        public bool Apply(HandFrame frame, bool hasBody, Vector3 shoulder, Vector3 pole, bool followHand)
        {
            if (!frame.Valid[W] || !frame.Valid[I] || !frame.Valid[M] || !frame.Valid[L])
                return false;

            Vector3 wrist = frame.Positions[W];
            Vector3 index = frame.Positions[I];
            Vector3 little = frame.Positions[L];
            Vector3 palmForward = frame.Positions[M] - wrist;
            Vector3 palmNormal = Vector3.Cross(index - wrist, little - wrist);
            if (palmForward.sqrMagnitude < 1e-8f || palmNormal.sqrMagnitude < 1e-12f)
                return false;

            armature.localScale = armatureScale * scale;
            float upperLen = upperLength * scale;
            float foreLen = foreLength * scale;

            Vector3 back = -palmForward.normalized;
            Vector3 elbow = wrist + back * foreLen;
            if (hasBody && !followHand)
                SolveArm(ref shoulder, wrist, upperLen, foreLen, pole, out elbow);
            else   // upper arm still points at the shoulder, but stays attached to the elbow
                shoulder = hasBody ? elbow + (shoulder - elbow).normalized * upperLen : elbow + back * upperLen;

            Vector3 foreDir = (wrist - elbow).normalized;
            Vector3 lateral = little - index;
            if (Vector3.Cross(foreDir, lateral).sqrMagnitude < 1e-10f)
                lateral = Vector3.Cross(palmNormal, foreDir);

            Quaternion foreFrame = ForearmFrame(foreDir, lateral);
            Quaternion foreDelta = foreFrame * foreRestInv;
            Quaternion upperDelta = Quaternion.FromToRotation(foreDelta * restUpperDir, (elbow - shoulder).normalized) * foreDelta;

            upperArm.SetPositionAndRotation(shoulder, upperDelta * restRotUpper);
            forearm.SetPositionAndRotation(elbow, foreDelta * restRotFore);
            WristPosition = wrist;
            ForearmRotation = foreFrame;
            if (cuffTop != null)
            {
                cuffTop.localPosition = cuffTopRest + cuffDir * CuffOpen;
                cuffBottom.localPosition = cuffBottomRest - cuffDir * CuffOpen;
            }

            // fingers: each bone is rotated from where its parent carries it to where tracking says it points
            Quaternion palmDelta = Quaternion.LookRotation(palmForward, palmNormal) * palmRestInv;

            foreach (var chain in Chains)
            {
                Transform metacarpal = bones[chain[0]];
                metacarpal.localScale = restScale[chain[0]] * Mathf.Max(1f - HandIn, 0.0001f);
                if (HandIn >= 1f)
                {
                    metacarpal.position = wrist;
                    continue;
                }

                Quaternion parentDelta = palmDelta;
                for (int k = 0; k < chain.Length - 1; k++)
                {
                    int joint = chain[k], next = chain[k + 1];

                
                    Vector3 from = k == 0 ? wrist : frame.Positions[joint];
                    Quaternion delta = parentDelta;
                    if ((k == 0 || frame.Valid[joint]) && frame.Valid[next])
                    {
                        Vector3 dir = frame.Positions[next] - from;
                        if (dir.sqrMagnitude > 1e-10f)
                            delta = Quaternion.FromToRotation(parentDelta * restDir[joint], dir.normalized) * parentDelta;
                    }

                    bones[joint].rotation = delta * restRot[joint];
                    if (k == 0) bones[joint].position = wrist - foreDir * HandIn * 0.04f;   // hand slides back into the forearm
                    parentDelta = delta;
                }
            }

            return true;
        }

        static void SolveArm(ref Vector3 shoulder, Vector3 wrist, float upperLen, float foreLen, Vector3 pole, out Vector3 elbow)
        {
            Vector3 toWrist = wrist - shoulder;
            float distance = toWrist.magnitude;
            Vector3 axis = distance > 1e-5f ? toWrist / distance : Vector3.forward;

            float reach = Mathf.Clamp(distance, Mathf.Abs(upperLen - foreLen) + 0.01f, (upperLen + foreLen) * 0.995f);
            shoulder = wrist - axis * reach;

            float along = (upperLen * upperLen - foreLen * foreLen + reach * reach) / (2f * reach);
            float height = Mathf.Sqrt(Mathf.Max(0f, upperLen * upperLen - along * along));

            Vector3 bend = pole - axis * Vector3.Dot(pole, axis);
            if (bend.sqrMagnitude < 1e-8f)
                bend = Vector3.Cross(axis, Vector3.right);

            elbow = shoulder + axis * along + bend.normalized * height;
        }
    }
}
