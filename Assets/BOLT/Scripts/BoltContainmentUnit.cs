using System.Collections.Generic;
using UnityEngine;

// B.O.L.T.'s restraint: a field emitter on a pillar that keeps the robot on a glowing leash.
// Its front holds the override lock. Melting the lock with the blowtorch breaks the leash,
// which is what sets BOLT loose before the boss fight.
// Built at runtime next to the cauldron on the factory level (see BoltFactoryQuestController).
public class BoltContainmentUnit : MonoBehaviour
{
    [Tooltip("The robot held by this unit (the leash is drawn to it)")]
    public Transform bolt;
    [Tooltip("The leash is only drawn while BOLT is closer than this (meters)")]
    public float maxLeashLength = 8f;

    public TorchBurnable Lock { get; private set; }

    private LineRenderer leash;
    private Transform leashOrigin;
    private Light emitterLight;
    private Renderer[] glowRenderers;
    private Material offMat;
    private GameObject slag;
    private GameObject lockIntact;
    private bool broken;
    private readonly List<Object> runtimeAssets = new List<Object>();

    // Builds the unit standing on the floor next to the cauldron, on the side facing the player.
    public static BoltContainmentUnit BuildNextTo(Transform cauldron, Transform playerHead, Transform boltTransform,
        float sideOffset = 0.35f, float gapFromCauldron = 0.3f)
    {
        Bounds b = GetBounds(cauldron);
        Vector3 center = b.center;
        float radius = Mathf.Max(b.extents.x, b.extents.z);
        float floorY = b.min.y;

        Vector3 toPlayer = playerHead != null ? playerHead.position - center : Vector3.forward;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude < 0.001f) toPlayer = Vector3.forward;
        toPlayer.Normalize();
        Vector3 side = Vector3.Cross(Vector3.up, toPlayer).normalized;

        Vector3 pos = center + toPlayer * (radius + gapFromCauldron) + side * sideOffset;
        pos.y = floorY;

