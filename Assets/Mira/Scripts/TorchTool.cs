using UnityEngine;
using UnityEngine.Events;
using VRPrototype;

public class TorchTool : MonoBehaviour
{
    [Header("References (auto-found if empty)")]
    [SerializeField] private HandTransformationController controller;
    [SerializeField] private HandGestureSystem gestureSystem;

    [Header("Torch parts (auto-found on the torch model if empty)")]
    [Tooltip("Empty child with a Box Collider = flame zone")]
    [SerializeField] private BoxCollider flameZone;
    [SerializeField] private ParticleSystem flame;
    [Tooltip("AudioSource with the burning sound (loop on, Play On Awake off)")]
    [SerializeField] private AudioSource burnSound;

    [Header("Burning")]
    [SerializeField] private float heatDuration = 3f;
    [Tooltip("Grace period so a brief tracking flicker doesn't reset progress")]
    [SerializeField] private float graceTime = 0.2f;
    [SerializeField] private LayerMask burnableLayers = ~0;

    [Header("Events")]
    public UnityEvent<float> onProgress = new UnityEvent<float>();   // 0..1
    public UnityEvent<TorchBurnable> onBurnComplete = new UnityEvent<TorchBurnable>();

    [SerializeField] private bool debugLogs;

    private readonly Collider[] hits = new Collider[16];
    private TorchBurnable target;
    private float heatTimer;
    private float lostTimer;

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
        Transform torch = controller.torchVisual.transform;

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

        if (burnSound != null)
        {
            if (on && !burnSound.isPlaying) burnSound.Play();
            else if (!on && burnSound.isPlaying) burnSound.Stop();
        }
    }

    private void GetZone(out Vector3 center, out Vector3 half, out Quaternion rotation)
    {
        Transform t = flameZone.transform;
        center = t.TransformPoint(flameZone.center);
        rotation = t.rotation;
        Vector3 s = t.lossyScale;
        half = Vector3.Scale(flameZone.size * 0.5f,
            new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)));
    }

    private TorchBurnable FindTarget()
    {
        if (flameZone == null) return null;

        GetZone(out Vector3 center, out Vector3 half, out Quaternion rotation);

        int count = Physics.OverlapBoxNonAlloc(center, half, hits, rotation,
            burnableLayers, QueryTriggerInteraction.Collide);

        TorchBurnable best = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            if (hits[i] == flameZone) continue;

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

        // Flame + sound are on whenever the torch is equipped AND the gesture is held
        SetFlame(bothMet);

        if (!ToolSelected())
        {
            ClearTarget();
            return;
        }

        TorchBurnable found = FindTarget();
        if (found != target)
        {
            ClearTarget();
            target = found;
        }

        if (target == null) return;

        if (bothMet)
        {
            lostTimer = 0f;
            heatTimer += Time.deltaTime;
            target.SetHeating(true);
            onProgress.Invoke(Mathf.Clamp01(heatTimer / heatDuration));

            if (heatTimer >= heatDuration)
            {
                TorchBurnable done = target;
                target = null;
                ResetProgress();
                done.Burn();
                onBurnComplete.Invoke(done);
            }
        }
        else
        {
            lostTimer += Time.deltaTime;
            if (lostTimer > graceTime)
            {
                target.SetHeating(false);
                ResetProgress();
            }
        }

        if (debugLogs && Time.frameCount % 30 == 0)
            Debug.Log($"Torch | toolSelected={ToolSelected()} gesture={GestureOn()} " +
                      $"zone={(flameZone != null)} target={(target != null ? target.name : "none")} heat={heatTimer:F1}");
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
        if (flameZone == null) return;
        GetZone(out Vector3 center, out Vector3 half, out Quaternion rotation);
        Gizmos.color = new Color(1f, 0.5f, 0f);
        Gizmos.matrix = Matrix4x4.TRS(center, rotation, Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, half * 2f);
    }
}