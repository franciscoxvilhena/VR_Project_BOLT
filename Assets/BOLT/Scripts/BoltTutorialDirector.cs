using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using VRPrototype;

public enum TutorialAction
{
    None,
    RaiseRightArm,
    EquipScissorsGesture,
    CutCable,
    EquipKnifeGesture,
    SliceBox,
    EquipHammerGesture,
    SmashBeaker,
    EquipTorchGesture,
    MeltPadlock
}

public enum TutorialMotion
{
    None,
    Roam,
    FloatCloserToFace,
    FocusRightArm,
    PointAtCable,
    PointAtBox,
    PointAtBeaker,
    PointAtPadlock,
    PullBack
}

public enum TutorialEffect
{
    None,
    FaceScanLaser,
    ArmSpotlightOn,
    ArmSpotlightOff,
    RoomHorrorGlitch,
    ArmMalfunctionBlackout
}

[Serializable]
public class TutorialStep
{
    public string stepId;
    public AudioClip voiceClip;
    [TextArea(2, 4)]
    public string subtitle;
    public string hintTitle;
    [TextArea(1, 3)]
    public string hintText;
    public BoltEmotion emotion = BoltEmotion.Standard;
    public TutorialMotion motion = TutorialMotion.Roam;
    public TutorialEffect effect = TutorialEffect.None;
    public TutorialAction requiredAction = TutorialAction.None;
    public float fallbackDuration = 4.5f;
    public float postLineDelay = 0.55f;
}

public class BoltTutorialDirector : MonoBehaviour
{
    [Header("Core References")]
    public BoltController bolt;
    public AudioSource voiceSource;
    public BoltTutorialUI tutorialUI;
    public BoltTutorialEffects effects;
    public Transform playerHead;
    public HandTransformationController toolController;
    public HandGestureSystem gestureSystem;
    public GameObject tutorialRoomRoot;

    [Header("Scene Props")]
    public ScissorsCuttable redCable;
    public KnifeCuttable cardboardBox;
    public HammerNail glassBeaker;
    public TorchBurnable steelPadlock;

    [Header("Prop Visual States")]
    public GameObject cableIntactVisual;
    public GameObject cableCutVisual;
    public GameObject boxIntactVisual;
    public GameObject boxSlicedVisual;
    public GameObject beakerVisual;
    public GameObject padlockIntactVisual;
    public GameObject padlockSlagVisual;

    [Header("Interaction SFX")]
    public AudioSource toolSfxSource;
    public AudioSource torchFlameLoopSource;
    public AudioClip buttonPressClip;
    public AudioClip toolMorphClip;
    public AudioClip scissorsEquipClip;
    public AudioClip scissorsSnipClip;
    public AudioClip cableCutClip;
    public AudioClip knifeEquipClip;
    public AudioClip boxSliceClip;
    public AudioClip hammerEquipClip;
    public AudioClip hammerHitClip;
    public AudioClip torchIgniteClip;
    public AudioClip padlockMeltClip;
    [Range(0f, 1f)] public float toolSfxVolume = 0.45f;

    [Header("Elevator Ending")]
    public PlatformRide platformRide;
    public float elevatorAscentDuration = 5.5f;
    public float blackoutBeforeAscentDelay = 0.9f;
    public bool openBlackoutOnArrival = true;

    [Header("Scenario Steps")]
    public List<TutorialStep> steps = new List<TutorialStep>();

    private IHandFrameSource frameSource;
    private ScissorsTool scissorsTool;
    private KnifeTool knifeTool;
    private TorchTool torchTool;
    private Coroutine tutorialRoutine;
    private bool skipRequested;
    private bool beakerSmashed;
    private bool wasTorchLit;
    private Transform activeLookTarget;
    private float nextRoamStepTime;
    private TutorialAction activeAction = TutorialAction.None;
    private Vector3 prevHammerPos;
    private bool hasPrevHammerPos;
    private float activeOutlinePulse;
    private Outline activePropOutline;
    private bool hasShownEquippedHint;
    private GameObject spawnedRoom;
    private GameObject postVolumeObj;
    private VolumeProfile runtimeVolumeProfile;
    private Transform wristAnchorCache;
    private Transform fallbackRightController;
    private bool spawnedRoomAtRuntime;
    private readonly List<Material> roomRuntimeMaterials = new List<Material>();

    private void Start()
    {
        ResolveReferences();
        SetupTutorialRoom();
        ArrangeWorkbenchForVR();

        if (steps.Count == 0)
            BuildDefaultScenario();

        HookPropEvents();
        ResetAllProps();

        if (bolt != null && playerHead != null)
        {
            Vector3 startPos = GetPointInFront(1.25f, 0.1f, 0.2f);
            bolt.TeleportTo(startPos, playerHead.position);
        }

        tutorialRoutine = StartCoroutine(RunTutorial());
    }

    private void OnDestroy()
    {
        if (toolController != null) toolController.onToolChanged.RemoveListener(OnToolChanged);
        if (scissorsTool != null)
        {
            scissorsTool.onSnip.RemoveListener(OnScissorsSnip);
            scissorsTool.onProgress.RemoveListener(OnToolProgress);
        }
        if (knifeTool != null) knifeTool.onProgress.RemoveListener(OnToolProgress);
        if (torchTool != null) torchTool.onProgress.RemoveListener(OnToolProgress);
        if (redCable != null) redCable.onCut.RemoveListener(OnCableCut);
        if (cardboardBox != null) cardboardBox.onCut.RemoveListener(OnBoxSliced);
        if (glassBeaker != null) glassBeaker.onNailDone.RemoveListener(OnBeakerSmashed);
        if (steelPadlock != null) steelPadlock.onBurn.RemoveListener(OnPadlockMelted);
        if (spawnedRoomAtRuntime && spawnedRoom != null) Destroy(spawnedRoom);
        if (postVolumeObj != null) Destroy(postVolumeObj);
        if (runtimeVolumeProfile != null) Destroy(runtimeVolumeProfile);
        for (int i = 0; i < roomRuntimeMaterials.Count; i++)
        {
            if (roomRuntimeMaterials[i] != null)
                Destroy(roomRuntimeMaterials[i]);
        }
        roomRuntimeMaterials.Clear();
    }

    private void Update()
    {
        if (playerHead == null && Camera.main != null)
            playerHead = Camera.main.transform;

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.f9Key.wasPressedThisFrame)
                skipRequested = true;

