using UnityEngine;
using UnityEngine.Events;
using VRPrototype;

public class HammerNail : MonoBehaviour
{
    [Header("References")]
    public HandTransformationController tools;
    public HandGestureSystem gestures;

    [Header("Hitting")]
    public int hitsNeeded = 3;
    public float sinkPerHit = 0.02f;
    public float hitCooldown = 0.3f;   // stops one swing counting several times
    public float minHitSpeed = 0.3f;   // m/s, set to 0 to disable the speed check
    public float minSwingSpeed = 0.75f;
    public float minApproachSpeed = 0.45f;

    [Header("Feedback (uses your Outline script)")]
    [SerializeField] private Outline outline;
    [SerializeField] private Color idleColor = Color.white;
    [SerializeField] private Color hitColor = Color.yellow;
    [SerializeField] private float flashDuration = 0.15f;

    public UnityEvent onNailDone;
    public bool IsDone => hits >= hitsNeeded;

    private int hits = 0;
    private float lastHitTime = -10f;
    private Vector3 lastHammerPos;
    private bool hasLastHammerPos;
    private Vector3 smoothedVelocity;
    private float hammerSpeed;
    private float recentPeakSpeed;
    private float recentPeakTime = -10f;
    private GameObject preparedHammer;

    void Awake()
    {
        if (outline == null) outline = GetComponent<Outline>();
        if (outline != null) outline.OutlineColor = idleColor;
    }

    void Start()
    {
        // Auto-find the references when they were not dragged in (as the knife/scissors/torch do)
        if (tools == null) tools = FindAnyObjectByType<HandTransformationController>();
        if (gestures == null && tools != null) gestures = tools.gestureSystem;
        if (gestures == null) gestures = FindAnyObjectByType<HandGestureSystem>();
    }

    // The nail is hit through physics, so the hammer model needs a collider and a rigidbody.
    // Add them when the model has none.
    void PrepareHammer(GameObject hammer)
    {
        preparedHammer = hammer;

        if (hammer.GetComponentInChildren<Collider>(true) == null)
        {
            foreach (MeshFilter filter in hammer.GetComponentsInChildren<MeshFilter>(true))
                filter.gameObject.AddComponent<BoxCollider>().isTrigger = true;
        }

        Rigidbody body = hammer.GetComponentInParent<Rigidbody>(true);
        if (body == null) body = hammer.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
    }

    void Update()
    {
        if (tools != null && tools.hammerVisual != null && tools.hammerVisual != preparedHammer)
            PrepareHammer(tools.hammerVisual);

        // Track hammer speed so a slow push doesn't count as a strike
        if (tools != null && tools.hammerVisual != null && tools.hammerVisual.activeInHierarchy)
        {
            Vector3 pos = tools.hammerVisual.transform.position;
            if (hasLastHammerPos && Time.deltaTime > 0f)
            {
                Vector3 rawVel = Vector3.ClampMagnitude((pos - lastHammerPos) / Time.deltaTime, 8f);
                float blend = 1f - Mathf.Exp(-14f * Time.deltaTime);
                smoothedVelocity = Vector3.Lerp(smoothedVelocity, rawVel, blend);
                hammerSpeed = smoothedVelocity.magnitude;
                if (hammerSpeed >= recentPeakSpeed || Time.time - recentPeakTime > 0.08f)
                {
                    recentPeakSpeed = hammerSpeed;
                    recentPeakTime = Time.time;
                }
            }
            lastHammerPos = pos;
            hasLastHammerPos = true;
        }
        else
        {
            hasLastHammerPos = false;
            smoothedVelocity = Vector3.zero;
            hammerSpeed = 0f;
            recentPeakSpeed = 0f;
        }
    }

    void OnTriggerEnter(Collider other)
    {
        TryHit(other);
    }

    void OnCollisionEnter(Collision collision)
    {
        TryHit(collision.collider);
    }

    void TryHit(Collider other)
    {
        if (hits >= hitsNeeded) return;
        if (tools == null || tools.hammerVisual == null) return;
        if (tools.currentTool != ProstheticTool.Hammer) return;
        if (gestures == null || gestures.GetGesture(tools.prostheticSide) != HandGesture.Fist) return;

        // Only count the hammer, not the hand or anything else
        if (!other.transform.IsChildOf(tools.hammerVisual.transform)) return;

        if (Time.time - lastHitTime < hitCooldown) return;
        float requiredSpeed = Mathf.Max(minHitSpeed, minSwingSpeed);
        float effectiveSpeed = Time.time - recentPeakTime <= 0.08f ? Mathf.Max(hammerSpeed, recentPeakSpeed) : hammerSpeed;
        if (effectiveSpeed < requiredSpeed) return;

        Vector3 toTarget = transform.position - tools.hammerVisual.transform.position;
        float towardSpeed = toTarget.sqrMagnitude > 1e-6f ? Vector3.Dot(smoothedVelocity, toTarget.normalized) : 0f;
        float downwardSpeed = -smoothedVelocity.y;
        if (Mathf.Max(towardSpeed, downwardSpeed) < minApproachSpeed) return;

        lastHitTime = Time.time;
        Hit();
    }

    [ContextMenu("Test Hit")]
    public void Hit()
    {
        hits++;
        ToolSounds.HammerHit();
        transform.position -= transform.up * sinkPerHit;
        Debug.Log("Nail hit " + hits + " of " + hitsNeeded);

        if (hits >= hitsNeeded)
        {
            CancelInvoke(nameof(ResetOutline));
            if (outline != null) outline.enabled = false;

            Debug.Log("Nail is in! Task done.");
            onNailDone.Invoke();
        }
        else
        {
            FlashOutline();
        }
    }

    private void FlashOutline()
    {
        if (outline == null) return;
        outline.OutlineColor = hitColor;
        CancelInvoke(nameof(ResetOutline));
        Invoke(nameof(ResetOutline), flashDuration);
    }

    private void ResetOutline()
    {
        if (outline != null) outline.OutlineColor = idleColor;
    }
}