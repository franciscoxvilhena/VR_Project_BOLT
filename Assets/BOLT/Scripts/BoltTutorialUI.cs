using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

public class BoltTutorialUI : MonoBehaviour
{
    [Header("Follow")]
    public Transform playerHead;
    public float hudDistance = 0.52f;
    public float verticalOffset = 0f;
    public float followSpeed = 6f;

    [Header("Subtitles")]
    public CanvasGroup subtitleGroup;
    public TMP_Text speakerText;
    public TMP_Text subtitleText;
    public float subtitleFadeSpeed = 10f;

    [Header("Top Hint Popup")]
    public CanvasGroup hintGroup;
    public RectTransform hintRect;
    public TMP_Text hintTitleText;
    public TMP_Text hintBodyText;
    public Image hintAccentBar;
    public Color hintActiveColor = new Color(0.10f, 0.96f, 1f, 1f);
    public Color hintDoneColor = new Color(0.25f, 0.95f, 0.45f, 1f);
    public float hintFadeSpeed = 10f;

    [Header("Blackout")]
    public CanvasGroup blackoutGroup;
    public TMP_Text blackoutText;

    [Header("Audio")]
    public AudioSource uiAudioSource;
    public AudioClip hintPopupClip;
    [Range(0f, 1f)] public float hintPopupVolume = 0.25f;

    private float targetSubtitleAlpha;
    private float targetHintAlpha;
    private float targetBlackoutAlpha;
    private float hintClearAt = -1f;
    private bool hasSnapped;
    private string currentHintTitle;
    private float hintProgress = -1f;
    private Vector3 accentBaseScale = Vector3.one;
    private bool accentScaleCached;
    private readonly List<Material> runtimeMaterials = new List<Material>();

    private void Awake()
    {
        // Francisco's light quads in the elevator shaft (scene roots named "Quad…") draw after the black screen so they stay visible during the ride
        foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            if (r.transform.parent == null && r.name.StartsWith("Quad")) r.material.renderQueue = 4003;
        if (hudDistance > 0.6f)
            hudDistance = 0.52f;
        transform.localScale = Vector3.one * 0.00092f;

        bool subtitleIsChildOfHud = subtitleGroup != null && subtitleGroup.transform.IsChildOf(transform);

        if (subtitleGroup != null)
        {
            subtitleGroup.alpha = 0f;
            if (subtitleIsChildOfHud)
            {
                RectTransform subRect = subtitleGroup.GetComponent<RectTransform>();
                if (subRect != null)
                {
                    subRect.anchorMin = new Vector2(0.5f, 0f);
                    subRect.anchorMax = new Vector2(0.5f, 0f);
                    subRect.pivot = new Vector2(0.5f, 0f);
                    subRect.anchoredPosition = new Vector2(0f, 32f);
                    subRect.sizeDelta = new Vector2(700f, 86f);
                }
                Image subBg = subtitleGroup.GetComponent<Image>();
                if (subBg != null)
                    subBg.color = new Color(0.02f, 0.03f, 0.05f, 0.92f);
            }
        }

        if (subtitleIsChildOfHud && speakerText != null)
        {
            RectTransform spRect = speakerText.rectTransform;
            spRect.anchorMin = new Vector2(0.5f, 1f);
            spRect.anchorMax = new Vector2(0.5f, 1f);
            spRect.pivot = new Vector2(0.5f, 1f);
            spRect.anchoredPosition = new Vector2(0f, -6f);
            spRect.sizeDelta = new Vector2(660f, 22f);
            speakerText.fontSize = 15f;
            speakerText.fontStyle = FontStyles.Bold;
        }

        if (subtitleIsChildOfHud && subtitleText != null)
        {
            RectTransform txtRect = subtitleText.rectTransform;
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.pivot = new Vector2(0.5f, 0.5f);
            txtRect.offsetMin = new Vector2(20f, 10f);
            txtRect.offsetMax = new Vector2(-20f, -26f);
            subtitleText.enableAutoSizing = true;
            subtitleText.fontSizeMin = 15f;
            subtitleText.fontSizeMax = 21f;
            subtitleText.alignment = TextAlignmentOptions.Center;
            subtitleText.margin = Vector4.zero;
        }

        if (hintGroup != null) hintGroup.alpha = 0f;
        if (hintRect != null)
        {
            hintRect.anchorMin = new Vector2(0.5f, 1f);
            hintRect.anchorMax = new Vector2(0.5f, 1f);
            hintRect.pivot = new Vector2(0.5f, 1f);
            hintRect.anchoredPosition = new Vector2(0f, -58f);
            hintRect.sizeDelta = new Vector2(760f, 134f);
            hintRect.localScale = Vector3.one * 0.9f;

            Image hintBg = hintRect.GetComponent<Image>();
            if (hintBg != null)
                hintBg.color = new Color(0.015f, 0.025f, 0.045f, 0.96f);
        }

        if (hintAccentBar != null)
        {
            RectTransform barRect = hintAccentBar.rectTransform;
            barRect.anchorMin = new Vector2(0f, 1f);
            barRect.anchorMax = new Vector2(1f, 1f);
            barRect.pivot = new Vector2(0.5f, 1f);
            barRect.anchoredPosition = Vector2.zero;
            barRect.sizeDelta = new Vector2(0f, 10f);
            hintAccentBar.color = hintActiveColor;
            accentBaseScale = barRect.localScale;
            accentScaleCached = true;
        }

        if (hintTitleText != null)
        {
            RectTransform titleRect = hintTitleText.rectTransform;
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.anchoredPosition = new Vector2(0f, -18f);
            titleRect.sizeDelta = new Vector2(-48f, 38f);
            hintTitleText.fontSize = 30f;
            hintTitleText.fontStyle = FontStyles.Bold;
            hintTitleText.color = new Color(0.28f, 0.98f, 1f, 1f);
            hintTitleText.alignment = TextAlignmentOptions.Center;
        }

        if (hintBodyText != null)
        {
            RectTransform bodyRect = hintBodyText.rectTransform;
            bodyRect.anchorMin = Vector2.zero;
            bodyRect.anchorMax = Vector2.one;
            bodyRect.pivot = new Vector2(0.5f, 0.5f);
            bodyRect.offsetMin = new Vector2(28f, 12f);
            bodyRect.offsetMax = new Vector2(-28f, -58f);
            hintBodyText.enableAutoSizing = true;
            hintBodyText.fontSizeMin = 21f;
            hintBodyText.fontSizeMax = 28f;
            hintBodyText.fontStyle = FontStyles.Bold;
            hintBodyText.color = Color.white;
            hintBodyText.alignment = TextAlignmentOptions.Center;
            hintBodyText.margin = Vector4.zero;
        }
        if (blackoutGroup != null)
        {
            blackoutGroup.alpha = 0f;
            blackoutGroup.transform.localScale = Vector3.one * 8f; // ~7.7 x 4.3 m at 0.52 m, wider than the headset view
            if (blackoutText != null)
                blackoutText.transform.localScale = Vector3.one * 0.125f;
        }

        ApplyOverlayRendering();
    }

