using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using VRPrototype;

public class BoltFactoryQuestController : MonoBehaviour
{
    public bool IsRunning { get; private set; }

    [Header("Station")]
    [Tooltip("Height of the station's table top above the surface the player stands on (meters)")]
    public float stationTopHeight = 0.95f;

    [Header("B.O.L.T. containment at the cauldron")]
    [Tooltip("Task 3 melts the lock of BOLT's containment unit, built next to the cauldron, instead of a lock on the table")]
    public bool containmentAtCauldron = true;
    [Tooltip("Name of the cauldron object in the scene")]
    public string cauldronObjectName = "Cauldron";
    [Tooltip("Sideways shift of the unit from the cauldron, as seen by the player (meters)")]
    public float containmentSideOffset = 0.35f;
    [Tooltip("Gap between the cauldron's edge and the unit, towards the player (meters)")]
    public float containmentGap = 0.3f;

    [Header("Optional Scene Overrides")]
    public ScissorsCuttable customCable;
    public KnifeCuttable customCrate;
    public TorchBurnable customOverrideLock;
    public AudioSource questAudioSource;
    public AudioClip breachAlarmClip;
    public AudioClip propCompleteClip;
    public AudioClip welcomeVoiceClip;
    public AudioClip breachVoiceClip;

    public UnityEvent onAmbushTriggered = new UnityEvent();

    private readonly List<Material> runtimeMaterials = new List<Material>();
    private readonly List<AudioClip> synthClips = new List<AudioClip>();

    private GameObject stationRoot;
    private GameObject cableIntactObj;
    private GameObject cableCutObj;
    private GameObject crateIntactObj;
    private GameObject crateOpenObj;
    private GameObject lockIntactObj;
    private GameObject lockSlagObj;

    private ScissorsCuttable activeCable;
    private KnifeCuttable activeCrate;
    private TorchBurnable activeLock;
    private BoltContainmentUnit containmentUnit;
    private BoltController cachedBolt;

    private bool cableDone;
    private bool crateDone;
    private bool lockDone;
    private bool skipStepRequested;

    private int activeTaskStage;
    private BoltTutorialUI cachedUI;
    private ScissorsTool scissorsTool;
    private KnifeTool knifeTool;
    private TorchTool torchTool;
    private AudioClip synthAlarmClip;
    private AudioClip synthDoneClip;

    private void Awake()
    {
        EnsureAudio();
    }

    private void OnDestroy()
    {
        UnhookToolProgress();
        CleanupStation();

        for (int i = 0; i < runtimeMaterials.Count; i++)
        {
            if (runtimeMaterials[i] != null)
                Destroy(runtimeMaterials[i]);
        }
        runtimeMaterials.Clear();

        for (int i = 0; i < synthClips.Count; i++)
        {
            if (synthClips[i] != null)
                Destroy(synthClips[i]);
        }
        synthClips.Clear();
    }

