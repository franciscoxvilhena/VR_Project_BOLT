using UnityEngine;

// Builds the torch's flame, its light and the sparks on the metal at runtime,
// for torch models that come without their own particle system.
public static class TorchFx
{
    private static Material particleMat;

    // Soft round dot, so the particles are not drawn as squares
    private static Texture2D MakeDotTexture()
    {
        const int size = 32;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        float r = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = Mathf.Sqrt((x - r) * (x - r) + (y - r) * (y - r)) / r;
            float a = Mathf.Clamp01(1f - d);
            a *= a;
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        tex.Apply();
        return tex;
    }

    public static Material ParticleMaterial()
    {
        if (particleMat != null) return particleMat;

        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        bool urp = shader != null;
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Transparent");

        particleMat = new Material(shader) { name = "TorchFx_Particles (runtime)" };
        Texture2D dot = MakeDotTexture();
        if (particleMat.HasProperty("_BaseMap")) particleMat.SetTexture("_BaseMap", dot);
        if (particleMat.HasProperty("_MainTex")) particleMat.SetTexture("_MainTex", dot);

        if (urp)
        {
            // Transparent, additive: the flame adds light instead of covering what is behind it
            particleMat.SetFloat("_Surface", 1f);
            particleMat.SetFloat("_Blend", 2f);
            particleMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            particleMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            particleMat.SetFloat("_ZWrite", 0f);
            particleMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            particleMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        return particleMat;
    }

    // Keeps a child at world scale 1, whatever scale the torch model was imported with
    private static void UndoParentScale(Transform t)
    {
        Vector3 s = t.parent != null ? t.parent.lossyScale : Vector3.one;
        t.localScale = new Vector3(
            Mathf.Abs(s.x) > 1e-5f ? 1f / s.x : 1f,
            Mathf.Abs(s.y) > 1e-5f ? 1f / s.y : 1f,
            Mathf.Abs(s.z) > 1e-5f ? 1f / s.z : 1f);
    }

    // Flame pointing along the parent's forward (+Z), plus a flickering light.
    public static ParticleSystem CreateFlame(Transform parent, out Light light)
    {
        var go = new GameObject("TorchFlame (runtime)");
        go.transform.SetParent(parent, false);
        UndoParentScale(go.transform);

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.duration = 1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.22f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.7f, 1.1f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.035f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.35f, 0.6f, 1f), new Color(1f, 0.65f, 0.15f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.maxParticles = 400;

        var emission = ps.emission;
        emission.rateOverTime = 160f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 6f;
        shape.radius = 0.004f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(new Color(0.55f, 0.75f, 1f), 0f), new GradientColorKey(new Color(1f, 0.6f, 0.1f), 0.35f), new GradientColorKey(new Color(1f, 0.25f, 0.05f), 1f) },
            new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));

        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial = ParticleMaterial();
        rend.renderMode = ParticleSystemRenderMode.Billboard;

        var lightGo = new GameObject("TorchFlameLight (runtime)");
        lightGo.transform.SetParent(go.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 0f, 0.06f);
        light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.6f, 0.25f);
        light.range = 0.8f;
        light.intensity = 0f;
        light.shadows = LightShadows.None;
        light.enabled = false;

        return ps;
    }

    // Small sparks and drops of molten metal flying off a heated object
    public static ParticleSystem CreateSparks(Transform parent)
    {
        var go = new GameObject("MeltSparks (runtime)");
        go.transform.SetParent(parent, false);
        UndoParentScale(go.transform);

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.004f, 0.009f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.4f, 0.05f));
        main.gravityModifier = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.maxParticles = 300;

        var emission = ps.emission;
        emission.rateOverTime = 0f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.03f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.9f, 0.5f), 0f), new GradientColorKey(new Color(1f, 0.3f, 0.05f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;

        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial = ParticleMaterial();

        return ps;
    }
}
