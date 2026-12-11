using System.Collections;
using UnityEngine;

namespace VRPrototype
{
    public class HideHandOnGrab : MonoBehaviour
    {
        [Header("Platform")]
        public PlatformRide platformRide;

        [Header("Third cube")]
        public CubeFistGrab cube;               // the cube that cuts the arm

        [Header("Hand hiding")]
        public Renderer[] renderersToHide;
        public float hideDelay = 0.5f;          // seconds after the platform lands before the arm disappears

        [Header("Falling object")]
        public Transform fallingObject;         // the object that drops
        public float fallDistance = 1f;         // how far it drops (world units)
        public float fallDuration = 0.2f;       // lower = faster
        public ParticleSystem particlePrefab;   // spawned where the object lands

        public AudioClip fallSound;
        [Range(0f, 1f)] public float fallSoundVolume = 1f;

        bool triggered;

        // Hook this to the cube's onPickedUp event
        public void TriggerCut()
        {
            if (triggered) return;
            triggered = true;
            StartCoroutine(CutSequence());
        }

        IEnumerator CutSequence()
        {
            // Sound as the platform starts to fall
            if (fallSound != null)
                AudioSource.PlayClipAtPoint(fallSound, fallingObject.position, fallSoundVolume);

            // 1. Quick fall (no physics), accelerating
            Vector3 start = fallingObject.position;
            Vector3 end = start + Vector3.down * fallDistance;
            float t = 0f;

            while (t < 1f)
            {
                t += Time.deltaTime / fallDuration;
                float eased = t * t; // ease-in
                fallingObject.position = Vector3.LerpUnclamped(start, end, Mathf.Min(eased, 1f));
                yield return null;
            }
            fallingObject.position = end;

            // 2. Particles at the landing spot
            if (particlePrefab != null)
            {
                var fx = Instantiate(particlePrefab, end, Quaternion.identity);
                fx.Play();
                Destroy(fx.gameObject, fx.main.duration + fx.main.startLifetime.constantMax);
            }

            // 3. Send the platform off
            if (platformRide != null) platformRide.Release();

            // 4. Arm disappears after a delay, cube drops
            yield return new WaitForSeconds(hideDelay);
            SetVisible(false);

            if (cube != null)
            {
                cube.Drop();          // detaches from the hand, gravity takes over
                cube.enabled = false; // can't be grabbed again
            }
        }

        public void SetVisible(bool visible)
        {
            foreach (var r in renderersToHide)
                if (r != null) r.enabled = visible;

            // the tracked arm model is the hand, so hide that too
            var arms = FindAnyObjectByType<TrackedArms>();
            if (arms != null) arms.SetArmVisible(HandSide.Right, visible);
        }
    }
}