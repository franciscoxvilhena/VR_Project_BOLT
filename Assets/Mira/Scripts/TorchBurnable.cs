using UnityEngine;
using UnityEngine.Events;

public class TorchBurnable : MonoBehaviour
{
    [Header("Result")]
    [Tooltip("Prefab that replaces this object when burned.")]
    [SerializeField] private GameObject burnedPrefab;

    [Header("Feedback (uses your Outline script)")]
    [SerializeField] private Outline outline;
    [SerializeField] private Color idleColor = Color.white;
    [SerializeField] private Color heatingColor = new Color(1f, 0.5f, 0f);

    public UnityEvent onBurn;
    public bool IsBurned { get; private set; }

    private void Awake()
    {
        if (outline == null) outline = GetComponent<Outline>();
        if (outline != null) outline.OutlineColor = idleColor;
    }

    public void SetHeating(bool heating)
    {
        if (IsBurned || outline == null) return;
        outline.OutlineColor = heating ? heatingColor : idleColor;
    }

    public void Burn()
    {
        if (IsBurned) return;
        IsBurned = true;

        if (burnedPrefab != null)
        {
            GameObject burned = Instantiate(burnedPrefab, transform.position, transform.rotation);
            burned.transform.localScale = transform.localScale;
        }

        onBurn?.Invoke();
        Destroy(gameObject);
    }
}