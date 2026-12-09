using System.Collections;
using UnityEngine;
using VRPrototype;

public class BoltTutorialEffects : MonoBehaviour
{
    [Header("Room Lighting & Materials")]
    public Light mainLight;
    public Renderer[] roomRenderers;
    public Material sterileMaterial;
    public Material rustedMaterial;

    [Header("BOLT Gadgets")]
    public LineRenderer scanLaser;
    public Light scanLaserLight;
    public Light armSpotlight;
    public ParticleSystem wristSparks;
    public ParticleSystem glassShatterFx;

    [Header("Audio")]
    public AudioSource sfxSource;
    public AudioSource roomAmbientSource;
    public AudioSource horrorAmbientSource;
    public AudioSource boltHoverSource;
    public AudioClip laserScanClip;
    public AudioClip spotlightClip;
    public AudioClip glitchScreechClip;
    public AudioClip armMalfunctionClip;
    public AudioClip powerOutageClip;
    public AudioClip glassBreakClip;
    public AudioClip stepDoneClip;
    public AudioClip elevatorLoopClip;
    public AudioClip elevatorStopClip;
    [Range(0f, 1f)] public float sfxMasterVolume = 0.55f;
    [Range(0f, 1f)] public float stepDoneVolume = 0.22f;
    [Range(0f, 1f)] public float elevatorVolume = 0.38f;

    private Color defaultLightColor = Color.white;
    private float defaultLightIntensity = 1f;
    private Color defaultAmbientSky;
    private Color defaultAmbientEquator;
    private Color defaultAmbientGround;
    private AudioClip defaultRoomAmbientClip;
    private bool defaultsSaved;
    private Light[] extraRoomLights;
    private Color[] extraLightDefaultColors;
    private float[] extraLightDefaultIntensities;
    private Material[][] originalRoomMaterials;

    private Coroutine laserRoutine;
    private Coroutine spotlightRoutine;
    private Coroutine glitchRoutine;
    private Coroutine malfunctionRoutine;

    private void Awake()
    {
        CacheLightDefaults();
        ResetEffects();
    }

    private void CacheLightDefaults()
    {
        if (defaultsSaved)
            return;

        if (mainLight != null)
        {
            defaultLightColor = mainLight.color;
            defaultLightIntensity = mainLight.intensity;
        }
        defaultAmbientSky = RenderSettings.ambientSkyColor;
        defaultAmbientEquator = RenderSettings.ambientEquatorColor;
        defaultAmbientGround = RenderSettings.ambientGroundColor;
        if (roomAmbientSource != null)
            defaultRoomAmbientClip = roomAmbientSource.clip;
        defaultsSaved = true;
    }

    public void ResetEffects()
    {
        CacheLightDefaults();

        if (laserRoutine != null) { StopCoroutine(laserRoutine); laserRoutine = null; }
        if (spotlightRoutine != null) { StopCoroutine(spotlightRoutine); spotlightRoutine = null; }
        if (glitchRoutine != null) { StopCoroutine(glitchRoutine); glitchRoutine = null; }
        if (malfunctionRoutine != null) { StopCoroutine(malfunctionRoutine); malfunctionRoutine = null; }

        if (scanLaser != null) scanLaser.enabled = false;
        if (scanLaserLight != null) scanLaserLight.enabled = false;
        if (armSpotlight != null) armSpotlight.enabled = false;
        if (wristSparks != null) wristSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (glassShatterFx != null) glassShatterFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        RestoreRoomState();

        if (roomAmbientSource != null)
        {
            if (defaultRoomAmbientClip != null)
                roomAmbientSource.clip = defaultRoomAmbientClip;
            roomAmbientSource.pitch = 1f;
            roomAmbientSource.volume = 0.32f;
            if (!roomAmbientSource.isPlaying)
                roomAmbientSource.Play();
        }
        if (boltHoverSource != null)
        {
            boltHoverSource.volume = 0.28f;
            if (!boltHoverSource.isPlaying)
                boltHoverSource.Play();
        }
        if (horrorAmbientSource != null)
        {
            horrorAmbientSource.volume = 0f;
            if (!horrorAmbientSource.isPlaying)
                horrorAmbientSource.Play();
        }
    }

    public void PlayFaceScanLaser(BoltController bolt, Transform head, float duration)
    {
        if (laserRoutine != null)
            StopCoroutine(laserRoutine);

        laserRoutine = StartCoroutine(FaceScanRoutine(bolt, head, duration));
    }