            if (kb.f5Key.wasPressedThisFrame)
                RestartTutorial();
        }

        UpdateTorchFlameAudio();
        UpdateActiveOutlinePulse();
        CheckVrHammerFallback();

        if (bolt != null && !bolt.IsFlying)
        {
            Vector3 lookPos = activeLookTarget != null ? activeLookTarget.position : (playerHead != null ? playerHead.position : bolt.transform.position + Vector3.left);
            bolt.FaceTowards(lookPos, 0.85f);
        }
    }

    private void LateUpdate()
    {
        if (toolController == null)
            return;

        if (wristAnchorCache == null)
            wristAnchorCache = toolController.transform.Find("ProstheticWristAnchor");

        if (wristAnchorCache == null)
            return;

        bool handTracked = false;
        if (frameSource != null && frameSource.IsRunning)
        {
            HandFrame frame = frameSource.GetFrame(toolController.prostheticSide);
            if (frame != null && frame.IsTracked && frame.IsValid(HandJoint.Wrist))
                handTracked = true;
        }

        if (handTracked)
            return;

        if (fallbackRightController == null || !fallbackRightController.gameObject.activeInHierarchy)
        {
            Transform rigRoot = playerHead != null ? playerHead.root : null;
            fallbackRightController = FindActiveChildByName(rigRoot, "Right Controller");
            if (fallbackRightController == null)
                fallbackRightController = FindActiveChildByName(rigRoot, "Right Hand");
        }

        if (fallbackRightController != null && fallbackRightController.gameObject.activeInHierarchy)
            wristAnchorCache.SetPositionAndRotation(fallbackRightController.position, fallbackRightController.rotation);
        else
            wristAnchorCache.position = new Vector3(0f, -100f, 0f);
    }

    private static Transform FindActiveChildByName(Transform root, string targetName)
    {
        if (root == null)
            return null;

        Transform[] children = root.GetComponentsInChildren<Transform>(false);
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i] != null && string.Equals(children[i].name, targetName, StringComparison.Ordinal))
                return children[i];
        }
        return null;
    }

    private void UpdateActiveOutlinePulse()
    {
        if (activePropOutline == null || !activePropOutline.enabled)
            return;

        activeOutlinePulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 5f);
        activePropOutline.OutlineWidth = Mathf.Lerp(4.5f, 8.5f, activeOutlinePulse);
    }

    private void CheckVrHammerFallback()
    {
        if (activeAction != TutorialAction.SmashBeaker || beakerSmashed || glassBeaker == null || toolController == null || gestureSystem == null)
        {
            hasPrevHammerPos = false;
            return;
        }

        HandSide side = toolController.prostheticSide;
        bool hammerReady = toolController.currentTool == ProstheticTool.Hammer && gestureSystem.GetGesture(side) == HandGesture.Fist;
        if (!hammerReady)
        {
            hasPrevHammerPos = false;
            return;
        }

        Vector3 probePos;
        if (toolController.hammerVisual != null)
        {
            probePos = toolController.hammerVisual.transform.position;
        }
        else if (frameSource != null && frameSource.IsRunning)
        {
            HandFrame frame = frameSource.GetFrame(side);
            if (frame == null || !frame.IsTracked)
            {
                hasPrevHammerPos = false;
                return;
            }
            if (frame.IsValid(HandJoint.Palm))
                probePos = frame.GetPosition(HandJoint.Palm);
            else if (frame.IsValid(HandJoint.Wrist))
                probePos = frame.GetPosition(HandJoint.Wrist);
            else
            {
                hasPrevHammerPos = false;
                return;
            }
        }
        else
        {
            hasPrevHammerPos = false;
            return;
        }

        float speed = 0f;
        if (hasPrevHammerPos && Time.deltaTime > 0f)
            speed = (probePos - prevHammerPos).magnitude / Time.deltaTime;

        prevHammerPos = probePos;
        hasPrevHammerPos = true;

        Vector3 beakerTarget = glassBeaker.transform.position + Vector3.up * 0.1f;
        if (speed >= 0.12f && Vector3.Distance(probePos, beakerTarget) <= 0.2f)
            glassBeaker.Hit();
    }

    private void UpdateTorchFlameAudio()
    {
        HandSide side = toolController != null ? toolController.prostheticSide : HandSide.Right;
        bool torchLit = toolController != null && gestureSystem != null &&
                        toolController.currentTool == ProstheticTool.Torch &&
                        gestureSystem.GetGesture(side) == HandGesture.Torch;

        if (torchLit && !wasTorchLit)
        {
            PlayToolClip(torchIgniteClip, 0.85f);
            if (torchFlameLoopSource != null && !torchFlameLoopSource.isPlaying)
            {
                torchFlameLoopSource.volume = 0.35f;
                torchFlameLoopSource.Play();
            }
        }
        else if (!torchLit && wasTorchLit)
        {
            if (torchFlameLoopSource != null && torchFlameLoopSource.isPlaying)
                torchFlameLoopSource.Stop();
        }

        wasTorchLit = torchLit;
    }

    private void ResolveReferences()
    {
        if (bolt == null)
            bolt = GetComponent<BoltController>();
        if (voiceSource == null)
            voiceSource = GetComponent<AudioSource>();
        if (effects == null)
            effects = GetComponent<BoltTutorialEffects>();
        if (tutorialUI == null)
            tutorialUI = FindAnyObjectByType<BoltTutorialUI>();
        if (playerHead == null && Camera.main != null)
            playerHead = Camera.main.transform;

        if (toolController == null)
        {
            HandTransformationController[] controllers = FindObjectsByType<HandTransformationController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (HandTransformationController c in controllers)
            {
                if (c.HasCustomToolVisuals())
                {
                    toolController = c;
                    break;
                }
            }
            if (toolController == null && controllers.Length > 0)
                toolController = controllers[0];
        }

        if (gestureSystem == null && toolController != null)
            gestureSystem = toolController.gestureSystem;
        if (gestureSystem == null)
            gestureSystem = FindAnyObjectByType<HandGestureSystem>();

        if (gestureSystem != null)
            frameSource = gestureSystem.GetComponent<IHandFrameSource>();
        if (frameSource == null)
            frameSource = FindAnyObjectByType<XRHandsFrameSource>();
        if (frameSource == null)
            frameSource = FindAnyObjectByType<WebcamHandFrameSource>();

        scissorsTool = FindAnyObjectByType<ScissorsTool>();
        knifeTool = FindAnyObjectByType<KnifeTool>();
        torchTool = FindAnyObjectByType<TorchTool>();
        if (platformRide == null)
            platformRide = FindAnyObjectByType<PlatformRide>(FindObjectsInactive.Include);

        if (glassBeaker != null)
        {
            glassBeaker.tools = toolController;
            glassBeaker.gestures = gestureSystem;
        }
    }

    private void SetupTutorialRoom()
    {
        GameObject oldRoom = GameObject.Find("RoomBeginning");
        if (oldRoom != null)
        {
            foreach (Renderer r in oldRoom.GetComponentsInChildren<Renderer>(true))
                r.enabled = false;
        }

        GameObject rootPlane = GameObject.Find("Plane");
        if (rootPlane != null)
        {
            foreach (Renderer r in rootPlane.GetComponentsInChildren<Renderer>(true))
                r.enabled = false;
        }

        GameObject levelsObj = GameObject.Find("LevelsBlockout");
        if (levelsObj != null)
        {
            Outline lvlOutline = levelsObj.GetComponent<Outline>();
            if (lvlOutline != null)
                lvlOutline.enabled = false;
        }

        if (platformRide != null)
        {
            MeshRenderer platRend = platformRide.GetComponent<MeshRenderer>();
            if (platRend != null)
                platRend.enabled = false;
        }

        GameObject existingRoom = tutorialRoomRoot != null ? tutorialRoomRoot : GameObject.Find("BOLT_TutorialRoom");
        if (existingRoom != null)
        {
            spawnedRoom = existingRoom;
            spawnedRoomAtRuntime = false;

            List<Renderer> existingGlitchRenderers = new List<Renderer>();
            foreach (Renderer rend in existingRoom.GetComponentsInChildren<Renderer>(true))
            {
                if (rend != null && rend.name.IndexOf("Observation_Glass", StringComparison.OrdinalIgnoreCase) < 0)
                    existingGlitchRenderers.Add(rend);
            }

            Light[] existingLights = existingRoom.GetComponentsInChildren<Light>(true);
            if (effects != null)
                effects.ConfigureCustomRoom(existingGlitchRenderers.ToArray(), existingLights);

            EnableCameraPostProcessing();
            if (GameObject.Find("BOLT_PostVolume") == null)
                SetupPostProcessing();
            return;
        }

        GameObject roomPrefab = Resources.Load<GameObject>("BOLT_Room");
        if (roomPrefab == null)
            return;

        Vector3 anchorOrigin = platformRide != null
            ? platformRide.transform.position
            : (playerHead != null ? new Vector3(playerHead.position.x, 0f, playerHead.position.z) : Vector3.zero);

        spawnedRoom = Instantiate(roomPrefab);
        spawnedRoom.name = "BOLT_TutorialRoom";
        spawnedRoomAtRuntime = true;
        spawnedRoom.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        Renderer ringRend = FindNamedRenderer(spawnedRoom.transform, "Player_Zone_Ring");
        Renderer glassRend = FindNamedRenderer(spawnedRoom.transform, "Observation_Glass");
        if (ringRend != null && glassRend != null)
        {
            Vector3 toGlass = glassRend.bounds.center - ringRend.bounds.center;
            toGlass.y = 0f;
            if (toGlass.sqrMagnitude > 0.001f)
                spawnedRoom.transform.rotation = Quaternion.FromToRotation(toGlass.normalized, Vector3.right);
        }
        else
        {
            spawnedRoom.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
        }

        Renderer floorRend = FindNamedRenderer(spawnedRoom.transform, "Floor_Panels");
        ringRend = FindNamedRenderer(spawnedRoom.transform, "Player_Zone_Ring");
        if (ringRend != null && floorRend != null)
        {
            Vector3 ringCenter = ringRend.bounds.center;
            float floorTopY = floorRend.bounds.max.y;
            spawnedRoom.transform.position += new Vector3(
                anchorOrigin.x - ringCenter.x,
                anchorOrigin.y - floorTopY + 0.004f,
                anchorOrigin.z - ringCenter.z);
        }
        else
        {
            spawnedRoom.transform.position = anchorOrigin + new Vector3(1.0f, -0.04f, 0f);
        }

        Dictionary<string, Material> matLookup = BuildRoomMaterials();
        List<Renderer> glitchRenderers = new List<Renderer>();
        Renderer[] allRenderers = spawnedRoom.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < allRenderers.Length; i++)
        {
            Renderer rend = allRenderers[i];
            if (rend == null)
                continue;

            Material[] current = rend.sharedMaterials;
            bool changed = false;
            for (int m = 0; m < current.Length; m++)
            {
                if (current[m] == null)
                    continue;

                Material mapped = ResolveRoomMaterial(current[m].name, matLookup);
                if (mapped != null)
                {
                    current[m] = mapped;
                    changed = true;
                }
            }
            if (changed)
                rend.sharedMaterials = current;

            if (rend.name.IndexOf("Ceiling", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rend.name.IndexOf("Room_Shell", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                rend.shadowCastingMode = ShadowCastingMode.Off;
            }

            if (rend.name.IndexOf("Observation_Glass", StringComparison.OrdinalIgnoreCase) < 0)
                glitchRenderers.Add(rend);
        }

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.18f, 0.24f, 0.30f, 1f);
        RenderSettings.ambientEquatorColor = new Color(0.12f, 0.15f, 0.20f, 1f);
        RenderSettings.ambientGroundColor = new Color(0.06f, 0.08f, 0.11f, 1f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.08f, 0.11f, 0.15f, 1f);
        RenderSettings.fogStartDistance = 6f;
        RenderSettings.fogEndDistance = 24f;

        if (effects != null && effects.mainLight != null)
        {
            effects.mainLight.transform.rotation = Quaternion.Euler(68f, 22f, 0f);
            effects.mainLight.color = new Color(0.92f, 0.96f, 1f, 1f);
            effects.mainLight.intensity = 1.15f;
            effects.mainLight.shadows = LightShadows.Soft;
            effects.mainLight.shadowStrength = 0.68f;
        }

        Light[] roomLights = CreateRoomLights(spawnedRoom.transform, anchorOrigin);
        if (effects != null)
            effects.ConfigureCustomRoom(glitchRenderers.ToArray(), roomLights);

        SetupPostProcessing();
    }

    private void EnableCameraPostProcessing()
    {
        if (Camera.main != null)
        {
            UniversalAdditionalCameraData camData = Camera.main.GetUniversalAdditionalCameraData();
            if (camData != null)
                camData.renderPostProcessing = true;
        }
        if (playerHead != null)
        {
            Camera headCam = playerHead.GetComponent<Camera>();
            if (headCam != null)
            {
                UniversalAdditionalCameraData headCamData = headCam.GetUniversalAdditionalCameraData();
                if (headCamData != null)
                    headCamData.renderPostProcessing = true;
            }
        }
    }

    private void SetupPostProcessing()
    {
        EnableCameraPostProcessing();

        postVolumeObj = new GameObject("BOLT_PostVolume");
        Volume volume = postVolumeObj.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 10f;

        runtimeVolumeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        Bloom bloom = runtimeVolumeProfile.Add<Bloom>(true);
        bloom.threshold.Override(0.82f);
        bloom.intensity.Override(0.52f);
        bloom.scatter.Override(0.68f);

        Tonemapping tone = runtimeVolumeProfile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.ACES);

        ColorAdjustments colorAdj = runtimeVolumeProfile.Add<ColorAdjustments>(true);
        colorAdj.postExposure.Override(0.15f);
        colorAdj.contrast.Override(16f);
        colorAdj.saturation.Override(12f);

        Vignette vignette = runtimeVolumeProfile.Add<Vignette>(true);
        vignette.intensity.Override(0.24f);
        vignette.smoothness.Override(0.45f);

        volume.profile = runtimeVolumeProfile;
    }

    private static Renderer FindNamedRenderer(Transform root, string partialName)
    {
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r.name.IndexOf(partialName, StringComparison.OrdinalIgnoreCase) >= 0)
                return r;
        }
        return null;
    }

    private Dictionary<string, Material> BuildRoomMaterials()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
            urpLit = Shader.Find("Standard");

        Dictionary<string, Material> dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        if (urpLit == null)
            return dict;

        dict["M_Panel_White"] = CreateRoomMaterial(urpLit, new Color(0.84f, 0.87f, 0.90f), 0.03f, 0.38f, Color.black, false);
        dict["M_Padded_Cushion"] = CreateRoomMaterial(urpLit, new Color(0.80f, 0.83f, 0.87f), 0f, 0.18f, Color.black, false);
        dict["M_Ceiling_Panel"] = CreateRoomMaterial(urpLit, new Color(0.74f, 0.77f, 0.82f), 0f, 0.22f, Color.black, false);
        dict["M_Floor_Panel"] = CreateRoomMaterial(urpLit, new Color(0.14f, 0.16f, 0.19f), 0.22f, 0.68f, Color.black, false);
        dict["M_Seam_Dark"] = CreateRoomMaterial(urpLit, new Color(0.03f, 0.04f, 0.05f), 0f, 0.15f, Color.black, false);
        dict["M_Metal_Graphite"] = CreateRoomMaterial(urpLit, new Color(0.11f, 0.13f, 0.16f), 0.78f, 0.64f, Color.black, false);
        dict["M_Observation_Glass"] = CreateRoomMaterial(urpLit, new Color(0.10f, 0.54f, 0.66f), 0.25f, 0.94f, new Color(0.12f, 0.45f, 0.56f), true);
        dict["M_Ceiling_Light"] = CreateRoomMaterial(urpLit, Color.white, 0f, 0.2f, new Color(2.8f, 3.0f, 3.2f), true);
        dict["M_Neon_Cyan"] = CreateRoomMaterial(urpLit, new Color(0.35f, 0.96f, 1f), 0f, 0.3f, new Color(0.55f, 2.8f, 3.2f), true);
        dict["M_Neon_Magenta"] = CreateRoomMaterial(urpLit, new Color(1f, 0.35f, 0.80f), 0f, 0.3f, new Color(3.0f, 0.65f, 2.0f), true);
        dict["M_Cam_Red"] = CreateRoomMaterial(urpLit, new Color(1f, 0.08f, 0.08f), 0f, 0.3f, new Color(3.4f, 0.12f, 0.12f), true);
        return dict;
    }

    private Material CreateRoomMaterial(Shader shader, Color baseColor, float metallic, float smoothness, Color emission, bool emissive)
    {
        Material mat = new Material(shader);
        if (mat.HasProperty("_BaseColor"))
            mat.SetColor("_BaseColor", baseColor);
        if (mat.HasProperty("_Color"))
            mat.SetColor("_Color", baseColor);
        if (mat.HasProperty("_Metallic"))
            mat.SetFloat("_Metallic", metallic);
        if (mat.HasProperty("_Smoothness"))
            mat.SetFloat("_Smoothness", smoothness);
        if (emissive)
        {
            mat.EnableKeyword("_EMISSION");
            if (mat.HasProperty("_EmissionColor"))
                mat.SetColor("_EmissionColor", emission);
        }
        roomRuntimeMaterials.Add(mat);
        return mat;
    }

    private static Material ResolveRoomMaterial(string rawName, Dictionary<string, Material> lookup)
    {
        foreach (KeyValuePair<string, Material> pair in lookup)
        {
            if (rawName.IndexOf(pair.Key, StringComparison.OrdinalIgnoreCase) >= 0)
                return pair.Value;
        }
        return null;
    }

    private static Light[] CreateRoomLights(Transform roomRoot, Vector3 anchorOrigin)
    {
        Light[] lights = new Light[4];

        GameObject spotObj = new GameObject("RoomSpot_Workbench");
        spotObj.transform.SetParent(roomRoot, true);
        spotObj.transform.position = anchorOrigin + new Vector3(0.65f, 4.35f, 0f);
        spotObj.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        Light spot = spotObj.AddComponent<Light>();
        spot.type = LightType.Spot;
        spot.shadows = LightShadows.None;
        spot.color = new Color(0.94f, 0.98f, 1f, 1f);
        spot.spotAngle = 72f;
        spot.innerSpotAngle = 32f;
        spot.range = 8.5f;
        spot.intensity = 7.5f;
        lights[0] = spot;

        GameObject rimObj = new GameObject("RoomRim_ObservationCyan");
        rimObj.transform.SetParent(roomRoot, true);
        rimObj.transform.position = anchorOrigin + new Vector3(4.9f, 2.9f, 0f);
        Light rim = rimObj.AddComponent<Light>();
        rim.type = LightType.Point;
        rim.shadows = LightShadows.None;
        rim.color = new Color(0.15f, 0.88f, 1f, 1f);
        rim.range = 8.5f;
        rim.intensity = 4.2f;
        lights[1] = rim;

        GameObject magLeftObj = new GameObject("RoomBounce_MagentaLeft");
        magLeftObj.transform.SetParent(roomRoot, true);
        magLeftObj.transform.position = anchorOrigin + new Vector3(-2.6f, 2.4f, 3.1f);
        Light magLeft = magLeftObj.AddComponent<Light>();
        magLeft.type = LightType.Point;
        magLeft.shadows = LightShadows.None;
        magLeft.color = new Color(1f, 0.25f, 0.72f, 1f);
        magLeft.range = 7.5f;
        magLeft.intensity = 3.2f;
        lights[2] = magLeft;

        GameObject magRightObj = new GameObject("RoomBounce_MagentaRight");
        magRightObj.transform.SetParent(roomRoot, true);
        magRightObj.transform.position = anchorOrigin + new Vector3(-2.6f, 2.4f, -3.1f);
        Light magRight = magRightObj.AddComponent<Light>();
        magRight.type = LightType.Point;
        magRight.shadows = LightShadows.None;
        magRight.color = new Color(1f, 0.25f, 0.72f, 1f);
        magRight.range = 7.5f;
        magRight.intensity = 3.2f;
        lights[3] = magRight;

        return lights;
    }

    private void ArrangeWorkbenchForVR()
    {
        Transform workbench = redCable != null ? redCable.transform.parent : null;
        if (workbench == null)
            return;

        Vector3 anchorOrigin;
        if (platformRide != null)
            anchorOrigin = platformRide.transform.position;
        else if (playerHead != null)
            anchorOrigin = new Vector3(playerHead.position.x, 0f, playerHead.position.z);
        else
            anchorOrigin = Vector3.zero;

        workbench.position = anchorOrigin + new Vector3(0.68f, 0f, 0f);

        Transform labTable = workbench.Find("LabTable");
        if (labTable != null)
        {
            labTable.localPosition = new Vector3(0f, 0.41f, 0f);
            labTable.localScale = new Vector3(0.52f, 0.82f, 1.56f);

            Renderer tableRend = labTable.GetComponent<Renderer>();
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (tableRend != null && urpLit != null &&
                (tableRend.sharedMaterial == null || tableRend.sharedMaterial.name.IndexOf("TableSurface", StringComparison.OrdinalIgnoreCase) < 0))
            {
                tableRend.sharedMaterial = CreateRoomMaterial(urpLit, new Color(0.16f, 0.18f, 0.22f), 0.45f, 0.55f, Color.black, false);
            }
        }

        if (redCable != null)
            redCable.transform.localPosition = new Vector3(-0.08f, 0.82f, 0.54f);
        if (cardboardBox != null)
            cardboardBox.transform.localPosition = new Vector3(-0.04f, 0.82f, 0.16f);
        if (glassBeaker != null)
            glassBeaker.transform.localPosition = new Vector3(-0.04f, 0.82f, -0.18f);
        if (steelPadlock != null)
            steelPadlock.transform.localPosition = new Vector3(-0.08f, 0.82f, -0.50f);
    }

    private void HookPropEvents()
    {
        if (toolController != null) toolController.onToolChanged.AddListener(OnToolChanged);
        if (scissorsTool != null)
        {
            scissorsTool.onSnip.AddListener(OnScissorsSnip);
            scissorsTool.onProgress.AddListener(OnToolProgress);
        }
        if (knifeTool != null) knifeTool.onProgress.AddListener(OnToolProgress);
        if (torchTool != null) torchTool.onProgress.AddListener(OnToolProgress);
        if (redCable != null) redCable.onCut.AddListener(OnCableCut);
        if (cardboardBox != null) cardboardBox.onCut.AddListener(OnBoxSliced);
        if (glassBeaker != null) glassBeaker.onNailDone.AddListener(OnBeakerSmashed);
        if (steelPadlock != null)
        {
            // The slag puddle is a child of the padlock: keep the object so OnPadlockMelted can show it
            steelPadlock.destroyOnBurn = false;
            steelPadlock.onBurn.AddListener(OnPadlockMelted);
        }
    }

    private void OnToolProgress(float progress)
    {
        if (tutorialUI == null)
            return;

        if (activeAction == TutorialAction.CutCable || activeAction == TutorialAction.SliceBox || activeAction == TutorialAction.MeltPadlock)
            tutorialUI.SetHintProgress(progress);
    }

    private void SetPropInteractive(Component prop, bool interactive)
    {
        if (prop == null)
            return;

        Collider col = prop.GetComponentInChildren<Collider>(true);
        if (col != null)
            col.enabled = interactive;

        Outline outline = prop.GetComponentInChildren<Outline>(true);
        if (outline != null)
        {
            outline.enabled = interactive;
            if (interactive)
            {
                outline.OutlineColor = new Color(0.15f, 0.92f, 1f, 1f);
                outline.OutlineWidth = 6f;
            }
        }
    }

    private void ActivatePropForAction(TutorialAction action)
    {
        activePropOutline = null;
        SetPropInteractive(redCable, action == TutorialAction.CutCable);
        SetPropInteractive(cardboardBox, action == TutorialAction.SliceBox);
        SetPropInteractive(glassBeaker, action == TutorialAction.SmashBeaker);
        SetPropInteractive(steelPadlock, action == TutorialAction.MeltPadlock);

        Component targetProp = null;
        if (action == TutorialAction.CutCable) targetProp = redCable;
        else if (action == TutorialAction.SliceBox) targetProp = cardboardBox;
        else if (action == TutorialAction.SmashBeaker) targetProp = glassBeaker;
        else if (action == TutorialAction.MeltPadlock) targetProp = steelPadlock;

        if (targetProp != null)
            activePropOutline = targetProp.GetComponentInChildren<Outline>(true);
    }

    private void PlayToolClip(AudioClip clip, float volume = 0.85f)
    {
        if (toolSfxSource != null && clip != null)
            toolSfxSource.PlayOneShot(clip, volume * toolSfxVolume);
    }

    private void OnToolChanged(ProstheticTool tool)
    {
        PlayToolClip(buttonPressClip, 0.45f);
        if (tool != ProstheticTool.None)
            PlayToolClip(toolMorphClip, 0.45f);

        if (tool == ProstheticTool.Scissors)
            PlayToolClip(scissorsEquipClip, 0.65f);
        else if (tool == ProstheticTool.Knife)
            PlayToolClip(knifeEquipClip, 0.65f);
        else if (tool == ProstheticTool.Hammer)
            PlayToolClip(hammerEquipClip, 0.65f);
    }

    private void OnScissorsSnip()
    {
        PlayToolClip(scissorsSnipClip, 0.8f);
    }

    private void ResetAllProps()
    {
        beakerSmashed = false;
        wasTorchLit = false;
        if (torchFlameLoopSource != null && torchFlameLoopSource.isPlaying)
            torchFlameLoopSource.Stop();
        if (cableIntactVisual != null) cableIntactVisual.SetActive(true);
        if (cableCutVisual != null) cableCutVisual.SetActive(false);
        if (boxIntactVisual != null) boxIntactVisual.SetActive(true);
        if (boxSlicedVisual != null) boxSlicedVisual.SetActive(false);
        if (beakerVisual != null) beakerVisual.SetActive(true);
        if (padlockIntactVisual != null) padlockIntactVisual.SetActive(true);
        if (padlockSlagVisual != null) padlockSlagVisual.SetActive(false);

        ActivatePropForAction(TutorialAction.None);
    }

    private void OnCableCut()
    {
        PlayToolClip(cableCutClip, 0.9f);
        if (cableIntactVisual != null) cableIntactVisual.SetActive(false);
        if (cableCutVisual != null) cableCutVisual.SetActive(true);
    }

    private void OnBoxSliced()
    {
        PlayToolClip(boxSliceClip, 0.9f);
        if (boxIntactVisual != null) boxIntactVisual.SetActive(false);
        if (boxSlicedVisual != null) boxSlicedVisual.SetActive(true);
    }

    private void OnBeakerSmashed()
    {
        beakerSmashed = true;
        PlayToolClip(hammerHitClip, 0.85f);
        if (beakerVisual != null) beakerVisual.SetActive(false);
        if (effects != null && glassBeaker != null)
            effects.PlayGlassShatter(glassBeaker.transform.position + Vector3.up * 0.08f);
    }

    private void OnPadlockMelted()
    {
        PlayToolClip(padlockMeltClip, 0.9f);
        if (padlockIntactVisual != null) padlockIntactVisual.SetActive(false);
        if (padlockSlagVisual != null) padlockSlagVisual.SetActive(true);
    }

    [ContextMenu("Restart Tutorial")]
    public void RestartTutorial()
    {
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    private Vector3 GetPointInFront(float dist, float side, float height)
    {
        if (playerHead == null)
            return transform.position;

        Vector3 forward = playerHead.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f)
            forward = Vector3.right;
        forward.Normalize();

        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        return playerHead.position + forward * dist + right * side + Vector3.up * height;
    }

    private void ApplyStepMotion(TutorialMotion motion)
    {
        if (bolt == null)
            return;

        activeLookTarget = playerHead;

        if (motion == TutorialMotion.FloatCloserToFace)
        {
            bolt.FlyTo(GetPointInFront(0.76f, 0.08f, 0.04f), playerHead);
        }
        else if (motion == TutorialMotion.PullBack)
        {
            bolt.FlyTo(GetPointInFront(1.45f, -0.22f, 0.14f), playerHead);
        }
        else if (motion == TutorialMotion.FocusRightArm)
        {
            bolt.FlyTo(GetPointInFront(1.1f, 0.38f, 0.05f), playerHead);
        }
        else if (motion == TutorialMotion.PointAtCable && redCable != null)
        {
            activeLookTarget = redCable.transform;
            bolt.FlyTo(redCable.transform.position + new Vector3(0.32f, 0.36f, 0.16f), redCable.transform);
        }
        else if (motion == TutorialMotion.PointAtBox && cardboardBox != null)
        {
            activeLookTarget = cardboardBox.transform;
            bolt.FlyTo(cardboardBox.transform.position + new Vector3(0.34f, 0.38f, -0.14f), cardboardBox.transform);
        }
        else if (motion == TutorialMotion.PointAtBeaker && glassBeaker != null)
        {
            activeLookTarget = glassBeaker.transform;
            bolt.FlyTo(glassBeaker.transform.position + new Vector3(0.32f, 0.36f, 0.14f), glassBeaker.transform);
        }
        else if (motion == TutorialMotion.PointAtPadlock && steelPadlock != null)
        {
            activeLookTarget = steelPadlock.transform;
            bolt.FlyTo(steelPadlock.transform.position + new Vector3(0.32f, 0.36f, -0.14f), steelPadlock.transform);
        }
        else if (motion == TutorialMotion.Roam)
        {
            float side = UnityEngine.Random.Range(-0.45f, 0.45f);
            float dist = UnityEngine.Random.Range(1.2f, 1.65f);
            float h = UnityEngine.Random.Range(-0.04f, 0.22f);
            bolt.FlyTo(GetPointInFront(dist, side, h), playerHead);
        }
    }

    private void ApplyStepEffect(TutorialEffect effect, float duration)
    {
        if (effects == null)
            return;

        HandSide side = toolController != null ? toolController.prostheticSide : HandSide.Right;

        if (effect == TutorialEffect.FaceScanLaser)
            effects.PlayFaceScanLaser(bolt, playerHead, Mathf.Min(duration, 2.8f));
        else if (effect == TutorialEffect.ArmSpotlightOn)
            effects.SetArmSpotlight(bolt, playerHead, frameSource, side, true);
        else if (effect == TutorialEffect.ArmSpotlightOff)
            effects.SetArmSpotlight(bolt, playerHead, frameSource, side, false);
        else if (effect == TutorialEffect.RoomHorrorGlitch)
            effects.PlayRoomGlitch(bolt, duration);
        else if (effect == TutorialEffect.ArmMalfunctionBlackout)
            effects.PlayArmMalfunction(playerHead, frameSource, side, Mathf.Max(duration - 0.15f, 1.2f));
    }

    private bool IsActionMet(TutorialAction action)
    {
        HandSide side = toolController != null ? toolController.prostheticSide : HandSide.Right;

        if (action == TutorialAction.RaiseRightArm)
        {
            if (frameSource != null && frameSource.IsRunning && playerHead != null)
            {
                HandFrame frame = frameSource.GetFrame(side);
                if (frame != null && frame.IsTracked)
                {
                    if (frame.IsValid(HandJoint.Wrist) && frame.GetPosition(HandJoint.Wrist).y >= playerHead.position.y - 0.45f)
                        return true;
                    if (frame.IsValid(HandJoint.Palm) && frame.GetPosition(HandJoint.Palm).y >= playerHead.position.y - 0.45f)
                        return true;
                }
            }
            return false;
        }

        if (action == TutorialAction.EquipScissorsGesture)
            return toolController != null && gestureSystem != null &&
                   toolController.currentTool == ProstheticTool.Scissors &&
                   gestureSystem.GetGesture(side) == HandGesture.Scissors;

        if (action == TutorialAction.CutCable)
            return redCable != null && redCable.IsCut;

        if (action == TutorialAction.EquipKnifeGesture)
            return toolController != null && gestureSystem != null &&
                   toolController.currentTool == ProstheticTool.Knife &&
                   gestureSystem.GetGesture(side) == HandGesture.Knife;

        if (action == TutorialAction.SliceBox)
            return cardboardBox != null && cardboardBox.IsCut;

        if (action == TutorialAction.EquipHammerGesture)
            return toolController != null && gestureSystem != null &&
                   toolController.currentTool == ProstheticTool.Hammer &&
                   gestureSystem.GetGesture(side) == HandGesture.Fist;

        if (action == TutorialAction.SmashBeaker)
            return beakerSmashed;

        if (action == TutorialAction.EquipTorchGesture)
            return toolController != null && gestureSystem != null &&
                   toolController.currentTool == ProstheticTool.Torch &&
                   gestureSystem.GetGesture(side) == HandGesture.Torch;

        if (action == TutorialAction.MeltPadlock)
            return steelPadlock != null && steelPadlock.IsBurned;

        return true;
    }

    private void CompleteActionOnSkip(TutorialAction action)
    {
        if (action == TutorialAction.EquipScissorsGesture && toolController != null)
            toolController.SelectScissors();
        else if (action == TutorialAction.CutCable && redCable != null && !redCable.IsCut)
            redCable.Cut();
        else if (action == TutorialAction.EquipKnifeGesture && toolController != null)
            toolController.SelectKnife();
        else if (action == TutorialAction.SliceBox && cardboardBox != null && !cardboardBox.IsCut)
            cardboardBox.Cut();
        else if (action == TutorialAction.EquipHammerGesture && toolController != null)
            toolController.SelectHammer();
        else if (action == TutorialAction.SmashBeaker && glassBeaker != null && !beakerSmashed)
            glassBeaker.Hit();
        else if (action == TutorialAction.EquipTorchGesture && toolController != null)
            toolController.SelectTorch();
        else if (action == TutorialAction.MeltPadlock && steelPadlock != null && !steelPadlock.IsBurned)
            steelPadlock.Burn();
    }

    private IEnumerator RunTutorial()
    {
        yield return new WaitForSeconds(0.4f);

        for (int i = 0; i < steps.Count; i++)
        {
            TutorialStep step = steps[i];
            skipRequested = false;

            if (bolt != null)
                bolt.SetEmotion(step.emotion);

            ApplyStepMotion(step.motion);

            float clipWait = step.voiceClip != null
                ? step.voiceClip.length + step.postLineDelay
                : step.fallbackDuration;

            ApplyStepEffect(step.effect, clipWait);

            if (tutorialUI != null)
                tutorialUI.ShowSubtitle("B.O.L.T.", step.subtitle);

            if (voiceSource != null && step.voiceClip != null)
            {
                voiceSource.clip = step.voiceClip;
                voiceSource.Play();
            }

            float timer = 0f;
            while (timer < clipWait)
            {
                if (skipRequested)
                {
                    skipRequested = false;
                    if (voiceSource != null && voiceSource.isPlaying)
                        voiceSource.Stop();
                    break;
                }
                timer += Time.deltaTime;
                yield return null;
            }

            if (step.effect == TutorialEffect.ArmMalfunctionBlackout)
            {
                yield return StartCoroutine(ElevatorAscentEndingRoutine());
                yield break;
            }

            if (step.requiredAction != TutorialAction.None)
            {
                activeAction = step.requiredAction;
                hasShownEquippedHint = false;
                ActivatePropForAction(activeAction);

                if (tutorialUI != null)
                    tutorialUI.ShowHint(step.hintTitle, step.hintText);

                nextRoamStepTime = Time.time + 3.5f;

                while (!IsActionMet(step.requiredAction))
                {
                    if (skipRequested)
                    {
                        skipRequested = false;
                        CompleteActionOnSkip(step.requiredAction);
                        break;
                    }

                    UpdateEquipStepDynamicHint(step.requiredAction);

                    if (bolt != null && !bolt.IsFlying && Time.time >= nextRoamStepTime)
                    {
                        nextRoamStepTime = Time.time + 4.5f;
                        if (step.motion == TutorialMotion.FocusRightArm || step.motion == TutorialMotion.Roam)
                            bolt.FlyTo(GetPointInFront(1.25f, UnityEngine.Random.Range(-0.35f, 0.35f), UnityEngine.Random.Range(0f, 0.2f)), playerHead);
                    }

                    yield return null;
                }

                activeAction = TutorialAction.None;
                ActivatePropForAction(TutorialAction.None);

                if (effects != null)
                    effects.PlayStepDone();

                if (tutorialUI != null)
                    tutorialUI.ShowHintComplete(step.hintTitle);

                yield return new WaitForSeconds(0.55f);
            }
        }

        if (tutorialUI != null)
            tutorialUI.HideSubtitle();
    }

    private void UpdateEquipStepDynamicHint(TutorialAction action)
    {
        if (hasShownEquippedHint || toolController == null || tutorialUI == null)
            return;

        string equippedMessage = null;
        if (action == TutorialAction.EquipScissorsGesture && toolController.currentTool == ProstheticTool.Scissors)
            equippedMessage = "Scissors active! Hold Peace sign (index + middle extended).";
        else if (action == TutorialAction.EquipKnifeGesture && toolController.currentTool == ProstheticTool.Knife)
            equippedMessage = "Knife active! Hold all fingers flat together.";
        else if (action == TutorialAction.EquipHammerGesture && toolController.currentTool == ProstheticTool.Hammer)
            equippedMessage = "Hammer active! Clench your right hand into a tight Fist.";
        else if (action == TutorialAction.EquipTorchGesture && toolController.currentTool == ProstheticTool.Torch)
            equippedMessage = "Blowtorch active! Point index finger out and drop your thumb.";

        if (equippedMessage != null)
        {
            hasShownEquippedHint = true;
            tutorialUI.UpdateHintBody(equippedMessage);
        }
    }

    private IEnumerator ElevatorAscentEndingRoutine()
    {
        activeAction = TutorialAction.None;
        ActivatePropForAction(TutorialAction.None);

        if (voiceSource != null && voiceSource.isPlaying)
            voiceSource.Stop();
        if (torchFlameLoopSource != null && torchFlameLoopSource.isPlaying)
            torchFlameLoopSource.Stop();
        if (tutorialUI != null)
        {
            tutorialUI.HideSubtitle();
            tutorialUI.HideHint();
            tutorialUI.SetBlackout(true, "[ NO POWER ]");
        }
        if (effects != null)
            effects.CutAllPower();

        yield return new WaitForSeconds(blackoutBeforeAscentDelay);

        if (tutorialUI != null)
            tutorialUI.SetBlackoutMessage("[ NO POWER ]\nEMERGENCY ELEVATOR ENGAGED");
        if (effects != null)
            effects.StartElevatorRide();

        if (platformRide != null)
        {
            Vector3 startPos = platformRide.transform.position;
            Vector3 targetPos = platformRide.stops != null && platformRide.stops.Length > 1 && platformRide.stops[1] != null
                ? platformRide.stops[1].position
                : startPos + Vector3.up * 23.37f;
            Vector3 boltOffset = bolt != null ? bolt.transform.position - startPos : Vector3.zero;

            float duration = Mathf.Max(0.5f, elevatorAscentDuration);
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / duration);
                float eased = u * u * (3f - 2f * u);
                platformRide.transform.position = Vector3.Lerp(startPos, targetPos, eased);

                if (bolt != null)
                {
                    Vector3 lookPos = playerHead != null ? playerHead.position : platformRide.transform.position + Vector3.right;
                    bolt.TeleportTo(platformRide.transform.position + boltOffset, lookPos);
                }

                yield return null;
            }

            platformRide.transform.position = targetPos;
        }
        else
        {
            yield return new WaitForSeconds(Mathf.Max(0.5f, elevatorAscentDuration));
        }

        if (effects != null)
            effects.StopElevatorRide();

        yield return new WaitForSeconds(0.6f);

        if (openBlackoutOnArrival)
        {
            if (effects != null)
                effects.RestoreAfterElevator();
            if (tutorialUI != null)
                tutorialUI.SetBlackout(false);
            if (bolt != null)
            {
                bolt.SetEmotion(BoltEmotion.Standard);
                if (playerHead != null)
                    bolt.TeleportTo(GetPointInFront(1.25f, 0.1f, 0.15f), playerHead.position);
            }
        }
    }

    public void BuildDefaultScenario()
    {
        steps = new List<TutorialStep>
        {
            new TutorialStep
            {
                stepId = "01_WakeUp_Scan",
                subtitle = "Good morning, test sub.. excuse me, Patient 404! I am B.O.L.T., your Basic Operational Learning Terminal. Visual sensors nominal? Blink if you can understand me.",
                emotion = BoltEmotion.Kind,
                motion = TutorialMotion.FloatCloserToFace,
                effect = TutorialEffect.FaceScanLaser,
                fallbackDuration = 6.2f
            },
            new TutorialStep
            {
                stepId = "02_Welcome_Annex",
                subtitle = "Excellent. Motor functions in your cerebral cortex haven't turned to mush. That puts you above the facility average. Welcome to the Rehabilitation and Engineering Annex.",
                emotion = BoltEmotion.Laugh,
                motion = TutorialMotion.Roam,
                fallbackDuration = 6.0f
            },
            new TutorialStep
            {
                stepId = "03_Recap_Collider",
                subtitle = "Brief recap: yesterday you decided that getting up close and personal with the Hadron Collider's primary test chamber during a live run was a fantastic idea. Spoiler alert: it wasn't. There was a minor spatial displacement incident.",
                emotion = BoltEmotion.Troll,
                motion = TutorialMotion.PullBack,
                fallbackDuration = 7.2f
            },
            new TutorialStep
            {
                stepId = "04_Lift_Right_Arm",
                subtitle = "The good news is, you survived. The bad news is, your right arm was atomized into quarks. It's currently residing somewhere in the fifth dimension. You should be very proud of it. But corporate spared no expense on the replacement. Lift your right arm, please.",
                hintTitle = "CALIBRATE RIGHT ARM",
                hintText = "Raise your right mechanical arm in front of you.",
                emotion = BoltEmotion.Standard,
                motion = TutorialMotion.FocusRightArm,
                requiredAction = TutorialAction.RaiseRightArm,
                fallbackDuration = 8.0f
            },
            new TutorialStep
            {
                stepId = "05_Arm_Spotlight",
                subtitle = "Heavy metal. Makes a Swiss Army knife look like a toothpick. We need to calibrate your basic toolset, otherwise you won't even be able to open a soda can without causing structural damage to the building.",
                emotion = BoltEmotion.Kind,
                motion = TutorialMotion.FocusRightArm,
                effect = TutorialEffect.ArmSpotlightOn,
                fallbackDuration = 6.5f
            },
            new TutorialStep
            {
                stepId = "06_Equip_Scissors",
                subtitle = "Let's start simple. Scissors. Activate the \"snip-snip\" protocol. Separate your index and middle fingers.",
                hintTitle = "EQUIP SCISSORS",
                hintText = "Poke the GREEN button on your right forearm and hold a Peace sign.",
                emotion = BoltEmotion.Standard,
                motion = TutorialMotion.FocusRightArm,
                effect = TutorialEffect.ArmSpotlightOff,
                requiredAction = TutorialAction.EquipScissorsGesture,
                fallbackDuration = 5.2f
            },
            new TutorialStep
            {
                stepId = "07_Cut_Red_Cable",
                subtitle = "Elegant. Now, cut that red cable on the table. Just the cable, please. I happen to like this table.",
                hintTitle = "CUT THE RED CABLE",
                hintText = "Aim the Scissors at the red cable and snip your fingers 3 times.",
                emotion = BoltEmotion.Kind,
                motion = TutorialMotion.PointAtCable,
                requiredAction = TutorialAction.CutCable,
                fallbackDuration = 4.8f
            },
            new TutorialStep
            {
                stepId = "08_Equip_Knife",
                subtitle = "Success. Next up: the Knife. A practical solution for opening packages or fending off aggressive breakroom appliances. Straighten your hand completely flat, like a blade, and give your wrist a sharp downward flick.",
                hintTitle = "EQUIP KNIFE",
                hintText = "Poke the RED button on your right forearm and keep your whole hand flat.",
                emotion = BoltEmotion.Troll,
                motion = TutorialMotion.FocusRightArm,
                requiredAction = TutorialAction.EquipKnifeGesture,
                fallbackDuration = 7.0f
            },
            new TutorialStep
            {
                stepId = "09_Slice_Box",
                subtitle = "Slice open that cardboard box. Go ahead, there's no bomb inside. Probably.",
                hintTitle = "SLICE THE CARDBOARD BOX",
                hintText = "Hold your flat Knife hand against the cardboard box for 2 seconds.",
                emotion = BoltEmotion.Troll,
                motion = TutorialMotion.PointAtBox,
                requiredAction = TutorialAction.SliceBox,
                fallbackDuration = 4.2f
            },
            new TutorialStep
            {
                stepId = "10_Equip_Hammer",
                subtitle = "A natural-born cardboard killer. Alright, time for some blunt force trauma. Hammer. Clench your hand into a tight fist.",
                hintTitle = "EQUIP HAMMER",
                hintText = "Poke the BLUE button on your right forearm and clench a tight Fist.",
                emotion = BoltEmotion.Laugh,
                motion = TutorialMotion.FocusRightArm,
                requiredAction = TutorialAction.EquipHammerGesture,
                fallbackDuration = 5.5f
            },
            new TutorialStep
            {
                stepId = "11_Smash_Beaker",
                subtitle = "See that glass beaker? I never liked its smug shape. Smash it.",
                hintTitle = "SMASH THE GLASS BEAKER",
                hintText = "Keep a tight Fist and swing the Hammer down onto the glass beaker.",
                emotion = BoltEmotion.Angry,
                motion = TutorialMotion.PointAtBeaker,
                requiredAction = TutorialAction.SmashBeaker,
                fallbackDuration = 4.0f
            },
            new TutorialStep
            {
                stepId = "12_Equip_Blowtorch",
                subtitle = "Oh, yes. Highly therapeutic, isn't it? Finally, for when things get a little too cold in the facility, we have the Blowtorch. Form your hand into a pistol shape. Point your index finger forward and drop your thumb to ignite the pilot light.",
                hintTitle = "EQUIP BLOWTORCH",
                hintText = "Poke the ORANGE button on your right forearm and make an L-shape gesture.",
                emotion = BoltEmotion.Kind,
                motion = TutorialMotion.FocusRightArm,
                requiredAction = TutorialAction.EquipTorchGesture,
                fallbackDuration = 7.4f
            },
            new TutorialStep
            {
                stepId = "13_Melt_Padlock",
                subtitle = "Excellent thermal output. Now, see that heavy steel padlock on the table? Melt it down to slag.",
                hintTitle = "MELT THE STEEL PADLOCK",
                hintText = "Hold your lit Blowtorch flame on the padlock for 3 seconds.",
                emotion = BoltEmotion.Troll,
                motion = TutorialMotion.PointAtPadlock,
                requiredAction = TutorialAction.MeltPadlock,
                fallbackDuration = 4.5f
            },
            new TutorialStep
            {
                stepId = "14_Kit_Calibrated",
                subtitle = "Beautiful. Scissors, a blade, a heavy-duty hammer, and a portable plasma torch. Your \"DIY Post-Collider Survival Kit\" is fully calibrated.",
                emotion = BoltEmotion.Kind,
                motion = TutorialMotion.PullBack,
                fallbackDuration = 6.0f
            },
            new TutorialStep
            {
                stepId = "15_Room_Glitch",
                subtitle = "",
                emotion = BoltEmotion.Sad,
                motion = TutorialMotion.None,
                effect = TutorialEffect.RoomHorrorGlitch,
                fallbackDuration = 1.6f
            },
            new TutorialStep
            {
                stepId = "16_Power_Fluctuation",
                subtitle = "Oh, ignore that. Just... a minor power fluctuation.",
                emotion = BoltEmotion.Standard,
                motion = TutorialMotion.FloatCloserToFace,
                fallbackDuration = 3.5f
            },
            new TutorialStep
            {
                stepId = "17_Arm_Malfunction",
                subtitle = "Wait, what are you doing to your— [NO POWER]",
                emotion = BoltEmotion.Angry,
                motion = TutorialMotion.FloatCloserToFace,
                effect = TutorialEffect.ArmMalfunctionBlackout,
                fallbackDuration = 2.6f
            }
        };
    }
}
