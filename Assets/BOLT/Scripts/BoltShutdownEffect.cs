using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// "Someone switched the TV off": the picture collapses into a bright horizontal line, the line
// shrinks to a dot, the dot fades out and everything stays black and silent.
// Drawn on quads in front of the player's camera with an always-on-top shader, so nothing in the
// scene (hands, UI, BOLT) can show through.
public class BoltShutdownEffect : MonoBehaviour
{
    [Header("Timing (seconds)")]
    public float flashDuration = 0.07f;
    public float collapseDuration = 0.14f;
    public float shrinkDuration = 0.12f;
    public float dotFadeDuration = 0.4f;
    [Tooltip("How fast the rest of the game's sound fades out")]
    public float worldAudioFade = 0.2f;

    [Header("Sound")]
    [Tooltip("Leave empty to use the built-in synthesized CRT switch-off sound")]
    public AudioClip shutdownClip;
    [Range(0f, 1f)] public float shutdownVolume = 0.9f;
    [Tooltip("Silence everything once the switch-off sound has played")]
    public bool muteAllAfterwards = true;

    public bool IsDone { get; private set; }

    private const float Distance = 0.25f;   // in front of the eyes
    private const float Cover = 1.6f;       // half size of a quad that covers the whole view at that distance
    private const float LineHalf = 0.0009f; // half height of the bright line

    private Transform root;
    private QuadPart blackFull, shutterTop, shutterBottom, line, flash;
    private AudioSource sfx;

