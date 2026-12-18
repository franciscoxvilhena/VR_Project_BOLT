using UnityEngine;
using UnityEngine.Events;
using VRPrototype;

public class TorchTool : MonoBehaviour
{
    [Header("References (auto-found if empty)")]
    [SerializeField] private HandTransformationController controller;
    [SerializeField] private HandGestureSystem gestureSystem;

    [Header("Torch parts (auto-found on the torch model if empty)")]
    [Tooltip("Empty child with a Box Collider = flame zone. If the model has none, the zone in front of the tip below is used.")]
    [SerializeField] private BoxCollider flameZone;
    [Tooltip("If the model has no particle system, a flame is created at its tip at runtime.")]
    [SerializeField] private ParticleSystem flame;
    [Tooltip("AudioSource with the burning sound (loop on, Play On Awake off)")]
    [SerializeField] private AudioSource burnSound;

    [Header("Flame zone when the model has no Box Collider (meters, along where the hand points)")]
    [SerializeField] private Vector3 zoneCenterOffset = new Vector3(0f, 0f, 0.12f);
    [SerializeField] private Vector3 zoneHalfExtents = new Vector3(0.05f, 0.05f, 0.09f);
    [Tooltip("Added around the flame zone on every side, so the flame does not have to be aimed perfectly")]
    [SerializeField] private float zonePadding = 0.02f;

    [Header("Burning")]
    [SerializeField] private float heatDuration = 3f;
    [Tooltip("Grace period so a brief tracking flicker doesn't reset progress")]
    [SerializeField] private float graceTime = 0.35f;
    [Tooltip("Heat stays on the target for this long after the zone slips off it")]
    [SerializeField] private float targetGrace = 0.5f;
    [Tooltip("Heat cools down at this share of the heating speed when the flame is off it, instead of dropping to zero")]
    [Range(0f, 2f)] [SerializeField] private float coolRate = 0.5f;
    [SerializeField] private LayerMask burnableLayers = ~0;

    [Header("Events")]
    public UnityEvent<float> onProgress = new UnityEvent<float>();   // 0..1
    public UnityEvent<TorchBurnable> onBurnComplete = new UnityEvent<TorchBurnable>();

    [SerializeField] private bool debugLogs;

    private readonly Collider[] hits = new Collider[16];
    private TorchBurnable target;
    private float heatTimer;
    private float lostTimer;
    private float targetLostTime = -1f;
    private Light flameLight;
    private GameObject partsBuiltFor;

    private void Awake()
    {
        if (controller == null)
            controller = FindAnyObjectByType<HandTransformationController>();
        if (gestureSystem == null && controller != null)
            gestureSystem = controller.gestureSystem;
        if (gestureSystem == null)
            gestureSystem = FindAnyObjectByType<HandGestureSystem>();
    }

