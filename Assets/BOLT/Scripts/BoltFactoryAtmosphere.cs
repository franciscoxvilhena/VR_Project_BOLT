using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class BoltFactoryAtmosphere : MonoBehaviour
{
    public Color emergencyRedColor = new Color(1f, 0.14f, 0.08f, 1f);
    public float emergencyPulseSpeed = 1.35f;
    public float emergencyMinIntensity = 0.06f;
    public float emergencyMaxIntensity = 0.45f;
    public float postVolumeBlendSpeed = 1.1f;
    [Tooltip("Hide objects named Copper_Pipes / Tank_Glow / Valve_Wheels on arrival.")] public bool hidePipesAndValves = false;
    [Tooltip("Replace the scene's lighting with the red emergency look on arrival.")] public bool overrideSceneLighting = false;

    private bool isActivated;
    private GameObject rigRoot;
    private GameObject postVolumeObj;
    private Volume postVolume;
    private VolumeProfile runtimeProfile;
    private Light furnaceCoreLight;
    private float furnaceBaseIntensity = 4f;
    private readonly List<Material> beaconMaterials = new List<Material>();
    private readonly List<Light> beaconLights = new List<Light>();
    private readonly List<Material> runtimeMaterials = new List<Material>();
    private readonly List<Texture2D> runtimeTextures = new List<Texture2D>();

    private void Start()
    {
        if (!isActivated && FindAnyObjectByType<BoltTutorialDirector>() == null)
        {
            GameObject factory = GameObject.Find("BOLT_Factory");
            if (factory == null)
                factory = GameObject.Find("BOLT_FactoryRoom");
            if (factory != null)
                ActivateForFactory(factory);
        }
    }

    private void OnDestroy()
    {
        if (rigRoot != null)
            Destroy(rigRoot);
        if (postVolumeObj != null)
            Destroy(postVolumeObj);
        if (runtimeProfile != null)
            Destroy(runtimeProfile);

        for (int i = 0; i < runtimeMaterials.Count; i++)
        {
            if (runtimeMaterials[i] != null)
                Destroy(runtimeMaterials[i]);
        }
        runtimeMaterials.Clear();
        beaconMaterials.Clear();
        beaconLights.Clear();

        for (int i = 0; i < runtimeTextures.Count; i++)
        {
            if (runtimeTextures[i] != null)
                Destroy(runtimeTextures[i]);
        }
        runtimeTextures.Clear();
    }

    public void ActivateForFactory(GameObject factoryRoot)
    {
        if (isActivated)
            return;
        if (hidePipesAndValves && factoryRoot != null) HidePipesAndValves(factoryRoot);
        if (!overrideSceneLighting) return;
        isActivated = true;

        EnsureAdditionalLightsEnabled();

        Vector3 center = factoryRoot != null ? factoryRoot.transform.position : transform.position;
        rigRoot = new GameObject("BOLT_FactoryAtmosphereRig");
        rigRoot.transform.position = center;

        beaconMaterials.Clear();
        beaconLights.Clear();

        if (factoryRoot != null)
        {
            Light[] lights = factoryRoot.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                Light l = lights[i];
                if (l == null)
                    continue;

                if (l.name.IndexOf("FurnaceCore", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    furnaceCoreLight = l;
                    furnaceBaseIntensity = 0.9f;
                    furnaceCoreLight.intensity = furnaceBaseIntensity;
                }
                else if (l.name.IndexOf("TableSpot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         l.name.IndexOf("TableSodiumSpot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         l.name.IndexOf("FactorySpot_Table", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }
                else if (l.name.IndexOf("ArmMagenta", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         l.name.IndexOf("ConveyorCyan", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    l.intensity = 0.30f;
                }
                else
                {
                    l.intensity *= 0.25f;
                }
            }

            Renderer[] renderers = factoryRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer rend = renderers[i];
                if (rend == null)
                    continue;

                Material[] shared = rend.sharedMaterials;
                bool hasAlarmMat = false;
                bool hasBeaconMat = false;
                for (int m = 0; m < shared.Length; m++)
                {
                    if (shared[m] == null)
                        continue;
                    if (shared[m].name.IndexOf("M_Beacon_Red", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        hasAlarmMat = true;
                        hasBeaconMat = true;
                    }
                    else if (shared[m].name.IndexOf("M_Cam_Red", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        hasAlarmMat = true;
                    }
                }

                if (!hasAlarmMat)
                    continue;

                Material[] mats = rend.materials;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null)
                        continue;
                    if (mats[m].name.IndexOf("M_Beacon_Red", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        mats[m].name.IndexOf("M_Cam_Red", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        mats[m].EnableKeyword("_EMISSION");
                        beaconMaterials.Add(mats[m]);
                        runtimeMaterials.Add(mats[m]);
                    }
                }

                if (hasBeaconMat && beaconLights.Count < 6)
                {
                    GameObject lampObj = new GameObject("FactoryLampLight_" + beaconLights.Count);
                    lampObj.transform.SetParent(rigRoot.transform, false);
                    lampObj.transform.position = rend.bounds.center;
                    Light lampLight = lampObj.AddComponent<Light>();
                    lampLight.type = LightType.Point;
                    lampLight.color = emergencyRedColor;
                    lampLight.range = 5.5f;
                    lampLight.intensity = emergencyMinIntensity;
                    lampLight.shadows = LightShadows.None;
                    beaconLights.Add(lampLight);
                }
            }
        }

        if (beaconLights.Count == 0)
        {
            GameObject fallbackObj = new GameObject("FactoryLampLight_Fallback");
            fallbackObj.transform.SetParent(rigRoot.transform, false);
            fallbackObj.transform.position = center + new Vector3(0f, 4.2f, 0f);
            Light fallbackLight = fallbackObj.AddComponent<Light>();
            fallbackLight.type = LightType.Point;
            fallbackLight.color = emergencyRedColor;
            fallbackLight.range = 10f;
            fallbackLight.intensity = emergencyMinIntensity;
            fallbackLight.shadows = LightShadows.None;
            beaconLights.Add(fallbackLight);
        }

        GameObject fillObj = new GameObject("FactoryFill_CoolSteel");
        fillObj.transform.SetParent(rigRoot.transform, false);
        fillObj.transform.position = center + new Vector3(1.0f, 3.6f, -3.2f);
        Light fillLight = fillObj.AddComponent<Light>();
        fillLight.type = LightType.Point;
        fillLight.color = new Color(0.28f, 0.50f, 0.78f, 1f);
        fillLight.intensity = 0.28f;
        fillLight.range = 14f;
        fillLight.shadows = LightShadows.None;

        CreateTableSpotlights(rigRoot.transform, factoryRoot, center);
        CreateFloatingMotes(rigRoot.transform, center + new Vector3(1.5f, 2.2f, 0f));
        SetupPostProcessing();
        ApplyIndustrialEnvironment();
    }

    private static void EnsureAdditionalLightsEnabled()
    {
        UniversalRenderPipelineAsset urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp != null && urp.additionalLightsRenderingMode != LightRenderingMode.Disabled)
            return;

        int current = QualitySettings.GetQualityLevel();
        int count = QualitySettings.names.Length;
        for (int i = current + 1; i < count; i++)
        {
            QualitySettings.SetQualityLevel(i, true);
            urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null && urp.additionalLightsRenderingMode != LightRenderingMode.Disabled)
                return;
        }
    }

    private static void HidePipesAndValves(GameObject factoryRoot)
    {
        Transform[] children = factoryRoot.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            Transform tr = children[i];
            if (tr == null)
                continue;
            string n = tr.name;
            if (n.IndexOf("Copper_Pipes", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Tank_Glow", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Valve_Wheels", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                tr.gameObject.SetActive(false);
            }
        }
    }

    private static void CreateTableSpotlights(Transform rigParent, GameObject factoryRoot, Vector3 fallbackCenter)
    {
        bool hasPrefabTableSpots = false;
        if (factoryRoot != null)
        {
            Light[] existing = factoryRoot.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] != null && existing[i].name.IndexOf("FactorySpot_Table", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    hasPrefabTableSpots = true;
                    break;
                }
            }
        }

        if (hasPrefabTableSpots)
            return;

        Vector3 tableCenter = fallbackCenter + new Vector3(0f, 0.85f, 0f);
        Vector3 wideAxis = Vector3.forward;

        if (factoryRoot != null)
        {
            Renderer[] rends = factoryRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null)
                    continue;
                if (r.name.IndexOf("Task_Table_Top", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    r.name.IndexOf("Task_Table_Surface", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    tableCenter = r.bounds.center;
                    if (r.bounds.size.x >= r.bounds.size.z)
                        wideAxis = Vector3.right;
                    else
                        wideAxis = Vector3.forward;
                    break;
                }
            }
        }

        CreateSpotLight("FactorySpot_TableCenter", rigParent, tableCenter + Vector3.up * 2.15f, tableCenter, new Color(1f, 0.96f, 0.90f, 1f), 62f, 28f, 7.5f, 52f);
        CreateSpotLight("FactorySpot_TableLeft", rigParent, tableCenter + wideAxis * (-0.95f) + Vector3.up * 2.0f, tableCenter + wideAxis * (-0.25f), new Color(0.86f, 0.95f, 1f, 1f), 54f, 24f, 7.5f, 36f);
        CreateSpotLight("FactorySpot_TableRight", rigParent, tableCenter + wideAxis * 0.95f + Vector3.up * 2.0f, tableCenter + wideAxis * 0.25f, new Color(0.86f, 0.95f, 1f, 1f), 54f, 24f, 7.5f, 36f);
    }

    private static void CreateSpotLight(string name, Transform parent, Vector3 pos, Vector3 target, Color color, float spotAngle, float innerAngle, float range, float intensity)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        obj.transform.position = pos;
        Vector3 dir = (target - pos).normalized;
        Vector3 upHint = Mathf.Abs(Vector3.Dot(dir, Vector3.up)) > 0.95f ? Vector3.right : Vector3.up;
        obj.transform.rotation = Quaternion.LookRotation(dir, upHint);
        Light l = obj.AddComponent<Light>();
        l.type = LightType.Spot;
        l.color = color;
        l.spotAngle = spotAngle;
        l.innerSpotAngle = innerAngle;
        l.range = range;
        l.intensity = intensity;
        l.shadows = LightShadows.None;
    }

    private void CreateFloatingMotes(Transform parent, Vector3 worldPos)
    {
        GameObject psObj = new GameObject("FactoryDustMotes");
        psObj.transform.SetParent(parent, false);
        psObj.transform.position = worldPos;

        ParticleSystem ps = psObj.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.duration = 6f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 8.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.03f, 0.10f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.014f, 0.032f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.58f, 0.34f, 0.48f), new Color(0.72f, 0.86f, 1f, 0.38f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 90;

        var emission = ps.emission;
        emission.rateOverTime = 14f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(8f, 4f, 8f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-0.04f, 0.04f);
        vel.y = new ParticleSystem.MinMaxCurve(0.04f, 0.12f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.04f, 0.04f);

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.75f, 0.25f), new GradientAlphaKey(0.75f, 0.75f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;

        Texture2D dot = BuildSoftDotTexture();
        runtimeTextures.Add(dot);

        Shader moteShader = Shader.Find("Sprites/Default");
        if (moteShader == null)
            moteShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");

        ParticleSystemRenderer rend = psObj.GetComponent<ParticleSystemRenderer>();
        if (rend != null && moteShader != null)
        {
            Material mat = new Material(moteShader);
            if (mat.HasProperty("_MainTex"))
                mat.SetTexture("_MainTex", dot);
            if (mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", dot);
            rend.sharedMaterial = mat;
            runtimeMaterials.Add(mat);
        }

        ps.Play();
    }

    private static Texture2D BuildSoftDotTexture()
    {
        const int size = 32;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                float a = Mathf.Clamp01(1f - d);
                a *= a;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        return tex;
    }

    private void SetupPostProcessing()
    {
        if (Camera.main != null)
        {
            UniversalAdditionalCameraData camData = Camera.main.GetUniversalAdditionalCameraData();
            if (camData != null)
                camData.renderPostProcessing = true;
        }

        postVolumeObj = new GameObject("BOLT_Factory_AtmosphereVolume");
        postVolume = postVolumeObj.AddComponent<Volume>();
        postVolume.isGlobal = true;
        postVolume.priority = 25f;
        postVolume.weight = 0f;

        runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();

        Tonemapping tone = runtimeProfile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.ACES);

        Bloom bloom = runtimeProfile.Add<Bloom>(true);
        bloom.threshold.Override(0.70f);
        bloom.intensity.Override(0.80f);
        bloom.scatter.Override(0.76f);
        bloom.tint.Override(new Color(1f, 0.94f, 0.90f));

        SplitToning split = runtimeProfile.Add<SplitToning>(true);
        split.shadows.Override(new Color(0.16f, 0.24f, 0.36f));
        split.highlights.Override(new Color(1f, 0.85f, 0.76f));
        split.balance.Override(-12f);

        ColorAdjustments adj = runtimeProfile.Add<ColorAdjustments>(true);
        adj.postExposure.Override(-0.08f);
        adj.contrast.Override(16f);
        adj.saturation.Override(12f);

        Vignette vig = runtimeProfile.Add<Vignette>(true);
        vig.color.Override(new Color(0.05f, 0.01f, 0.01f));
        vig.intensity.Override(0.36f);
        vig.smoothness.Override(0.58f);

        FilmGrain grain = runtimeProfile.Add<FilmGrain>(true);
        grain.type.Override(FilmGrainLookup.Thin1);
        grain.intensity.Override(0.12f);
        grain.response.Override(0.8f);

        ChromaticAberration ca = runtimeProfile.Add<ChromaticAberration>(true);
        ca.intensity.Override(0.05f);

        postVolume.profile = runtimeProfile;
    }

    private static void ApplyIndustrialEnvironment()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.024f, 0.024f, 0.030f, 1f);
        RenderSettings.fogDensity = 0.026f;

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.048f, 0.056f, 0.072f, 1f);
        RenderSettings.ambientEquatorColor = new Color(0.036f, 0.040f, 0.052f, 1f);
        RenderSettings.ambientGroundColor = new Color(0.016f, 0.016f, 0.022f, 1f);
    }

    private void Update()
    {
        if (!isActivated)
            return;

        if (postVolume != null && postVolume.weight < 1f)
            postVolume.weight = Mathf.MoveTowards(postVolume.weight, 1f, Time.deltaTime * postVolumeBlendSpeed);

        float wave = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(Time.time * emergencyPulseSpeed), 1.8f);

        RenderSettings.ambientEquatorColor = Color.Lerp(new Color(0.036f, 0.040f, 0.052f, 1f), new Color(0.082f, 0.026f, 0.030f, 1f), wave);
        RenderSettings.ambientSkyColor = Color.Lerp(new Color(0.048f, 0.056f, 0.072f, 1f), new Color(0.072f, 0.036f, 0.042f, 1f), wave * 0.6f);

        Color emissionCol = emergencyRedColor * Mathf.Lerp(0.25f, 2.8f, wave);
        for (int i = 0; i < beaconMaterials.Count; i++)
        {
            if (beaconMaterials[i] != null && beaconMaterials[i].HasProperty("_EmissionColor"))
                beaconMaterials[i].SetColor("_EmissionColor", emissionCol);
        }

        float lightIntensity = Mathf.Lerp(emergencyMinIntensity, emergencyMaxIntensity, wave);
        for (int i = 0; i < beaconLights.Count; i++)
        {
            if (beaconLights[i] != null)
                beaconLights[i].intensity = lightIntensity;
        }

        if (furnaceCoreLight != null)
        {
            float furnaceWave = 0.84f + 0.32f * Mathf.PerlinNoise(Time.time * 2.2f, 1.7f);
            furnaceCoreLight.intensity = furnaceBaseIntensity * furnaceWave;
        }
    }
}
