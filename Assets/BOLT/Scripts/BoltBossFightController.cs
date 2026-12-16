using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using VRPrototype;

public class BoltBossFightController : MonoBehaviour
{
    public bool IsActive { get; private set; }

    [Header("Optional Audio Overrides")]
    public AudioSource bossAudioSource;
    public AudioClip phaseStartClip;
    public AudioClip weakpointHitClip;
    public AudioClip laserChargeClip;
    public AudioClip laserBeamClip;
    public AudioClip bossHitClip;
    public AudioClip bossDefeatClip;
    public AudioClip[] phaseVoiceClips;
    public AudioClip[] hitVoiceClips;

    [Header("Laser hit: taser zap")]
    [Tooltip("When the laser touches the player, the view crackles with static and a taser buzz plays")]
    public bool taserOnLaserHit = true;
    [Tooltip("Leave empty for the built-in taser crackle")]
    public AudioClip taserClip;

    [Header("Ending: switch-off after victory")]
    [Tooltip("After BOLT's last line the picture collapses and goes black, like a TV being switched off")]
    public bool shutdownAfterVictory = true;
    [Tooltip("Pause between the end of BOLT's last line and the switch-off (seconds)")]
    public float shutdownDelayAfterVoice = 0.6f;
    [Tooltip("Leave empty for the built-in CRT switch-off sound")]
    public AudioClip shutdownClip;

    private IHandFrameSource frameSource;
    private ScissorsTool scissorsTool;

    private readonly List<Material> runtimeMaterials = new List<Material>();
    private readonly List<GameObject> activeWeakpoints = new List<GameObject>();
    private readonly List<AudioClip> synthClips = new List<AudioClip>();

    private AudioClip synthPhaseStart;
    private AudioClip synthWeakpointHit;
    private AudioClip synthLaserCharge;
    private AudioClip synthLaserBeam;
    private AudioClip synthBossHit;
    private AudioClip synthBossDefeat;

    private LineRenderer bossLaserLine;
    private Material laserMat;
    private Light laserGlowLight;
    private ParticleSystem impactSparks;
    private Material sparkMat;

    private float lastSnipTime = -10f;
    private bool skipPhaseRequested;
    private Vector3 prevHammerPos;
    private bool hasPrevHammerPos;
    private Vector3 smoothedHammerVel;
    private Vector3 prevRightHandPos;
    private bool hasPrevRightHandPos;
    private Vector3 smoothedRightHandVel;
    private Vector3 prevLeftHandPos;
    private bool hasPrevLeftHandPos;
    private Vector3 smoothedLeftHandVel;
    private float lastKnockTime = -10f;
    private float lastHitVoiceTime = -10f;
    private int hitVoiceCursor;

    private static readonly Color GreenScissors = new Color(0.18f, 0.92f, 0.42f, 1f);
    private static readonly Color OrangeTorch = new Color(1.0f, 0.54f, 0.10f, 1f);
    private static readonly Color RedKnife = new Color(1.0f, 0.22f, 0.30f, 1f);
    private static readonly Color BlueHammer = new Color(0.22f, 0.66f, 1.0f, 1f);

    private void Awake()
    {
        BuildSynthAudio();
        EnsureAudioSource();
    }

