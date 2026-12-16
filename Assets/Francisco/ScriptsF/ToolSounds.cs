using UnityEngine;
using VRPrototype;

// One per scene. Hammer and knife sounds, and a buzzer when a tool touches an object meant for
// another tool, or the right object without the tool's hand gesture.
[RequireComponent(typeof(AudioSource))]
public class ToolSounds : MonoBehaviour
{
    public AudioClip hammerHit, knifeCut, wrongBuzzer;
    public float buzzCooldown = 1.5f;
    public float gestureGrace = 0.5f;   // the gesture may flicker off this long without a buzz
    public Vector3 toolZone = new Vector3(0.05f, 0.05f, 0.08f);
    static ToolSounds I;
    HandTransformationController tools;
    AudioSource source;
    readonly Collider[] hits = new Collider[16];
    float lastBuzz = -10f, lastGesture = -10f;

    void Awake() { I = this; source = GetComponent<AudioSource>(); tools = FindAnyObjectByType<HandTransformationController>(); }
    void OnDestroy() { if (I == this) I = null; }
    void Play(AudioClip clip) { if (clip) source.PlayOneShot(clip); }
    public static void HammerHit() { if (I) I.Play(I.hammerHit); }
    // Call every frame while cutting with the time cut so far: repeats the clip until the cut is done
    public static void Cutting(float time) { if (I && I.knifeCut && time % I.knifeCut.length < Time.deltaTime) I.Play(I.knifeCut); }

    void Update()
    {
        if (tools == null) return;
        var (visual, gesture) = tools.currentTool switch
        {
            ProstheticTool.Knife => (tools.knifeVisual, HandGesture.Knife),
            ProstheticTool.Scissors => (tools.scissorsVisual, HandGesture.Scissors),
            ProstheticTool.Hammer => (tools.hammerVisual, HandGesture.Fist),
            ProstheticTool.Torch => (tools.torchVisual, HandGesture.Torch),
            _ => (null, HandGesture.None)
        };
        if (tools.gestureSystem && tools.gestureSystem.GetGesture(tools.prostheticSide) == gesture) lastGesture = Time.time;
        if (visual == null || !visual.activeInHierarchy || Time.time - lastBuzz < buzzCooldown) return;

        tools.GetToolZone(visual, Vector3.zero, toolZone, false, out Vector3 center, out Vector3 half, out Quaternion rot);
        int n = Physics.OverlapBoxNonAlloc(center, half, hits, rot, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++)
        {
            ProstheticTool needed = ToolFor(hits[i]);
            if (needed == ProstheticTool.None || (needed == tools.currentTool && Time.time - lastGesture < gestureGrace)) continue;
            lastBuzz = Time.time;
            Play(wrongBuzzer);
            return;
        }
    }

    // The tool an object is waiting for, or None when it is no tool target or already done
    static ProstheticTool ToolFor(Collider c)
    {
        if (c.GetComponentInParent<KnifeCuttable>() is var k && k) return k.IsCut ? ProstheticTool.None : ProstheticTool.Knife;
        if (c.GetComponentInParent<ScissorsCuttable>() is var s && s) return s.IsCut ? ProstheticTool.None : ProstheticTool.Scissors;
        if (c.GetComponentInParent<TorchBurnable>() is var t && t) return t.IsBurned ? ProstheticTool.None : ProstheticTool.Torch;
        if (c.GetComponentInParent<HammerNail>() is var h && h) return h.IsDone ? ProstheticTool.None : ProstheticTool.Hammer;
        return ProstheticTool.None;
    }
}
