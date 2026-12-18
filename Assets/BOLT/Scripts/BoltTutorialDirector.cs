using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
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
    public float postLineDelay = 0.75f;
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
    public BoltWristHoloWheel wristHoloWheel;
    public BoltFactoryAtmosphere factoryAtmosphere;
    public GameObject tutorialRoomRoot;

    [Header("Scene Props")]
    public ScissorsCuttable redCable;
    public KnifeCuttable cardboardBox;
    public HammerNail glassBeaker;
    public TorchBurnable steelPadlock;

    [Header("Instruction Prefabs (spawn when equip hint shows, destroy when tool is equipped)")]
    public GameObject scissorsInstructionPrefab;
    public GameObject knifeInstructionPrefab;
    public GameObject hammerInstructionPrefab;
    public GameObject torchInstructionPrefab;
    public float instructionDistance = 0.75f;
    public float instructionSide = 0.0f;
    public float instructionHeight = 0.05f;
    [Tooltip("Seconds the prefab stays after the tool is equipped.")]
    public float instructionDestroyDelay = 0.4f;
    [Tooltip("Tick if the prefab appears mirrored / seen from behind.")]
    public bool flipInstructionFacing = false;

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

    [Header("Workbench")]
    [Tooltip("Height of the table top above the surface the player stands on (meters). 0.95 suits working standing up.")]
    public float workbenchTopHeight = 0.95f;

    [Header("Elevator Ending")]
    public PlatformRide platformRide;
    public float elevatorAscentDuration = 5.5f;
    public float blackoutBeforeAscentDelay = 0.9f;
    public bool openBlackoutOnArrival = true;

    [Header("Interactive Extras & Bossfight")]
    public BoltBossFightController bossFight;
    public BoltFactoryQuestController factoryQuests;
    public BoltInteractiveDuck interactiveDuck;
    public AudioClip[] interruptVoiceClips;
    public bool enableInterruptReactions = true;
    public bool runFactoryQuestsOnArrival = false; // Mark's factory tasks are off: new tool tasks are being made by hand in the factory room
    public bool startBossFightAfterElevator = false;
    [Tooltip("Level 2: the boss fight waits until the player melts B.O.L.T.'s containment lock next to the cauldron")]
    public bool bossFightAfterContainmentMelted = true;
    public string containmentCauldronName = "Cauldron";
    public float containmentSideOffset = 0.35f;
    public float containmentGap = 0.3f;
    [Tooltip("The containment unit only appears once every level-2 task (knife cuts, cauldron melt) is done")]
    public bool containmentAfterAllTasks = true;
    [Tooltip("When the scrap in the cauldron is melted, the pipes in the cauldron sink and disappear")]
    public bool hideCauldronPipesOnMelt = true;

    [Header("Pacing")]
    public float introSettleDelay = 4.5f;
    public float postActionDelay = 0.85f;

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
    private Vector3 smoothedHammerVel;
    private float lastHammerFallbackHit = -10f;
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
    private ProstheticTool activeRequiredButtonTool = ProstheticTool.None;
    private GameObject activeInstruction;
    private ProstheticTool lastHighlightedButtonTool = (ProstheticTool)(-1);
    private int interruptCount;
    private int duckPokeCountDuringSpeech;
    private bool isBoltSpeaking;
    private float lastDuckGlanceTime = -10f;
    private Coroutine duckGlanceRoutine;
    private AudioClip fallbackAngryClip;
    private bool bossFightStarted;
    private Coroutine bossFightRoutine;

    private void Start()
    {
        ResolveReferences();
        NormalizeToolVisuals();
        CleanupVisualNoise();
        if (voiceSource != null)
        {
            voiceSource.volume = 1f;
            voiceSource.spatialBlend = 0.25f;
            voiceSource.minDistance = 2.5f;
            voiceSource.maxDistance = 20f;
        }
        SetupTutorialRoom();
        ConfigureStaticSubtitleMonitor();
        ArrangeWorkbenchForVR();

        if (steps.Count == 0)
            BuildDefaultScenario();
        SyncEquipStepHints();

        HookPropEvents();
        ResetAllProps();

        if (bolt != null && playerHead != null)
        {
            Vector3 startPos = GetPointInFront(1.45f, 0.12f, 0.16f);
            bolt.TeleportTo(startPos, playerHead.position);
            bolt.SetEmotion(BoltEmotion.Kind);
        }

        tutorialRoutine = StartCoroutine(RunTutorial());
    }

    private void OnDestroy()
    {
        activeRequiredButtonTool = ProstheticTool.None;
        RefreshForearmButtonHighlight(true);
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
        if (interactiveDuck != null) interactiveDuck.onDuckInteracted -= OnDuckInteracted;
        if (fallbackAngryClip != null) Destroy(fallbackAngryClip);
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
        if (kb != null &&
            (bossFight == null || !bossFight.IsActive) &&
            (factoryQuests == null || !factoryQuests.IsRunning))
        {
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.f9Key.wasPressedThisFrame)
                skipRequested = true;

            if (kb.f5Key.wasPressedThisFrame)
                RestartTutorial();
        }

        UpdateTorchFlameAudio();
        UpdateActiveOutlinePulse();
        CheckVrHammerFallback();
        if (activeRequiredButtonTool != ProstheticTool.None)
            RefreshForearmButtonHighlight(false);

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

        if (wristHoloWheel != null && wristHoloWheel.IsDesktopPreviewActive)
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
            smoothedHammerVel = Vector3.zero;
            return;
        }

        HandSide side = toolController.prostheticSide;
        bool hammerReady = toolController.currentTool == ProstheticTool.Hammer && gestureSystem.GetGesture(side) == HandGesture.Fist;
        if (!hammerReady)
        {
            hasPrevHammerPos = false;
            smoothedHammerVel = Vector3.zero;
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
                smoothedHammerVel = Vector3.zero;
                return;
            }
            if (frame.IsValid(HandJoint.Palm))
                probePos = frame.GetPosition(HandJoint.Palm);
            else if (frame.IsValid(HandJoint.Wrist))
                probePos = frame.GetPosition(HandJoint.Wrist);
            else
            {
                hasPrevHammerPos = false;
                smoothedHammerVel = Vector3.zero;
                return;
            }
        }
        else
        {
            hasPrevHammerPos = false;
            smoothedHammerVel = Vector3.zero;
            return;
        }

        if (hasPrevHammerPos && Time.deltaTime > 0f)
        {
            Vector3 rawVel = Vector3.ClampMagnitude((probePos - prevHammerPos) / Time.deltaTime, 8f);
            smoothedHammerVel = Vector3.Lerp(smoothedHammerVel, rawVel, 1f - Mathf.Exp(-14f * Time.deltaTime));
        }

        prevHammerPos = probePos;
        hasPrevHammerPos = true;

        Vector3 beakerTarget = glassBeaker.transform.position + Vector3.up * 0.1f;
        if (Time.time - lastHammerFallbackHit >= 0.35f &&
            Vector3.Distance(probePos, beakerTarget) <= 0.16f &&
            smoothedHammerVel.magnitude >= 0.75f)
        {
            Vector3 toBeaker = beakerTarget - probePos;
            float toward = toBeaker.sqrMagnitude > 1e-6f ? Vector3.Dot(smoothedHammerVel, toBeaker.normalized) : 0f;
            if (Mathf.Max(toward, -smoothedHammerVel.y) >= 0.45f)
            {
                lastHammerFallbackHit = Time.time;
                glassBeaker.Hit();
            }
        }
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

        if (wristHoloWheel == null)
            wristHoloWheel = FindAnyObjectByType<BoltWristHoloWheel>(FindObjectsInactive.Include);
        if (wristHoloWheel == null)
            wristHoloWheel = gameObject.AddComponent<BoltWristHoloWheel>();

        wristHoloWheel.toolController = toolController;
        wristHoloWheel.playerHead = playerHead;

        if (factoryAtmosphere == null)
            factoryAtmosphere = FindAnyObjectByType<BoltFactoryAtmosphere>(FindObjectsInactive.Include);
        if (factoryAtmosphere == null)
            factoryAtmosphere = gameObject.AddComponent<BoltFactoryAtmosphere>();

        if (bossFight == null)
            bossFight = FindAnyObjectByType<BoltBossFightController>(FindObjectsInactive.Include);
        if (bossFight == null)
            bossFight = gameObject.AddComponent<BoltBossFightController>();

        if (factoryQuests == null)
            factoryQuests = FindAnyObjectByType<BoltFactoryQuestController>(FindObjectsInactive.Include);
        if (factoryQuests == null)
            factoryQuests = gameObject.AddComponent<BoltFactoryQuestController>();

        if (interruptVoiceClips == null || interruptVoiceClips.Length == 0)
        {
            interruptVoiceClips = new AudioClip[]
            {
                Resources.Load<AudioClip>("Audio/Voice_L2/VO_Int_01_WasntFinished"),
                Resources.Load<AudioClip>("Audio/Voice_L2/VO_Int_02_Seriously"),
                Resources.Load<AudioClip>("Audio/Voice_L2/VO_Int_03_Speedrunner")
            };
        }

        BuildFallbackAngryClip();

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
            glassBeaker.minHitSpeed = Mathf.Max(glassBeaker.minHitSpeed, 0.75f);
        }
    }

    private void NormalizeToolVisuals()
    {
        if (toolController == null)
            return;

        NormalizeSingleToolVisual(toolController.hammerVisual, 0.28f, 0.36f);
        NormalizeSingleToolVisual(toolController.scissorsVisual, 0.24f, 0.38f);
        NormalizeSingleToolVisual(toolController.knifeVisual, 0.26f, 0.38f);
        NormalizeSingleToolVisual(toolController.torchVisual, 0.26f, 0.38f);
    }

    private void NormalizeSingleToolVisual(GameObject visual, float targetSize, float maxAllowedSize)
    {
        if (visual == null)
            return;

        RepairBrokenToolShaders(visual);

        Transform vt = visual.transform;
        Bounds localBounds = new Bounds();
        bool hasBounds = false;

        MeshFilter[] filters = visual.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < filters.Length; i++)
        {
            MeshFilter mf = filters[i];
            if (mf == null || mf.sharedMesh == null)
                continue;
            EncapsulateMeshBounds(vt, mf.transform, mf.sharedMesh.bounds, ref localBounds, ref hasBounds);
        }

        SkinnedMeshRenderer[] skins = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < skins.Length; i++)
        {
            SkinnedMeshRenderer smr = skins[i];
            if (smr == null || smr.sharedMesh == null)
                continue;
            EncapsulateMeshBounds(vt, smr.transform, smr.sharedMesh.bounds, ref localBounds, ref hasBounds);
        }

        if (!hasBounds)
            return;

        Vector3 absScale = new Vector3(Mathf.Abs(vt.localScale.x), Mathf.Abs(vt.localScale.y), Mathf.Abs(vt.localScale.z));
        Vector3 scaledSize = Vector3.Scale(localBounds.size, absScale);
        float maxDim = Mathf.Max(scaledSize.x, Mathf.Max(scaledSize.y, scaledSize.z));

        if (maxDim > maxAllowedSize && maxDim > 0.0001f)
        {
            float factor = targetSize / maxDim;
            vt.localScale *= factor;
            Vector3 scaledCenter = Vector3.Scale(localBounds.center, vt.localScale);
            if (scaledCenter.magnitude > 0.08f)
                vt.localPosition = toolController.toolOffset - (vt.localRotation * scaledCenter);
        }
    }

    private void RepairBrokenToolShaders(GameObject visual)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
            return;

        Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer rend = renderers[i];
            if (rend == null)
                continue;

            Material[] mats = rend.sharedMaterials;
            bool changed = false;
            for (int m = 0; m < mats.Length; m++)
            {
                Material mat = mats[m];
                bool broken = mat == null || mat.shader == null ||
                    string.Equals(mat.shader.name, "Hidden/InternalErrorShader", StringComparison.Ordinal) ||
                    string.Equals(mat.shader.name, "Standard", StringComparison.Ordinal);

                if (!broken)
                    continue;

                Color col = new Color(0.22f, 0.24f, 0.28f, 1f);
                if (mat != null && mat.HasProperty("_Color"))
                    col = mat.GetColor("_Color");
                else if (mat != null && mat.HasProperty("_BaseColor"))
                    col = mat.GetColor("_BaseColor");

                Material fixedMat = new Material(urpLit);
                fixedMat.SetColor("_BaseColor", col);
                fixedMat.SetFloat("_Metallic", 0.55f);
                fixedMat.SetFloat("_Smoothness", 0.50f);
                roomRuntimeMaterials.Add(fixedMat);
                mats[m] = fixedMat;
                changed = true;
            }
            if (changed)
                rend.sharedMaterials = mats;
        }
    }

    private static void EncapsulateMeshBounds(Transform visualRoot, Transform meshTransform, Bounds meshBounds, ref Bounds localBounds, ref bool hasBounds)
    {
        Vector3 c = meshBounds.center;
        Vector3 e = meshBounds.extents;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = new Vector3(
                c.x + ((i & 1) == 0 ? -e.x : e.x),
                c.y + ((i & 2) == 0 ? -e.y : e.y),
                c.z + ((i & 4) == 0 ? -e.z : e.z));
            Vector3 inVisual = visualRoot.InverseTransformPoint(meshTransform.TransformPoint(corner));
            if (!hasBounds)
            {
                localBounds = new Bounds(inVisual, Vector3.zero);
                hasBounds = true;
            }
            else
            {
                localBounds.Encapsulate(inVisual);
            }
        }
    }

    private void ConfigureStaticSubtitleMonitor()
    {
        GameObject monitor = GameObject.Find("BOLT_SubtitleMonitor");
        if (monitor == null)
            return;

        Vector3 pos = monitor.transform.position;
        pos.y = 1.86f;
        monitor.transform.position = pos;

        Transform bodyTr = monitor.transform.Find("Monitor_Body");
        if (bodyTr != null)
        {
            bodyTr.localPosition = new Vector3(0f, 0f, 0.035f);
            bodyTr.localScale = new Vector3(3.42f, 0.78f, 0.07f);
        }

        Transform topTrimTr = monitor.transform.Find("Monitor_TopTrim");
        if (topTrimTr != null)
        {
            topTrimTr.localPosition = new Vector3(0f, 0.402f, 0.025f);
            topTrimTr.localScale = new Vector3(3.44f, 0.024f, 0.085f);
        }

        Transform botTrimTr = monitor.transform.Find("Monitor_BottomTrim");
        if (botTrimTr != null)
        {
            botTrimTr.localPosition = new Vector3(0f, -0.402f, 0.025f);
            botTrimTr.localScale = new Vector3(3.44f, 0.024f, 0.085f);
        }

        Transform canvasTr = monitor.transform.Find("SubtitleMonitorCanvas");
        if (canvasTr != null)
        {
            RectTransform canvasRect = canvasTr.GetComponent<RectTransform>();
            if (canvasRect != null)
            {
                canvasRect.localPosition = new Vector3(0f, 0f, -0.006f);
                canvasRect.sizeDelta = new Vector2(960f, 210f);
                canvasRect.localScale = Vector3.one * 0.00345f;
            }
        }

        if (tutorialUI != null && tutorialUI.subtitleGroup != null && tutorialUI.subtitleGroup.transform.IsChildOf(monitor.transform))
        {
            if (tutorialUI.speakerText != null)
            {
                RectTransform spRect = tutorialUI.speakerText.rectTransform;
                spRect.anchoredPosition = new Vector2(0f, -12f);
                spRect.sizeDelta = new Vector2(900f, 42f);
                tutorialUI.speakerText.fontSize = 34f;
                tutorialUI.speakerText.fontStyle = FontStyles.Bold;
            }
            if (tutorialUI.subtitleText != null)
            {
                RectTransform txtRect = tutorialUI.subtitleText.rectTransform;
                txtRect.offsetMin = new Vector2(36f, 16f);
                txtRect.offsetMax = new Vector2(-36f, -58f);
                tutorialUI.subtitleText.enableAutoSizing = true;
                tutorialUI.subtitleText.fontSizeMin = 38f;
                tutorialUI.subtitleText.fontSizeMax = 64f;
                tutorialUI.subtitleText.fontStyle = FontStyles.Bold;
            }
        }
    }

    private void CleanupVisualNoise()
    {
        HandGestureDebugView[] debugViews = FindObjectsByType<HandGestureDebugView>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < debugViews.Length; i++)
        {
            HandGestureDebugView view = debugViews[i];
            if (view == null)
                continue;
            view.showMetrics = false;
            view.drawLeftHandSkeleton = false;
            view.drawRightHandSkeleton = false;
            view.enabled = false;
        }

        MonoBehaviour[] allBehaviours = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < allBehaviours.Length; i++)
        {
            MonoBehaviour mb = allBehaviours[i];
            if (mb == null)
                continue;
            if (string.Equals(mb.GetType().Name, "HandVisualizer", StringComparison.Ordinal))
            {
                Type t = mb.GetType();
                var drawProp = t.GetProperty("drawMeshes");
                if (drawProp != null && drawProp.CanWrite)
                    drawProp.SetValue(mb, false);
                var jointsProp = t.GetProperty("debugDrawJoints");
                if (jointsProp != null && jointsProp.CanWrite)
                    jointsProp.SetValue(mb, false);
                mb.enabled = false;
            }
        }

        if (playerHead != null)
        {
            Transform rigRoot = playerHead.root;
            MonoBehaviour[] rigBehaviours = rigRoot.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < rigBehaviours.Length; i++)
            {
                MonoBehaviour mb = rigBehaviours[i];
                if (mb == null)
                    continue;
                string typeName = mb.GetType().Name;
                if (typeName.IndexOf("LineVisual", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    typeName.IndexOf("CurveVisual", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    typeName.IndexOf("Reticle", StringComparison.OrdinalIgnoreCase) >= 0)
                    mb.enabled = false;
            }

            Transform[] rigTransforms = rigRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < rigTransforms.Length; i++)
            {
                Transform tr = rigTransforms[i];
                if (tr == null)
                    continue;
                if (tr.name.IndexOf("Reticle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    tr.name.IndexOf("Line Visual", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    tr.name.IndexOf("CurveVisual", StringComparison.OrdinalIgnoreCase) >= 0)
                    tr.gameObject.SetActive(false);
            }

            LineRenderer[] rigLines = rigRoot.GetComponentsInChildren<LineRenderer>(true);
            for (int i = 0; i < rigLines.Length; i++)
            {
                LineRenderer lr = rigLines[i];
                if (lr == null || lr.name.IndexOf("Scan", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                lr.enabled = false;
            }
        }
    }

    private void SyncEquipStepHints()
    {
        for (int i = 0; i < steps.Count; i++)
        {
            TutorialStep step = steps[i];
            if (step == null)
                continue;
            if (step.stepId == "06_Equip_Scissors")
                step.hintText = "Tap SCISSORS on forearm -> Peace sign";
            else if (step.stepId == "08_Equip_Knife")
                step.hintText = "Tap KNIFE on forearm -> Flat hand";
            else if (step.stepId == "10_Equip_Hammer")
                step.hintText = "Tap HAMMER on forearm -> Tight fist";
            else if (step.stepId == "12_Equip_Blowtorch")
                step.hintText = "Tap TORCH on forearm -> Pistol pose";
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

        GameObject oldFactory = GameObject.Find("RoomFactory1");
        GameObject factoryRoom = GameObject.Find("BOLT_FactoryRoom");
        Transform workbenchTr = redCable != null ? redCable.transform.parent : null;
        if (workbenchTr == null)
        {
            GameObject wbObj = GameObject.Find("TutorialWorkbench");
            if (wbObj != null)
                workbenchTr = wbObj.transform;
        }
        if (oldFactory != null)
        {
            foreach (Renderer r in oldFactory.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null)
                    continue;
                if (factoryRoom != null && r.transform.IsChildOf(factoryRoom.transform))
                    continue;
                if (workbenchTr != null && r.transform.IsChildOf(workbenchTr))
                    continue;
                r.enabled = false;
            }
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
                if (rend != null &&
                    rend.name.IndexOf("Observation_Glass", StringComparison.OrdinalIgnoreCase) < 0 &&
                    rend.name.IndexOf("Monitor_", StringComparison.OrdinalIgnoreCase) < 0)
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

        // Stand the table on the top face of the platform, not on its centre (the platform is a
        // 10 cm thick cube, so its centre is 5 cm below where the player stands)
        if (platformRide != null)
            anchorOrigin.y = GetSurfaceTopY(platformRide.transform);

        workbench.position = anchorOrigin + new Vector3(0.68f, 0f, 0f);

        float top = Mathf.Max(0.5f, workbenchTopHeight);
        Transform labTable = workbench.Find("LabTable");
        if (labTable != null)
        {
            labTable.localPosition = new Vector3(0f, top * 0.5f, 0f);
            labTable.localScale = new Vector3(0.52f, top, 1.56f);

            Renderer tableRend = labTable.GetComponent<Renderer>();
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (tableRend != null && urpLit != null &&
                (tableRend.sharedMaterial == null || tableRend.sharedMaterial.name.IndexOf("TableSurface", StringComparison.OrdinalIgnoreCase) < 0))
            {
                tableRend.sharedMaterial = CreateRoomMaterial(urpLit, new Color(0.16f, 0.18f, 0.22f), 0.45f, 0.55f, Color.black, false);
            }
        }

        if (redCable != null)
            redCable.transform.localPosition = new Vector3(-0.08f, top, 0.54f);
        if (cardboardBox != null)
            cardboardBox.transform.localPosition = new Vector3(-0.04f, top, 0.16f);
        if (glassBeaker != null)
            glassBeaker.transform.localPosition = new Vector3(-0.04f, top, -0.18f);
        if (steelPadlock != null)
            steelPadlock.transform.localPosition = new Vector3(-0.08f, top, -0.50f);

        if (interactiveDuck == null)
            interactiveDuck = BoltInteractiveDuck.SpawnOnWorkbench(workbench, toolController, gestureSystem, playerHead);
        if (interactiveDuck != null && interactiveDuck.transform.parent == workbench)
        {
            Vector3 duckPos = interactiveDuck.transform.localPosition;
            duckPos.y = top;
            interactiveDuck.transform.localPosition = duckPos;
        }
        if (interactiveDuck != null)
        {
            interactiveDuck.onDuckInteracted -= OnDuckInteracted;
            interactiveDuck.onDuckInteracted += OnDuckInteracted;
        }
    }

    // World height of the top face of a floor-like object (its collider, else its renderer).
    // Falls back to the transform's own position when it has neither.
    public static float GetSurfaceTopY(Transform surface)
    {
        if (surface == null)
            return 0f;

        Collider col = surface.GetComponent<Collider>();
        if (col != null && col.enabled)
            return col.bounds.max.y;

        Renderer rend = surface.GetComponent<Renderer>();
        if (rend != null)
            return rend.bounds.max.y;

        return surface.position.y;
    }

    private void BuildFallbackAngryClip()
    {
        if (fallbackAngryClip != null)
            return;

        int sr = 22050;
        float dur = 0.42f;
        int len = Mathf.CeilToInt(sr * dur);
        float[] data = new float[len];
        float phase = 0f;
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / len;
            float env = Mathf.Sin(t * Mathf.PI);
            float f = Mathf.Lerp(540f, 180f, t) + Mathf.Sin(t * 75f) * 85f;
            phase += 2f * Mathf.PI * f / sr;
            data[i] = Mathf.Clamp(Mathf.Sin(phase) * 2.1f, -0.8f, 0.8f) * env * 0.42f;
        }
        fallbackAngryClip = AudioClip.Create("BoltAngryBuzz", len, 1, sr, false);
        fallbackAngryClip.SetData(data, 0);
    }

    private void OnDuckInteracted(string kind)
    {
        if (!isBoltSpeaking || bolt == null || interactiveDuck == null)
            return;

        duckPokeCountDuringSpeech++;
        if (duckPokeCountDuringSpeech < 2 || Time.time - lastDuckGlanceTime < 3.2f)
            return;

        lastDuckGlanceTime = Time.time;
        if (duckGlanceRoutine != null)
            StopCoroutine(duckGlanceRoutine);
        duckGlanceRoutine = StartCoroutine(DuckGlanceRoutine());
    }

    private IEnumerator DuckGlanceRoutine()
    {
        Transform prevLook = activeLookTarget;
        if (interactiveDuck != null)
            activeLookTarget = interactiveDuck.transform;
        if (bolt != null)
            bolt.SetEmotion(duckPokeCountDuringSpeech % 4 == 0 ? BoltEmotion.Sad : BoltEmotion.Troll);
        yield return new WaitForSeconds(1.6f);
        activeLookTarget = prevLook != null ? prevLook : playerHead;
        duckGlanceRoutine = null;
    }

    private IEnumerator PlayInterruptReactionRoutine()
    {
        interruptCount++;
        if (bolt != null)
        {
            bolt.SetEmotion(BoltEmotion.Angry);
            bolt.FlyTo(GetPointInFront(0.86f, 0f, 0.08f), playerHead);
        }

        string line;
        if (interruptCount == 1)
            line = "Hey! I wasn't finished talking!";
        else if (interruptCount == 2)
            line = "Seriously?! Let me finish my sentence!";
        else
            line = "Fine! Do everything yourself, speedrunner!";

        if (tutorialUI != null)
            tutorialUI.ShowSubtitle("B.O.L.T.", line);

        AudioClip clip = null;
        if (interruptVoiceClips != null && interruptVoiceClips.Length > 0)
            clip = interruptVoiceClips[(interruptCount - 1) % interruptVoiceClips.Length];
        if (clip == null)
            clip = fallbackAngryClip != null ? fallbackAngryClip : (effects != null ? effects.glitchScreechClip : null);

        if (voiceSource != null && clip != null)
        {
            voiceSource.clip = clip;
            voiceSource.Play();
        }

        float wait = clip != null && clip.length > 0.8f ? Mathf.Min(clip.length + 0.35f, 2.6f) : 1.75f;
        float t = 0f;
        while (t < wait)
        {
            if (skipRequested)
            {
                skipRequested = false;
                if (voiceSource != null && voiceSource.isPlaying)
                    voiceSource.Stop();
                break;
            }
            t += Time.deltaTime;
            yield return null;
        }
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

    private GameObject GetInstructionPrefab(TutorialAction action)
    {
        if (action == TutorialAction.EquipScissorsGesture) return scissorsInstructionPrefab;
        if (action == TutorialAction.EquipKnifeGesture) return knifeInstructionPrefab;
        if (action == TutorialAction.EquipHammerGesture) return hammerInstructionPrefab;
        if (action == TutorialAction.EquipTorchGesture) return torchInstructionPrefab;
        return null;
    }

    private void SpawnInstruction(TutorialAction action)
    {
        DespawnInstruction(true);

        GameObject prefab = GetInstructionPrefab(action);
        if (prefab == null)
            return;

        Vector3 pos = GetPointInFront(instructionDistance, instructionSide, instructionHeight);
        Vector3 away = playerHead != null ? pos - playerHead.position : Vector3.forward;
        away.y = 0f;
        if (away.sqrMagnitude < 0.0001f)
            away = Vector3.forward;
        if (flipInstructionFacing)
            away = -away;

        activeInstruction = Instantiate(prefab, pos, Quaternion.LookRotation(away.normalized, Vector3.up));
        activeInstruction.SetActive(true);
    }

    private void DespawnInstruction(bool immediate = false)
    {
        if (activeInstruction == null)
            return;

        Destroy(activeInstruction, immediate ? 0f : instructionDestroyDelay);
        activeInstruction = null;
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

    private static ProstheticTool GetRequiredButtonTool(TutorialAction action)
    {
        if (action == TutorialAction.EquipScissorsGesture)
            return ProstheticTool.Scissors;
        if (action == TutorialAction.EquipKnifeGesture)
            return ProstheticTool.Knife;
        if (action == TutorialAction.EquipHammerGesture)
            return ProstheticTool.Hammer;
        if (action == TutorialAction.EquipTorchGesture)
            return ProstheticTool.Torch;
        return ProstheticTool.None;
    }

    private void RefreshForearmButtonHighlight(bool force)
    {
        ProstheticTool desired = activeRequiredButtonTool;
        if (desired != ProstheticTool.None && toolController != null && toolController.currentTool == desired)
            desired = ProstheticTool.None;

        if (!force && desired == lastHighlightedButtonTool)
            return;

        lastHighlightedButtonTool = desired;
        if (wristHoloWheel != null)
            wristHoloWheel.SetHighlightedTool(desired);

        ForearmButton[] buttons = FindObjectsByType<ForearmButton>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < buttons.Length; i++)
        {
            if (buttons[i] != null)
                buttons[i].isHighlighted = desired != ProstheticTool.None && buttons[i].toolToSelect == desired;
        }
    }

    private void OnToolChanged(ProstheticTool tool)
    {
        RefreshForearmButtonHighlight(true);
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
        yield return null;
        CleanupVisualNoise();

        float settleTimer = 0f;
        while (settleTimer < introSettleDelay)
        {
            if (skipRequested)
            {
                skipRequested = false;
                break;
            }
            settleTimer += Time.deltaTime;
            yield return null;
        }

        for (int i = 0; i < steps.Count; i++)
        {
            TutorialStep step = steps[i];
            skipRequested = false;

            activeRequiredButtonTool = GetRequiredButtonTool(step.requiredAction);
            RefreshForearmButtonHighlight(true);

            if (bolt != null)
                bolt.SetEmotion(step.emotion);

            ApplyStepMotion(step.motion);

            float clipWait = step.voiceClip != null
                ? step.voiceClip.length + step.postLineDelay
                : step.fallbackDuration;

            ApplyStepEffect(step.effect, clipWait);

            if (tutorialUI != null)
                tutorialUI.ShowSubtitle("B.O.L.T.", step.subtitle);

            bool hasAction = step.requiredAction != TutorialAction.None && step.effect != TutorialEffect.ArmMalfunctionBlackout;
            bool alreadyMetAtStart = hasAction && IsActionMet(step.requiredAction);
            bool interruptedEarly = false;

            if (hasAction)
            {
                activeAction = step.requiredAction;
                hasShownEquippedHint = false;
                ActivatePropForAction(activeAction);
                SpawnInstruction(activeAction);
                if (tutorialUI != null)
                    tutorialUI.ShowHint(step.hintTitle, step.hintText);
            }

            if (voiceSource != null && step.voiceClip != null)
            {
                voiceSource.clip = step.voiceClip;
                voiceSource.Play();
            }

            isBoltSpeaking = true;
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

                if (hasAction)
                {
                    UpdateEquipStepDynamicHint(step.requiredAction);
                    if (enableInterruptReactions &&
                        !alreadyMetAtStart &&
                        step.requiredAction != TutorialAction.RaiseRightArm &&
                        timer >= 0.45f &&
                        timer < clipWait - 0.55f &&
                        IsActionMet(step.requiredAction))
                    {
                        interruptedEarly = true;
                        if (voiceSource != null && voiceSource.isPlaying)
                            voiceSource.Stop();
                        break;
                    }
                }

                timer += Time.deltaTime;
                yield return null;
            }
            isBoltSpeaking = false;

            if (interruptedEarly)
                yield return StartCoroutine(PlayInterruptReactionRoutine());

            if (step.effect == TutorialEffect.ArmMalfunctionBlackout)
            {
                yield return StartCoroutine(ElevatorAscentEndingRoutine());
                yield break;
            }

            if (hasAction)
            {
                if (tutorialUI != null && !interruptedEarly)
                    tutorialUI.HideSubtitle();

                nextRoamStepTime = Time.time + 3.5f;

                while (!interruptedEarly && !IsActionMet(step.requiredAction))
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
                DespawnInstruction();
                ActivatePropForAction(TutorialAction.None);
                activeRequiredButtonTool = ProstheticTool.None;
                RefreshForearmButtonHighlight(true);

                if (effects != null)
                    effects.PlayStepDone();

                if (tutorialUI != null)
                    tutorialUI.ShowHintComplete(step.hintTitle);

                yield return new WaitForSeconds(postActionDelay);
            }
        }

        activeRequiredButtonTool = ProstheticTool.None;
        RefreshForearmButtonHighlight(true);

        if (tutorialUI != null)
            tutorialUI.HideSubtitle();
    }

    private void UpdateEquipStepDynamicHint(TutorialAction action)
    {
        if (hasShownEquippedHint || toolController == null || tutorialUI == null)
            return;

        string equippedMessage = null;
        if (action == TutorialAction.EquipScissorsGesture && toolController.currentTool == ProstheticTool.Scissors)
            equippedMessage = "Scissors ready -> hold Peace sign";
        else if (action == TutorialAction.EquipKnifeGesture && toolController.currentTool == ProstheticTool.Knife)
            equippedMessage = "Knife ready -> hold hand flat";
        else if (action == TutorialAction.EquipHammerGesture && toolController.currentTool == ProstheticTool.Hammer)
            equippedMessage = "Hammer ready -> clench tight fist";
        else if (action == TutorialAction.EquipTorchGesture && toolController.currentTool == ProstheticTool.Torch)
            equippedMessage = "Blowtorch ready -> point index, drop thumb";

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
        activeRequiredButtonTool = ProstheticTool.None;
        RefreshForearmButtonHighlight(true);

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
        HideHands.Set(true);

        yield return new WaitForSeconds(blackoutBeforeAscentDelay);

        if (tutorialUI != null)
            tutorialUI.SetBlackoutMessage("[ NO POWER ]\nEMERGENCY ELEVATOR ENGAGED");
        if (effects != null)
            effects.StartElevatorRide();

        if (platformRide != null)
        {
            Vector3 startPos = platformRide.transform.position;
            Vector3 targetPos;
            if (platformRide.stops != null && platformRide.stops.Length > 2 && platformRide.stops[2] != null)
                targetPos = platformRide.stops[2].position;
            else if (platformRide.stops != null && platformRide.stops.Length > 1 && platformRide.stops[1] != null)
                targetPos = platformRide.stops[1].position;
            else
                targetPos = startPos + Vector3.up * 34.69f;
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
        HideHands.Set(false);

        if (openBlackoutOnArrival)
        {
            if (effects != null)
                effects.RestoreAfterElevator();
            if (factoryAtmosphere != null)
                factoryAtmosphere.ActivateForFactory(GameObject.Find("BOLT_FactoryRoom"));
            if (tutorialUI != null)
            {
                tutorialUI.SetBlackout(false);
                tutorialUI.HideSubtitle();
            }
            if (bolt != null)
            {
                bolt.SetEmotion(BoltEmotion.Standard);
                if (playerHead != null)
                    bolt.TeleportTo(GetPointInFront(1.25f, 0.1f, 0.15f), playerHead.position);
            }

            if (hideCauldronPipesOnMelt)
                HookCauldronPipes();

            if (runFactoryQuestsOnArrival && factoryQuests != null)
            {
                yield return new WaitForSeconds(2.5f);
                Transform platRoot = platformRide != null ? platformRide.transform : null;
                yield return StartCoroutine(factoryQuests.RunFactoryQuests(
                    bolt,
                    tutorialUI,
                    effects,
                    toolController,
                    gestureSystem,
                    wristHoloWheel,
                    playerHead,
                    platRoot,
                    TriggerBossFight));
            }
            else if (startBossFightAfterElevator && bossFight != null)
            {
                yield return new WaitForSeconds(2.5f);
                if (bossFightAfterContainmentMelted)
                    yield return StartCoroutine(WaitForContainmentLockMelted());
                TriggerBossFight();
            }
        }
    }

    // Waits until every task object on the factory level is done: knife cuts, scissors cuts and torch melts.
    // Task objects are the ones roughly at the cauldron's height (level 1 tutorial props are far below).
    private class LevelTask
    {
        public string label;
        public GameObject go;
        public Func<bool> isDone;
    }

    private IEnumerator WaitForLevelTwoTasks(float levelY)
    {
        var tasks = new List<LevelTask>();
        const float range = 4f;
        foreach (KnifeCuttable k in FindObjectsByType<KnifeCuttable>(FindObjectsSortMode.None))
            if (IsLevelTask(k, levelY, range) && !k.IsCut)
            { KnifeCuttable c = k; tasks.Add(new LevelTask { label = "Cut " + PrettyTaskName(c.name), go = c.gameObject, isDone = () => c == null || c.IsCut }); }
        foreach (ScissorsCuttable sc in FindObjectsByType<ScissorsCuttable>(FindObjectsSortMode.None))
            if (IsLevelTask(sc, levelY, range) && !sc.IsCut)
            { ScissorsCuttable c = sc; tasks.Add(new LevelTask { label = "Snip " + PrettyTaskName(c.name), go = c.gameObject, isDone = () => c == null || c.IsCut }); }
        foreach (TorchBurnable tb in FindObjectsByType<TorchBurnable>(FindObjectsSortMode.None))
            if (IsLevelTask(tb, levelY, range) && !tb.IsBurned && tb.GetComponentInParent<BoltContainmentUnit>() == null)
            { TorchBurnable c = tb; tasks.Add(new LevelTask { label = "Melt " + PrettyTaskName(c.name), go = c.gameObject, isDone = () => c == null || c.IsBurned }); }

        int total = tasks.Count;
        var names = new List<string>();
        foreach (LevelTask t in tasks) names.Add(t.label);
        Debug.Log("[BOLT] Level 2 tasks before the containment unit appears (" + total + "): " + string.Join(", ", names));
        if (total == 0)
            yield break;

        skipRequested = false;
        string shownBody = null;
        while (true)
        {
            if (skipRequested)
            {
                // Enter / F9 in the editor: skip the remaining level 2 tasks
                skipRequested = false;
                Debug.Log("[BOLT] Level 2 tasks skipped");
                break;
            }

            int finished = 0;
            var left = new List<string>();
            foreach (LevelTask t in tasks)
            {
                if (t.isDone()) { finished++; continue; }
                left.Add(t.label);
                // Keep the remaining tasks highlighted so the player can find them
                Outline ol = t.go != null ? t.go.GetComponent<Outline>() : null;
                if (ol != null && !ol.enabled) ol.enabled = true;
            }
            if (finished >= total)
                break;

            string body = "Done " + finished + " / " + total + "\nLeft: " + string.Join(", ", left);
            if (body != shownBody && tutorialUI != null)
            {
                shownBody = body;
                tutorialUI.ShowHint("FACTORY TASKS", body);
            }
            yield return new WaitForSeconds(0.25f);
        }
        if (tutorialUI != null)
            tutorialUI.ShowHintComplete("FACTORY TASKS DONE");
        yield return new WaitForSeconds(1.2f);
    }

    private static string PrettyTaskName(string n)
    {
        n = System.Text.RegularExpressions.Regex.Replace(n, @"\s*\(\d+\)", "");
        n = n.Replace("ScissorsInteractible", "").Replace("Interactible", "").Replace(" End", "").Trim();
        return n.Length > 0 ? n : "object";
    }

    // A level-2 task: at the cauldron's height (level 1 tutorial props are far below) and something the player can hit
    private static bool IsLevelTask(Component c, float levelY, float range)
    {
        if (c == null || !c.gameObject.activeInHierarchy)
            return false;
        if (Mathf.Abs(c.transform.position.y - levelY) >= range)
            return false;
        foreach (Collider col in c.GetComponentsInChildren<Collider>())
            if (col.enabled)
                return true;
        return false;
    }

    // The scrap in the cauldron (TorchBurnable) melts: the pipes sticking out of the cauldron sink in and disappear.
    private bool cauldronPipesHooked;

    private void HookCauldronPipes()
    {
        if (cauldronPipesHooked)
            return;
        GameObject cauldron = GameObject.Find(containmentCauldronName);
        if (cauldron == null)
            return;
        TorchBurnable scrap = cauldron.GetComponentInChildren<TorchBurnable>();
        if (scrap == null || scrap.IsBurned)
            return;

        Bounds cb = GetRendererBounds(cauldron.transform);
        var pipes = new List<Transform>();
        foreach (Renderer rend in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            Transform pipe = FindPipeRoot(rend.transform);
            if (pipe == null || pipes.Contains(pipe) || pipe.IsChildOf(cauldron.transform))
                continue;
            Vector3 c = rend.bounds.center;
            Vector2 flat = new Vector2(c.x - cb.center.x, c.z - cb.center.z);
            float radius = Mathf.Max(cb.extents.x, cb.extents.z) + 0.15f;
            if (flat.magnitude <= radius && c.y >= cb.min.y - 0.1f && c.y <= cb.max.y + 1.2f)
                pipes.Add(pipe);
        }
        if (pipes.Count == 0)
            return;

        cauldronPipesHooked = true;
        float sinkTo = cb.min.y;
        scrap.onBurn.AddListener(() => StartCoroutine(SinkPipesRoutine(pipes, sinkTo)));
    }

    // The highest ancestor whose name contains "Pipe" (pipe prefabs have several mesh children)
    private static Transform FindPipeRoot(Transform t)
    {
        Transform found = null;
        for (Transform x = t; x != null; x = x.parent)
            if (x.name.IndexOf("Pipe", StringComparison.OrdinalIgnoreCase) >= 0 && x.name != "PipesF")
                found = x;
        return found;
    }

    private static Bounds GetRendererBounds(Transform t)
    {
        Renderer[] rends = t.GetComponentsInChildren<Renderer>(false);
        if (rends.Length == 0) return new Bounds(t.position, Vector3.one * 0.6f);
        Bounds b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
        return b;
    }

    private IEnumerator SinkPipesRoutine(List<Transform> pipes, float sinkToY)
    {
        var startPos = new List<Vector3>();
        var startScale = new List<Vector3>();
        foreach (Transform p in pipes)
        {
            startPos.Add(p != null ? p.position : Vector3.zero);
            startScale.Add(p != null ? p.localScale : Vector3.one);
            if (p != null)
                foreach (Collider col in p.GetComponentsInChildren<Collider>())
                    col.enabled = false;
        }

        const float duration = 1.4f;
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / duration);
            for (int i = 0; i < pipes.Count; i++)
            {
                if (pipes[i] == null) continue;
                Vector3 target = new Vector3(startPos[i].x, Mathf.Min(startPos[i].y, sinkToY), startPos[i].z);
                pipes[i].position = Vector3.Lerp(startPos[i], target, k) + UnityEngine.Random.insideUnitSphere * 0.003f;
                pipes[i].localScale = Vector3.Lerp(startScale[i], startScale[i] * 0.35f, k);
            }
            yield return null;
        }
        foreach (Transform p in pipes)
            if (p != null) p.gameObject.SetActive(false);
    }

    // Builds B.O.L.T.'s containment unit next to the cauldron and waits until its lock is melted with the blowtorch.
    // If there is no cauldron in the scene, returns at once (the boss fight then starts as before).
    private IEnumerator WaitForContainmentLockMelted()
    {
        GameObject cauldron = GameObject.Find(containmentCauldronName);
        if (cauldron == null)
        {
            Debug.LogWarning("[BOLT] Cauldron '" + containmentCauldronName + "' not found: boss fight starts without the containment lock.");
            yield break;
        }

        if (hideCauldronPipesOnMelt)
            HookCauldronPipes();

        if (containmentAfterAllTasks)
            yield return StartCoroutine(WaitForLevelTwoTasks(cauldron.transform.position.y));

        BoltContainmentUnit unit = FindAnyObjectByType<BoltContainmentUnit>();
        if (unit == null)
        {
            unit = BoltContainmentUnit.BuildNextTo(
                cauldron.transform,
                playerHead,
                bolt != null ? bolt.transform : null,
                containmentSideOffset,
                containmentGap);
            if (unit != null)
            {
                unit.PlayAppear(1.6f);
                if (effects != null)
                    effects.PlayStepDone();
                if (tutorialUI != null)
                    tutorialUI.ShowHint("ALL TASKS DONE", "Something is rising next to the cauldron...");
                yield return new WaitForSeconds(1.8f);
            }
        }

        TorchBurnable lockBurnable = unit != null ? unit.Lock : null;
        if (lockBurnable == null)
            yield break;

        if (!lockBurnable.IsBurned)
        {
            bool melted = false;
            UnityEngine.Events.UnityAction onMelt = () => melted = true;
            lockBurnable.onBurn.AddListener(onMelt);

            Collider lockCol = lockBurnable.GetComponent<Collider>();
            if (lockCol != null) lockCol.enabled = true;
            Outline lockOutline = lockBurnable.GetComponent<Outline>();
            if (lockOutline != null) lockOutline.enabled = true;

            if (tutorialUI != null)
                tutorialUI.ShowHint("B.O.L.T. CONTAINMENT", "Tap ORANGE -> Melt the containment lock by the cauldron");

            while (!melted && !lockBurnable.IsBurned)
                yield return null;

            lockBurnable.onBurn.RemoveListener(onMelt);
            if (lockOutline != null) lockOutline.enabled = false;
            if (tutorialUI != null)
                tutorialUI.ShowHintComplete("CONTAINMENT BREACHED");
        }

        // Short breach moment before the fight: BOLT is free and angry
        if (bolt != null)
            bolt.SetEmotion(BoltEmotion.Angry);
        if (effects != null)
            effects.PlayRoomGlitch(bolt, 1.2f);
        yield return new WaitForSeconds(1.6f);
        if (tutorialUI != null)
            tutorialUI.HideHint();
    }

    public void TriggerBossFight()
    {
        if (bossFightStarted || bossFight == null || bossFight.IsActive)
            return;

        bossFightStarted = true;
        if (tutorialUI != null)
            tutorialUI.HideSubtitle();
        activeLookTarget = playerHead;
        bossFightRoutine = StartCoroutine(RunBossFightRoutine());
    }

    private IEnumerator RunBossFightRoutine()
    {
        if (bossFight == null)
            yield break;

        yield return StartCoroutine(bossFight.RunBossFight(
            bolt,
            tutorialUI,
            effects,
            toolController,
            gestureSystem,
            wristHoloWheel,
            playerHead,
            interruptCount));
    }

    public void BuildDefaultScenario()
    {
        steps = new List<TutorialStep>
        {
            new TutorialStep
            {
                stepId = "01_WakeUp_Scan",
                subtitle = "I am B.O.L.T. — visual sensors nominal?",
                emotion = BoltEmotion.Kind,
                motion = TutorialMotion.FloatCloserToFace,
                effect = TutorialEffect.FaceScanLaser,
                fallbackDuration = 6.2f
            },
            new TutorialStep
            {
                stepId = "02_Welcome_Annex",
                subtitle = "Welcome to the Rehabilitation Annex.",
                emotion = BoltEmotion.Laugh,
                motion = TutorialMotion.Roam,
                fallbackDuration = 6.0f
            },
            new TutorialStep
            {
                stepId = "03_Recap_Collider",
                subtitle = "Yesterday: Hadron Collider incident.",
                emotion = BoltEmotion.Troll,
                motion = TutorialMotion.PullBack,
                fallbackDuration = 7.2f
            },
            new TutorialStep
            {
                stepId = "04_Lift_Right_Arm",
                subtitle = "New mechanical arm installed. Lift it up.",
                hintTitle = "RAISE RIGHT ARM",
                hintText = "Lift your right arm up",
                emotion = BoltEmotion.Standard,
                motion = TutorialMotion.FocusRightArm,
                requiredAction = TutorialAction.RaiseRightArm,
                fallbackDuration = 8.0f
            },
            new TutorialStep
            {
                stepId = "05_Arm_Spotlight",
                subtitle = "Let's calibrate your basic toolset.",
                emotion = BoltEmotion.Kind,
                motion = TutorialMotion.FocusRightArm,
                effect = TutorialEffect.ArmSpotlightOn,
                fallbackDuration = 6.5f
            },
            new TutorialStep
            {
                stepId = "06_Equip_Scissors",
                subtitle = "Scissors: separate index and middle fingers.",
                hintTitle = "EQUIP SCISSORS",
                hintText = "Tap SCISSORS on forearm -> Peace sign",
                emotion = BoltEmotion.Standard,
                motion = TutorialMotion.FocusRightArm,
                effect = TutorialEffect.ArmSpotlightOff,
                requiredAction = TutorialAction.EquipScissorsGesture,
                fallbackDuration = 5.2f
            },
            new TutorialStep
            {
                stepId = "07_Cut_Red_Cable",
                subtitle = "Cut the red cable on the table.",
                hintTitle = "CUT RED CABLE",
                hintText = "Snip red cable 3 times",
                emotion = BoltEmotion.Kind,
                motion = TutorialMotion.PointAtCable,
                requiredAction = TutorialAction.CutCable,
                fallbackDuration = 4.8f
            },
            new TutorialStep
            {
                stepId = "08_Equip_Knife",
                subtitle = "Knife: hold your hand completely flat.",
                hintTitle = "EQUIP KNIFE",
                hintText = "Tap KNIFE on forearm -> Flat hand",
                emotion = BoltEmotion.Troll,
                motion = TutorialMotion.FocusRightArm,
                requiredAction = TutorialAction.EquipKnifeGesture,
                fallbackDuration = 7.0f
            },
            new TutorialStep
            {
                stepId = "09_Slice_Box",
                subtitle = "Slice open the cardboard box.",
                hintTitle = "SLICE BOX",
                hintText = "Hold blade on box (2s)",
                emotion = BoltEmotion.Troll,
                motion = TutorialMotion.PointAtBox,
                requiredAction = TutorialAction.SliceBox,
                fallbackDuration = 4.2f
            },
            new TutorialStep
            {
                stepId = "10_Equip_Hammer",
                subtitle = "Hammer: clench a tight fist.",
                hintTitle = "EQUIP HAMMER",
                hintText = "Tap HAMMER on forearm -> Tight fist",
                emotion = BoltEmotion.Laugh,
                motion = TutorialMotion.FocusRightArm,
                requiredAction = TutorialAction.EquipHammerGesture,
                fallbackDuration = 5.5f
            },
            new TutorialStep
            {
                stepId = "11_Smash_Beaker",
                subtitle = "Smash the glass beaker.",
                hintTitle = "SMASH BEAKER",
                hintText = "Swing fist onto glass beaker",
                emotion = BoltEmotion.Angry,
                motion = TutorialMotion.PointAtBeaker,
                requiredAction = TutorialAction.SmashBeaker,
                fallbackDuration = 4.0f
            },
            new TutorialStep
            {
                stepId = "12_Equip_Blowtorch",
                subtitle = "Blowtorch: point index, drop thumb.",
                hintTitle = "EQUIP BLOWTORCH",
                hintText = "Tap TORCH on forearm -> Pistol pose",
                emotion = BoltEmotion.Kind,
                motion = TutorialMotion.FocusRightArm,
                requiredAction = TutorialAction.EquipTorchGesture,
                fallbackDuration = 7.4f
            },
            new TutorialStep
            {
                stepId = "13_Melt_Padlock",
                subtitle = "Melt the heavy steel padlock.",
                hintTitle = "MELT PADLOCK",
                hintText = "Hold flame on padlock (3s)",
                emotion = BoltEmotion.Troll,
                motion = TutorialMotion.PointAtPadlock,
                requiredAction = TutorialAction.MeltPadlock,
                fallbackDuration = 4.5f
            },
            new TutorialStep
            {
                stepId = "14_Kit_Calibrated",
                subtitle = "All four tools calibrated.",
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
                subtitle = "Just a minor power fluctuation.",
                emotion = BoltEmotion.Standard,
                motion = TutorialMotion.FloatCloserToFace,
                fallbackDuration = 3.5f
            },
            new TutorialStep
            {
                stepId = "17_Arm_Malfunction",
                subtitle = "Wait — [NO POWER]",
                emotion = BoltEmotion.Angry,
                motion = TutorialMotion.FloatCloserToFace,
                effect = TutorialEffect.ArmMalfunctionBlackout,
                fallbackDuration = 2.6f
            }
        };
    }
}