        var root = new GameObject("BOLT_ContainmentUnit");
        root.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(toPlayer, Vector3.up));
        var unit = root.AddComponent<BoltContainmentUnit>();
        unit.bolt = boltTransform;
        unit.Build();
        return unit;
    }

    private static Bounds GetBounds(Transform t)
    {
        Renderer[] rends = t.GetComponentsInChildren<Renderer>(false);
        if (rends.Length == 0) return new Bounds(t.position, Vector3.one * 0.6f);
        Bounds b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
        return b;
    }

    private void Build()
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) lit = Shader.Find("Standard");

        Material body = MakeMat(lit, new Color(0.13f, 0.15f, 0.18f), 0.8f, 0.55f, Color.black);
        Material hazard = MakeMat(lit, new Color(0.95f, 0.76f, 0.1f), 0.05f, 0.4f, new Color(0.3f, 0.22f, 0.02f));
        Material field = MakeMat(lit, new Color(0.2f, 0.9f, 1f), 0.1f, 0.6f, new Color(0.3f, 1.6f, 2.2f));
        Material core = MakeMat(lit, new Color(1f, 0.45f, 0.08f), 0.3f, 0.45f, new Color(1.4f, 0.5f, 0.06f));
        Material slagMat = MakeMat(lit, new Color(0.22f, 0.1f, 0.05f), 0.2f, 0.2f, new Color(0.5f, 0.14f, 0.02f));
        offMat = MakeMat(lit, new Color(0.08f, 0.1f, 0.12f), 0.6f, 0.4f, Color.black);

        Transform r = transform;
        // Base and pillar (front = +Z, towards the player)
        Box("Base", r, new Vector3(0f, 0.04f, 0f), new Vector3(0.42f, 0.08f, 0.42f), body);
        Box("Pillar", r, new Vector3(0f, 0.6f, 0f), new Vector3(0.16f, 1.04f, 0.16f), body);
        Box("HazardLow", r, new Vector3(0f, 0.2f, 0f), new Vector3(0.175f, 0.04f, 0.175f), hazard);
        Box("HazardHigh", r, new Vector3(0f, 0.86f, 0f), new Vector3(0.175f, 0.04f, 0.175f), hazard);

        // Field emitter on top: plates with glowing rings
        Box("EmitterPlate", r, new Vector3(0f, 1.15f, 0f), new Vector3(0.32f, 0.05f, 0.32f), body);
        var rings = new List<Renderer>
        {
            Box("EmitterRingA", r, new Vector3(0f, 1.19f, 0f), new Vector3(0.26f, 0.025f, 0.26f), field).GetComponent<Renderer>(),
            Box("EmitterRingB", r, new Vector3(0f, 1.23f, 0f), new Vector3(0.18f, 0.025f, 0.18f), field).GetComponent<Renderer>(),
            Box("EmitterTip", r, new Vector3(0f, 1.28f, 0f), new Vector3(0.06f, 0.07f, 0.06f), field).GetComponent<Renderer>()
        };
        // Two field rods on the sides of the pillar
        rings.Add(Box("FieldRodL", r, new Vector3(-0.11f, 0.6f, 0.05f), new Vector3(0.02f, 0.6f, 0.02f), field).GetComponent<Renderer>());
        rings.Add(Box("FieldRodR", r, new Vector3(0.11f, 0.6f, 0.05f), new Vector3(0.02f, 0.6f, 0.02f), field).GetComponent<Renderer>());
        glowRenderers = rings.ToArray();

        leashOrigin = new GameObject("LeashOrigin").transform;
        leashOrigin.SetParent(r, false);
        leashOrigin.localPosition = new Vector3(0f, 1.32f, 0f);

        var lightGo = new GameObject("EmitterLight");
        lightGo.transform.SetParent(r, false);
        lightGo.transform.localPosition = new Vector3(0f, 1.3f, 0.1f);
        emitterLight = lightGo.AddComponent<Light>();
        emitterLight.type = LightType.Point;
        emitterLight.color = new Color(0.35f, 0.9f, 1f);
        emitterLight.range = 1.6f;
        emitterLight.intensity = 1.8f;
        emitterLight.shadows = LightShadows.None;

        // The override lock on the front, at hand height: this is what the blowtorch melts
        var lockGo = new GameObject("ContainmentLock");
        lockGo.transform.SetParent(r, false);
        lockGo.transform.localPosition = new Vector3(0f, 0.98f, 0.1f);

        lockIntact = new GameObject("LockIntact");
        lockIntact.transform.SetParent(lockGo.transform, false);
        Box("LockFrame", lockIntact.transform, new Vector3(0f, 0f, 0f), new Vector3(0.17f, 0.17f, 0.05f), body);
        Box("LockCore", lockIntact.transform, new Vector3(0f, 0f, 0.03f), new Vector3(0.1f, 0.1f, 0.03f), core);
        Box("LockShackle", lockIntact.transform, new Vector3(0f, 0.11f, 0f), new Vector3(0.11f, 0.05f, 0.035f), body);

        slag = new GameObject("LockSlag");
        slag.transform.SetParent(r, false);
        Box("SlagDrip", slag.transform, new Vector3(0f, 0.9f, 0.1f), new Vector3(0.09f, 0.1f, 0.04f), slagMat);
        Box("SlagPuddle", slag.transform, new Vector3(0f, 0.09f, 0.16f), new Vector3(0.2f, 0.02f, 0.16f), slagMat);
        slag.SetActive(false);

        var col = lockGo.AddComponent<BoxCollider>();
        col.isTrigger = true;
        col.size = new Vector3(0.22f, 0.24f, 0.16f);
        col.center = new Vector3(0f, 0.02f, 0.02f);

        var outline = lockGo.AddComponent<Outline>();
        outline.OutlineMode = Outline.Mode.OutlineAll;
        outline.OutlineColor = new Color(1f, 0.54f, 0.1f, 1f);
        outline.OutlineWidth = 6f;
        outline.enabled = false;

        Lock = lockGo.AddComponent<TorchBurnable>();
        Lock.destroyOnBurn = false;
        Lock.onBurn.AddListener(OnLockMelted);

        BuildLeash();
    }

    private void BuildLeash()
    {
        var go = new GameObject("BoltLeash");
        go.transform.SetParent(transform, false);
        leash = go.AddComponent<LineRenderer>();
        leash.useWorldSpace = true;
        leash.positionCount = 12;
        leash.startWidth = 0.014f;
        leash.endWidth = 0.008f;
        leash.numCapVertices = 2;
        leash.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        leash.receiveShadows = false;

        Shader s = Shader.Find("Sprites/Default");
        if (s == null) s = Shader.Find("Universal Render Pipeline/Unlit");
        var mat = new Material(s) { color = new Color(0.4f, 0.95f, 1f, 0.85f) };
        runtimeAssets.Add(mat);
        leash.sharedMaterial = mat;
        leash.enabled = false;
    }

    private void Update()
    {
        if (broken || leash == null) return;

        bool show = bolt != null && bolt.gameObject.activeInHierarchy &&
                    Vector3.Distance(leashOrigin.position, bolt.position) <= maxLeashLength;
        leash.enabled = show;
        if (show)
        {
            // Slightly wavy energy beam from the emitter to BOLT
            Vector3 a = leashOrigin.position;
            Vector3 b = bolt.position;
            Vector3 dir = b - a;
            Vector3 perp = Vector3.Cross(dir.normalized, Vector3.up);
            if (perp.sqrMagnitude < 0.001f) perp = Vector3.right;
            perp.Normalize();
            int n = leash.positionCount;
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)(n - 1);
                float wave = Mathf.Sin(u * Mathf.PI) * Mathf.Sin(Time.time * 9f + u * 14f) * 0.025f;
                Vector3 jitter = (i > 0 && i < n - 1) ? Random.insideUnitSphere * 0.006f : Vector3.zero;
                leash.SetPosition(i, a + dir * u + perp * wave + Vector3.up * wave * 0.5f + jitter);
            }
            float w = 0.012f + Mathf.PerlinNoise(Time.time * 7f, 0.4f) * 0.006f;
            leash.startWidth = w;
            leash.endWidth = w * 0.6f;
        }

        if (emitterLight != null)
            emitterLight.intensity = 1.4f + Mathf.PerlinNoise(Time.time * 5f, 1.7f) * 0.9f;
    }

    private void OnLockMelted()
    {
        if (broken) return;
        broken = true;

        if (lockIntact != null) lockIntact.SetActive(false);
        if (slag != null) slag.SetActive(true);
        if (leash != null) leash.enabled = false;
        if (emitterLight != null) emitterLight.enabled = false;

        // Field dies: the glowing parts go dark
        if (glowRenderers != null)
            foreach (Renderer rend in glowRenderers)
                if (rend != null) rend.sharedMaterial = offMat;

        // Burst of sparks where the leash snapped
        ParticleSystem sparks = TorchFx.CreateSparks(leashOrigin);
        var emission = sparks.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 80), new ParticleSystem.Burst(0.15f, 40) });
        var main = sparks.main;
        main.loop = false;
        main.duration = 0.5f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.2f);
        sparks.Play();
    }

    private Material MakeMat(Shader shader, Color baseColor, float metallic, float smoothness, Color emission)
    {
        var m = new Material(shader);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
        if (m.HasProperty("_Color")) m.SetColor("_Color", baseColor);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (emission.maxColorComponent > 0.001f && m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        runtimeAssets.Add(m);
        return m;
    }

    private static GameObject Box(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        Object.Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    private void OnDestroy()
    {
        foreach (Object o in runtimeAssets)
            if (o != null) Destroy(o);
    }
}
