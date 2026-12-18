using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public class TorchBurnable : MonoBehaviour
{
    [Header("Result")]
    [Tooltip("Prefab that replaces this object when burned.")]
    [SerializeField] private GameObject burnedPrefab;
    [Tooltip("Destroy this object when it is burned. Turn off when something else swaps the visuals " +
             "(the tutorial shows the slag that is a child of this object).")]
    public bool destroyOnBurn = true;

    [Header("Feedback (uses your Outline script)")]
    [SerializeField] private Outline outline;
    [SerializeField] private Color idleColor = Color.white;
    [SerializeField] private Color heatingColor = new Color(1f, 0.5f, 0f);

    [Header("Heat glow")]
    [Tooltip("Colour the metal turns while it heats up")]
    public Color hotColor = new Color(1f, 0.35f, 0.05f);
    [Tooltip("Emission at full heat (HDR, above 1 glows)")]
    public float hotEmission = 2.5f;
    [Tooltip("How much the object trembles at full heat (meters)")]
    public float shakeAmount = 0.0025f;

    public UnityEvent onBurn = new UnityEvent();
    public bool IsBurned { get; private set; }

    private struct MatState { public Material mat; public Color baseColor; public bool hasBase; public string colorProp; }
    private readonly List<MatState> mats = new List<MatState>();
    private bool matsReady;
    private float heat;            // 0..1
    private bool heating;
    private Vector3 restLocalPos;
    private bool shaking;
    private ParticleSystem sparks;

    private void Awake()
    {
        if (outline == null) outline = GetComponent<Outline>();
        if (outline != null) outline.OutlineColor = idleColor;
    }

    public void SetHeating(bool on)
    {
        heating = on && !IsBurned;
        if (!heating) SetHeatProgress(0f);
        if (IsBurned || outline == null) return;
        outline.OutlineColor = on ? heatingColor : idleColor;
    }

    // 0 = cold, 1 = about to melt. Called every frame by TorchTool while the flame is on it.
    public void SetHeatProgress(float progress)
    {
        if (IsBurned) return;
        heat = Mathf.Clamp01(progress);
        ApplyGlow();
        UpdateSparks(heat > 0.01f);
    }

    private void LateUpdate()
    {
        if (IsBurned) return;

        if (heat > 0.01f)
        {
            if (!shaking) { restLocalPos = transform.localPosition; shaking = true; }
            transform.localPosition = restLocalPos + Random.insideUnitSphere * (shakeAmount * heat * heat);
        }
        else if (shaking)
        {
            transform.localPosition = restLocalPos;
            shaking = false;
        }
    }

    private void PrepareMaterials()
    {
        if (matsReady) return;
        matsReady = true;

        foreach (Renderer r in GetComponentsInChildren<Renderer>(false))
        {
            if (r is ParticleSystemRenderer) continue;
            foreach (Material m in r.materials)   // instanced copies, the shared material stays untouched
            {
                if (m == null) continue;
                MatState st = new MatState { mat = m };
                if (m.HasProperty("_BaseColor")) { st.colorProp = "_BaseColor"; st.baseColor = m.GetColor("_BaseColor"); st.hasBase = true; }
                else if (m.HasProperty("_Color")) { st.colorProp = "_Color"; st.baseColor = m.GetColor("_Color"); st.hasBase = true; }
                if (m.HasProperty("_EmissionColor")) m.EnableKeyword("_EMISSION");
                mats.Add(st);
            }
        }
    }

    private void ApplyGlow()
    {
        if (heat <= 0f && !matsReady) return;
        PrepareMaterials();

        // Starts slowly, then the metal really lights up towards the end
        float t = heat * heat;
        foreach (MatState st in mats)
        {
            if (st.mat == null) continue;
            if (st.hasBase)
                st.mat.SetColor(st.colorProp, Color.Lerp(st.baseColor, hotColor, t));
            if (st.mat.HasProperty("_EmissionColor"))
                st.mat.SetColor("_EmissionColor", hotColor * (hotEmission * t));
        }
    }

    private void UpdateSparks(bool on)
    {
        if (on && sparks == null)
            sparks = TorchFx.CreateSparks(transform);

        if (sparks == null) return;
        var emission = sparks.emission;
        emission.rateOverTime = on ? Mathf.Lerp(8f, 60f, heat) : 0f;
        if (on && !sparks.isPlaying) sparks.Play();
    }

    public void Burn()
    {
        if (IsBurned) return;
        IsBurned = true;
        heating = false;

        if (shaking) { transform.localPosition = restLocalPos; shaking = false; }
        if (sparks != null) sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);

        if (burnedPrefab != null)
        {
            GameObject burned = Instantiate(burnedPrefab, transform.position, transform.rotation);
            burned.transform.localScale = transform.localScale;
        }

        if (outline != null) outline.enabled = false;
        onBurn?.Invoke();

        if (destroyOnBurn)
        {
            Destroy(gameObject);
        }
        else
        {
            // Stay in the scene (other scripts show the melted state) but stop being a target
            foreach (Collider c in GetComponents<Collider>())
                c.enabled = false;
        }
    }
}