    private void OnDestroy()
    {
        for (int i = 0; i < runtimeMaterials.Count; i++)
        {
            if (runtimeMaterials[i] != null)
                Destroy(runtimeMaterials[i]);
        }
        runtimeMaterials.Clear();
    }

    private void ApplyOverlayRendering()
    {
        Canvas canvas = GetComponent<Canvas>();
        if (canvas != null)
        {
            canvas.overrideSorting = true;
            canvas.sortingOrder = 500;
        }

        Shader uiShader = Resources.Load<Shader>("UI_OverlayAlways");
        if (uiShader == null)
            uiShader = Shader.Find("BOLT/UI Overlay Always");
        if (uiShader == null)
            uiShader = Shader.Find("UI/Default");

        Material uiMat = null;
        Material blackoutMat = null;
        if (uiShader != null)
        {
            uiMat = new Material(uiShader);
            if (uiMat.HasProperty("unity_GUIZTestMode"))
                uiMat.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
            uiMat.renderQueue = 4000;
            runtimeMaterials.Add(uiMat);

            blackoutMat = new Material(uiShader);
            if (blackoutMat.HasProperty("unity_GUIZTestMode"))
                blackoutMat.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
            blackoutMat.renderQueue = 4002;
            runtimeMaterials.Add(blackoutMat);
        }

        Image[] images = GetComponentsInChildren<Image>(true);
        for (int i = 0; i < images.Length; i++)
        {
            Image img = images[i];
            if (img == null)
                continue;

            bool isBlackout = blackoutGroup != null && img.transform.IsChildOf(blackoutGroup.transform);
            Material targetMat = isBlackout ? blackoutMat : uiMat;
            if (targetMat != null)
                img.material = targetMat;
        }

        Shader tmpOverlay = Shader.Find("TextMeshPro/Distance Field Overlay");
        if (tmpOverlay == null)
            tmpOverlay = Shader.Find("TextMeshPro/Mobile/Distance Field Overlay");
        TMP_Text[] texts = GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < texts.Length; i++)
        {
            TMP_Text tmp = texts[i];
            if (tmp == null || tmp.fontSharedMaterial == null)
                continue;

            Material mat = new Material(tmp.fontSharedMaterial);
            if (tmpOverlay != null)
                mat.shader = tmpOverlay;
            if (mat.HasProperty("unity_GUIZTestMode"))
                mat.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);

