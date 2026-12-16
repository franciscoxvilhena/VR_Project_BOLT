using System.Linq;
using UnityEngine;
using VRPrototype;

// Lets the player smack BOLT with a hand or a tool: it gets knocked back, spins, gets angry and floats back.
// Subtitles are left alone so a hit never wipes the current tutorial line.
[DefaultExecutionOrder(100)] // runs after BoltController has placed BOLT this frame
public class BoltHittable : MonoBehaviour
{
    public float hitRadius = 0.3f;      // how close a hand or tool tip must get to BOLT's body
    public float minHitSpeed = 1.2f;    // m/s, slower touches are ignored
    public float knockPerSpeed = 0.15f; // how far a hit sends BOLT
    public float hammerMultiplier = 2f; // hammer hits hit harder
    public float spinDegrees = 40f;
    public float recoverTime = 0.5f;
    public float cooldown = 1f;
    public AudioClip hitClip;           // empty = glitch screech

    BoltController bolt;
    BoltTutorialDirector director;
    BoltBossFightController boss;
    IHandFrameSource hands;
    HandTransformationController[] tools;
    readonly Vector3[] last = new Vector3[4];
    Vector3 knock, knockVel;
    Quaternion spin = Quaternion.identity;
    BoltEmotion before;
    float nextHit;

    void Start()
    {
        bolt = GetComponent<BoltController>();
        director = GetComponent<BoltTutorialDirector>();
        boss = FindAnyObjectByType<BoltBossFightController>();
        hands = FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).OfType<IHandFrameSource>().FirstOrDefault();
        tools = FindObjectsByType<HandTransformationController>(FindObjectsSortMode.None);
    }

    void LateUpdate()
    {
        for (int i = 0; i < 2 && hands != null && hands.IsRunning; i++)
        {
            HandFrame f = hands.GetFrame((HandSide)i);
            if (f != null && f.IsTracked) Check(i, f.Positions[(int)HandJoint.Palm], 1f);
        }
        for (int i = 0; i < tools.Length && i < 2; i++)
        {
            var t = tools[i];
            var v = t.currentTool switch { ProstheticTool.Hammer => t.hammerVisual, ProstheticTool.Knife => t.knifeVisual, ProstheticTool.Scissors => t.scissorsVisual, ProstheticTool.Torch => t.torchVisual, _ => null };
            if (v == null || !v.activeInHierarchy) continue;
            t.GetToolZone(v, Vector3.zero, Vector3.zero, true, out Vector3 tip, out _, out _);
            Check(2 + i, tip, t.currentTool == ProstheticTool.Hammer ? hammerMultiplier : 1f);
        }

        knock = Vector3.SmoothDamp(knock, Vector3.zero, ref knockVel, recoverTime);
        spin = Quaternion.Slerp(spin, Quaternion.identity, Time.deltaTime / recoverTime);
        transform.SetPositionAndRotation(transform.position + knock, spin * transform.rotation);
    }

    void Check(int id, Vector3 p, float power)
    {
        Vector3 vel = (p - last[id]) / Mathf.Max(Time.deltaTime, 0.001f), toBolt = bolt.BodyCenter + knock - p;
        bool fresh = last[id] != Vector3.zero;
        last[id] = p;
        if (!fresh || toBolt.magnitude > hitRadius || vel.magnitude < minHitSpeed || Vector3.Dot(vel, toBolt) <= 0f || Time.time < nextHit) return;
        if ((boss != null && boss.IsActive) || (director != null && director.voiceSource != null && director.voiceSource.isPlaying)) return; // never interrupt the story or the fight
        Hit(vel, power);
    }

    void Hit(Vector3 vel, float power)
    {
        nextHit = Time.time + cooldown;
        knockVel += vel.normalized * Mathf.Min(vel.magnitude, 5f) * knockPerSpeed * power / recoverTime;
        spin = Quaternion.AngleAxis(spinDegrees * power, Vector3.Cross(Vector3.up, vel).normalized) * spin;

        if (bolt.CurrentEmotion != BoltEmotion.Angry) before = bolt.CurrentEmotion;
        bolt.SetEmotion(BoltEmotion.Angry);
        AudioClip clip = hitClip != null ? hitClip : director != null && director.effects != null ? director.effects.glitchScreechClip : null;
        if (clip != null && bolt.sfxSource != null) bolt.sfxSource.PlayOneShot(clip);
        CancelInvoke(nameof(CalmDown));
        Invoke(nameof(CalmDown), 1.8f);
    }

    void CalmDown() { if (bolt.CurrentEmotion == BoltEmotion.Angry) bolt.SetEmotion(before); }
}
