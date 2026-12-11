
using System.Collections;
using UnityEngine;

namespace VRPrototype
{
    public class HideHandOnGrab : MonoBehaviour
    {
        [Header("Platform")]
        public PlatformRide platformRide;

        [Header("Third cube")]
        public CubeFistGrab cube;

        [Header("Hand hiding")]
        public Renderer[] renderersToHide;
        public float hideDelay = 0.5f;

        [Header("Falling object")]
        public Transform fallingObject;
        public float fallDistance = 1f;
        public float fallDuration = 0.2f;
        public ParticleSystem particlePrefab;

        [Header("Fall Sound")]
        public AudioClip fallSound;
        [Range(0f, 1f)] public float fallSoundVolume = 1f;

        [Header("Additional Spawn Sound")]
        public AudioClip spawnSound;
        [Range(0f, 1f)] public float spawnSoundVolume = 1f;

        bool triggered;

        public void TriggerCut()
        {
            if (triggered) return;

            triggered = true;
            StartCoroutine(CutSequence());
        }

        IEnumerator CutSequence()
        {
            if (fallingObject != null)
            {
                if (fallSound != null)
                {
                    AudioSource.PlayClipAtPoint(
                        fallSound,
                        fallingObject.position,
                        fallSoundVolume
                    );
                }

                if (spawnSound != null)
                {
                    AudioSource.PlayClipAtPoint(
                        spawnSound,
                        fallingObject.position,
                        spawnSoundVolume
                    );
                }
            }

            if (fallingObject != null)
            {
                Vector3 start = fallingObject.position;
                Vector3 end = start + Vector3.down * fallDistance;

                float t = 0f;

                while (t < 1f)
                {
                    t += Time.deltaTime / fallDuration;

                    float eased = t * t;

                    fallingObject.position = Vector3.LerpUnclamped(
                        start,
                        end,
                        Mathf.Min(eased, 1f)
                    );

                    yield return null;
                }

                fallingObject.position = end;

                if (particlePrefab != null)
                {
                    var fx = Instantiate(
                        particlePrefab,
                        end,
                        Quaternion.identity
                    );

                    fx.Play();

                    Destroy(
                        fx.gameObject,
                        fx.main.duration +
                        fx.main.startLifetime.constantMax
                    );
                }
            }

            if (platformRide != null)
                platformRide.Release();

            yield return new WaitForSeconds(hideDelay);

            SetVisible(false);

            if (cube != null)
            {
                cube.Drop();
                cube.enabled = false;
            }
        }

        public void SetVisible(bool visible)
        {
            foreach (var r in renderersToHide)
            {
                if (r != null)
                    r.enabled = visible;
            }

            var arms = FindAnyObjectByType<TrackedArms>();

            if (arms != null)
                arms.SetArmVisible(HandSide.Right, visible);
        }
    }
}