            bool isBlackout = blackoutGroup != null && tmp.transform.IsChildOf(blackoutGroup.transform);
            mat.renderQueue = isBlackout ? 4003 : 4001;
            runtimeMaterials.Add(mat);
            tmp.fontMaterial = mat;
        }
    }

    private void LateUpdate()
    {
        if (playerHead == null && Camera.main != null)
            playerHead = Camera.main.transform;

        if (playerHead != null)
        {
            Vector3 aimDir = playerHead.forward;
            bool blackout = targetBlackoutAlpha > 0f; // during the blackout, lock the HUD to the head so you can't peek past it
            if (!blackout) aimDir.y = Mathf.Clamp(aimDir.y, -0.45f, 0.45f);
            if (aimDir.sqrMagnitude < 0.0001f)
                aimDir = Vector3.right;
            aimDir.Normalize();

            Vector3 desiredPos = playerHead.position + aimDir * hudDistance + Vector3.up * (blackout ? 0f : verticalOffset);
            Quaternion desiredRot = blackout ? playerHead.rotation : Quaternion.LookRotation(aimDir, Vector3.up);

            if (!hasSnapped || blackout)
            {
                transform.SetPositionAndRotation(desiredPos, desiredRot);
                hasSnapped = true;
            }
            else
            {
                float t = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
                transform.position = Vector3.Lerp(transform.position, desiredPos, t);
                transform.rotation = Quaternion.Slerp(transform.rotation, desiredRot, t);
            }
        }

        if (hintClearAt > 0f && Time.time >= hintClearAt)
        {
            hintClearAt = -1f;
            targetHintAlpha = 0f;
        }

        if (subtitleGroup != null)
            subtitleGroup.alpha = Mathf.MoveTowards(subtitleGroup.alpha, targetSubtitleAlpha, subtitleFadeSpeed * Time.deltaTime);

        if (hintGroup != null)
            hintGroup.alpha = Mathf.MoveTowards(hintGroup.alpha, targetHintAlpha, hintFadeSpeed * Time.deltaTime);

        if (hintRect != null)
        {
            float targetScale = targetHintAlpha > 0.5f ? 1f : 0.92f;
            hintRect.localScale = Vector3.Lerp(hintRect.localScale, Vector3.one * targetScale, 1f - Mathf.Exp(-12f * Time.deltaTime));
        }

        if (blackoutGroup != null)
            blackoutGroup.alpha = Mathf.MoveTowards(blackoutGroup.alpha, targetBlackoutAlpha, 18f * Time.deltaTime);
    }

    public void ShowSubtitle(string speaker, string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            HideSubtitle();
            return;
        }

        if (speakerText != null)
            speakerText.text = speaker;
        if (subtitleText != null)
            subtitleText.text = line;

        targetSubtitleAlpha = 1f;
    }

    public void HideSubtitle()
    {
        targetSubtitleAlpha = 0f;
    }

    public void ShowHint(string title, string body)
    {
        hintClearAt = -1f;
        currentHintTitle = title;
        hintProgress = -1f;

        if (hintTitleText != null)
            hintTitleText.text = title;
        if (hintBodyText != null)
            hintBodyText.text = body;
        if (hintAccentBar != null)
        {
            hintAccentBar.color = hintActiveColor;
            if (accentScaleCached)
                hintAccentBar.rectTransform.localScale = accentBaseScale;
        }
        if (hintRect != null)
            hintRect.localScale = Vector3.one * 0.88f;

        targetHintAlpha = 1f;
        if (uiAudioSource != null && hintPopupClip != null)
            uiAudioSource.PlayOneShot(hintPopupClip, hintPopupVolume);
    }

    public void UpdateHintBody(string body)
    {
        if (hintBodyText != null)
            hintBodyText.text = body;
    }

    public void SetHintProgress(float progress)
    {
        progress = Mathf.Clamp01(progress);
        if (Mathf.Abs(progress - hintProgress) < 0.005f)
            return;

        hintProgress = progress;

        if (progress > 0.001f)
        {
            if (hintTitleText != null)
                hintTitleText.text = currentHintTitle + "  " + Mathf.RoundToInt(progress * 100f) + "%";
            if (hintAccentBar != null && accentScaleCached)
                hintAccentBar.rectTransform.localScale = new Vector3(accentBaseScale.x * Mathf.Lerp(0.15f, 1f, progress), accentBaseScale.y, accentBaseScale.z);
        }
        else
        {
            if (hintTitleText != null)
                hintTitleText.text = currentHintTitle;
            if (hintAccentBar != null && accentScaleCached)
                hintAccentBar.rectTransform.localScale = accentBaseScale;
        }
    }

    public void ShowHintComplete(string title)
    {
        hintProgress = -1f;
        if (hintTitleText != null)
            hintTitleText.text = string.IsNullOrEmpty(title) ? "CALIBRATED" : title + " - OK";
        if (hintAccentBar != null)
        {
            hintAccentBar.color = hintDoneColor;
            if (accentScaleCached)
                hintAccentBar.rectTransform.localScale = accentBaseScale;
        }

        targetHintAlpha = 1f;
        hintClearAt = Time.time + 0.9f;
    }

    public void HideHint()
    {
        hintClearAt = -1f;
        targetHintAlpha = 0f;
    }

    public void SetBlackout(bool active, string message = "[ NO POWER ]")
    {
        if (blackoutText != null)
            blackoutText.text = message;

        targetBlackoutAlpha = active ? 1f : 0f;
        if (!active && blackoutGroup != null)
            blackoutGroup.alpha = 0f;
    }

    public void SetBlackoutMessage(string message)
    {
        if (blackoutText != null)
            blackoutText.text = message;
    }
}
