using System;
using System.Collections.Generic;
using UnityEngine;
using VRPrototype;

public class BoltInteractiveDuck : MonoBehaviour
{
    public HandTransformationController toolController;
    public HandGestureSystem gestureSystem;
    public Transform playerHead;
    public float repairDelay = 2.4f;
    public float minHammerSpeed = 0.55f;

    [Header("Optional Audio Overrides")]
    public AudioSource audioSource;
    public AudioClip squeakClip;
    public AudioClip squishClip;
    public AudioClip snipClip;
    public AudioClip stitchClip;
    public AudioClip sizzleClip;

    public Action<string> onDuckInteracted;

    private enum DuckDamageState
    {
        Intact,
        Flattened,
        CutApart,
        SlicedApart,
        Charred,
        Repairing
    }

    private IHandFrameSource frameSource;
    private ScissorsTool scissorsTool;

    private Transform bodyPivot;
    private Transform leftHalf;
    private Transform rightHalf;
    private Transform headPivot;
    private GameObject[] stitchRings;
    private ParticleSystem burnParticles;
    private ParticleSystem sparkParticles;

    private Material yellowMat;
    private Material orangeMat;
    private Material blackMat;
    private Material whiteMat;
    private Material stitchMat;
    private Material smokeMat;
    private Material sparkMat;

    private AudioClip synthSqueak;
    private AudioClip synthSquish;
    private AudioClip synthSnip;
    private AudioClip synthStitch;
    private AudioClip synthSizzle;

    private DuckDamageState state = DuckDamageState.Intact;
    private float stateTimer;
    private float burnAccum;
    private float lastSnipTime = -10f;
    private float lastPokeTime = -10f;
    private float nextTorchSqueakTime = -10f;
    private float squashBounceTimer;

    private Vector3 prevHammerPos;
    private bool hasPrevHammerPos;
    private Vector3 smoothedHammerVel;

    private static readonly Color DuckYellow = new Color(0.98f, 0.80f, 0.08f, 1f);
    private static readonly Color DuckCharred = new Color(0.11f, 0.10f, 0.09f, 1f);
    private static readonly Color DuckOrange = new Color(0.98f, 0.44f, 0.06f, 1f);

    public static BoltInteractiveDuck SpawnOnWorkbench(Transform workbench, HandTransformationController tools, HandGestureSystem gestures, Transform head)
    {
        if (workbench == null)
            return null;

        BoltInteractiveDuck existing = workbench.GetComponentInChildren<BoltInteractiveDuck>(true);
        if (existing != null)
        {
            existing.toolController = tools;
            existing.gestureSystem = gestures;
            existing.playerHead = head;
            return existing;
        }

        GameObject root = new GameObject("InteractiveRubberDuck");
        root.transform.SetParent(workbench, false);
        root.transform.localPosition = new Vector3(-0.14f, 0.82f, -0.68f);
        root.transform.localRotation = Quaternion.Euler(0f, -112f, 0f);

        BoltInteractiveDuck duck = root.AddComponent<BoltInteractiveDuck>();
        duck.toolController = tools;
        duck.gestureSystem = gestures;
        duck.playerHead = head;
        duck.Initialize();
        return duck;
    }

    private void Awake()
    {
        if (bodyPivot == null)
            Initialize();
    }

    private void OnDestroy()
    {
        if (scissorsTool != null)
            scissorsTool.onSnip.RemoveListener(OnScissorsSnip);

        DestroySafe(yellowMat);
        DestroySafe(orangeMat);
        DestroySafe(blackMat);
        DestroySafe(whiteMat);
        DestroySafe(stitchMat);
        DestroySafe(smokeMat);
        DestroySafe(sparkMat);
        DestroySafe(synthSqueak);
        DestroySafe(synthSquish);
        DestroySafe(synthSnip);
        DestroySafe(synthStitch);
        DestroySafe(synthSizzle);
    }

    private void Initialize()
    {
        ResolveDependencies();
        if (bodyPivot != null) return; // already built: AddComponent runs Awake first, so building again left a second, intact duck behind the split one
        BuildMaterials();
        BuildVisuals();
        BuildAudio();
    }

