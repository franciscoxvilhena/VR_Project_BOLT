using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Hands;

namespace VRPrototype
{
    [RequireComponent(typeof(Rigidbody))]
    public class CubeFistGrab : MonoBehaviour
    {
        [Header("References")]
        public HandGestureSystem gestureSystem;

        [Header("Settings")]
        public float grabRadius = 0.3f;       // right fist this close picks the cube up
        public float touchRadius = 0.2f;      // left hand this close plays the error sound

        [Header("Error sound")]
        public AudioClip errorSound;
        [Range(0f, 1f)] public float errorVolume = 1f;
        public float errorDuration = 1f;      // the sound is cut off after this many seconds
        public float errorCooldown = 1.5f;    // wait before it can play again

        [Header("Debug")]
        public bool debugLog = false;

        [Header("Events")]
        public UnityEvent onPickedUp;
        public UnityEvent onDropped;

        static bool rightHandBusy;            // right hand holds only one cube

        IHandFrameSource frameSource;
        Rigidbody rb;
        AudioSource audioSource;
        bool held;
        Vector3 holdOffset;
        float nextErrorTime;
        float stopErrorTime = -1f;
        float nextDebugTime;

        void Awake()
        {
            rb = GetComponent<Rigidbody>();

            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 1f;
        }

        void OnDisable()
        {
            if (held) rightHandBusy = false;
            StopError();
        }

        void Update()
        {
            // cut the error sound after errorDuration
            if (stopErrorTime > 0f && Time.time >= stopErrorTime)
                StopError();

            if (gestureSystem == null)
            {
                if (debugLog) Debug.LogWarning("CubeFistGrab: gestureSystem is not assigned", this);
                return;
            }

            if (frameSource == null) frameSource = FindFrameSource();
            if (frameSource == null || !frameSource.IsRunning)
            {
                StopError();
                return;
            }

            bool hasRight = TryGetPalm(HandSide.Right, out Vector3 rightPos);
            bool hasLeft = TryGetPalm(HandSide.Left, out Vector3 leftPos);

            if (debugLog && Time.time >= nextDebugTime)
            {
                nextDebugTime = Time.time + 0.5f;
                string r = hasRight ? Vector3.Distance(rightPos, transform.position).ToString("F2") : "NOT TRACKED";
                string l = hasLeft ? Vector3.Distance(leftPos, transform.position).ToString("F2") : "NOT TRACKED";
                Debug.Log($"CubeFistGrab [{name}] right: {gestureSystem.GetGesture(HandSide.Right)}, dist {r} | " +
                          $"left: {gestureSystem.GetGesture(HandSide.Left)}, dist {l} | held {held} | busy {rightHandBusy}", this);
            }

            // left hand touching the cube (any gesture) plays the error sound,
            // and the sound stops as soon as the hand leaves or is lost
            bool leftTouching = hasLeft && Vector3.Distance(leftPos, transform.position) <= touchRadius;
            if (leftTouching)
                PlayError();
            else
                StopError();

            if (held)
            {
                if (!hasRight || gestureSystem.GetGesture(HandSide.Right) != HandGesture.Fist)
                    Drop(); // fist lost or hand not tracked
                return;
            }

            // right hand: fist near the cube picks it up
            if (hasRight && !rightHandBusy
                && gestureSystem.GetGesture(HandSide.Right) == HandGesture.Fist
                && Vector3.Distance(rightPos, transform.position) <= grabRadius)
            {
                held = true;
                rightHandBusy = true;
                rb.isKinematic = true;
                holdOffset = transform.position - rightPos; // keeps its place in the hand
                onPickedUp.Invoke();
            }
        }

        void LateUpdate()
        {
            if (held && TryGetPalm(HandSide.Right, out Vector3 palm))
                transform.position = palm + holdOffset;
        }

        void PlayError()
        {
            if (errorSound == null || Time.time < nextErrorTime) return;

            nextErrorTime = Time.time + Mathf.Max(errorCooldown, errorDuration);
            audioSource.clip = errorSound;
            audioSource.volume = errorVolume;
            audioSource.Play();
            stopErrorTime = Time.time + errorDuration;
        }

        void StopError()
        {
            if (audioSource != null && audioSource.isPlaying)
                audioSource.Stop();
            stopErrorTime = -1f;
        }

        public void Drop()
        {
            if (!held) return;
            held = false;
            rightHandBusy = false;
            rb.isKinematic = false; // gravity takes over
            onDropped.Invoke();
        }

        // palm = halfway between the wrist and the middle finger base
        bool TryGetPalm(HandSide side, out Vector3 pos)
        {
            pos = Vector3.zero;
            if (frameSource == null || !frameSource.IsRunning) return false;

            HandFrame frame = frameSource.GetFrame(side);
            int w = (int)HandJoint.Wrist;
            int m = (int)HandJoint.MiddleProximal;
            if (frame == null || !frame.IsTracked || !frame.Valid[w] || !frame.Valid[m]) return false;

            pos = (frame.Positions[w] + frame.Positions[m]) * 0.5f;
            return true;
        }

        IHandFrameSource FindFrameSource()
        {
            var source = gestureSystem.GetComponent<IHandFrameSource>();
            if (source != null) return source;

            var xr = FindAnyObjectByType<XRHandsFrameSource>();
            if (xr != null) return xr;

            return FindAnyObjectByType<WebcamHandFrameSource>();
        }
    }
}