    private void Update()
    {
        if (!IsRunning)
            return;

        Keyboard kb = Keyboard.current;
        if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.f9Key.wasPressedThisFrame))
            skipStepRequested = true;
    }

    private void EnsureAudio()
    {
        if (questAudioSource == null)
        {
            questAudioSource = gameObject.AddComponent<AudioSource>();
            questAudioSource.playOnAwake = false;
            questAudioSource.spatialBlend = 0.25f;
        }

        if (synthAlarmClip == null)
            synthAlarmClip = CreateAlarmClip("FactoryBreachAlarm", 0.55f);
        if (synthDoneClip == null)
            synthDoneClip = CreateChimeClip("FactoryQuestDone", 0.25f);
        if (welcomeVoiceClip == null)
            welcomeVoiceClip = Resources.Load<AudioClip>("Audio/Voice_L2/VO_L2_01_Factory_Welcome");
        if (breachVoiceClip == null)
            breachVoiceClip = Resources.Load<AudioClip>("Audio/Voice_L2/VO_L2_02_Override_Panic");
    }

    private AudioClip CreateAlarmClip(string clipName, float dur)
    {
        int sr = 22050;
        int len = Mathf.CeilToInt(sr * dur);
        float[] data = new float[len];
        float phase = 0f;
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / len;
            float env = Mathf.Sin(t * Mathf.PI);
            float f = Mathf.PingPong(t * 4f, 1f) > 0.5f ? 780f : 520f;
            phase += 2f * Mathf.PI * f / sr;
            data[i] = Mathf.Clamp(Mathf.Sin(phase) * 1.8f, -0.8f, 0.8f) * env * 0.42f;
        }
        AudioClip c = AudioClip.Create(clipName, len, 1, sr, false);
        c.SetData(data, 0);
        synthClips.Add(c);
        return c;
    }

    private AudioClip CreateChimeClip(string clipName, float dur)
    {
        int sr = 22050;
        int len = Mathf.CeilToInt(sr * dur);
        float[] data = new float[len];
        float phase = 0f;
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / len;
            float env = 1f - t;
            float f = Mathf.Lerp(520f, 880f, t);
            phase += 2f * Mathf.PI * f / sr;
            data[i] = Mathf.Sin(phase) * env * 0.32f;
        }
        AudioClip c = AudioClip.Create(clipName, len, 1, sr, false);
        c.SetData(data, 0);
        synthClips.Add(c);
        return c;
    }

    public IEnumerator RunFactoryQuests(
        BoltController bolt,
        BoltTutorialUI ui,
        BoltTutorialEffects effects,
        HandTransformationController tools,
        HandGestureSystem gestures,
        BoltWristHoloWheel holoWheel,
        Transform playerHead,
        Transform platformRoot,
        Action onReadyForBossFight)
    {
        if (IsRunning)
            yield break;

        IsRunning = true;
        EnsureAudio();
        cachedUI = ui;
        cachedBolt = bolt;
        if (ui != null) ui.HideSubtitle();

        HookToolProgress();
        SetupStation(playerHead, platformRoot);
        SetTaskInteractable(0);

        if (bolt != null && playerHead != null)
        {
            bolt.SetEmotion(BoltEmotion.Kind);
            bolt.FlyTo(GetFrontPos(playerHead, 1.15f, 0.15f, 0.08f), playerHead);
        }

        if (ui != null)
            ui.ShowHint("FACTORY SHIFT", "Complete 3 maintenance tasks");

        PlayQuestClip(welcomeVoiceClip, 0.9f);
        float introDur = welcomeVoiceClip != null ? Mathf.Max(2.6f, welcomeVoiceClip.length + 0.35f) : 2.6f;

        skipStepRequested = false;
        float introT = 0f;
        while (introT < introDur && !skipStepRequested)
        {
            introT += Time.deltaTime;
            yield return null;
        }
        skipStepRequested = false;

        activeTaskStage = 1;
        SetTaskInteractable(1);
        if (bolt != null && activeCable != null)
        {
            bolt.SetEmotion(BoltEmotion.Kind);
            bolt.FlyTo(GetFrontPos(playerHead, 1.08f, -0.30f, 0.12f), activeCable.transform);
        }
        if (ui != null)
            ui.ShowHint("FACTORY 1/3: POWER LINE", "Tap GREEN -> Cut jammed cable");

        while (!cableDone)
        {
            UpdateForearmHighlight(holoWheel, tools, ProstheticTool.Scissors);
            if (tools != null && tools.currentTool == ProstheticTool.Scissors && ui != null)
                ui.UpdateHintBody("Snip jammed cable 3 times");

            if (skipStepRequested)
            {
                skipStepRequested = false;
                if (activeCable != null && !activeCable.IsCut)
                    activeCable.Cut();
                else
                    cableDone = true;
                break;
            }
            yield return null;
        }

        SetHighlightedTool(holoWheel, ProstheticTool.None);
        SetTaskInteractable(0);
        if (effects != null) effects.PlayStepDone();
        PlayQuestClip(propCompleteClip != null ? propCompleteClip : synthDoneClip, 0.6f);
        if (ui != null) ui.ShowHintComplete("1/3: POWER LINE CUT");
        yield return new WaitForSeconds(1.5f);

        activeTaskStage = 2;
        SetTaskInteractable(2);
        if (bolt != null && activeCrate != null)
        {
            bolt.SetEmotion(BoltEmotion.Standard);
            bolt.FlyTo(GetFrontPos(playerHead, 1.08f, 0f, 0.14f), activeCrate.transform);
        }
        if (ui != null)
            ui.ShowHint("FACTORY 2/3: HAZMAT CRATE", "Tap RED -> Slice crate seal");

        while (!crateDone)
        {
            UpdateForearmHighlight(holoWheel, tools, ProstheticTool.Knife);
            if (tools != null && tools.currentTool == ProstheticTool.Knife && ui != null)
                ui.UpdateHintBody("Hold flat blade on crate");

            if (skipStepRequested)
            {
                skipStepRequested = false;
                if (activeCrate != null && !activeCrate.IsCut)
                    activeCrate.Cut();
                else
                    crateDone = true;
                break;
            }
            yield return null;
        }

        SetHighlightedTool(holoWheel, ProstheticTool.None);
        SetTaskInteractable(0);
        if (effects != null) effects.PlayStepDone();
        PlayQuestClip(propCompleteClip != null ? propCompleteClip : synthDoneClip, 0.6f);
        if (ui != null) ui.ShowHintComplete("2/3: CRATE OPENED");
        yield return new WaitForSeconds(1.5f);

        activeTaskStage = 3;
        SetTaskInteractable(3);
        if (bolt != null && activeLock != null)
        {
            bolt.SetEmotion(BoltEmotion.Troll);
            bolt.FlyTo(GetFrontPos(playerHead, 1.08f, 0.30f, 0.12f), activeLock.transform);
        }
        if (ui != null)
            ui.ShowHint("FACTORY 3/3: OVERRIDE LOCK", containmentUnit != null
                ? "Tap ORANGE -> Melt B.O.L.T. containment lock"
                : "Tap ORANGE -> Melt reactor lock");

        while (!lockDone)
        {
            UpdateForearmHighlight(holoWheel, tools, ProstheticTool.Torch);
            if (tools != null && tools.currentTool == ProstheticTool.Torch && ui != null)
                ui.UpdateHintBody("Hold Blowtorch flame on lock");

            if (skipStepRequested)
            {
                skipStepRequested = false;
                if (activeLock != null && !activeLock.IsBurned)
                    activeLock.Burn();
                else
                    lockDone = true;
                break;
            }
            yield return null;
        }

        activeTaskStage = 0;
        SetHighlightedTool(holoWheel, ProstheticTool.None);
        SetTaskInteractable(0);

        PlayQuestClip(breachAlarmClip != null ? breachAlarmClip : synthAlarmClip, 0.8f);
        if (effects != null)
            effects.PlayRoomGlitch(bolt, 1.3f);

        if (bolt != null && playerHead != null)
        {
            bolt.SetEmotion(BoltEmotion.Angry);
            bolt.FlyTo(GetFrontPos(playerHead, 0.92f, 0f, 0.08f), playerHead);
        }

        if (ui != null)
            ui.ShowHint("OVERRIDE BREACH!", "B.O.L.T. locked down — defend yourself!");

        PlayQuestClip(breachVoiceClip, 0.92f);
        float twistDur = breachVoiceClip != null ? Mathf.Max(2.8f, breachVoiceClip.length + 0.35f) : 2.8f;

        onAmbushTriggered.Invoke();

        skipStepRequested = false;
        float twistT = 0f;
        while (twistT < twistDur && !skipStepRequested)
        {
            twistT += Time.deltaTime;
            yield return null;
        }
        skipStepRequested = false;

        CleanupStation();
        UnhookToolProgress();
        IsRunning = false;
        onReadyForBossFight?.Invoke();
    }

    private void SetupStation(Transform playerHead, Transform platformRoot)
    {
        CleanupStation();
        cableDone = false;
        crateDone = false;
        lockDone = false;

        if (customCable != null && customCrate != null && customOverrideLock != null)
        {
            activeCable = customCable;
            activeCrate = customCrate;
            activeLock = customOverrideLock;
            HookPropCallbacks();
            return;
        }

        Vector3 forward = playerHead != null ? playerHead.forward : Vector3.left;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) forward = Vector3.left;
        forward.Normalize();

        // Top face of the platform the player stands on, not its centre
        float floorY = platformRoot != null
            ? BoltTutorialDirector.GetSurfaceTopY(platformRoot)
            : (playerHead != null ? playerHead.position.y - 1.48f : 0f);
        float top = Mathf.Max(0.5f, stationTopHeight);

        Vector3 baseOrigin = playerHead != null
            ? new Vector3(playerHead.position.x, floorY, playerHead.position.z)
            : new Vector3(0f, floorY, 0f);

        stationRoot = new GameObject("BOLT_FactoryStation");
        stationRoot.transform.position = baseOrigin + forward * 0.66f;
        stationRoot.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) urpLit = Shader.Find("Standard");

        Material benchMat = CreateLitMat(urpLit, new Color(0.12f, 0.14f, 0.17f, 1f), 0.72f, 0.58f, Color.black);
        Material trimMat = CreateLitMat(urpLit, new Color(0.16f, 0.85f, 0.95f, 1f), 0.1f, 0.4f, new Color(0.15f, 0.95f, 1.1f));
        Material redCableMat = CreateLitMat(urpLit, new Color(0.95f, 0.14f, 0.14f, 1f), 0.1f, 0.45f, new Color(0.9f, 0.1f, 0.1f));
        Material crateMat = CreateLitMat(urpLit, new Color(0.24f, 0.27f, 0.30f, 1f), 0.6f, 0.5f, Color.black);
        Material tapeMat = CreateLitMat(urpLit, new Color(0.95f, 0.76f, 0.10f, 1f), 0.05f, 0.4f, new Color(0.45f, 0.35f, 0.04f));
        Material lockMat = CreateLitMat(urpLit, new Color(0.96f, 0.42f, 0.08f, 1f), 0.3f, 0.45f, new Color(1.1f, 0.42f, 0.06f));
        Material slagMat = CreateLitMat(urpLit, new Color(0.22f, 0.10f, 0.05f, 1f), 0.2f, 0.2f, new Color(0.45f, 0.12f, 0.02f));

        float legHeight = top - 0.04f;
        CreateBox("StationTop", stationRoot.transform, new Vector3(0f, top - 0.03f, 0f), new Vector3(1.18f, 0.06f, 0.46f), benchMat, false);
        CreateBox("StationLegL", stationRoot.transform, new Vector3(-0.52f, legHeight * 0.5f, 0f), new Vector3(0.08f, legHeight, 0.38f), benchMat, false);
        CreateBox("StationLegR", stationRoot.transform, new Vector3(0.52f, legHeight * 0.5f, 0f), new Vector3(0.08f, legHeight, 0.38f), benchMat, false);
        CreateBox("StationTrim", stationRoot.transform, new Vector3(0f, top - 0.02f, -0.232f), new Vector3(1.18f, 0.022f, 0.01f), trimMat, false);

        if (customCable == null)
            BuildCableProp(stationRoot.transform, new Vector3(-0.36f, top, 0f), benchMat, redCableMat);
        else
            activeCable = customCable;

        if (customCrate == null)
            BuildCrateProp(stationRoot.transform, new Vector3(0f, top, 0f), crateMat, tapeMat);
        else
            activeCrate = customCrate;

        if (customOverrideLock != null)
            activeLock = customOverrideLock;
        else if (!TryBuildContainmentAtCauldron(playerHead))
            BuildLockProp(stationRoot.transform, new Vector3(0.36f, top, 0f), benchMat, lockMat, slagMat);

        HookPropCallbacks();
    }

    private void BuildCableProp(Transform parent, Vector3 localPos, Material mountMat, Material cableMat)
    {
        GameObject holder = new GameObject("FactoryProp_CableHolder");
        holder.transform.SetParent(parent, false);
        holder.transform.localPosition = localPos;

        CreateBox("MountL", holder.transform, new Vector3(-0.09f, 0.04f, 0f), new Vector3(0.05f, 0.08f, 0.06f), mountMat, false);
        CreateBox("MountR", holder.transform, new Vector3(0.09f, 0.04f, 0f), new Vector3(0.05f, 0.08f, 0.06f), mountMat, false);

        cableIntactObj = new GameObject("FactoryPowerCable");
        cableIntactObj.transform.SetParent(holder.transform, false);
        cableIntactObj.transform.localPosition = new Vector3(0f, 0.065f, 0f);

        GameObject wireMesh = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        wireMesh.name = "CableMesh";
        DestroyCollider(wireMesh);
        wireMesh.transform.SetParent(cableIntactObj.transform, false);
        wireMesh.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        wireMesh.transform.localScale = new Vector3(0.032f, 0.09f, 0.032f);
        Renderer r = wireMesh.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = cableMat;

        BoxCollider col = cableIntactObj.AddComponent<BoxCollider>();
        col.size = new Vector3(0.20f, 0.10f, 0.10f);
        col.isTrigger = true;

        Outline ol = cableIntactObj.AddComponent<Outline>();
        ol.OutlineMode = Outline.Mode.OutlineAll;
        ol.OutlineColor = new Color(0.18f, 0.92f, 0.42f, 1f);
        ol.OutlineWidth = 6f;
        ol.enabled = false;

        activeCable = cableIntactObj.AddComponent<ScissorsCuttable>();

        cableCutObj = new GameObject("FactoryPowerCableCut");
        cableCutObj.transform.SetParent(holder.transform, false);
        cableCutObj.transform.localPosition = Vector3.zero;
        CreateBox("CutEndL", cableCutObj.transform, new Vector3(-0.055f, 0.045f, 0f), new Vector3(0.04f, 0.025f, 0.025f), cableMat, false);
        CreateBox("CutEndR", cableCutObj.transform, new Vector3(0.055f, 0.045f, 0f), new Vector3(0.04f, 0.025f, 0.025f), cableMat, false);
        cableCutObj.SetActive(false);
    }

    private void BuildCrateProp(Transform parent, Vector3 localPos, Material crateMat, Material tapeMat)
    {
        GameObject root = new GameObject("FactoryHazmatCrate");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = localPos;

        crateIntactObj = new GameObject("CrateIntact");
        crateIntactObj.transform.SetParent(root.transform, false);
        CreateBox("CrateBody", crateIntactObj.transform, new Vector3(0f, 0.085f, 0f), new Vector3(0.20f, 0.17f, 0.18f), crateMat, false);
        CreateBox("CrateTape", crateIntactObj.transform, new Vector3(0f, 0.172f, 0f), new Vector3(0.21f, 0.014f, 0.045f), tapeMat, false);

        crateOpenObj = new GameObject("CrateOpened");
        crateOpenObj.transform.SetParent(root.transform, false);
        CreateBox("CrateHalfL", crateOpenObj.transform, new Vector3(-0.07f, 0.08f, 0f), new Vector3(0.09f, 0.16f, 0.18f), crateMat, false);
        CreateBox("CrateHalfR", crateOpenObj.transform, new Vector3(0.07f, 0.08f, 0f), new Vector3(0.09f, 0.16f, 0.18f), crateMat, false);
        crateOpenObj.SetActive(false);

        BoxCollider col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.09f, 0f);
        col.size = new Vector3(0.22f, 0.18f, 0.20f);
        col.isTrigger = true;

        Outline ol = root.AddComponent<Outline>();
        ol.OutlineMode = Outline.Mode.OutlineAll;
        ol.OutlineColor = new Color(1.0f, 0.22f, 0.30f, 1f);
        ol.OutlineWidth = 6f;
        ol.enabled = false;

        activeCrate = root.AddComponent<KnifeCuttable>();
    }

    // Puts BOLT's containment unit next to the cauldron and makes its lock the task-3 target.
    // Returns false when there is no cauldron in the scene (then the lock goes on the table as before).
    private bool TryBuildContainmentAtCauldron(Transform playerHead)
    {
        if (!containmentAtCauldron)
            return false;

        if (containmentUnit == null)
        {
            GameObject cauldron = GameObject.Find(cauldronObjectName);
            if (cauldron == null)
                return false;

            containmentUnit = BoltContainmentUnit.BuildNextTo(
                cauldron.transform,
                playerHead,
                cachedBolt != null ? cachedBolt.transform : null,
                containmentSideOffset,
                containmentGap);
        }

        activeLock = containmentUnit.Lock;
        return activeLock != null;
    }

    private void BuildLockProp(Transform parent, Vector3 localPos, Material bodyMat, Material coreMat, Material slagMat)
    {
        GameObject root = new GameObject("FactoryOverrideLock");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = localPos;

        lockIntactObj = new GameObject("LockIntact");
        lockIntactObj.transform.SetParent(root.transform, false);
        CreateBox("LockBody", lockIntactObj.transform, new Vector3(0f, 0.08f, 0f), new Vector3(0.14f, 0.14f, 0.09f), bodyMat, false);
        CreateBox("LockCore", lockIntactObj.transform, new Vector3(0f, 0.085f, -0.048f), new Vector3(0.08f, 0.08f, 0.025f), coreMat, false);
        CreateBox("LockShackle", lockIntactObj.transform, new Vector3(0f, 0.165f, 0f), new Vector3(0.09f, 0.045f, 0.03f), bodyMat, false);

        lockSlagObj = new GameObject("LockSlag");
        lockSlagObj.transform.SetParent(root.transform, false);
        CreateBox("SlagPuddle", lockSlagObj.transform, new Vector3(0f, 0.02f, 0f), new Vector3(0.17f, 0.04f, 0.14f), slagMat, false);
        lockSlagObj.SetActive(false);

        BoxCollider col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.09f, 0f);
        col.size = new Vector3(0.18f, 0.20f, 0.16f);
        col.isTrigger = true;

        Outline ol = root.AddComponent<Outline>();
        ol.OutlineMode = Outline.Mode.OutlineAll;
        ol.OutlineColor = new Color(1.0f, 0.54f, 0.10f, 1f);
        ol.OutlineWidth = 6f;
        ol.enabled = false;

        activeLock = root.AddComponent<TorchBurnable>();
        activeLock.destroyOnBurn = false;
    }

    private void HookPropCallbacks()
    {
        if (activeCable != null)
            activeCable.onCut.AddListener(OnCableCut);
        if (activeCrate != null)
            activeCrate.onCut.AddListener(OnCrateCut);
        if (activeLock != null)
        {
            activeLock.destroyOnBurn = false;
            activeLock.onBurn.AddListener(OnLockBurned);
        }
    }

    private void OnCableCut()
    {
        cableDone = true;
        if (cableCutObj != null) cableCutObj.SetActive(true);
    }

    private void OnCrateCut()
    {
        crateDone = true;
        if (crateIntactObj != null) crateIntactObj.SetActive(false);
        if (crateOpenObj != null) crateOpenObj.SetActive(true);
    }

    private void OnLockBurned()
    {
        lockDone = true;
        if (lockIntactObj != null) lockIntactObj.SetActive(false);
        if (lockSlagObj != null) lockSlagObj.SetActive(true);
    }

    private void HookToolProgress()
    {
        scissorsTool = FindAnyObjectByType<ScissorsTool>();
        knifeTool = FindAnyObjectByType<KnifeTool>();
        torchTool = FindAnyObjectByType<TorchTool>();
        if (scissorsTool != null) scissorsTool.onProgress.AddListener(OnToolProgress);
        if (knifeTool != null) knifeTool.onProgress.AddListener(OnToolProgress);
        if (torchTool != null) torchTool.onProgress.AddListener(OnToolProgress);
    }

    private void UnhookToolProgress()
    {
        if (scissorsTool != null) scissorsTool.onProgress.RemoveListener(OnToolProgress);
        if (knifeTool != null) knifeTool.onProgress.RemoveListener(OnToolProgress);
        if (torchTool != null) torchTool.onProgress.RemoveListener(OnToolProgress);
    }

    private void OnToolProgress(float progress)
    {
        if (!IsRunning || cachedUI == null || activeTaskStage == 0)
            return;
        cachedUI.SetHintProgress(progress);
    }

    private void SetTaskInteractable(int stage)
    {
        SetPropState(activeCable, stage == 1);
        SetPropState(activeCrate, stage == 2);
        SetPropState(activeLock, stage == 3);
    }

    private static void SetPropState(Component comp, bool active)
    {
        if (comp == null)
            return;
        Collider[] cols = comp.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] != null)
                cols[i].enabled = active;
        }
        Outline ol = comp.GetComponentInChildren<Outline>(true);
        if (ol != null)
            ol.enabled = active;
    }

    private void CleanupStation()
    {
        if (activeCable != null) activeCable.onCut.RemoveListener(OnCableCut);
        if (activeCrate != null) activeCrate.onCut.RemoveListener(OnCrateCut);
        if (activeLock != null) activeLock.onBurn.RemoveListener(OnLockBurned);
        if (stationRoot != null)
        {
            Destroy(stationRoot);
            stationRoot = null;
        }
    }

    private static GameObject CreateBox(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat, bool keepCollider)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        if (!keepCollider)
            DestroyCollider(go);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        Renderer r = go.GetComponent<Renderer>();
        if (r != null && mat != null)
            r.sharedMaterial = mat;
        return go;
    }

    private Material CreateLitMat(Shader shader, Color baseColor, float metallic, float smoothness, Color emission)
    {
        Material m = new Material(shader);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
        if (m.HasProperty("_Color")) m.SetColor("_Color", baseColor);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (emission.maxColorComponent > 0.001f)
        {
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission);
        }
        runtimeMaterials.Add(m);
        return m;
    }

    private static void UpdateForearmHighlight(BoltWristHoloWheel holoWheel, HandTransformationController tools, ProstheticTool requiredTool)
    {
        ProstheticTool desired = (tools != null && tools.currentTool == requiredTool) ? ProstheticTool.None : requiredTool;
        SetHighlightedTool(holoWheel, desired);
    }

    private static void SetHighlightedTool(BoltWristHoloWheel holoWheel, ProstheticTool desired)
    {
        if (holoWheel != null)
            holoWheel.SetHighlightedTool(desired);

        ForearmButton[] buttons = FindObjectsByType<ForearmButton>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < buttons.Length; i++)
        {
            if (buttons[i] != null)
                buttons[i].isHighlighted = desired != ProstheticTool.None && buttons[i].toolToSelect == desired;
        }
    }

    private void PlayQuestClip(AudioClip clip, float volume)
    {
        if (questAudioSource != null && clip != null)
            questAudioSource.PlayOneShot(clip, volume);
    }

    private static Vector3 GetFrontPos(Transform head, float dist, float side, float height)
    {
        if (head == null)
            return new Vector3(dist, 1.4f + height, side);

        Vector3 forward = head.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f)
            forward = Vector3.left;
        forward.Normalize();

        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        return head.position + forward * dist + right * side + Vector3.up * height;
    }

    private static void DestroyCollider(GameObject go)
    {
        Collider c = go.GetComponent<Collider>();
        if (c != null)
            Destroy(c);
    }
}