    public void SetArmSpotlight(BoltController bolt, Transform head, IHandFrameSource source, HandSide side, bool active)
    {
        if (spotlightRoutine != null)
        {
            StopCoroutine(spotlightRoutine);
            spotlightRoutine = null;
        }

        if (!active)
        {
            if (armSpotlight != null)
                armSpotlight.enabled = false;
            return;
        }

        PlayClip(spotlightClip, 0.65f);
        spotlightRoutine = StartCoroutine(ArmSpotlightRoutine(bolt, head, source, side));
    }

    public void PlayRoomGlitch(BoltController bolt, float duration)
    {
        if (glitchRoutine != null)
            StopCoroutine(glitchRoutine);

        glitchRoutine = StartCoroutine(RoomGlitchRoutine(bolt, duration));
    }

    public void PlayArmMalfunction(Transform head, IHandFrameSource source, HandSide side, float duration)
    {
        if (malfunctionRoutine != null)
            StopCoroutine(malfunctionRoutine);

        malfunctionRoutine = StartCoroutine(ArmMalfunctionRoutine(head, source, side, duration));
    }

    public void PlayGlassShatter(Vector3 pos)
    {
        if (glassShatterFx != null)
        {
            glassShatterFx.transform.position = pos;
            glassShatterFx.Play();
        }
        PlayClip(glassBreakClip, 0.85f);
    }

    public void PlayStepDone()
    {
        if (sfxSource != null && stepDoneClip != null)
            sfxSource.PlayOneShot(stepDoneClip, stepDoneVolume);
    }

    public void CutAllPower()
    {
        if (armSpotlight != null) armSpotlight.enabled = false;
        if (scanLaser != null) scanLaser.enabled = false;
        if (scanLaserLight != null) scanLaserLight.enabled = false;
        if (wristSparks != null) wristSparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);

        if (roomAmbientSource != null) roomAmbientSource.Stop();
        if (boltHoverSource != null) boltHoverSource.Stop();
        if (horrorAmbientSource != null)
        {
            horrorAmbientSource.volume = 0.28f;
            if (!horrorAmbientSource.isPlaying)
                horrorAmbientSource.Play();
        }
        if (sfxSource != null && powerOutageClip != null)
            sfxSource.PlayOneShot(powerOutageClip, 0.95f * sfxMasterVolume);

        if (mainLight != null)
            mainLight.intensity = 0f;

        if (extraRoomLights != null)
        {
            for (int i = 0; i < extraRoomLights.Length; i++)
            {
                if (extraRoomLights[i] != null)
                    extraRoomLights[i].intensity = 0f;
            }
        }

