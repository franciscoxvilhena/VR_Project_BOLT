using UnityEngine;
using UnityEngine.Events;

namespace VRPrototype
{
    // A round button on the forearm, pressed by the index fingertip of the other hand.
    // The press is checked against the button's own shape: the fingertip has to come down onto
    // the top of the button from above, inside its radius. Brushing past it from the side or
    // from below does not press it, and neither do other colliders (such as the tool models).
    public class ForearmButton : MonoBehaviour
    {
        public HandTransformationController transformationController;
        public ProstheticTool toolToSelect = ProstheticTool.Scissors;
        public HandSide pressingHand = HandSide.Left;

        [Header("Hit area (meters)")]
        [Tooltip("How far from the button's centre line the fingertip may be. Keep it close to the visible radius.")]
        public float hitRadius = 0.017f;
        [Tooltip("Extra radius allowed once the finger is already pressing, so a small wobble does not release it")]
        public float releaseRadiusMargin = 0.008f;
        [Tooltip("Fingertip height above the top face that counts as a press")]
        public float pressHeight = 0.006f;
        [Tooltip("How far below the top face the fingertip may sink and still count")]
        public float pressDepthLimit = 0.02f;
        [Tooltip("The fingertip has to hover above the button within this height before it can press")]
        public float approachHeight = 0.06f;
        [Tooltip("Fingertip height above the top face that releases the press")]
        public float releaseHeight = 0.02f;

        [Header("Timing")]
        public float pressCooldown = 0.35f;
        [Tooltip("After any forearm button is pressed, all of them ignore presses for this long")]
        public float globalLockout = 0.4f;

        [Header("Look")]
        public float pressDepth = 0.008f;
        public float moveSpeed = 12f;
        public float hoverBrighten = 0.35f;

        public UnityEvent onPressed = new UnityEvent();

        private static float lastAnyPressTime = -10f;

        private IHandFrameSource frameSource;
        private Vector3 restLocalPosition;
        private bool isPressed;
        private bool approachedFromAbove;
        private bool isHovering;
        private float lastPressTime = -10f;
        private Renderer rend;
        private Color baseColor;
        private bool hasBaseColor;

        private void Awake()
        {
            restLocalPosition = transform.localPosition;

            if (transformationController == null)
                transformationController = GetComponentInParent<HandTransformationController>();

            if (transformationController == null)
                transformationController = FindAnyObjectByType<HandTransformationController>();

            frameSource = FindAnyObjectByType<XRHandsFrameSource>();
            if (frameSource == null)
                frameSource = FindAnyObjectByType<WebcamHandFrameSource>();

            rend = GetComponent<Renderer>();
        }

        public Vector3 RestLocalPosition
        {
            get => restLocalPosition;
            set => transform.localPosition = restLocalPosition = value;
        }

        private bool HandTrackingRunning => frameSource != null && frameSource.IsRunning;

        private void Update()
        {
            CheckFingertip();
            UpdateButtonVisual();
        }

        // Centre of the top face and the direction the button faces, taken from its rest pose
        // so the press animation does not move the hit area.
        private void GetTopFace(out Vector3 topCenter, out Vector3 up)
        {
            Transform parent = transform.parent;
            Vector3 restWorld = parent != null ? parent.TransformPoint(restLocalPosition) : restLocalPosition;
            up = transform.up;

            // Unity's cylinder is 2 units tall, so half its height is localScale.y in world units
            float halfHeight = transform.lossyScale.y;
            topCenter = restWorld + up * halfHeight;
        }

        private void CheckFingertip()
        {
            isHovering = false;

            if (!HandTrackingRunning)
            {
                approachedFromAbove = false;
                return;
            }

            HandFrame frame = frameSource.GetFrame(pressingHand);
            if (frame == null || !frame.IsTracked || !frame.IsValid(HandJoint.IndexTip))
            {
                approachedFromAbove = false;
                if (isPressed) Release();
                return;
            }

            GetTopFace(out Vector3 topCenter, out Vector3 up);
            Vector3 toFinger = frame.GetPosition(HandJoint.IndexTip) - topCenter;
            float height = Vector3.Dot(toFinger, up);
            float radial = Vector3.ProjectOnPlane(toFinger, up).magnitude;

            if (isPressed)
            {
                if (height >= releaseHeight || radial > hitRadius + releaseRadiusMargin || height < -pressDepthLimit * 2f)
                    Release();
                return;
            }

            bool insideRadius = radial <= hitRadius;

            // Remember that the finger came in from above the button, inside its radius
            if (insideRadius && height > pressHeight && height <= approachHeight)
            {
                approachedFromAbove = true;
                isHovering = true;
            }
            else if (!insideRadius || height > approachHeight || height < -pressDepthLimit)
            {
                approachedFromAbove = false;
            }

            if (approachedFromAbove && insideRadius && height <= pressHeight && height >= -pressDepthLimit)
            {
                approachedFromAbove = false;
                if (TriggerPressInternal())
                    isPressed = true;
            }
        }

        private void Release()
        {
            isPressed = false;
            approachedFromAbove = false;
        }

        // Only a fallback for controllers or the simulator, when there is no hand tracking.
        // Colliders that belong to the prosthetic (the tool models) are ignored.
        private void OnTriggerEnter(Collider other)
        {
            if (HandTrackingRunning || isPressed || IsOwnTool(other))
                return;

            if (TriggerPressInternal())
                isPressed = true;
        }

        private void OnTriggerExit(Collider other)
        {
            if (HandTrackingRunning || !isPressed || IsOwnTool(other))
                return;

            Release();
        }

        private bool IsOwnTool(Collider other)
        {
            if (other == null) return true;
            if (transformationController != null && other.transform.IsChildOf(transformationController.transform))
                return true;
            if (transform.parent != null && other.transform.IsChildOf(transform.parent))
                return true;
            return false;
        }

        [ContextMenu("Press Button")]
        public void TriggerPress()
        {
            TriggerPressInternal();
        }

        private bool TriggerPressInternal()
        {
            if (Time.time - lastPressTime < pressCooldown)
                return false;
            if (Time.time - lastAnyPressTime < globalLockout)
                return false;

            lastPressTime = Time.time;
            lastAnyPressTime = Time.time;
            Debug.Log("Button pressed: " + toolToSelect);

            if (transformationController != null)
                transformationController.TransformHand(toolToSelect);

            onPressed.Invoke();
            return true;
        }

        private void UpdateButtonVisual()
        {
            Vector3 target = isPressed
                ? restLocalPosition - new Vector3(0f, pressDepth, 0f)
                : restLocalPosition;

            transform.localPosition = Vector3.Lerp(transform.localPosition, target, Time.deltaTime * moveSpeed);

            if (rend == null) return;
            if (!hasBaseColor)
            {
                baseColor = rend.material.color;
                hasBaseColor = true;
            }

            float glow = isPressed ? hoverBrighten * 1.5f : (isHovering ? hoverBrighten : 0f);
            Color wanted = Color.Lerp(baseColor, Color.white, glow);
            rend.material.color = Color.Lerp(rend.material.color, wanted, Time.deltaTime * moveSpeed);
        }

        private void OnDrawGizmosSelected()
        {
            GetTopFace(out Vector3 topCenter, out Vector3 up);
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(topCenter, hitRadius);
            Gizmos.DrawLine(topCenter, topCenter + up * approachHeight);
        }
    }
}