    private void OnDestroy()
    {
        if (scissorsTool != null)
            scissorsTool.onSnip.RemoveListener(OnScissorsSnip);

        ClearWeakpoints();
        if (bossLaserLine != null)
            Destroy(bossLaserLine.gameObject);
        if (impactSparks != null)
            Destroy(impactSparks.gameObject);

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
        if (!IsActive)
            return;

        Keyboard kb = Keyboard.current;
        if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.f9Key.wasPressedThisFrame))
            skipPhaseRequested = true;
    }

    private void EnsureAudioSource()
    {
        if (bossAudioSource == null)
        {
            bossAudioSource = gameObject.AddComponent<AudioSource>();
            bossAudioSource.playOnAwake = false;
            bossAudioSource.spatialBlend = 0.25f;
            bossAudioSource.minDistance = 2f;
            bossAudioSource.maxDistance = 18f;
        }
    }

    private void BuildSynthAudio()
    {
        if (synthPhaseStart != null)
            return;

        synthPhaseStart = CreateToneSweep("BossPhaseStart", 320f, 680f, 0.28f, 0.35f, false);
        synthWeakpointHit = CreateToneSweep("BossWeakpointHit", 920f, 280f, 0.20f, 0.48f, true);
        synthLaserCharge = CreateToneSweep("BossLaserCharge", 220f, 1180f, 0.85f, 0.36f, false);
        synthLaserBeam = CreateToneSweep("BossLaserBeam", 145f, 95f, 0.45f, 0.42f, true);
        synthBossHit = CreateImpactClip("BossHammerHit", 0.38f);
        synthBossDefeat = CreateToneSweep("BossDefeat", 640f, 95f, 0.95f, 0.48f, false);
    }

    private AudioClip CreateToneSweep(string clipName, float f0, float f1, float dur, float gain, bool gritty)
    {
        int sr = 22050;
        int len = Mathf.CeilToInt(sr * dur);
        float[] data = new float[len];
        float phase = 0f;
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / len;
            float env = Mathf.Sin(t * Mathf.PI);
            float f = Mathf.Lerp(f0, f1, t);
            phase += 2f * Mathf.PI * f / sr;
            float s = Mathf.Sin(phase);
            if (gritty)
                s = Mathf.Clamp(s * 2.2f, -0.85f, 0.85f);
            data[i] = s * env * gain;
        }
        AudioClip c = AudioClip.Create(clipName, len, 1, sr, false);
        c.SetData(data, 0);
        synthClips.Add(c);
        return c;
    }

    private AudioClip CreateImpactClip(string clipName, float dur)
    {
        int sr = 22050;
        int len = Mathf.CeilToInt(sr * dur);
        float[] data = new float[len];
        float phase = 0f;
        System.Random rng = new System.Random(42);
        for (int i = 0; i < len; i++)
        {
            float t = (float)i / len;
            float env = Mathf.Pow(1f - t, 1.8f);
            float f = Mathf.Lerp(210f, 48f, t);
            phase += 2f * Mathf.PI * f / sr;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            data[i] = (Mathf.Sin(phase) * 0.72f + noise * 0.42f) * env * 0.65f;
        }
        AudioClip c = AudioClip.Create(clipName, len, 1, sr, false);
        c.SetData(data, 0);
        synthClips.Add(c);
        return c;
    }

    private void OnScissorsSnip()
    {
        lastSnipTime = Time.time;
    }

    public IEnumerator RunBossFight(
        BoltController bolt,
        BoltTutorialUI ui,
        BoltTutorialEffects effects,
        HandTransformationController tools,
        HandGestureSystem gestures,
        BoltWristHoloWheel holoWheel,
        Transform playerHead,
        int tutorialInterruptCount)
    {
        if (IsActive)
            yield break;

        IsActive = true;
        EnsureAudioSource();
        BuildSynthAudio();
        LoadDefaultVoiceClips();
        ResolveHelpers(gestures);
        EnsureLaserAndSparks();
        hasPrevRightHandPos = false;
        hasPrevLeftHandPos = false;
        smoothedRightHandVel = Vector3.zero;
        smoothedLeftHandVel = Vector3.zero;
        if (ui != null) ui.HideSubtitle();

        yield return StartCoroutine(PhaseIntro(bolt, ui, playerHead, tutorialInterruptCount));
        yield return StartCoroutine(Phase1CutTethers(bolt, ui, effects, tools, gestures, holoWheel, playerHead));
        yield return StartCoroutine(Phase2MeltArmor(bolt, ui, effects, tools, gestures, holoWheel, playerHead));
        yield return StartCoroutine(Phase3SliceSeal(bolt, ui, effects, tools, gestures, holoWheel, playerHead));
        yield return StartCoroutine(Phase4HammerCore(bolt, ui, effects, tools, gestures, holoWheel, playerHead));
        yield return StartCoroutine(PhaseVictory(bolt, ui, holoWheel, playerHead));

        SetHighlightedTool(holoWheel, ProstheticTool.None);
        ClearWeakpoints();
        DisableLaser();
        IsActive = false;
    }

    private void ResolveHelpers(HandGestureSystem gestures)
    {
        if (gestures != null)
            frameSource = gestures.GetComponent<IHandFrameSource>();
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
    }

    private void EnsureLaserAndSparks()
    {
        if (bossLaserLine == null)
        {
            GameObject lrObj = new GameObject("BOLT_BossLaser");
            bossLaserLine = lrObj.AddComponent<LineRenderer>();
            bossLaserLine.useWorldSpace = true;
            bossLaserLine.positionCount = 2;
            bossLaserLine.startWidth = 0.01f;
            bossLaserLine.endWidth = 0.01f;

            Shader spriteShader = Shader.Find("Sprites/Default");
            if (spriteShader != null)
            {
                laserMat = new Material(spriteShader);
                laserMat.color = new Color(1f, 0.14f, 0.14f, 0.95f);
                runtimeMaterials.Add(laserMat);
                bossLaserLine.sharedMaterial = laserMat;
            }
            bossLaserLine.enabled = false;

            GameObject lightObj = new GameObject("LaserLight");
            lightObj.transform.SetParent(lrObj.transform, false);
            laserGlowLight = lightObj.AddComponent<Light>();
            laserGlowLight.type = LightType.Point;
            laserGlowLight.color = new Color(1f, 0.18f, 0.12f, 1f);
            laserGlowLight.range = 3.2f;
            laserGlowLight.intensity = 3.5f;
            laserGlowLight.enabled = false;
        }

        if (impactSparks == null)
        {
            GameObject spObj = new GameObject("BOLT_BossSparks");
            impactSparks = spObj.AddComponent<ParticleSystem>();
            impactSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = impactSparks.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.5f;
            main.startLifetime = 0.55f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.1f, 2.8f);
            main.startSize = 0.028f;
            main.startColor = new Color(0.35f, 0.96f, 1f, 1f);
            main.gravityModifier = 0.45f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = impactSparks.emission;
            em.enabled = true;
            em.rateOverTime = 0f;

            Shader spriteShader = Shader.Find("Sprites/Default");
            if (spriteShader != null)
            {
                sparkMat = new Material(spriteShader);
                sparkMat.color = Color.white;
                runtimeMaterials.Add(sparkMat);
                ParticleSystemRenderer pr = spObj.GetComponent<ParticleSystemRenderer>();
                if (pr != null)
                    pr.sharedMaterial = sparkMat;
            }
            impactSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    private IEnumerator PhaseIntro(BoltController bolt, BoltTutorialUI ui, Transform head, int interruptCount)
    {
        skipPhaseRequested = false;
        if (bolt != null)
        {
            bolt.SetEmotion(BoltEmotion.Angry);
            bolt.FlyTo(GetFrontPos(head, 1.12f, 0f, 0.06f), head);
        }

        PlaySfx(phaseStartClip != null ? phaseStartClip : synthPhaseStart, 0.72f);
        PlayVoiceSlot(0);

        if (ui != null)
            ui.ShowHint("B.O.L.T. BOSS", "Match tool color to target");

        float t = 0f;
        while (t < 4.2f && !skipPhaseRequested)
        {
            t += Time.deltaTime;
            yield return null;
        }
        skipPhaseRequested = false;
    }

    private IEnumerator Phase1CutTethers(
        BoltController bolt,
        BoltTutorialUI ui,
        BoltTutorialEffects effects,
        HandTransformationController tools,
        HandGestureSystem gestures,
        BoltWristHoloWheel holoWheel,
        Transform head)
    {
        skipPhaseRequested = false;
        ClearWeakpoints();

        GameObject leftTether = CreateTetherWeakpoint("Weakpoint_LeftTether", GreenScissors);
        GameObject rightTether = CreateTetherWeakpoint("Weakpoint_RightTether", GreenScissors);
        bool leftCut = false;
        bool rightCut = false;
        float leftHold = 0f;
        float rightHold = 0f;

        if (bolt != null)
        {
            bolt.SetEmotion(BoltEmotion.Troll);
            bolt.FlyTo(GetFrontPos(head, 0.70f, 0f, 0.02f), head);
        }

        PlaySfx(phaseStartClip != null ? phaseStartClip : synthPhaseStart, 0.65f);
        PlayVoiceSlot(1);

        if (ui != null)
            ui.ShowHint("1/4: SCISSORS", "Tap GREEN -> Cut 2 cables");

        float swaySeed = 0f;
        while ((!leftCut || !rightCut) && !skipPhaseRequested)
        {
            swaySeed += Time.deltaTime;
            UpdateForearmHighlight(holoWheel, tools, ProstheticTool.Scissors);
            UpdatePhysicalPushAndBonk(bolt, tools, gestures, head);

            if (bolt != null && head != null && !bolt.IsFlying)
            {
                bolt.FaceTowards(head.position, 1.4f);
            }

            Vector3 center = bolt != null ? bolt.BodyCenter : GetFrontPos(head, 0.74f, 0f, 0f);
            Vector3 rightDir = head != null ? head.right : Vector3.forward;
            rightDir.y = 0f;
            if (rightDir.sqrMagnitude < 0.001f)
                rightDir = Vector3.forward;
            rightDir.Normalize();

            Vector3 toPlayer = head != null ? (head.position - center) : Vector3.left;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 0.001f)
                toPlayer = Vector3.left;
            toPlayer.Normalize();

            float bobSide = Mathf.Sin(swaySeed * 0.65f) * 0.05f;
            Vector3 leftPos = center - rightDir * 0.25f + toPlayer * 0.14f + rightDir * bobSide - Vector3.up * 0.10f;
            Vector3 rightPos = center + rightDir * 0.25f + toPlayer * 0.14f + rightDir * bobSide - Vector3.up * 0.10f;

            if (!leftCut)
            {
                leftTether.transform.position = leftPos;
                PulseWeakpointRing(leftTether, 1f);
            }
            if (!rightCut)
            {
                rightTether.transform.position = rightPos;
                PulseWeakpointRing(rightTether, 1f);
            }

            bool equipped = tools != null && tools.currentTool == ProstheticTool.Scissors;
            if (ui != null && equipped)
                ui.UpdateHintBody("Snip the 2 GREEN cables");

            if (equipped)
            {
                Vector3 tip = GetToolWorldPos(tools, gestures, ProstheticTool.Scissors);
                HandSide side = tools.prostheticSide;
                bool scissorsPose = gestures != null && gestures.GetGesture(side) == HandGesture.Scissors;
                bool recentSnip = Time.time - lastSnipTime <= 0.35f;

                if (!leftCut && Vector3.Distance(tip, leftPos) <= 0.21f)
                {
                    if (recentSnip)
                    {
                        lastSnipTime = -10f;
                        leftCut = true;
                    }
                    else if (scissorsPose)
                    {
                        leftHold += Time.deltaTime;
                        if (leftHold >= 0.32f)
                            leftCut = true;
                    }

                    if (leftCut)
                        OnTetherSevered(leftTether, leftPos, bolt, ui, rightCut ? 1f : 0.5f);
                }
                else
                {
                    leftHold = Mathf.Max(0f, leftHold - Time.deltaTime);
                }

                if (!rightCut && Vector3.Distance(tip, rightPos) <= 0.21f)
                {
                    if (recentSnip)
                    {
                        lastSnipTime = -10f;
                        rightCut = true;
                    }
                    else if (scissorsPose)
                    {
                        rightHold += Time.deltaTime;
                        if (rightHold >= 0.32f)
                            rightCut = true;
                    }

                    if (rightCut)
                        OnTetherSevered(rightTether, rightPos, bolt, ui, leftCut ? 1f : 0.5f);
                }
                else
                {
                    rightHold = Mathf.Max(0f, rightHold - Time.deltaTime);
                }
            }

            yield return null;
        }

        skipPhaseRequested = false;
        ClearWeakpoints();
        SetHighlightedTool(holoWheel, ProstheticTool.None);
        if (effects != null) effects.PlayStepDone();
        if (ui != null) ui.ShowHintComplete("1/4: TETHERS CUT");
        yield return new WaitForSeconds(1.8f);
    }

    private void OnTetherSevered(GameObject tetherObj, Vector3 pos, BoltController bolt, BoltTutorialUI ui, float progress)
    {
        if (tetherObj != null)
            tetherObj.SetActive(false);
        EmitSparks(pos, GreenScissors, 22);
        PlaySfx(weakpointHitClip != null ? weakpointHitClip : synthWeakpointHit, 0.8f);
        if (bolt != null)
            bolt.SetEmotion(BoltEmotion.Angry);
        if (ui != null)
            ui.SetHintProgress(progress);
    }

    private IEnumerator Phase2MeltArmor(
        BoltController bolt,
        BoltTutorialUI ui,
        BoltTutorialEffects effects,
        HandTransformationController tools,
        HandGestureSystem gestures,
        BoltWristHoloWheel holoWheel,
        Transform head)
    {
        skipPhaseRequested = false;
        ClearWeakpoints();

        GameObject armorLock = CreateChestWeakpoint("Weakpoint_ArmorLock", OrangeTorch, new Vector3(0.11f, 0.085f, 0.04f), true);
        Renderer lockRend = armorLock.GetComponentInChildren<Renderer>();
        float meltProgress = 0f;
        bool wasTorchLit = false;

        if (ui != null)
            ui.ShowHint("2/4: BLOWTORCH", "Tap ORANGE -> Dodge laser");
        PlayVoiceSlot(2);

        float readyWait = 0f;
        while (readyWait < 1.2f && !skipPhaseRequested)
        {
            readyWait += Time.deltaTime;
            UpdateForearmHighlight(holoWheel, tools, ProstheticTool.Torch);
            UpdateChestWeakpointPose(armorLock, bolt, head, 0.22f);
            PulseWeakpointRing(armorLock, 1f);
            yield return null;
        }

        while (meltProgress < 1f && !skipPhaseRequested)
        {
            UpdateForearmHighlight(holoWheel, tools, ProstheticTool.Torch);
            UpdatePhysicalPushAndBonk(bolt, tools, gestures, head);

            if (bolt != null)
            {
                bolt.SetEmotion(BoltEmotion.Angry);
                bolt.FlyTo(GetFrontPos(head, 1.15f, 0f, 0.08f), head);
            }
            if (ui != null)
                ui.UpdateHintBody("RED LASER — Lean aside");

            PlaySfx(laserChargeClip != null ? laserChargeClip : synthLaserCharge, 0.65f);

            float warnTimer = 0f;
            while (warnTimer < 1.8f && meltProgress < 1f && !skipPhaseRequested)
            {
                warnTimer += Time.deltaTime;
                UpdateForearmHighlight(holoWheel, tools, ProstheticTool.Torch);
                UpdatePhysicalPushAndBonk(bolt, tools, gestures, head);
                Vector3 center = UpdateChestWeakpointPose(armorLock, bolt, head, 0.22f);
                PulseWeakpointRing(armorLock, 0.85f);

                if (head != null)
                {
                    Vector3 target = head.position + head.right * -0.45f;
                    ShowLaser(center, target, 0.008f, new Color(1f, 0.25f, 0.25f, 0.6f), 1.4f);
                }
                yield return null;
            }

            if (skipPhaseRequested)
                break;

            PlaySfx(laserBeamClip != null ? laserBeamClip : synthLaserBeam, 0.72f);
            float sweepTimer = 0f;
            bool playerTagged = false;
            Vector3 lockedForward = head != null ? head.forward : Vector3.left;
            lockedForward.y = 0f;
            if (lockedForward.sqrMagnitude < 0.001f) lockedForward = Vector3.left;
            lockedForward.Normalize();
            Vector3 lockedRight = Vector3.Cross(Vector3.up, lockedForward).normalized;
            float beamHeight = head != null ? head.position.y - 0.04f : 1.5f;
            Vector3 beamPivot = (head != null ? head.position : Vector3.zero) - lockedForward * 0.1f;

            while (sweepTimer < 2.2f && !skipPhaseRequested)
            {
                sweepTimer += Time.deltaTime;
                UpdateForearmHighlight(holoWheel, tools, ProstheticTool.Torch);
                UpdatePhysicalPushAndBonk(bolt, tools, gestures, head);
                Vector3 center = UpdateChestWeakpointPose(armorLock, bolt, head, 0.22f);

                float u = Mathf.Clamp01(sweepTimer / 2.2f);
                float sideOffset = Mathf.Lerp(-0.62f, 0.62f, u);
                Vector3 beamEnd = new Vector3(beamPivot.x, beamHeight, beamPivot.z) + lockedRight * sideOffset + lockedForward * 0.4f;
                ShowLaser(center, beamEnd, 0.036f, new Color(1f, 0.08f, 0.06f, 1f), 4.5f);

                if (!playerTagged && head != null)
                {
                    float headDist = DistancePointToSegment(head.position, center, beamEnd);
                    if (headDist < 0.17f)
                    {
                        playerTagged = true;
                        if (bolt != null)
                            bolt.SetEmotion(BoltEmotion.Laugh);
                        PlaySfx(weakpointHitClip != null ? weakpointHitClip : synthWeakpointHit, 0.55f);
                        if (taserOnLaserHit)
                            BoltTaserEffect.Play(head, taserClip);
                    }
                }
                yield return null;
            }

            DisableLaser();
            if (skipPhaseRequested)
                break;

            if (bolt != null)
            {
                bolt.SetEmotion(BoltEmotion.Sad);
                bolt.FlyTo(GetFrontPos(head, 0.66f, 0f, -0.02f), head);
            }
            if (ui != null)
                ui.UpdateHintBody("Melt ORANGE lock");

            float coolTimer = 0f;
            while (coolTimer < 7.5f && meltProgress < 1f && !skipPhaseRequested)
            {
                coolTimer += Time.deltaTime;
                UpdateForearmHighlight(holoWheel, tools, ProstheticTool.Torch);
                UpdatePhysicalPushAndBonk(bolt, tools, gestures, head);
                Vector3 lockPos = UpdateChestWeakpointPose(armorLock, bolt, head, 0.22f);
                PulseWeakpointRing(armorLock, 1.15f);

                if (bolt != null && head != null && !bolt.IsFlying)
                    bolt.FaceTowards(head.position, 1.4f);

                bool torchReady = tools != null && gestures != null &&
                                  tools.currentTool == ProstheticTool.Torch &&
                                  gestures.GetGesture(tools.prostheticSide) == HandGesture.Torch;

                if (torchReady)
                {
                    Vector3 flamePos = GetToolWorldPos(tools, gestures, ProstheticTool.Torch, true);
                    if (Vector3.Distance(flamePos, lockPos) <= 0.40f)
                    {
                        meltProgress = Mathf.Clamp01(meltProgress + Time.deltaTime / 1.6f);
                        if (ui != null)
                            ui.SetHintProgress(meltProgress);
                        if (!wasTorchLit)
                        {
                            EmitSparks(lockPos, OrangeTorch, 10);
                            wasTorchLit = true;
                        }
                        if (lockRend != null && lockRend.material != null && lockRend.material.HasProperty("_EmissionColor"))
                        {
                            Color hot = Color.Lerp(OrangeTorch * 1.25f, Color.white * 2.0f, meltProgress);
                            lockRend.material.SetColor("_EmissionColor", hot);
                        }
                    }
                    else
                    {
                        wasTorchLit = false;
                    }
                }
                else
                {
                    wasTorchLit = false;
                }

                yield return null;
            }
        }

        skipPhaseRequested = false;
        DisableLaser();
        Vector3 shatterPos = armorLock != null ? armorLock.transform.position : GetFrontPos(head, 0.7f, 0f, 0f);
        EmitSparks(shatterPos, OrangeTorch, 30);
        PlaySfx(weakpointHitClip != null ? weakpointHitClip : synthWeakpointHit, 0.85f);
        ClearWeakpoints();
        SetHighlightedTool(holoWheel, ProstheticTool.None);
        if (effects != null) effects.PlayStepDone();
        if (ui != null) ui.ShowHintComplete("2/4: ARMOR MELTED");
        yield return new WaitForSeconds(1.8f);
    }

    private IEnumerator Phase3SliceSeal(
        BoltController bolt,
        BoltTutorialUI ui,
        BoltTutorialEffects effects,
        HandTransformationController tools,
        HandGestureSystem gestures,
        BoltWristHoloWheel holoWheel,
        Transform head)
    {
        skipPhaseRequested = false;
        ClearWeakpoints();

        GameObject redSeal = CreateChestWeakpoint("Weakpoint_CoreSeal", RedKnife, new Vector3(0.18f, 0.032f, 0.03f), false);
        float sliceProgress = 0f;
        float nextStrafeTime = Time.time + 4.8f;
        float targetSide = 0.14f;

        if (bolt != null)
        {
            bolt.SetEmotion(BoltEmotion.Angry);
            bolt.FlyTo(GetFrontPos(head, 0.68f, 0f, 0.02f), head);
        }

        PlaySfx(phaseStartClip != null ? phaseStartClip : synthPhaseStart, 0.68f);
        PlayVoiceSlot(3);

        if (ui != null)
            ui.ShowHint("3/4: KNIFE", "Tap RED -> Slice seal");

        float sparkTimer = 0f;
        while (sliceProgress < 1f && !skipPhaseRequested)
        {
            UpdateForearmHighlight(holoWheel, tools, ProstheticTool.Knife);
            UpdatePhysicalPushAndBonk(bolt, tools, gestures, head);

            if (Time.time >= nextStrafeTime && bolt != null)
            {
                nextStrafeTime = Time.time + 5.0f;
                targetSide = -targetSide;
                bolt.SetEmotion(targetSide > 0f ? BoltEmotion.Troll : BoltEmotion.Angry);
                bolt.FlyTo(GetFrontPos(head, 0.68f, targetSide, UnityEngine.Random.Range(-0.03f, 0.06f)), head);
            }

            if (bolt != null && head != null && !bolt.IsFlying)
                bolt.FaceTowards(head.position, 1.5f);

            Vector3 sealPos = UpdateChestWeakpointPose(redSeal, bolt, head, 0.22f);
            PulseWeakpointRing(redSeal, 1.0f);

            bool knifeReady = tools != null && tools.currentTool == ProstheticTool.Knife;
            if (ui != null && knifeReady)
                ui.UpdateHintBody("Hold flat blade on RED seal");

            bool gestureOk = knifeReady && gestures != null && gestures.GetGesture(tools.prostheticSide) == HandGesture.Knife;
            if (gestureOk)
            {
                Vector3 bladePos = GetToolWorldPos(tools, gestures, ProstheticTool.Knife);
                if (Vector3.Distance(bladePos, sealPos) <= 0.24f)
                {
                    sliceProgress = Mathf.Clamp01(sliceProgress + Time.deltaTime / 1.2f);
                    if (ui != null)
                        ui.SetHintProgress(sliceProgress);

                    sparkTimer += Time.deltaTime;
                    if (sparkTimer >= 0.14f)
                    {
                        sparkTimer = 0f;
                        EmitSparks(sealPos, RedKnife, 8);
                    }
                }
            }

            yield return null;
        }

        skipPhaseRequested = false;
        EmitSparks(redSeal != null ? redSeal.transform.position : GetFrontPos(head, 0.7f, 0f, 0f), RedKnife, 28);
        PlaySfx(weakpointHitClip != null ? weakpointHitClip : synthWeakpointHit, 0.85f);
        ClearWeakpoints();
        SetHighlightedTool(holoWheel, ProstheticTool.None);
        if (effects != null) effects.PlayStepDone();
        if (ui != null) ui.ShowHintComplete("3/4: SEAL SLICED");
        yield return new WaitForSeconds(1.8f);
    }

    private IEnumerator Phase4HammerCore(
        BoltController bolt,
        BoltTutorialUI ui,
        BoltTutorialEffects effects,
        HandTransformationController tools,
        HandGestureSystem gestures,
        BoltWristHoloWheel holoWheel,
        Transform head)
    {
        skipPhaseRequested = false;
        hasPrevHammerPos = false;
        smoothedHammerVel = Vector3.zero;
        ClearWeakpoints();

        GameObject blueCore = CreateChestWeakpoint("Weakpoint_ExposedCore", BlueHammer, new Vector3(0.105f, 0.105f, 0.105f), true);

        if (bolt != null)
        {
            bolt.SetEmotion(BoltEmotion.Sad);
            bolt.FlyTo(GetFrontPos(head, 0.62f, 0f, -0.02f), head);
        }

        PlaySfx(phaseStartClip != null ? phaseStartClip : synthPhaseStart, 0.72f);

        if (ui != null)
            ui.ShowHint("4/4: HAMMER", "Tap BLUE -> Smash core");

        bool knockedOut = false;
        Vector3 finalKnockImpulse = Vector3.zero;
        while (!knockedOut && !skipPhaseRequested)
        {
            UpdateForearmHighlight(holoWheel, tools, ProstheticTool.Hammer);

            if (bolt != null && head != null && !bolt.IsFlying)
                bolt.FaceTowards(head.position, 1.6f);

            Vector3 corePos = UpdateChestWeakpointPose(blueCore, bolt, head, 0.24f);
            float throb = 1f + 0.10f * Mathf.Sin(Time.time * 5.5f);
            if (blueCore != null)
                blueCore.transform.localScale = Vector3.one * throb;

            bool hammerSelected = tools != null && tools.currentTool == ProstheticTool.Hammer;
            if (ui != null && hammerSelected)
                ui.UpdateHintBody("Swing fist at BLUE core");

            bool fistReady = hammerSelected && gestures != null && gestures.GetGesture(tools.prostheticSide) == HandGesture.Fist;
            if (fistReady)
            {
                Vector3 hammerPos = GetToolWorldPos(tools, gestures, ProstheticTool.Hammer);
                if (hasPrevHammerPos && Time.deltaTime > 0f)
                {
                    Vector3 rawVel = Vector3.ClampMagnitude((hammerPos - prevHammerPos) / Time.deltaTime, 9f);
                    smoothedHammerVel = Vector3.Lerp(smoothedHammerVel, rawVel, 1f - Mathf.Exp(-14f * Time.deltaTime));
                }
                prevHammerPos = hammerPos;
                hasPrevHammerPos = true;

                Vector3 boltPos = bolt != null ? bolt.BodyCenter : corePos;
                bool hitTarget = Vector3.Distance(hammerPos, corePos) <= 0.28f || Vector3.Distance(hammerPos, boltPos) <= 0.28f;
                if (hitTarget && smoothedHammerVel.magnitude >= 0.55f)
                {
                    Vector3 aimTarget = Vector3.Distance(hammerPos, corePos) <= Vector3.Distance(hammerPos, boltPos) ? corePos : boltPos;
                    Vector3 toCore = (aimTarget - hammerPos).normalized;
                    if (Vector3.Dot(smoothedHammerVel, toCore) >= 0.22f)
                    {
                        finalKnockImpulse = smoothedHammerVel.normalized * 5.2f + Vector3.up * 0.9f;
                        knockedOut = true;
                    }
                }
            }
            else
            {
                hasPrevHammerPos = false;
                smoothedHammerVel = Vector3.zero;
            }

            if (!knockedOut)
                UpdatePhysicalPushAndBonk(bolt, tools, gestures, head, false);

            yield return null;
        }

        skipPhaseRequested = false;
        Vector3 hitPos = blueCore != null ? blueCore.transform.position : GetFrontPos(head, 0.62f, 0f, 0f);
        EmitSparks(hitPos, BlueHammer, 48);
        PlaySfx(bossHitClip != null ? bossHitClip : synthBossHit, 0.95f);
        if (bolt != null)
        {
            if (finalKnockImpulse.sqrMagnitude < 0.1f && head != null)
                finalKnockImpulse = (bolt.BodyCenter - head.position).normalized * 4.5f + Vector3.up * 0.8f;
            bolt.ApplyKnockback(finalKnockImpulse, 2.8f);
        }
        ClearWeakpoints();
        SetHighlightedTool(holoWheel, ProstheticTool.None);
        if (effects != null) effects.PlayStepDone();
    }

    private IEnumerator PhaseVictory(BoltController bolt, BoltTutorialUI ui, BoltWristHoloWheel holoWheel, Transform head)
    {
        SetHighlightedTool(holoWheel, ProstheticTool.None);
        ClearWeakpoints();
        DisableLaser();

        PlaySfx(bossDefeatClip != null ? bossDefeatClip : synthBossDefeat, 0.82f);
        PlayVoiceSlot(4);
        float voiceLength = phaseVoiceClips != null && phaseVoiceClips.Length > 4 && phaseVoiceClips[4] != null
            ? phaseVoiceClips[4].length
            : 0f;

        if (bolt != null)
        {
            bolt.SetEmotion(BoltEmotion.Sad);
            bolt.FlyTo(GetFrontPos(head, 1.55f, 0.12f, -0.18f), head);
        }

        if (ui != null)
            ui.ShowHintComplete("B.O.L.T. DEFEATED");

        // Wait until BOLT has finished speaking (and at least the old 4.5 s)
        float victoryDuration = Mathf.Max(4.5f, voiceLength + (shutdownAfterVictory ? shutdownDelayAfterVoice : 0f));
        float victoryTimer = 0f;
        while (victoryTimer < victoryDuration)
        {
            victoryTimer += Time.deltaTime;
            UpdatePhysicalPushAndBonk(bolt, null, null, head);
            yield return null;
        }

        if (ui != null)
        {
            ui.HideSubtitle();
            ui.HideHint();
        }

        if (shutdownAfterVictory)
        {
            BoltShutdownEffect fx = BoltShutdownEffect.Play(head, shutdownClip);
            while (fx != null && !fx.IsDone)
                yield return null;

            // Keep it black under everything else too
            if (ui != null)
                ui.SetBlackout(true, string.Empty);
        }
    }

    private void LoadDefaultVoiceClips()
    {
        string[] phaseNames =
        {
            "VO_Boss_00_Intro_Breach",
            "VO_Boss_01_Phase1_Scissors",
            "VO_Boss_02_Phase2_Armor",
            "VO_Boss_03_Phase3_Titanium",
            "VO_Boss_04_Defeat"
        };

        if (phaseVoiceClips == null || phaseVoiceClips.Length < phaseNames.Length)
        {
            AudioClip[] expanded = new AudioClip[phaseNames.Length];
            if (phaseVoiceClips != null)
                Array.Copy(phaseVoiceClips, expanded, Mathf.Min(phaseVoiceClips.Length, phaseNames.Length));
            phaseVoiceClips = expanded;
        }

        for (int i = 0; i < phaseNames.Length; i++)
        {
            if (phaseVoiceClips[i] == null)
                phaseVoiceClips[i] = Resources.Load<AudioClip>("Audio/Voice_L2/" + phaseNames[i]);
        }

        string[] hitNames =
        {
            "VO_Hit_01_Ouch",
            "VO_Hit_02_StopIt",
            "VO_Hit_03_ComeOn"
        };

        if (hitVoiceClips == null || hitVoiceClips.Length == 0)
        {
            hitVoiceClips = new AudioClip[hitNames.Length];
            for (int i = 0; i < hitNames.Length; i++)
                hitVoiceClips[i] = Resources.Load<AudioClip>("Audio/Voice_L2/" + hitNames[i]);
        }
    }

    private void UpdatePhysicalPushAndBonk(
        BoltController bolt,
        HandTransformationController tools,
        HandGestureSystem gestures,
        Transform head,
        bool allowHammerWhack = true)
    {
        if (bolt == null)
            return;

        float dt = Time.deltaTime;
        bool hasRight = false;
        Vector3 rightPos = Vector3.zero;
        bool isHammer = allowHammerWhack && tools != null && tools.currentTool == ProstheticTool.Hammer;

        if (isHammer && tools.hammerVisual != null)
        {
            tools.GetToolZone(tools.hammerVisual, new Vector3(0f, 0f, 0.06f), new Vector3(0.05f, 0.05f, 0.07f), false, out rightPos, out _, out _);
            hasRight = true;
        }
        else if (frameSource != null && frameSource.IsRunning)
        {
            HandSide rightSide = tools != null ? tools.prostheticSide : HandSide.Right;
            HandFrame rf = frameSource.GetFrame(rightSide);
            if (rf != null && rf.IsTracked)
            {
                if (rf.IsValid(HandJoint.Palm))
                {
                    rightPos = rf.GetPosition(HandJoint.Palm);
                    hasRight = true;
                }
                else if (rf.IsValid(HandJoint.IndexTip))
                {
                    rightPos = rf.GetPosition(HandJoint.IndexTip);
                    hasRight = true;
                }
            }
        }

        if (hasRight)
        {
            if (hasPrevRightHandPos && dt > 0f)
            {
                Vector3 rawV = Vector3.ClampMagnitude((rightPos - prevRightHandPos) / dt, 10f);
                smoothedRightHandVel = Vector3.Lerp(smoothedRightHandVel, rawV, 1f - Mathf.Exp(-14f * dt));
            }
            prevRightHandPos = rightPos;
            hasPrevRightHandPos = true;
        }
        else
        {
            hasPrevRightHandPos = false;
            smoothedRightHandVel = Vector3.zero;
        }

        bool hasLeft = false;
        Vector3 leftPos = Vector3.zero;
        if (frameSource != null && frameSource.IsRunning)
        {
            HandSide leftSide = (tools != null && tools.prostheticSide == HandSide.Left) ? HandSide.Right : HandSide.Left;
            HandFrame lf = frameSource.GetFrame(leftSide);
            if (lf != null && lf.IsTracked)
            {
                if (lf.IsValid(HandJoint.Palm))
                {
                    leftPos = lf.GetPosition(HandJoint.Palm);
                    hasLeft = true;
                }
                else if (lf.IsValid(HandJoint.IndexTip))
                {
                    leftPos = lf.GetPosition(HandJoint.IndexTip);
                    hasLeft = true;
                }
            }
        }

        if (hasLeft)
        {
            if (hasPrevLeftHandPos && dt > 0f)
            {
                Vector3 rawV = Vector3.ClampMagnitude((leftPos - prevLeftHandPos) / dt, 10f);
                smoothedLeftHandVel = Vector3.Lerp(smoothedLeftHandVel, rawV, 1f - Mathf.Exp(-14f * dt));
            }
            prevLeftHandPos = leftPos;
            hasPrevLeftHandPos = true;
        }
        else
        {
            hasPrevLeftHandPos = false;
            smoothedLeftHandVel = Vector3.zero;
        }

        if (Time.time - lastKnockTime < 0.42f)
            return;

        Vector3 bodyCenter = bolt.BodyCenter;

        if (isHammer && hasRight && Vector3.Distance(rightPos, bodyCenter) <= 0.29f && smoothedRightHandVel.magnitude >= 0.45f)
        {
            Vector3 dir = smoothedRightHandVel.magnitude > 0.1f ? smoothedRightHandVel.normalized : (bodyCenter - rightPos).normalized;
            float speed = Mathf.Clamp(smoothedRightHandVel.magnitude * 2.4f, 3.0f, 6.2f);
            bolt.ApplyKnockback(dir * speed + Vector3.up * 0.75f, 2.2f);
            EmitSparks(bodyCenter, BlueHammer, 18);
            PlaySfx(bossHitClip != null ? bossHitClip : synthBossHit, 0.78f);
            bolt.SetEmotion(BoltEmotion.Angry);
            PlayHitBark();
            lastKnockTime = Time.time;
            return;
        }

        bool rightBarePush = hasRight && !isHammer && (tools == null || tools.currentTool == ProstheticTool.None || Vector3.Distance(rightPos, bodyCenter) <= 0.19f);
        if (rightBarePush && Vector3.Distance(rightPos, bodyCenter) <= 0.22f && (smoothedRightHandVel.magnitude >= 0.22f || Vector3.Distance(rightPos, bodyCenter) <= 0.15f))
        {
            Vector3 pushDir = smoothedRightHandVel.magnitude >= 0.22f ? smoothedRightHandVel.normalized : (bodyCenter - rightPos).normalized;
            float pushSpeed = Mathf.Clamp(Mathf.Max(smoothedRightHandVel.magnitude, 0.85f) * 1.75f, 1.5f, 3.6f);
            bolt.ApplyKnockback(pushDir * pushSpeed + Vector3.up * 0.22f, 1.15f);
            EmitSparks(bodyCenter, new Color(0.4f, 0.95f, 1f, 1f), 8);
            PlaySfx(weakpointHitClip != null ? weakpointHitClip : synthWeakpointHit, 0.42f);
            bolt.SetEmotion(BoltEmotion.Angry);
            PlayHitBark();
            lastKnockTime = Time.time;
            return;
        }

        if (hasLeft && Vector3.Distance(leftPos, bodyCenter) <= 0.22f && (smoothedLeftHandVel.magnitude >= 0.22f || Vector3.Distance(leftPos, bodyCenter) <= 0.15f))
        {
            Vector3 pushDir = smoothedLeftHandVel.magnitude >= 0.22f ? smoothedLeftHandVel.normalized : (bodyCenter - leftPos).normalized;
            float pushSpeed = Mathf.Clamp(Mathf.Max(smoothedLeftHandVel.magnitude, 0.85f) * 1.75f, 1.5f, 3.6f);
            bolt.ApplyKnockback(pushDir * pushSpeed + Vector3.up * 0.22f, 1.15f);
            EmitSparks(bodyCenter, new Color(0.4f, 0.95f, 1f, 1f), 8);
            PlaySfx(weakpointHitClip != null ? weakpointHitClip : synthWeakpointHit, 0.42f);
            bolt.SetEmotion(BoltEmotion.Angry);
            PlayHitBark();
            lastKnockTime = Time.time;
        }
    }

    private void PlayHitBark()
    {
        if (Time.time - lastHitVoiceTime < 1.5f || hitVoiceClips == null || hitVoiceClips.Length == 0)
            return;

        AudioClip clip = hitVoiceClips[hitVoiceCursor % hitVoiceClips.Length];
        hitVoiceCursor++;
        if (clip != null && bossAudioSource != null)
        {
            lastHitVoiceTime = Time.time;
            bossAudioSource.PlayOneShot(clip, 0.88f);
        }
    }

    private GameObject CreateTetherWeakpoint(string name, Color color)
    {
        GameObject root = new GameObject(name);
        activeWeakpoints.Add(root);

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) urpLit = Shader.Find("Standard");
        Material mat = CreateGlowMat(urpLit, color, 1.15f);

        GameObject cable = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        cable.name = "Cable";
        DestroyCollider(cable);
        cable.transform.SetParent(root.transform, false);
        cable.transform.localScale = new Vector3(0.022f, 0.095f, 0.022f);
        Renderer cr = cable.GetComponent<Renderer>();
        if (cr != null) cr.sharedMaterial = mat;

        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ring.name = "TargetOrb";
        DestroyCollider(ring);
        ring.transform.SetParent(root.transform, false);
        ring.transform.localPosition = Vector3.zero;
        ring.transform.localScale = new Vector3(0.056f, 0.056f, 0.056f);
        Renderer rr = ring.GetComponent<Renderer>();
        if (rr != null) rr.sharedMaterial = mat;

        return root;
    }

    private GameObject CreateChestWeakpoint(string name, Color color, Vector3 scale, bool useSphere)
    {
        GameObject root = new GameObject(name);
        activeWeakpoints.Add(root);

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) urpLit = Shader.Find("Standard");
        Material mat = CreateGlowMat(urpLit, color, 1.15f);

        GameObject mesh = GameObject.CreatePrimitive(useSphere ? PrimitiveType.Sphere : PrimitiveType.Cube);
        mesh.name = "TargetMesh";
        DestroyCollider(mesh);
        mesh.transform.SetParent(root.transform, false);
        mesh.transform.localScale = scale;
        Renderer r = mesh.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = mat;

        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ring.name = "RingAccent";
        DestroyCollider(ring);
        ring.transform.SetParent(root.transform, false);
        ring.transform.localScale = new Vector3(scale.x * 1.16f, Mathf.Max(0.01f, scale.y * 0.25f), scale.z * 1.16f);
        Renderer rr = ring.GetComponent<Renderer>();
        if (rr != null) rr.sharedMaterial = mat;

        return root;
    }

    private Vector3 UpdateChestWeakpointPose(GameObject wp, BoltController bolt, Transform head, float frontOffset)
    {
        Vector3 center = bolt != null ? bolt.BodyCenter : GetFrontPos(head, 0.7f, 0f, 0f);
        Vector3 toPlayer = head != null ? (head.position - center) : Vector3.left;
        toPlayer.y *= 0.35f;
        if (toPlayer.sqrMagnitude < 0.0001f) toPlayer = Vector3.left;
        toPlayer.Normalize();

        Vector3 pos = center + toPlayer * frontOffset - Vector3.up * 0.11f;
        if (wp != null)
        {
            wp.transform.position = pos;
            wp.transform.rotation = Quaternion.LookRotation(toPlayer, Vector3.up);
        }
        return pos;
    }

    private void PulseWeakpointRing(GameObject wp, float baseMult)
    {
        if (wp == null)
            return;
        float s = baseMult * (1f + 0.12f * Mathf.Sin(Time.time * 8f));
        wp.transform.localScale = Vector3.one * s;
    }

    private Material CreateGlowMat(Shader shader, Color color, float emissionPower)
    {
        Material m = new Material(shader);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        m.EnableKeyword("_EMISSION");
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", color * emissionPower);
        runtimeMaterials.Add(m);
        return m;
    }

    private void ClearWeakpoints()
    {
        for (int i = 0; i < activeWeakpoints.Count; i++)
        {
            if (activeWeakpoints[i] != null)
                Destroy(activeWeakpoints[i]);
        }
        activeWeakpoints.Clear();
    }

    private void UpdateForearmHighlight(BoltWristHoloWheel holoWheel, HandTransformationController tools, ProstheticTool requiredTool)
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

    private Vector3 GetToolWorldPos(HandTransformationController tools, HandGestureSystem gestures, ProstheticTool tool, bool startAtTip = false)
    {
        if (tools != null)
        {
            GameObject visual = null;
            if (tool == ProstheticTool.Scissors) visual = tools.scissorsVisual;
            else if (tool == ProstheticTool.Torch) visual = tools.torchVisual;
            else if (tool == ProstheticTool.Knife) visual = tools.knifeVisual;
            else if (tool == ProstheticTool.Hammer) visual = tools.hammerVisual;

            if (visual != null)
            {
                Vector3 centerOff = startAtTip ? new Vector3(0f, 0f, 0.12f) : new Vector3(0f, 0f, 0.06f);
                Vector3 halfExt = startAtTip ? new Vector3(0.05f, 0.05f, 0.09f) : new Vector3(0.04f, 0.04f, 0.06f);
                tools.GetToolZone(visual, centerOff, halfExt, startAtTip, out Vector3 c, out _, out _);
                return c;
            }
        }

        HandSide side = tools != null ? tools.prostheticSide : HandSide.Right;
        if (frameSource != null && frameSource.IsRunning)
        {
            HandFrame frame = frameSource.GetFrame(side);
            if (frame != null && frame.IsTracked)
            {
                if (frame.IsValid(HandJoint.Palm))
                    return frame.GetPosition(HandJoint.Palm);
                if (frame.IsValid(HandJoint.Wrist))
                    return frame.GetPosition(HandJoint.Wrist);
            }
        }
        return Vector3.zero;
    }

    private void ShowLaser(Vector3 start, Vector3 end, float width, Color color, float lightIntensity)
    {
        if (bossLaserLine == null)
            return;
        bossLaserLine.enabled = true;
        bossLaserLine.startWidth = width;
        bossLaserLine.endWidth = width;
        bossLaserLine.SetPosition(0, start);
        bossLaserLine.SetPosition(1, end);
        if (laserMat != null)
            laserMat.color = color;
        if (laserGlowLight != null)
        {
            laserGlowLight.enabled = true;
            laserGlowLight.transform.position = end;
            laserGlowLight.intensity = lightIntensity;
        }
    }

    private void DisableLaser()
    {
        if (bossLaserLine != null)
            bossLaserLine.enabled = false;
        if (laserGlowLight != null)
            laserGlowLight.enabled = false;
    }

    private void EmitSparks(Vector3 pos, Color color, int count)
    {
        if (impactSparks == null)
            return;
        impactSparks.transform.position = pos;
        var main = impactSparks.main;
        main.startColor = color;
        impactSparks.Emit(count);
    }

    private void PlaySfx(AudioClip clip, float volume)
    {
        if (bossAudioSource != null && clip != null)
            bossAudioSource.PlayOneShot(clip, volume);
    }

    private void PlayVoiceSlot(int index)
    {
        if (bossAudioSource == null || phaseVoiceClips == null || index < 0 || index >= phaseVoiceClips.Length)
            return;
        if (phaseVoiceClips[index] != null)
            bossAudioSource.PlayOneShot(phaseVoiceClips[index], 0.9f);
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

    private static float DistancePointToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float sqrLen = ab.sqrMagnitude;
        if (sqrLen < 1e-6f)
            return Vector3.Distance(p, a);
        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / sqrLen);
        Vector3 proj = a + ab * t;
        return Vector3.Distance(p, proj);
    }

    private static void DestroyCollider(GameObject go)
    {
        Collider col = go.GetComponent<Collider>();
        if (col != null)
            Destroy(col);
    }
}