    private class QuadPart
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
            mesh.RecalculateBounds();
            // Never culled: the camera is right behind it
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10f);
        }

        public void SetAlpha(float a)
        {
            Color c = color;
            c.a = Mathf.Clamp01(a);
            mat.SetColor("_Color", c);
        }

        public void SetVisible(bool on) => go.SetActive(on);
    }

    // Starts the switch-off in front of the given head/camera. Wait for IsDone to know it is fully black.
    public static BoltShutdownEffect Play(Transform head, AudioClip clip = null)
    {
        if (head == null && Camera.main != null) head = Camera.main.transform;
        var go = new GameObject("BOLT_ShutdownEffect");
        var fx = go.AddComponent<BoltShutdownEffect>();
        if (clip != null) fx.shutdownClip = clip;
        fx.StartCoroutine(fx.Run(head));
        return fx;
    }

    private bool mutedListener;

    private void OnDestroy()
    {
        // Give the sound back when the scene is reloaded (F5 restart)
        if (mutedListener) AudioListener.volume = 1f;
        if (root != null) Destroy(root.gameObject);
    }

    public IEnumerator Run(Transform head)
    {
        BuildOverlay(head);

        // Sound of the set switching off, and the rest of the game fading out under it
        AudioClip clip = shutdownClip != null ? shutdownClip : CreateCrtOffClip();
        sfx.clip = clip;
        sfx.volume = shutdownVolume;
        sfx.Play();
        StartCoroutine(FadeOutWorldAudio());

        // 1. Short bright flash
        float t = 0f;
        flash.SetVisible(true);
        while (t < flashDuration)
        {
            t += Time.unscaledDeltaTime;
            flash.SetAlpha(Mathf.Lerp(0.55f, 0f, t / flashDuration));
            yield return null;
        }
        flash.SetVisible(false);

        // 2. The picture is squeezed into a thin horizontal line
        shutterTop.SetVisible(true);
        shutterBottom.SetVisible(true);
        line.SetVisible(true);
        t = 0f;
        while (t < collapseDuration)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / collapseDuration);
            float gap = Mathf.Lerp(Cover, LineHalf, k * k); // speeds up as it closes
            shutterTop.SetRect(-Cover, Cover, gap, Cover);
            shutterBottom.SetRect(-Cover, Cover, -Cover, -gap);
            line.SetRect(-Cover, Cover, -gap, gap);
            line.SetAlpha(Mathf.Pow(k, 1.5f));         // what is left of the picture gets brighter
            yield return null;
        }

        // From here on the whole view is black except the line
        blackFull.SetVisible(true);
        shutterTop.SetVisible(false);
        shutterBottom.SetVisible(false);
        line.SetAlpha(1f);

        // 3. The line shrinks sideways into a dot
        t = 0f;
        while (t < shrinkDuration)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / shrinkDuration);
            float half = Mathf.Lerp(Cover, LineHalf * 1.6f, 1f - (1f - k) * (1f - k));
            float h = Mathf.Lerp(LineHalf, LineHalf * 1.6f, k);
            line.SetRect(-half, half, -h, h);
            yield return null;
        }

        // 4. The dot fades away
        t = 0f;
        while (t < dotFadeDuration)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / dotFadeDuration);
            float s = LineHalf * 1.6f * Mathf.Lerp(1f, 0.4f, k);
            line.SetRect(-s, s, -s, s);
            line.SetAlpha(1f - k);
            yield return null;
        }
        line.SetVisible(false);

        IsDone = true;

        if (muteAllAfterwards)
        {
            while (sfx != null && sfx.isPlaying)
                yield return null;
            AudioListener.volume = 0f;
            mutedListener = true;
        }
    }

    private void LateUpdate()
    {
        // Stay glued to the eyes even if the camera object changes
        if (root != null && root.parent == null && Camera.main != null)
        {
            root.SetParent(Camera.main.transform, false);
            root.localPosition = new Vector3(0f, 0f, Distance);
            root.localRotation = Quaternion.identity;
        }
    }

    private IEnumerator FadeOutWorldAudio()
    {
        var sources = new List<AudioSource>();
        var startVolumes = new List<float>();
        foreach (AudioSource src in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
        {
            if (src == null || src == sfx) continue;
            sources.Add(src);
            startVolumes.Add(src.volume);
        }

        float t = 0f;
        while (t < worldAudioFade)
        {
            t += Time.unscaledDeltaTime;
            float k = 1f - Mathf.Clamp01(t / worldAudioFade);
            for (int i = 0; i < sources.Count; i++)
                if (sources[i] != null) sources[i].volume = startVolumes[i] * k;
            yield return null;
        }

        foreach (AudioSource src in sources)
        {
            if (src == null) continue;
            src.Stop();
            src.volume = 0f;
        }
    }

    private void BuildOverlay(Transform head)
    {
        root = new GameObject("ShutdownOverlay").transform;
        if (head != null)
        {
            root.SetParent(head, false);
            root.localPosition = new Vector3(0f, 0f, Distance);
            root.localRotation = Quaternion.identity;
        }

        Shader shader = Resources.Load<Shader>("UI_OverlayAlways");
        if (shader == null) shader = Shader.Find("BOLT/UI Overlay Always");
        if (shader == null) shader = Shader.Find("UI/Default");

        // Drawn after the tutorial UI (render queue 4000-4003), so it covers the subtitles too
        blackFull = MakeQuad("Black", shader, Color.black, 4990);
        blackFull.SetRect(-Cover, Cover, -Cover, Cover);
        shutterTop = MakeQuad("ShutterTop", shader, Color.black, 4991);
        shutterBottom = MakeQuad("ShutterBottom", shader, Color.black, 4991);
        line = MakeQuad("Line", shader, new Color(0.92f, 0.97f, 1f, 1f), 4995);
        flash = MakeQuad("Flash", shader, Color.white, 4996);
        flash.SetRect(-Cover, Cover, -Cover, Cover);

        blackFull.SetVisible(false);
        shutterTop.SetVisible(false);
        shutterBottom.SetVisible(false);
        line.SetVisible(false);
        flash.SetVisible(false);

        sfx = root.gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0f;
        sfx.loop = false;
        sfx.ignoreListenerPause = true;
    }

    private QuadPart MakeQuad(string name, Shader shader, Color color, int queue)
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

        var mat = new Material(shader) { name = "Shutdown_" + name, renderQueue = queue };
        if (mat.HasProperty("unity_GUIZTestMode"))
            mat.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
        rend.sharedMaterial = mat;

        var part = new QuadPart { go = go, mesh = mesh, mat = mat, color = color };
        part.SetAlpha(color.a);
        return part;
    }

    // Click, a falling "zzzp" as the picture collapses, a low thump and fading static crackle
    public static AudioClip CreateCrtOffClip()
    {
        const int sr = 44100;
        const float dur = 1.3f;
        int len = Mathf.CeilToInt(sr * dur);
        float[] data = new float[len];
        var rng = new System.Random(7);
        float sweepPhase = 0f, whinePhase = 0f;

        for (int i = 0; i < len; i++)
        {
            float t = i / (float)sr;
            float s = 0f;

            // Relay click
            if (t < 0.008f)
                s += ((float)rng.NextDouble() * 2f - 1f) * (1f - t / 0.008f) * 0.9f;

            // Falling sweep while the picture collapses
            if (t < 0.32f)
            {
                float k = t / 0.32f;
                float f = Mathf.Lerp(1100f, 45f, Mathf.Sqrt(k));
                sweepPhase += 2f * Mathf.PI * f / sr;
                float wave = Mathf.Sin(sweepPhase) + 0.35f * Mathf.Sin(sweepPhase * 3f);
                s += wave * 0.28f * (1f - k);
            }

            // Low thump of the tube losing power
            s += Mathf.Sin(2f * Mathf.PI * 55f * t) * Mathf.Exp(-t * 9f) * 0.55f;

            // Thin high whine dying away
            whinePhase += 2f * Mathf.PI * 7800f / sr;
            s += Mathf.Sin(whinePhase) * Mathf.Exp(-t * 4.5f) * 0.05f;

            // Static crackle, thinning out
            float crackleChance = 0.02f * Mathf.Exp(-t * 3.5f);
            if (rng.NextDouble() < crackleChance)
                s += ((float)rng.NextDouble() * 2f - 1f) * 0.6f * Mathf.Exp(-t * 2.5f);

            data[i] = s;
        }

        float peak = 0.0001f;
        for (int i = 0; i < len; i++) peak = Mathf.Max(peak, Mathf.Abs(data[i]));
        float norm = 0.9f / peak;
        for (int i = 0; i < len; i++) data[i] *= norm;

        // Short fade at the very end so it does not cut off with a pop
        int tail = sr / 50;
        for (int i = 0; i < tail; i++) data[len - 1 - i] *= i / (float)tail;

        AudioClip clip = AudioClip.Create("CRT_SwitchOff", len, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }
}
