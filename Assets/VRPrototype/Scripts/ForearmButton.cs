using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace VRPrototype
{
    // A round button on the forearm, pressed by the index fingertip of the other hand.
    // The press is checked against the button's own shape: the fingertip has to come down onto
    // the top of the button from above, inside its radius. Brushing past it from the side or
    // from below does not press it, and neither do other colliders (such as the tool models).
    [DefaultExecutionOrder(100)]
    public class ForearmButton : MonoBehaviour
    {
        public HandTransformationController transformationController;
        public ProstheticTool toolToSelect = ProstheticTool.Scissors;
        public HandSide pressingHand = HandSide.Left;

        [Header("Hit area (meters)")]
        [Tooltip("How far from the button's centre line the fingertip may be. Keep it close to the visible radius.")]
        public float hitRadius = 0.025f;
        [Tooltip("Extra radius allowed once the finger is already pressing, so a small wobble does not release it")]
        public float releaseRadiusMargin = 0.012f;
        [Tooltip("Fingertip height above the top face that counts as a press")]
        public float pressHeight = 0.016f;
        [Tooltip("How far below the top face the fingertip may sink and still count")]
        public float pressDepthLimit = 0.040f;
        [Tooltip("The fingertip has to hover above the button within this height before it can press")]
        public float approachHeight = 0.14f;
        [Tooltip("Extra horizontal margin allowed while approaching from above so diagonal taps register reliably")]
        public float approachRadiusMargin = 0.045f;
        [Tooltip("Seconds to remember that the fingertip recently approached from above")]
        public float approachMemory = 0.25f;
        [Tooltip("Fingertip height above the top face that releases the press")]
        public float releaseHeight = 0.030f;

        [Header("Timing")]
        public float pressCooldown = 0.25f;
        [Tooltip("After any forearm button is pressed, all of them ignore presses for this long")]
        public float globalLockout = 0.30f;

        [Header("Look")]
        public float pressDepth = 0.006f;
        public float moveSpeed = 12f;
        public float hoverBrighten = 0.35f;

        [Header("Highlight")]
        public bool isHighlighted;
        public float highlightBlinkSpeed = 7.5f;
        public float highlightEmissionIntensity = 3.2f;

        public UnityEvent onPressed = new UnityEvent();

        public bool IsHovering => isHovering;
        public bool IsPressed => isPressed;

        private static readonly List<ForearmButton> activeButtons = new List<ForearmButton>();
        private static float lastAnyPressTime = -10f;

        private IHandFrameSource frameSource;
        private Vector3 restLocalPosition;
        private Vector3 restLocalScale = Vector3.one;
        private bool hasRestScale;
        private bool isPressed;
        private float lastAboveTime = -10f;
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

        private void OnEnable()
        {
            if (!activeButtons.Contains(this))
                activeButtons.Add(this);
        }

        private void OnDisable()
        {
            activeButtons.Remove(this);
        }

        private void LateUpdate()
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
            float parentScaleY = parent != null ? Mathf.Abs(parent.lossyScale.y) : 1f;
            float halfHeight = (hasRestScale ? restLocalScale.y : transform.localScale.y) * parentScaleY;
            topCenter = restWorld + up * halfHeight;
        }

        private bool IsClosestButtonTo(Vector3 tipPos, float myRadial)
        {
            for (int i = 0; i < activeButtons.Count; i++)
            {
                ForearmButton other = activeButtons[i];
                if (other == null || other == this || other.pressingHand != pressingHand)
                    continue;
                other.GetTopFace(out Vector3 otherTop, out Vector3 otherUp);
                Vector3 toOther = tipPos - otherTop;
                float otherHeight = Vector3.Dot(toOther, otherUp);
                if (otherHeight > approachHeight || otherHeight < -pressDepthLimit)
                    continue;
                float otherRadial = Vector3.ProjectOnPlane(toOther, otherUp).magnitude;
                if (otherRadial <= other.hitRadius && otherRadial < myRadial - 0.001f)
                    return false;
            }
            return true;
        }

        private void CheckFingertip()
        {
            isHovering = false;

            if (!HandTrackingRunning)
            {
                lastAboveTime = -10f;
                return;
            }

            HandFrame frame = frameSource.GetFrame(pressingHand);
            if (frame == null || !frame.IsTracked || !frame.IsValid(HandJoint.IndexTip))
            {
                lastAboveTime = -10f;
                if (isPressed) Release();
                return;
            }

            Vector3 tipPos = frame.GetPosition(HandJoint.IndexTip);
            GetTopFace(out Vector3 topCenter, out Vector3 up);
            Vector3 toFinger = tipPos - topCenter;
            float height = Vector3.Dot(toFinger, up);
            float radial = Vector3.ProjectOnPlane(toFinger, up).magnitude;

            if (isPressed)
            {
                if (height >= releaseHeight || radial > hitRadius + releaseRadiusMargin || height < -pressDepthLimit * 2f)
                    Release();
                return;
            }

            if (height > pressHeight && height <= approachHeight && radial <= hitRadius + approachRadiusMargin)
                lastAboveTime = Time.time;
            else if (height < -pressDepthLimit)
                lastAboveTime = -10f;

            bool insideRadius = radial <= hitRadius;
            bool closest = insideRadius && IsClosestButtonTo(tipPos, radial);
            isHovering = closest && height > pressHeight && height <= 0.065f;

            if (closest && height <= pressHeight && height >= -pressDepthLimit && Time.time - lastAboveTime <= approachMemory)
            {
                lastAboveTime = -10f;
                if (TriggerPressInternal())
                    isPressed = true;
            }
        }

        private void Release()
        {
            isPressed = false;
            lastAboveTime = -10f;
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
            if (!hasRestScale)
            {
                restLocalScale = transform.localScale;
                hasRestScale = true;
            }

            Vector3 target = isPressed
                ? restLocalPosition - new Vector3(0f, pressDepth, 0f)
                : restLocalPosition;

            transform.localPosition = Vector3.Lerp(transform.localPosition, target, Time.deltaTime * moveSpeed);

            if (isHighlighted && !isPressed)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * highlightBlinkSpeed);
                Vector3 targetScale = Vector3.Scale(restLocalScale, new Vector3(Mathf.Lerp(1f, 1.18f, pulse), Mathf.Lerp(1f, 1.55f, pulse), Mathf.Lerp(1f, 1.18f, pulse)));
                transform.localScale = Vector3.Lerp(transform.localScale, targetScale, Time.deltaTime * moveSpeed);

                if (rend == null) return;
                if (!hasBaseColor)
                {
                    baseColor = rend.material.color;
                    hasBaseColor = true;
                }

                rend.material.color = Color.Lerp(baseColor, Color.white, Mathf.Lerp(0.15f, 0.85f, pulse));
                rend.material.EnableKeyword("_EMISSION");
                if (rend.material.HasProperty("_EmissionColor"))
                    rend.material.SetColor("_EmissionColor", Color.Lerp(baseColor, Color.white, 0.3f) * (pulse * highlightEmissionIntensity));
                return;
            }

            transform.localScale = Vector3.Lerp(transform.localScale, restLocalScale, Time.deltaTime * moveSpeed);

            if (rend == null) return;
            if (!hasBaseColor)
            {
                baseColor = rend.material.color;
                hasBaseColor = true;
            }

            float glow = isPressed ? hoverBrighten * 1.5f : (isHovering ? hoverBrighten : 0f);
            Color wanted = Color.Lerp(baseColor, Color.white, glow);
            rend.material.color = Color.Lerp(rend.material.color, wanted, Time.deltaTime * moveSpeed);
            if (rend.material.HasProperty("_EmissionColor"))
                rend.material.SetColor("_EmissionColor", Color.black);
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
