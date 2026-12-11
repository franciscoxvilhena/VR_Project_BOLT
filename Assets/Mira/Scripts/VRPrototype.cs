using UnityEngine;
using UnityEngine.Events;

namespace VRPrototype
{
    [RequireComponent(typeof(Rigidbody))]
    public class CubeFistGrab : MonoBehaviour
    {
        [Header("References")]
        public HandGestureSystem gestureSystem;
        public Transform rightHand;   // right wrist / palm transform
        public Transform leftHand;    // left wrist / palm transform

        [Header("Settings")]
        public float grabRadius = 0.15f;      // how close the fist must be to the cube
        public AudioClip errorSound;          // plays when the left hand tries
        [Range(0f, 1f)] public float errorVolume = 1f;
        public float errorCooldown = 1f;

        [Header("Events")]
        public UnityEvent onPickedUp;
        public UnityEvent onDropped;

        static bool rightHandBusy;            // right hand holds only one cube

        Rigidbody rb;
        bool held;
        float nextErrorTime;

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
        }

        void OnDisable()
        {
            if (held) rightHandBusy = false;
        }

        void Update()
        {
            if (gestureSystem == null) return;

            if (!held)
            {
                TryRightGrab();
                TryLeftError();
            }
            else if (gestureSystem.GetGesture(HandSide.Right) != HandGesture.Fist)
            {
                Drop(); // fist lost or hand not tracked
            }
        }

        void TryRightGrab()
        {
            if (rightHand == null || rightHandBusy) return;
            if (gestureSystem.GetGesture(HandSide.Right) != HandGesture.Fist) return;
            if (Vector3.Distance(rightHand.position, transform.position) > grabRadius) return;

            held = true;
            rightHandBusy = true;
            rb.isKinematic = true;
            transform.SetParent(rightHand, true); // keeps its pose relative to the hand
            onPickedUp.Invoke();
        }

        void TryLeftError()
        {
            if (leftHand == null) return;
            if (Time.time < nextErrorTime) return;
            if (gestureSystem.GetGesture(HandSide.Left) != HandGesture.Fist) return;
            if (Vector3.Distance(leftHand.position, transform.position) > grabRadius) return;

            nextErrorTime = Time.time + errorCooldown;
            if (errorSound != null)
                AudioSource.PlayClipAtPoint(errorSound, transform.position, errorVolume);
        }

        public void Drop()
        {
            if (!held) return;
            held = false;
            rightHandBusy = false;
            transform.SetParent(null, true);
            rb.isKinematic = false; // gravity takes over
            onDropped.Invoke();
        }
    }
}