        RenderSettings.ambientSkyColor = Color.black;
        RenderSettings.ambientEquatorColor = Color.black;
        RenderSettings.ambientGroundColor = Color.black;
    }

    public void StartElevatorRide()
    {
        if (roomAmbientSource == null)
            return;

        if (elevatorLoopClip != null)
        {
            roomAmbientSource.clip = elevatorLoopClip;
            roomAmbientSource.pitch = 1f;
        }
        else
        {
            roomAmbientSource.pitch = 0.58f;
        }

        roomAmbientSource.loop = true;
        roomAmbientSource.volume = elevatorVolume;
        roomAmbientSource.Play();
    }

    public void StopElevatorRide()
    {
        if (roomAmbientSource != null)
        {
            roomAmbientSource.Stop();
            roomAmbientSource.pitch = 1f;
            if (defaultRoomAmbientClip != null)
                roomAmbientSource.clip = defaultRoomAmbientClip;
        }

        AudioClip stopClip = elevatorStopClip != null ? elevatorStopClip : stepDoneClip;
        if (sfxSource != null && stopClip != null)
            sfxSource.PlayOneShot(stopClip, stepDoneVolume);
    }

    public void RestoreAfterElevator()
    {
        RestoreRoomState();
        if (horrorAmbientSource != null)
            horrorAmbientSource.volume = 0.08f;
        if (boltHoverSource != null)
        {
            boltHoverSource.volume = 0.24f;
            if (!boltHoverSource.isPlaying)
                boltHoverSource.Play();
        }
    }

    private void PlayClip(AudioClip clip, float volumeScale = 1f)
    {
        if (sfxSource != null && clip != null)
            sfxSource.PlayOneShot(clip, volumeScale * sfxMasterVolume);
    }

    public void ConfigureCustomRoom(Renderer[] renderers, Light[] lights)
    {
        defaultsSaved = false;
        CacheLightDefaults();

        roomRenderers = renderers;
        if (renderers != null)
        {
            originalRoomMaterials = new Material[renderers.Length][];
            for (int i = 0; i < renderers.Length; i++)
                originalRoomMaterials[i] = renderers[i] != null ? renderers[i].sharedMaterials : null;
        }
        else
        {
            originalRoomMaterials = null;
        }

        extraRoomLights = lights;
        if (lights != null)
        {
            extraLightDefaultColors = new Color[lights.Length];
            extraLightDefaultIntensities = new float[lights.Length];
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null)
                {
                    extraLightDefaultColors[i] = lights[i].color;
                    extraLightDefaultIntensities[i] = lights[i].intensity;
                }
            }
        }
        else
        {
            extraLightDefaultColors = null;
            extraLightDefaultIntensities = null;
        }
    }

    private void SwapRoomMaterial(Material mat)
    {
        if (mat == null || roomRenderers == null)
            return;

        foreach (Renderer rend in roomRenderers)
        {
            if (rend == null)
                continue;

            int count = Mathf.Max(1, rend.sharedMaterials.Length);
            Material[] mats = new Material[count];
            for (int i = 0; i < count; i++)
                mats[i] = mat;
            rend.sharedMaterials = mats;
        }
    }

    private void RestoreRoomState()
    {
        if (mainLight != null)
        {
            mainLight.color = defaultLightColor;
            mainLight.intensity = defaultLightIntensity;
        }

        if (extraRoomLights != null && extraLightDefaultColors != null && extraLightDefaultIntensities != null)
        {
            for (int i = 0; i < extraRoomLights.Length; i++)
            {
                if (extraRoomLights[i] != null)
                {
                    extraRoomLights[i].color = extraLightDefaultColors[i];
                    extraRoomLights[i].intensity = extraLightDefaultIntensities[i];
                }
            }
        }

        if (defaultsSaved)
        {
            RenderSettings.ambientSkyColor = defaultAmbientSky;
            RenderSettings.ambientEquatorColor = defaultAmbientEquator;
            RenderSettings.ambientGroundColor = defaultAmbientGround;
        }

        if (originalRoomMaterials != null && roomRenderers != null && originalRoomMaterials.Length == roomRenderers.Length)
        {
            for (int i = 0; i < roomRenderers.Length; i++)
            {
                if (roomRenderers[i] != null && originalRoomMaterials[i] != null)
                    roomRenderers[i].sharedMaterials = originalRoomMaterials[i];
            }
        }
        else
        {
            SwapRoomMaterial(sterileMaterial);
        }
    }

    private Vector3 ResolveWristWorldPosition(Transform head, IHandFrameSource source, HandSide side)
    {
        if (source != null && source.IsRunning)
        {
            HandFrame frame = source.GetFrame(side);
            if (frame != null && frame.IsTracked)
            {
                if (frame.IsValid(HandJoint.Wrist))
                    return frame.GetPosition(HandJoint.Wrist);
                if (frame.IsValid(HandJoint.Palm))
                    return frame.GetPosition(HandJoint.Palm);
            }
        }

        if (head != null)
        {
            Vector3 flatFwd = head.forward;
            flatFwd.y = 0f;
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.right;
            flatFwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, flatFwd).normalized;
            float sign = side == HandSide.Right ? 1f : -1f;
            return head.position + flatFwd * 0.45f + right * (0.22f * sign) - Vector3.up * 0.25f;
        }

        return transform.position;
    }

    private IEnumerator FaceScanRoutine(BoltController bolt, Transform head, float duration)
    {
        PlayClip(laserScanClip, 0.7f);
        if (scanLaser != null)
        {
            scanLaser.startWidth = 0.0025f;
            scanLaser.endWidth = 0.0045f;
            scanLaser.enabled = true;
        }
        if (scanLaserLight != null) scanLaserLight.enabled = true;

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            Vector3 origin = bolt != null ? bolt.BodyCenter : transform.position;
            Vector3 targetCenter = head != null ? head.position + head.forward * 0.38f - Vector3.up * 0.03f : origin + transform.forward;
            Vector3 right = head != null ? head.right : Vector3.forward;

            float waveX = Mathf.Sin(elapsed * 9f) * 0.14f;
            float waveY = Mathf.Cos(elapsed * 4.5f) * 0.07f;
            Vector3 hitPoint = targetCenter + right * waveX + Vector3.up * waveY;

            if (scanLaser != null)
            {
                scanLaser.positionCount = 3;
                scanLaser.SetPosition(0, hitPoint - right * 0.07f);
                scanLaser.SetPosition(1, origin);
                scanLaser.SetPosition(2, hitPoint + right * 0.07f);
            }

            if (scanLaserLight != null)
            {
                scanLaserLight.transform.position = origin;
                scanLaserLight.transform.LookAt(hitPoint);
            }

            yield return null;
        }

        if (scanLaser != null) scanLaser.enabled = false;
        if (scanLaserLight != null) scanLaserLight.enabled = false;
        laserRoutine = null;
    }

    private IEnumerator ArmSpotlightRoutine(BoltController bolt, Transform head, IHandFrameSource source, HandSide side)
    {
        if (armSpotlight != null)
            armSpotlight.enabled = true;

        while (armSpotlight != null && armSpotlight.enabled)
        {
            Vector3 origin = bolt != null ? bolt.BodyCenter : transform.position;
            Vector3 wristPos = ResolveWristWorldPosition(head, source, side);
            armSpotlight.transform.position = origin;
            armSpotlight.transform.LookAt(wristPos);
            yield return null;
        }

        spotlightRoutine = null;
    }

    private IEnumerator RoomGlitchRoutine(BoltController bolt, float duration)
    {
        CacheLightDefaults();
        PlayClip(glitchScreechClip, 0.9f);

        float elapsed = 0f;
        bool flipped = false;
        float nextToggle = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            if (elapsed >= nextToggle)
            {
                flipped = !flipped;
                nextToggle = elapsed + Random.Range(0.05f, 0.16f);

                if (flipped)
                {
                    SwapRoomMaterial(rustedMaterial);
                    if (mainLight != null)
                    {
                        mainLight.color = new Color(1f, 0.1f, 0.08f, 1f);
                        mainLight.intensity = Random.Range(0.25f, 0.9f);
                    }
                    if (extraRoomLights != null)
                    {
                        for (int i = 0; i < extraRoomLights.Length; i++)
                        {
                            if (extraRoomLights[i] != null)
                            {
                                extraRoomLights[i].color = new Color(1f, 0.12f, 0.08f, 1f);
                                extraRoomLights[i].intensity = Random.Range(0.4f, 2.2f);
                            }
                        }
                    }
                    RenderSettings.ambientSkyColor = new Color(0.22f, 0.03f, 0.03f, 1f);
                    RenderSettings.ambientEquatorColor = new Color(0.14f, 0.02f, 0.02f, 1f);
                    RenderSettings.ambientGroundColor = new Color(0.08f, 0.01f, 0.01f, 1f);

                    if (horrorAmbientSource != null)
                        horrorAmbientSource.volume = 0.55f;

                    if (bolt != null)
                        bolt.SetEmotion(BoltEmotion.Sad);
                }
                else
                {
                    if (horrorAmbientSource != null)
                        horrorAmbientSource.volume = 0f;
                    RestoreRoomState();
                    if (bolt != null)
                        bolt.SetEmotion(BoltEmotion.Standard);
                }
            }

            if (bolt != null)
            {
                Vector3 jitter = Random.insideUnitSphere * 0.015f;
                bolt.transform.position += jitter;
            }

            yield return null;
        }

        if (horrorAmbientSource != null)
            horrorAmbientSource.volume = 0f;
        RestoreRoomState();
        if (bolt != null)
            bolt.SetEmotion(BoltEmotion.Standard);

        glitchRoutine = null;
    }

    private IEnumerator ArmMalfunctionRoutine(Transform head, IHandFrameSource source, HandSide side, float duration)
    {
        PlayClip(armMalfunctionClip, 0.85f);
        if (wristSparks != null)
            wristSparks.Play();

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            Vector3 wristPos = ResolveWristWorldPosition(head, source, side);
            if (wristSparks != null)
                wristSparks.transform.position = wristPos;

            if (mainLight != null)
                mainLight.intensity = Mathf.Lerp(defaultLightIntensity, 0.15f, Mathf.PingPong(elapsed * 14f, 1f));
            if (extraRoomLights != null && extraLightDefaultIntensities != null)
            {
                float pulse = Mathf.PingPong(elapsed * 14f, 1f);
                for (int i = 0; i < extraRoomLights.Length; i++)
                {
                    if (extraRoomLights[i] != null)
                        extraRoomLights[i].intensity = Mathf.Lerp(extraLightDefaultIntensities[i], 0.3f, pulse);
                }
            }

            yield return null;
        }

        malfunctionRoutine = null;
    }
}
