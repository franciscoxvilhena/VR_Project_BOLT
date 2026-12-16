using System.Collections;
using UnityEngine;

// The player got zapped: for about a second and a half the view crackles with electric static
// (blue-white flashes and jittering glitch bars) and a taser buzz plays.
// The camera itself is not moved (that makes people sick in VR); the static is drawn on quads in
// front of the eyes with an always-on-top shader.
public class BoltTaserEffect : MonoBehaviour
{
    public float duration = 1.5f;
    [Range(0f, 1f)] public float volume = 0.8f;
    [Tooltip("Leave empty for the built-in synthesized taser crackle")]
    public AudioClip zapClip;

    private const float Distance = 0.25f;
    private const float Cover = 1.6f;
    private const int BarCount = 9;

    private static BoltTaserEffect active;

    private Transform root;
    private Part tint, flash;
    private readonly Part[] bars = new Part[BarCount];
    private AudioSource sfx;

    private class Part
    {
        public GameObject go;
        public Mesh mesh;
        public Material mat;
        public Color color;

        public void SetRect(float xMin, float xMax, float yMin, float yMax)
        {
            mesh.vertices = new[]
            {
                new Vector3(xMin, yMin, 0f), new Vector3(xMax, yMin, 0f),
                new Vector3(xMin, yMax, 0f), new Vector3(xMax, yMax, 0f)
            };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10f);
        }

        public void SetColor(Color c, float alpha)
        {
            c.a = Mathf.Clamp01(alpha);
            mat.SetColor("_Color", c);
        }
    }

    // Zaps the player. A second zap while one is running just restarts it.
    public static BoltTaserEffect Play(Transform head, AudioClip clip = null)
    {
        if (head == null && Camera.main != null) head = Camera.main.transform;
        if (active != null) Destroy(active.gameObject);

        var go = new GameObject("BOLT_TaserEffect");
        var fx = go.AddComponent<BoltTaserEffect>();
        if (clip != null) fx.zapClip = clip;
        active = fx;
        fx.StartCoroutine(fx.Run(head));
        return fx;
    }

    private IEnumerator Run(Transform head)
    {
        Build(head);

        sfx.clip = zapClip != null ? zapClip : CreateZapClip(duration);
        sfx.volume = volume;
        sfx.Play();

        Color electric = new Color(0.55f, 0.8f, 1f);
        float t = 0f;
        float nextShuffle = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / duration);
            // Strong at first, a few aftershocks, then gone
            float strength = (1f - k) * (0.75f + 0.25f * Mathf.Sin(t * 40f));
            if (k > 0.55f && Random.value < 0.04f) strength = Mathf.Max(strength, 0.6f);

            // Bright hit at the very start
            float flashA = Mathf.Clamp01(1f - t / 0.12f) * 0.75f;
            flash.SetColor(Color.white, flashA);

            // Blue tint flickering over the whole view
            tint.SetColor(electric, strength * Random.Range(0.08f, 0.3f));

            // Glitch bars jump to new places every few frames
            if (t >= nextShuffle)
            {
                nextShuffle = t + Random.Range(0.025f, 0.06f);
                for (int i = 0; i < bars.Length; i++)
                {
                    bool on = Random.value < 0.35f + 0.55f * strength;
                    bars[i].go.SetActive(on);
                    if (!on) continue;

                    float y = Random.Range(-0.35f, 0.35f);
                    float h = Random.Range(0.002f, 0.03f) * (0.5f + strength);
                    float x0 = Random.Range(-0.6f, 0.2f);
                    float w = Random.Range(0.15f, 0.9f);
                    bars[i].SetRect(x0, x0 + w, y - h, y + h);
                    Color c = Random.value < 0.4f ? Color.white : electric;
                    bars[i].SetColor(c, Random.Range(0.25f, 0.85f) * strength);
                }
            }

            // Whole static layer trembles a little
            if (root != null)
                root.localPosition = new Vector3(Random.Range(-1f, 1f) * 0.004f * strength,
                                                 Random.Range(-1f, 1f) * 0.004f * strength, Distance);
            yield return null;
        }

        while (sfx != null && sfx.isPlaying)
            yield return null;
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (root != null) Destroy(root.gameObject);
        if (active == this) active = null;
    }

    private void Build(Transform head)
    {
        root = new GameObject("TaserOverlay").transform;
        if (head != null)
        {
            root.SetParent(head, false);
            root.localPosition = new Vector3(0f, 0f, Distance);
            root.localRotation = Quaternion.identity;
        }

        Shader shader = Resources.Load<Shader>("UI_OverlayAlways");
        if (shader == null) shader = Shader.Find("BOLT/UI Overlay Always");
        if (shader == null) shader = Shader.Find("UI/Default");

        // Above the tutorial UI (4000-4003), below the switch-off effect (4990+)
        tint = MakeQuad("Tint", shader, 4950);
        tint.SetRect(-Cover, Cover, -Cover, Cover);
        for (int i = 0; i < bars.Length; i++)
        {
            bars[i] = MakeQuad("Bar" + i, shader, 4951);
            bars[i].go.SetActive(false);
        }
        flash = MakeQuad("Flash", shader, 4952);
        flash.SetRect(-Cover, Cover, -Cover, Cover);

        sfx = root.gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0f;
    }

    private Part MakeQuad(string name, Shader shader, int queue)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root, false);

        var mesh = new Mesh { name = name };
        mesh.vertices = new Vector3[4];
        mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
        mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
        mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };

        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var rend = go.AddComponent<MeshRenderer>();
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;

        var mat = new Material(shader) { name = "Taser_" + name, renderQueue = queue };
        rend.sharedMaterial = mat;

        var part = new Part { go = go, mesh = mesh, mat = mat, color = Color.white };
        part.SetColor(Color.white, 0f);
        return part;
    }

    // Rapid electric snaps over a buzzing hum, thinning out at the end
    public static AudioClip CreateZapClip(float dur)
    {
        const int sr = 44100;
        int len = Mathf.CeilToInt(sr * dur);
        float[] data = new float[len];
        var rng = new System.Random(11);
        float humPhase = 0f;
        float snap = 0f;

        for (int i = 0; i < len; i++)
        {
            float t = i / (float)sr;
            float k = t / dur;
            float env = k < 0.02f ? k / 0.02f : Mathf.Pow(1f - k, 0.7f);

            // Buzzing hum (square-ish, wobbling pitch)
            float f = 95f + 25f * Mathf.Sin(t * 31f);
            humPhase += 2f * Mathf.PI * f / sr;
            float hum = Mathf.Sign(Mathf.Sin(humPhase)) * 0.25f + Mathf.Sin(humPhase * 3f) * 0.1f;

            // Electric snaps: short bursts of noise, very dense at first
            if (rng.NextDouble() < 0.0025f * (1.2f - k))
                snap = 1f;
            snap *= 0.993f;
            float noise = ((float)rng.NextDouble() * 2f - 1f) * snap;

            // Constant hiss under it
            float hiss = ((float)rng.NextDouble() * 2f - 1f) * 0.12f;

            data[i] = (hum + noise * 0.9f + hiss) * env;
        }

        float peak = 0.0001f;
        for (int i = 0; i < len; i++) peak = Mathf.Max(peak, Mathf.Abs(data[i]));
        for (int i = 0; i < len; i++) data[i] *= 0.9f / peak;

        AudioClip clip = AudioClip.Create("TaserZap", len, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }
}