    private void ResolveDependencies()
    {
        if (toolController == null)
            toolController = FindAnyObjectByType<HandTransformationController>();
        if (gestureSystem == null && toolController != null)
            gestureSystem = toolController.gestureSystem;
        if (gestureSystem == null)
            gestureSystem = FindAnyObjectByType<HandGestureSystem>();
        if (playerHead == null && Camera.main != null)
            playerHead = Camera.main.transform;

        if (gestureSystem != null)
            frameSource = gestureSystem.GetComponent<IHandFrameSource>();
        if (frameSource == null)
            frameSource = FindAnyObjectByType<XRHandsFrameSource>();
        if (frameSource == null)
            frameSource = FindAnyObjectByType<WebcamHandFrameSource>();

        scissorsTool = FindAnyObjectByType<ScissorsTool>();
        if (scissorsTool != null)
        {
            scissorsTool.onSnip.RemoveListener(OnScissorsSnip);
            scissorsTool.onSnip.AddListener(OnScissorsSnip);
        }

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
                audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0.75f;
            audioSource.minDistance = 0.5f;
            audioSource.maxDistance = 6f;
        }
    }

    private void BuildMaterials()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
            urpLit = Shader.Find("Standard");

        yellowMat = CreateLitMat(urpLit, DuckYellow, 0.04f, 0.62f, Color.black);
        orangeMat = CreateLitMat(urpLit, DuckOrange, 0.02f, 0.52f, Color.black);
        blackMat = CreateLitMat(urpLit, new Color(0.05f, 0.05f, 0.06f, 1f), 0.1f, 0.85f, Color.black);
        whiteMat = CreateLitMat(urpLit, Color.white, 0f, 0.9f, Color.black);
        stitchMat = CreateLitMat(urpLit, new Color(0.18f, 0.96f, 1f, 1f), 0.1f, 0.4f, new Color(0.2f, 2.2f, 2.6f));

        Shader particleShader = Shader.Find("Sprites/Default");
        if (particleShader != null)
        {
            smokeMat = new Material(particleShader);
            smokeMat.color = new Color(0.18f, 0.16f, 0.15f, 0.8f);
            sparkMat = new Material(particleShader);
            sparkMat.color = new Color(0.3f, 0.95f, 1f, 0.95f);
        }
    }

    private static Material CreateLitMat(Shader shader, Color baseColor, float metallic, float smoothness, Color emission)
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
        if (emission.maxColorComponent > 0.001f)
        {
            mat.EnableKeyword("_EMISSION");
            if (mat.HasProperty("_EmissionColor"))
                mat.SetColor("_EmissionColor", emission);
        }
        return mat;
    }

    private void BuildVisuals()
    {
        GameObject pivotObj = new GameObject("DuckPivot");
        pivotObj.transform.SetParent(transform, false);
        bodyPivot = pivotObj.transform;

        GameObject leftObj = new GameObject("LeftHalf");
        leftObj.transform.SetParent(bodyPivot, false);
        leftHalf = leftObj.transform;

        GameObject rightObj = new GameObject("RightHalf");
        rightObj.transform.SetParent(bodyPivot, false);
        rightHalf = rightObj.transform;

        BuildHalfSide(leftHalf, -1f);
        BuildHalfSide(rightHalf, 1f);

        GameObject stitchRoot = new GameObject("StitchRings");
        stitchRoot.transform.SetParent(bodyPivot, false);
        stitchRings = new GameObject[3];
        for (int i = 0; i < 3; i++)
        {
            GameObject stitch = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stitch.name = "Stitch_" + i;
            DestroyCollider(stitch);
            stitch.transform.SetParent(stitchRoot.transform, false);
            stitch.transform.localPosition = new Vector3(0f, 0.055f + (i == 1 ? 0.035f : 0f), (i - 1) * 0.038f);
            stitch.transform.localScale = new Vector3(0.022f, 0.006f, 0.006f);
            stitch.transform.localRotation = Quaternion.Euler(0f, i % 2 == 0 ? 18f : -18f, 0f);
            Renderer r = stitch.GetComponent<Renderer>();
            if (r != null)
                r.sharedMaterial = stitchMat;
            stitch.SetActive(false);
            stitchRings[i] = stitch;
        }

        burnParticles = CreateBurstParticles("BurnSmoke", bodyPivot, new Vector3(0f, 0.06f, 0f), smokeMat, new Color(0.22f, 0.18f, 0.15f, 0.85f), 0.022f, 0.35f);
        sparkParticles = CreateBurstParticles("StitchSparks", bodyPivot, new Vector3(0f, 0.06f, 0f), sparkMat, new Color(0.25f, 0.96f, 1f, 1f), 0.014f, 0.55f);

        BoxCollider standCollider = gameObject.AddComponent<BoxCollider>();
        standCollider.center = new Vector3(0f, 0.065f, 0f);
        standCollider.size = new Vector3(0.11f, 0.13f, 0.13f);
        standCollider.isTrigger = true;
    }

    private void BuildHalfSide(Transform halfParent, float sideSign)
    {
        float xShift = sideSign * 0.022f;

        CreatePart(PrimitiveType.Sphere, "Body_" + sideSign, halfParent,
            new Vector3(xShift, 0.044f, -0.006f),
            new Vector3(0.056f, 0.072f, 0.114f),
            Quaternion.identity, yellowMat);

        CreatePart(PrimitiveType.Sphere, "Wing_" + sideSign, halfParent,
            new Vector3(sideSign * 0.046f, 0.048f, -0.006f),
            new Vector3(0.022f, 0.042f, 0.068f),
            Quaternion.Euler(0f, 0f, sideSign * -16f), yellowMat);

        CreatePart(PrimitiveType.Cube, "Tail_" + sideSign, halfParent,
            new Vector3(sideSign * 0.011f, 0.068f, -0.062f),
            new Vector3(0.024f, 0.028f, 0.036f),
            Quaternion.Euler(-34f, 0f, 0f), yellowMat);

        CreatePart(PrimitiveType.Sphere, "Head_" + sideSign, halfParent,
            new Vector3(sideSign * 0.015f, 0.104f, 0.032f),
            new Vector3(0.038f, 0.066f, 0.068f),
            Quaternion.identity, yellowMat);

        CreatePart(PrimitiveType.Cube, "BeakTop_" + sideSign, halfParent,
            new Vector3(sideSign * 0.009f, 0.099f, 0.074f),
            new Vector3(0.020f, 0.012f, 0.032f),
            Quaternion.Euler(6f, 0f, 0f), orangeMat);

        CreatePart(PrimitiveType.Cube, "BeakBot_" + sideSign, halfParent,
            new Vector3(sideSign * 0.008f, 0.089f, 0.071f),
            new Vector3(0.018f, 0.008f, 0.026f),
            Quaternion.Euler(-8f, 0f, 0f), orangeMat);

        CreatePart(PrimitiveType.Sphere, "Eye_" + sideSign, halfParent,
            new Vector3(sideSign * 0.027f, 0.114f, 0.055f),
            new Vector3(0.013f, 0.013f, 0.013f),
            Quaternion.identity, blackMat);

        CreatePart(PrimitiveType.Sphere, "EyeGlint_" + sideSign, halfParent,
            new Vector3(sideSign * 0.031f, 0.117f, 0.060f),
            new Vector3(0.0045f, 0.0045f, 0.0045f),
            Quaternion.identity, whiteMat);
    }

    private void CreatePart(PrimitiveType type, string partName, Transform parent, Vector3 localPos, Vector3 localScale, Quaternion localRot, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = partName;
        DestroyCollider(go);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        go.transform.localRotation = localRot;
        Renderer rend = go.GetComponent<Renderer>();
        if (rend != null)
            rend.sharedMaterial = mat;
    }

    private static void DestroyCollider(GameObject go)
    {
        Collider col = go.GetComponent<Collider>();
        if (col != null)
            Destroy(col);
    }

    private static ParticleSystem CreateBurstParticles(string name, Transform parent, Vector3 localPos, Material mat, Color color, float startSize, float speed)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = localPos;

        ParticleSystem ps = obj.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.6f;
        main.startLifetime = 0.65f;
        main.startSpeed = speed;
        main.startSize = startSize;
        main.startColor = color;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = -0.15f;

        var emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 0f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.03f;

        ParticleSystemRenderer pr = obj.GetComponent<ParticleSystemRenderer>();
        if (pr != null && mat != null)
            pr.sharedMaterial = mat;

        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        return ps;
    }

    private void BuildAudio()
    {
        synthSqueak = BuildSqueakClip(880f, 1280f, 0.16f);
        synthSquish = BuildSquishClip(0.24f);
        synthSnip = BuildSnipClip(0.11f);
        synthStitch = BuildStitchClip(0.32f);
        synthSizzle = BuildSizzleClip(0.36f);
    }

    private static AudioClip BuildSqueakClip(float startFreq, float peakFreq, float dur)
    {
        int sr = 22050;
        int len = Mathf.CeilToInt(sr * dur);
        float[] data = new float[len];
        float phase = 0f;
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / len;
            float env = Mathf.Sin(t * Mathf.PI);
            float f = Mathf.Lerp(startFreq, peakFreq, Mathf.Sin(t * Mathf.PI));
            phase += 2f * Mathf.PI * f / sr;
            data[i] = (Mathf.Sin(phase) * 0.7f + Mathf.Sin(phase * 2f) * 0.25f) * env * 0.45f;
        }
        AudioClip clip = AudioClip.Create("DuckSqueak", len, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildSquishClip(float dur)
    {
        int sr = 22050;
        int len = Mathf.CeilToInt(sr * dur);
        float[] data = new float[len];
        float phase = 0f;
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / len;
            float env = (1f - t) * Mathf.Min(1f, t * 18f);
            float f = Mathf.Lerp(520f, 140f, t);
            phase += 2f * Mathf.PI * f / sr;
            data[i] = Mathf.Sin(phase) * env * 0.5f;
        }
        AudioClip clip = AudioClip.Create("DuckSquish", len, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildSnipClip(float dur)
    {
        int sr = 22050;
        int len = Mathf.CeilToInt(sr * dur);
        float[] data = new float[len];
        float phase = 0f;
        System.Random rng = new System.Random(17);
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / len;
            float env = Mathf.Pow(1f - t, 2f);
            phase += 2f * Mathf.PI * 1950f / sr;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            data[i] = (Mathf.Sin(phase) * 0.4f + noise * 0.55f) * env * 0.42f;
        }
        AudioClip clip = AudioClip.Create("DuckSnip", len, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildStitchClip(float dur)
    {
        int sr = 22050;
        int len = Mathf.CeilToInt(sr * dur);
        float[] data = new float[len];
        float phase = 0f;
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / len;
            float env = Mathf.Sin(t * Mathf.PI);
            float f = Mathf.Lerp(420f, 1380f, t) + Mathf.Sin(t * 95f) * 90f;
            phase += 2f * Mathf.PI * f / sr;
            data[i] = Mathf.Sin(phase) * env * 0.38f;
        }
        AudioClip clip = AudioClip.Create("DuckStitch", len, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildSizzleClip(float dur)
    {
        int sr = 22050;
        int len = Mathf.CeilToInt(sr * dur);
        float[] data = new float[len];
        System.Random rng = new System.Random(91);
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / len;
            float env = Mathf.Sin(t * Mathf.PI);
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            data[i] = noise * env * 0.34f;
        }
        AudioClip clip = AudioClip.Create("DuckSizzle", len, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    private void OnScissorsSnip()
    {
        lastSnipTime = Time.time;
    }

    private void Update()
    {
        if (bodyPivot == null)
            return;

        UpdateHammerVelocity();
        UpdateDamageState();
        CheckToolInteractions();
        UpdateIdleBounce();
    }

    private void UpdateIdleBounce()
    {
        if (squashBounceTimer > 0f && state == DuckDamageState.Intact)
        {
            squashBounceTimer = Mathf.Max(0f, squashBounceTimer - Time.deltaTime * 4.5f);
            float s = Mathf.Sin(squashBounceTimer * Mathf.PI);
            bodyPivot.localScale = new Vector3(1f + 0.24f * s, 1f - 0.24f * s, 1f + 0.24f * s);
        }
        else if (state == DuckDamageState.Intact)
        {
            bodyPivot.localScale = Vector3.Lerp(bodyPivot.localScale, Vector3.one, 1f - Mathf.Exp(-14f * Time.deltaTime));
        }
    }

    private void UpdateDamageState()
    {
        if (state == DuckDamageState.Intact)
            return;

        stateTimer += Time.deltaTime;
        if (stateTimer < repairDelay)
            return;

        float repairT = Mathf.Clamp01((stateTimer - repairDelay) / 0.55f);

        if (state == DuckDamageState.Flattened)
        {
            bodyPivot.localScale = Vector3.Lerp(new Vector3(1.55f, 0.14f, 1.55f), Vector3.one, EaseOutBack(repairT));
            if (repairT >= 1f)
            {
                PlayClip(squeakClip != null ? squeakClip : synthSqueak, 0.65f, 1.08f);
                ResetVisualState();
            }
        }
        else if (state == DuckDamageState.CutApart || state == DuckDamageState.SlicedApart)
        {
            SetStitchesActive(true);
            float inv = 1f - repairT;
            if (state == DuckDamageState.CutApart)
            {
                leftHalf.localPosition = Vector3.Lerp(Vector3.zero, new Vector3(-0.052f, 0.008f, 0f), inv);
                rightHalf.localPosition = Vector3.Lerp(Vector3.zero, new Vector3(0.052f, 0.008f, 0f), inv);
                leftHalf.localRotation = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(0f, 0f, 32f), inv);
                rightHalf.localRotation = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(0f, 0f, -32f), inv);
            }
            else
            {
                leftHalf.localPosition = Vector3.Lerp(Vector3.zero, new Vector3(-0.042f, 0f, 0.025f), inv);
                rightHalf.localPosition = Vector3.Lerp(Vector3.zero, new Vector3(0.042f, 0.026f, -0.025f), inv);
                leftHalf.localRotation = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(14f, 0f, 22f), inv);
                rightHalf.localRotation = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(-14f, 0f, -22f), inv);
            }

            if (repairT >= 1f)
            {
                if (sparkParticles != null)
                    sparkParticles.Emit(14);
                PlayClip(stitchClip != null ? stitchClip : synthStitch, 0.7f, 1.0f);
                ResetVisualState();
            }
        }
        else if (state == DuckDamageState.Charred)
        {
            float shake = Mathf.Sin(repairT * 42f) * (1f - repairT) * 16f;
            bodyPivot.localRotation = Quaternion.Euler(0f, shake, shake * 0.5f);
            SetYellowColor(Color.Lerp(DuckCharred, DuckYellow, repairT));
            if (repairT >= 1f)
            {
                PlayClip(squeakClip != null ? squeakClip : synthSqueak, 0.6f, 1.15f);
                ResetVisualState();
            }
        }
    }

    private void ResetVisualState()
    {
        state = DuckDamageState.Intact;
        stateTimer = 0f;
        burnAccum = 0f;
        bodyPivot.localScale = Vector3.one;
        bodyPivot.localRotation = Quaternion.identity;
        leftHalf.localPosition = Vector3.zero;
        leftHalf.localRotation = Quaternion.identity;
        rightHalf.localPosition = Vector3.zero;
        rightHalf.localRotation = Quaternion.identity;
        SetYellowColor(DuckYellow);
        SetStitchesActive(false);
    }

    private void CheckToolInteractions()
    {
        if (state != DuckDamageState.Intact && stateTimer >= repairDelay)
            return;

        Vector3 duckCenter = transform.position + Vector3.up * 0.065f;
        HandSide side = toolController != null ? toolController.prostheticSide : HandSide.Right;
        HandGesture gesture = gestureSystem != null ? gestureSystem.GetGesture(side) : HandGesture.None;
        ProstheticTool tool = toolController != null ? toolController.currentTool : ProstheticTool.None;

        Vector3 tipPos = GetActiveToolWorldPos(tool, side);

        if (tool == ProstheticTool.Hammer && gesture == HandGesture.Fist)
        {
            float dist = Vector3.Distance(tipPos, duckCenter);
            if (dist <= 0.17f && smoothedHammerVel.magnitude >= minHammerSpeed)
            {
                TriggerFlatten();
                return;
            }
        }

        if (tool == ProstheticTool.Scissors)
        {
            float dist = Vector3.Distance(tipPos, duckCenter);
            if (dist <= 0.16f && (Time.time - lastSnipTime <= 0.35f || gesture == HandGesture.Scissors))
            {
                if (Time.time - lastSnipTime <= 0.35f)
                {
                    lastSnipTime = -10f;
                    TriggerCutApart();
                    return;
                }
            }
        }

        if (tool == ProstheticTool.Knife && gesture == HandGesture.Knife)
        {
            float dist = Vector3.Distance(tipPos, duckCenter);
            if (dist <= 0.16f && state == DuckDamageState.Intact)
            {
                TriggerSliceApart();
                return;
            }
        }

        if (tool == ProstheticTool.Torch && gesture == HandGesture.Torch)
        {
            Vector3 flameCenter = GetTorchFlameWorldPos();
            float dist = Vector3.Distance(flameCenter, duckCenter);
            if (dist <= 0.24f)
            {
                burnAccum += Time.deltaTime;
                float t = Mathf.Clamp01(burnAccum / 0.5f);
                SetYellowColor(Color.Lerp(DuckYellow, DuckCharred, t));
                if (Time.time >= nextTorchSqueakTime)
                {
                    nextTorchSqueakTime = Time.time + 0.35f;
                    PlayClip(sizzleClip != null ? sizzleClip : synthSizzle, 0.55f, 1.0f);
                    PlayClip(squeakClip != null ? squeakClip : synthSqueak, 0.55f, 1.45f);
                    if (burnParticles != null)
                        burnParticles.Emit(6);
                }
                if (burnAccum >= 0.5f && state != DuckDamageState.Charred)
                    TriggerCharred();
                return;
            }
        }

        if (Time.time - lastPokeTime >= 0.7f)
        {
            Vector3 handPos = GetHandPokePosition(HandSide.Left);
            Vector3 rHandPos = GetHandPokePosition(HandSide.Right);
            float dLeft = Vector3.Distance(handPos, duckCenter);
            float dRight = tool == ProstheticTool.None ? Vector3.Distance(rHandPos, duckCenter) : 99f;
            if (dLeft <= 0.12f || dRight <= 0.12f)
            {
                lastPokeTime = Time.time;
                squashBounceTimer = 1f;
                PlayClip(squeakClip != null ? squeakClip : synthSqueak, 0.72f, UnityEngine.Random.Range(0.95f, 1.15f));
                onDuckInteracted?.Invoke("poke");
            }
        }
    }

    private void TriggerFlatten()
    {
        if (state == DuckDamageState.Flattened && stateTimer < 0.35f)
            return;
        ResetVisualState();
        state = DuckDamageState.Flattened;
        stateTimer = 0f;
        bodyPivot.localScale = new Vector3(1.55f, 0.14f, 1.55f);
        PlayClip(squishClip != null ? squishClip : synthSquish, 0.85f, 0.92f);
        if (sparkParticles != null)
            sparkParticles.Emit(8);
        onDuckInteracted?.Invoke("hammer");
    }

    private void TriggerCutApart()
    {
        if (state == DuckDamageState.CutApart && stateTimer < 0.35f)
            return;
        ResetVisualState();
        state = DuckDamageState.CutApart;
        stateTimer = 0f;
        leftHalf.localPosition = new Vector3(-0.052f, 0.008f, 0f);
        rightHalf.localPosition = new Vector3(0.052f, 0.008f, 0f);
        leftHalf.localRotation = Quaternion.Euler(0f, 0f, 32f);
        rightHalf.localRotation = Quaternion.Euler(0f, 0f, -32f);
        PlayClip(snipClip != null ? snipClip : synthSnip, 0.8f, 1.0f);
        if (sparkParticles != null)
            sparkParticles.Emit(12);
        onDuckInteracted?.Invoke("scissors");
    }

    private void TriggerSliceApart()
    {
        ResetVisualState();
        state = DuckDamageState.SlicedApart;
        stateTimer = 0f;
        leftHalf.localPosition = new Vector3(-0.042f, 0f, 0.025f);
        rightHalf.localPosition = new Vector3(0.042f, 0.026f, -0.025f);
        leftHalf.localRotation = Quaternion.Euler(14f, 0f, 22f);
        rightHalf.localRotation = Quaternion.Euler(-14f, 0f, -22f);
        PlayClip(snipClip != null ? snipClip : synthSnip, 0.78f, 0.86f);
        if (sparkParticles != null)
            sparkParticles.Emit(10);
        onDuckInteracted?.Invoke("knife");
    }

    private void TriggerCharred()
    {
        state = DuckDamageState.Charred;
        stateTimer = 0f;
        SetYellowColor(DuckCharred);
        if (burnParticles != null)
            burnParticles.Emit(16);
        PlayClip(sizzleClip != null ? sizzleClip : synthSizzle, 0.75f, 0.95f);
        onDuckInteracted?.Invoke("torch");
    }

    private Vector3 GetActiveToolWorldPos(ProstheticTool tool, HandSide side)
    {
        if (toolController != null)
        {
            GameObject visual = null;
            if (tool == ProstheticTool.Scissors) visual = toolController.scissorsVisual;
            else if (tool == ProstheticTool.Knife) visual = toolController.knifeVisual;
            else if (tool == ProstheticTool.Hammer) visual = toolController.hammerVisual;
            else if (tool == ProstheticTool.Torch) visual = toolController.torchVisual;

            if (visual != null)
            {
                toolController.GetToolZone(visual, new Vector3(0f, 0f, 0.06f), new Vector3(0.04f, 0.04f, 0.06f), false,
                    out Vector3 center, out _, out _);
                return center;
            }
        }
        return GetHandPokePosition(side);
    }

    private Vector3 GetTorchFlameWorldPos()
    {
        if (toolController != null && toolController.torchVisual != null)
        {
            toolController.GetToolZone(toolController.torchVisual, new Vector3(0f, 0f, 0.12f), new Vector3(0.05f, 0.05f, 0.09f), true,
                out Vector3 center, out _, out _);
            return center;
        }
        HandSide side = toolController != null ? toolController.prostheticSide : HandSide.Right;
        return GetHandPokePosition(side);
    }

    private Vector3 GetHandPokePosition(HandSide side)
    {
        if (frameSource != null && frameSource.IsRunning)
        {
            HandFrame frame = frameSource.GetFrame(side);
            if (frame != null && frame.IsTracked)
            {
                if (frame.IsValid(HandJoint.IndexTip))
                    return frame.GetPosition(HandJoint.IndexTip);
                if (frame.IsValid(HandJoint.Palm))
                    return frame.GetPosition(HandJoint.Palm);
                if (frame.IsValid(HandJoint.Wrist))
                    return frame.GetPosition(HandJoint.Wrist);
            }
        }
        return new Vector3(0f, -100f, 0f);
    }

    private void UpdateHammerVelocity()
    {
        if (toolController == null || toolController.currentTool != ProstheticTool.Hammer)
        {
            hasPrevHammerPos = false;
            smoothedHammerVel = Vector3.zero;
            return;
        }

        Vector3 probePos = GetActiveToolWorldPos(ProstheticTool.Hammer, toolController.prostheticSide);
        if (probePos.y < -50f)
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
    }

    private void SetYellowColor(Color c)
    {
        if (yellowMat == null)
            return;
        if (yellowMat.HasProperty("_BaseColor"))
            yellowMat.SetColor("_BaseColor", c);
        if (yellowMat.HasProperty("_Color"))
            yellowMat.SetColor("_Color", c);
    }

    private void SetStitchesActive(bool active)
    {
        if (stitchRings == null)
            return;
        float pulse = 0.7f + 0.3f * Mathf.Sin(Time.time * 14f);
        for (int i = 0; i < stitchRings.Length; i++)
        {
            if (stitchRings[i] != null)
            {
                stitchRings[i].SetActive(active);
                stitchRings[i].transform.localScale = new Vector3(0.024f * pulse, 0.007f, 0.007f);
            }
        }
    }

    private void PlayClip(AudioClip clip, float volume, float pitch)
    {
        if (audioSource == null || clip == null)
            return;
        audioSource.pitch = pitch;
        audioSource.PlayOneShot(clip, volume);
    }

    private static float EaseOutBack(float t)
    {
        float c1 = 1.70158f;
        float c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
    }

    private static void DestroySafe(UnityEngine.Object obj)
    {
        if (obj != null)
            Destroy(obj);
    }
}