    // Runs every frame because the torch model can get swapped at runtime
    private void EnsureParts()
    {
        if (controller == null || controller.torchVisual == null) return;
        GameObject torchObj = controller.torchVisual;
        Transform torch = torchObj.transform;

        if (flameZone == null)
        {
            flameZone = torch.GetComponentInChildren<BoxCollider>(true);
            if (flameZone != null) flameZone.isTrigger = true;
        }
        if (flame == null)
        {
            flame = torch.GetComponentInChildren<ParticleSystem>(true);
            if (flame != null)
            {
                var main = flame.main;
                main.playOnAwake = false;
                flame.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
        if (burnSound == null)
        {
            burnSound = torch.GetComponentInChildren<AudioSource>(true);
            if (burnSound != null)
            {
                burnSound.loop = true;
                burnSound.playOnAwake = false;
            }
        }

        // The model has no flame of its own: put one on its tip, pointing where the hand points
        if (flame == null && partsBuiltFor != torchObj)
        {
            partsBuiltFor = torchObj;
            flame = TorchFx.CreateFlame(torch, out flameLight);
            float reach = controller.GetToolReach(torchObj);
            Quaternion handRot = controller.ToolRotation;
            flame.transform.SetPositionAndRotation(torch.position + handRot * new Vector3(0f, 0f, reach), handRot);
        }
        if (flameLight == null && flame != null)
            flameLight = flame.GetComponentInChildren<Light>(true);
    }

    private bool ToolSelected()
    {
        return controller != null && controller.currentTool == ProstheticTool.Torch;
    }

    private bool GestureOn()
    {
        return gestureSystem != null && controller != null &&
               gestureSystem.GetGesture(controller.prostheticSide) == HandGesture.Torch;
    }

    private void SetFlame(bool on)
    {
        if (flame != null)
        {
            if (on && !flame.isPlaying) flame.Play();
            else if (!on && flame.isPlaying) flame.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        if (flameLight != null)
        {
            flameLight.enabled = on;
            if (on) flameLight.intensity = 1.6f + Mathf.PerlinNoise(Time.time * 18f, 0.3f) * 1.4f;
        }

        if (burnSound != null)
        {
            if (on && !burnSound.isPlaying) burnSound.Play();
            else if (!on && burnSound.isPlaying) burnSound.Stop();
        }
    }

    private void GetZone(out Vector3 center, out Vector3 half, out Quaternion rotation)
    {
        if (flameZone != null)
        {
            Transform t = flameZone.transform;
            center = t.TransformPoint(flameZone.center);
            rotation = t.rotation;
            Vector3 s = t.lossyScale;
            half = Vector3.Scale(flameZone.size * 0.5f,
                new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)));
        }
        else
        {
            controller.GetToolZone(controller.torchVisual, zoneCenterOffset, zoneHalfExtents, true,
                out center, out half, out rotation);
        }
        half += Vector3.one * zonePadding;
    }

    private TorchBurnable FindTarget()
    {
        if (controller == null || (flameZone == null && controller.torchVisual == null)) return null;

        GetZone(out Vector3 center, out Vector3 half, out Quaternion rotation);

        int count = Physics.OverlapBoxNonAlloc(center, half, hits, rotation,
            burnableLayers, QueryTriggerInteraction.Collide);

        Transform torch = controller.torchVisual != null ? controller.torchVisual.transform : null;
        TorchBurnable best = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            if (hits[i] == flameZone) continue;
            if (torch != null && hits[i].transform.IsChildOf(torch)) continue;

            var b = hits[i].GetComponentInParent<TorchBurnable>();
            if (b == null || b.IsBurned) continue;

            float d = (hits[i].ClosestPoint(center) - center).sqrMagnitude;
            if (d < bestDist) { bestDist = d; best = b; }
        }
        return best;
    }

    private void Update()
    {
        EnsureParts();

        bool bothMet = ToolSelected() && GestureOn();

        // Flame, light and sound are on whenever the torch is equipped AND the gesture is held
        SetFlame(bothMet);

        if (!ToolSelected())
        {
            ClearTarget();
            return;
        }

        TorchBurnable found = FindTarget();
        if (found != null) targetLostTime = -1f;
        if (found == null && target != null && !target.IsBurned)
        {
            if (targetLostTime < 0f) targetLostTime = Time.time;
            if (Time.time - targetLostTime <= targetGrace) found = target;
        }
        if (found != target)
        {
            ClearTarget();
            target = found;
            targetLostTime = -1f;
        }

        if (target == null) return;

        bool onTarget = bothMet && targetLostTime < 0f;
        if (onTarget)
        {
            lostTimer = 0f;
            heatTimer += Time.deltaTime;
            target.SetHeating(true);
        }
        else
        {
            lostTimer += Time.deltaTime;
            if (lostTimer > graceTime)
                heatTimer = Mathf.Max(0f, heatTimer - Time.deltaTime * coolRate);
            if (heatTimer <= 0f)
            {
                target.SetHeating(false);
                ResetProgress();
                return;
            }
        }

        float progress = Mathf.Clamp01(heatTimer / heatDuration);
        target.SetHeatProgress(progress);
        onProgress.Invoke(progress);

        if (heatTimer >= heatDuration)
        {
            TorchBurnable done = target;
            target = null;
            ResetProgress();
            done.Burn();
            onBurnComplete.Invoke(done);
        }

        if (debugLogs && Time.frameCount % 30 == 0)
            Debug.Log($"Torch | toolSelected={ToolSelected()} gesture={GestureOn()} " +
                      $"zone={(flameZone != null ? "collider" : "tip")} target={(target != null ? target.name : "none")} heat={heatTimer:F1}");
    }

    private void ClearTarget()
    {
        if (target != null) target.SetHeating(false);
        target = null;
        ResetProgress();
    }

    private void ResetProgress()
    {
        if (heatTimer > 0f) onProgress.Invoke(0f);
        heatTimer = 0f;
        lostTimer = 0f;
    }

    private void OnDrawGizmosSelected()
    {
        if (controller == null || (flameZone == null && controller.torchVisual == null)) return;
        GetZone(out Vector3 center, out Vector3 half, out Quaternion rotation);
        Gizmos.color = new Color(1f, 0.5f, 0f);
        Gizmos.matrix = Matrix4x4.TRS(center, rotation, Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, half * 2f);
    }
}
