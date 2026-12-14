using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using VRPrototype;

public class BoltWristHoloWheel : MonoBehaviour
{
    public HandTransformationController toolController;
    public Transform playerHead;
    public HandSide prostheticSide = HandSide.Right;
    public float selectCooldown = 0.35f;

    public bool IsOpen { get; private set; }
    public bool IsDesktopPreviewActive { get; private set; }

    private class KeycapOverlay
    {
        public ForearmButton button;
        public ProstheticTool tool;
        public Color accentColor;
        public GameObject root;
        public RectTransform canvasRect;
        public CanvasGroup group;
        public Image background;
        public Image topStrip;
        public Image bottomStrip;
        public RawImage icon;
        public float flashUntil;
    }

    private IHandFrameSource frameSource;
    private Transform attachedParent;
    private GameObject deckRoot;
    private GameObject cursorDot;
    private Material cursorMat;
    private Transform wristAnchorCache;
    private GameObject previewArmSleeve;
    private Material previewArmMat;
    private float nextButtonScanTime;
    private float nextSelectTime = -10f;
    private ProstheticTool highlightedTool = ProstheticTool.None;
    private readonly List<KeycapOverlay> overlays = new List<KeycapOverlay>();
    private readonly List<Texture2D> generatedTextures = new List<Texture2D>();
    private readonly Dictionary<ProstheticTool, Texture2D> iconCache = new Dictionary<ProstheticTool, Texture2D>();
    private readonly HashSet<ForearmButton> subscribedButtons = new HashSet<ForearmButton>();

    private void Start()
    {
        ResolveReferences();
        CreateCursorDot();
        SyncForearmButtons();
    }

    private void OnDestroy()
    {
        if (toolController != null)
            toolController.onToolChanged.RemoveListener(OnToolChanged);

        ClearOverlayObjects();
        if (cursorDot != null)
            Destroy(cursorDot);
        if (cursorMat != null)
            Destroy(cursorMat);
        if (previewArmSleeve != null)
            Destroy(previewArmSleeve);
        if (previewArmMat != null)
            Destroy(previewArmMat);

        for (int i = 0; i < generatedTextures.Count; i++)
        {
            if (generatedTextures[i] != null)
                Destroy(generatedTextures[i]);
        }
        generatedTextures.Clear();
        iconCache.Clear();
    }

    public void SetHighlightedTool(ProstheticTool tool)
    {
        highlightedTool = tool;
    }

    private void ResolveReferences()
    {
        if (playerHead == null && Camera.main != null)
            playerHead = Camera.main.transform;

        if (toolController == null)
        {
            HandTransformationController[] controllers = FindObjectsByType<HandTransformationController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < controllers.Length; i++)
            {
                if (controllers[i] != null && controllers[i].HasCustomToolVisuals())
                {
                    toolController = controllers[i];
                    break;
                }
            }
            if (toolController == null && controllers.Length > 0)
                toolController = controllers[0];
        }

        if (toolController != null)
        {
            prostheticSide = toolController.prostheticSide;
            toolController.onToolChanged.RemoveListener(OnToolChanged);
            toolController.onToolChanged.AddListener(OnToolChanged);
        }

        if (frameSource == null)
            frameSource = FindAnyObjectByType<XRHandsFrameSource>();
        if (frameSource == null)
            frameSource = FindAnyObjectByType<WebcamHandFrameSource>();
    }

    private void OnToolChanged(ProstheticTool tool)
    {
        for (int i = 0; i < overlays.Count; i++)
        {
            if (overlays[i].tool == tool)
                overlays[i].flashUntil = Time.time + 0.24f;
        }
    }

    private void ClearOverlayObjects()
    {
        if (deckRoot != null)
            Destroy(deckRoot);
        deckRoot = null;

        for (int i = 0; i < overlays.Count; i++)
        {
            if (overlays[i] != null && overlays[i].root != null)
                Destroy(overlays[i].root);
        }
        overlays.Clear();
        attachedParent = null;
    }

    private void SyncForearmButtons()
    {
        ForearmButton[] found = FindObjectsByType<ForearmButton>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        List<ForearmButton> matching = new List<ForearmButton>();
        for (int i = 0; i < found.Length; i++)
        {
            ForearmButton btn = found[i];
            if (btn == null)
                continue;
            if (toolController != null && btn.transformationController != null && btn.transformationController != toolController)
                continue;
            matching.Add(btn);
        }

        if (matching.Count == 0)
            return;

        Transform currentParent = matching[0].transform.parent;
        bool needsRebuild = overlays.Count != matching.Count || attachedParent != currentParent;
        if (!needsRebuild)
        {
            for (int i = 0; i < overlays.Count; i++)
            {
                if (overlays[i].button == null || overlays[i].root == null || overlays[i].button.transform.parent != currentParent)
                {
                    needsRebuild = true;
                    break;
                }
            }
        }

        if (!needsRebuild)
            return;

        ClearOverlayObjects();
        attachedParent = currentParent;

        float baseButtonY = matching[0].RestLocalPosition.y;
        deckRoot = BuildDeckBaseplate(currentParent, baseButtonY);

        for (int i = 0; i < matching.Count; i++)
        {
            ForearmButton btn = matching[i];
            if (!btn.gameObject.activeSelf)
                btn.gameObject.SetActive(true);

            ProstheticTool btnTool = btn.toolToSelect;
            if (!subscribedButtons.Contains(btn))
            {
                subscribedButtons.Add(btn);
                btn.onPressed.AddListener(() => OnToolChanged(btnTool));
            }

            overlays.Add(BuildKeycapOverlay(currentParent, btn));
        }

        IsOpen = overlays.Count > 0;
    }

    private GameObject BuildDeckBaseplate(Transform parent, float baseButtonY)
    {
        GameObject obj = new GameObject("BOLT_ForearmHoloDeck", typeof(RectTransform), typeof(Canvas), typeof(Image));
        obj.transform.SetParent(parent, false);

        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(120f, 420f);   // fits the single row of forearm buttons
        rect.localPosition = new Vector3(0f, baseButtonY - 0.003f, -0.120f);
        rect.localRotation = Quaternion.Euler(90f, 0f, 0f);
        rect.localScale = Vector3.one * 0.00050f;

        Canvas canvas = obj.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.overrideSorting = false;
        canvas.sortingOrder = 22;

        Image bg = obj.GetComponent<Image>();
        bg.color = new Color(0.015f, 0.03f, 0.06f, 0.56f);

        Color railCyan = new Color(0.18f, 0.94f, 1f, 0.85f);
        Color sideCyan = new Color(0.18f, 0.94f, 1f, 0.45f);

        CreateDeckRail("TopRail", obj.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 4f), railCyan);
        CreateDeckRail("BottomRail", obj.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 4f), railCyan);
        CreateDeckRail("LeftRail", obj.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(3f, 0f), sideCyan);
        CreateDeckRail("RightRail", obj.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(3f, 0f), sideCyan);

        GameObject hdrObj = new GameObject("DeckHeader", typeof(RectTransform), typeof(TextMeshProUGUI));
        hdrObj.transform.SetParent(obj.transform, false);
        RectTransform hdrRect = hdrObj.GetComponent<RectTransform>();
        hdrRect.anchorMin = new Vector2(0f, 1f);
        hdrRect.anchorMax = new Vector2(1f, 1f);
        hdrRect.pivot = new Vector2(0.5f, 1f);
        hdrRect.anchoredPosition = new Vector2(0f, -6f);
        hdrRect.sizeDelta = new Vector2(-12f, 18f);

        TextMeshProUGUI hdrTmp = hdrObj.GetComponent<TextMeshProUGUI>();
        if (TMP_Settings.defaultFontAsset != null)
            hdrTmp.font = TMP_Settings.defaultFontAsset;
        hdrTmp.text = "PROSTHETIC DECK";
        hdrTmp.fontSize = 11f;
        hdrTmp.fontStyle = FontStyles.Bold;
        hdrTmp.alignment = TextAlignmentOptions.Center;
        hdrTmp.color = new Color(0.28f, 0.96f, 1f, 0.75f);

        return obj;
    }

    private static void CreateDeckRail(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 sizeDelta, Color color)
    {
        GameObject rail = new GameObject(name, typeof(RectTransform), typeof(Image));
        rail.transform.SetParent(parent, false);
        RectTransform r = rail.GetComponent<RectTransform>();
        r.anchorMin = anchorMin;
        r.anchorMax = anchorMax;
        r.pivot = pivot;
        r.anchoredPosition = Vector2.zero;
        r.sizeDelta = sizeDelta;
        Image img = rail.GetComponent<Image>();
        img.color = color;
    }

    private KeycapOverlay BuildKeycapOverlay(Transform parent, ForearmButton btn)
    {
        ProstheticTool tool = btn.toolToSelect;
        Color accent = GetToolAccent(tool);

        GameObject obj = new GameObject("HoloKeycap_" + tool, typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(Image));
        obj.transform.SetParent(parent, false);

        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(76f, 76f);
        rect.localScale = Vector3.one * 0.00050f;
        rect.localRotation = Quaternion.Euler(90f, 0f, 0f);
        rect.localPosition = btn.transform.localPosition + Vector3.up * (btn.transform.localScale.y + 0.0025f);

        Canvas canvas = obj.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.overrideSorting = false;
        canvas.sortingOrder = 26;

        CanvasGroup group = obj.GetComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;

        Image bg = obj.GetComponent<Image>();
        bg.color = new Color(0.02f, 0.045f, 0.08f, 0.86f);

        GameObject topObj = new GameObject("TopAccent", typeof(RectTransform), typeof(Image));
        topObj.transform.SetParent(obj.transform, false);
        RectTransform topRect = topObj.GetComponent<RectTransform>();
        topRect.anchorMin = new Vector2(0f, 1f);
        topRect.anchorMax = new Vector2(1f, 1f);
        topRect.pivot = new Vector2(0.5f, 1f);
        topRect.anchoredPosition = Vector2.zero;
        topRect.sizeDelta = new Vector2(0f, 6f);
        Image topImg = topObj.GetComponent<Image>();
        topImg.color = accent;

        GameObject botObj = new GameObject("BottomAccent", typeof(RectTransform), typeof(Image));
        botObj.transform.SetParent(obj.transform, false);
        RectTransform botRect = botObj.GetComponent<RectTransform>();
        botRect.anchorMin = new Vector2(0f, 0f);
        botRect.anchorMax = new Vector2(1f, 0f);
        botRect.pivot = new Vector2(0.5f, 0f);
        botRect.anchoredPosition = Vector2.zero;
        botRect.sizeDelta = new Vector2(0f, 3f);
        Image botImg = botObj.GetComponent<Image>();
        botImg.color = new Color(accent.r, accent.g, accent.b, 0.55f);

        GameObject iconObj = new GameObject("Icon", typeof(RectTransform), typeof(RawImage));
        iconObj.transform.SetParent(obj.transform, false);
        RectTransform iconRect = iconObj.GetComponent<RectTransform>();
        iconRect.anchorMin = new Vector2(0.5f, 0.5f);
        iconRect.anchorMax = new Vector2(0.5f, 0.5f);
        iconRect.pivot = new Vector2(0.5f, 0.5f);
        iconRect.anchoredPosition = new Vector2(0f, 8f);
        iconRect.sizeDelta = new Vector2(36f, 36f);
        RawImage rawIcon = iconObj.GetComponent<RawImage>();
        rawIcon.texture = GetOrCreateIcon(tool);
        rawIcon.color = Color.Lerp(accent, Color.white, 0.4f);

        GameObject txtObj = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        txtObj.transform.SetParent(obj.transform, false);
        RectTransform txtRect = txtObj.GetComponent<RectTransform>();
        txtRect.anchorMin = new Vector2(0f, 0f);
        txtRect.anchorMax = new Vector2(1f, 0f);
        txtRect.pivot = new Vector2(0.5f, 0f);
        txtRect.anchoredPosition = new Vector2(0f, 5f);
        txtRect.sizeDelta = new Vector2(-6f, 18f);

        TextMeshProUGUI tmp = txtObj.GetComponent<TextMeshProUGUI>();
        if (TMP_Settings.defaultFontAsset != null)
            tmp.font = TMP_Settings.defaultFontAsset;
        tmp.text = GetToolLabel(tool);
        tmp.fontSize = 11f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;

        return new KeycapOverlay
        {
            button = btn,
            tool = tool,
            accentColor = accent,
            root = obj,
            canvasRect = rect,
            group = group,
            background = bg,
            topStrip = topImg,
            bottomStrip = botImg,
            icon = rawIcon
        };
    }

    private void CreateCursorDot()
    {
        cursorDot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        cursorDot.name = "BOLT_ForearmFingerCursor";
        Collider col = cursorDot.GetComponent<Collider>();
        if (col != null)
            Destroy(col);
        cursorDot.transform.localScale = Vector3.one * 0.005f;
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Unlit");
        Renderer rend = cursorDot.GetComponent<Renderer>();
        if (rend != null && shader != null)
        {
            cursorMat = new Material(shader);
            cursorMat.color = new Color(0.25f, 0.96f, 1f, 0.92f);
            rend.sharedMaterial = cursorMat;
        }
        cursorDot.SetActive(false);
    }

    private void UpdateFingertipCursor()
    {
        if (cursorDot == null)
            return;

        if (frameSource == null || !frameSource.IsRunning || deckRoot == null)
        {
            if (cursorDot.activeSelf)
                cursorDot.SetActive(false);
            return;
        }

        HandSide pressingSide = prostheticSide == HandSide.Right ? HandSide.Left : HandSide.Right;
        HandFrame frame = frameSource.GetFrame(pressingSide);
        if (frame == null || !frame.IsTracked || !frame.IsValid(HandJoint.IndexTip))
        {
            if (cursorDot.activeSelf)
                cursorDot.SetActive(false);
            return;
        }

        Vector3 tipPos = frame.GetPosition(HandJoint.IndexTip);
        bool show = Vector3.Distance(tipPos, deckRoot.transform.position) <= 0.15f;
        if (cursorDot.activeSelf != show)
            cursorDot.SetActive(show);
        if (show)
            cursorDot.transform.position = tipPos;
    }

    private void LateUpdate()
    {
        if (Time.time >= nextButtonScanTime)
        {
            nextButtonScanTime = Time.time + 0.5f;
            SyncForearmButtons();
        }

        HandleSimulatorShortcuts();
        UpdateFingertipCursor();

        for (int i = 0; i < overlays.Count; i++)
            UpdateKeycapOverlay(overlays[i]);
    }

    private void HandleSimulatorShortcuts()
    {
        if (frameSource != null && frameSource.IsRunning)
        {
            HandFrame frame = frameSource.GetFrame(prostheticSide);
            if (frame != null && frame.IsTracked)
            {
                IsDesktopPreviewActive = false;
                if (previewArmSleeve != null && previewArmSleeve.activeSelf)
                    previewArmSleeve.SetActive(false);
                return;
            }
        }

        Keyboard kb = Keyboard.current;
        if (kb != null && kb.hKey.wasPressedThisFrame)
            IsDesktopPreviewActive = !IsDesktopPreviewActive;

        UpdateDesktopPreviewPose();

        if (kb == null || Time.time < nextSelectTime || toolController == null)
            return;

        if (kb.digit1Key.wasPressedThisFrame) SelectToolShortcut(ProstheticTool.Scissors);
        else if (kb.digit2Key.wasPressedThisFrame) SelectToolShortcut(ProstheticTool.Hammer);
        else if (kb.digit3Key.wasPressedThisFrame) SelectToolShortcut(ProstheticTool.Knife);
        else if (kb.digit4Key.wasPressedThisFrame) SelectToolShortcut(ProstheticTool.Torch);
        else if (kb.digit0Key.wasPressedThisFrame) SelectToolShortcut(ProstheticTool.None);
    }

    private void UpdateDesktopPreviewPose()
    {
        if (toolController == null)
            return;

        if (wristAnchorCache == null)
            wristAnchorCache = toolController.transform.Find("ProstheticWristAnchor");

        if (!IsDesktopPreviewActive || playerHead == null || wristAnchorCache == null)
        {
            if (previewArmSleeve != null && previewArmSleeve.activeSelf)
                previewArmSleeve.SetActive(false);
            return;
        }

        Vector3 targetPos = playerHead.position + playerHead.forward * 0.36f - playerHead.up * 0.11f + playerHead.right * 0.04f;
        Vector3 armForward = (-playerHead.right * 0.65f + playerHead.up * 0.45f + playerHead.forward * 0.60f).normalized;
        Vector3 armUp = (-playerHead.forward * 0.78f + playerHead.up * 0.62f).normalized;
        wristAnchorCache.SetPositionAndRotation(targetPos, Quaternion.LookRotation(armForward, armUp));

        if (previewArmSleeve == null)
        {
            previewArmSleeve = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            previewArmSleeve.name = "BOLT_PreviewForearmSleeve";
            Collider col = previewArmSleeve.GetComponent<Collider>();
            if (col != null)
                Destroy(col);
            previewArmSleeve.transform.SetParent(wristAnchorCache, false);
            previewArmSleeve.transform.localPosition = new Vector3(0f, -0.004f, -0.092f);
            previewArmSleeve.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            previewArmSleeve.transform.localScale = new Vector3(0.072f, 0.105f, 0.056f);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Renderer rend = previewArmSleeve.GetComponent<Renderer>();
            if (rend != null && urpLit != null)
            {
                previewArmMat = new Material(urpLit);
                previewArmMat.SetColor("_BaseColor", new Color(0.14f, 0.16f, 0.19f, 1f));
                previewArmMat.SetFloat("_Metallic", 0.65f);
                previewArmMat.SetFloat("_Smoothness", 0.45f);
                rend.sharedMaterial = previewArmMat;
            }
        }

        if (!previewArmSleeve.activeSelf)
            previewArmSleeve.SetActive(true);
    }

    private void SelectToolShortcut(ProstheticTool tool)
    {
        nextSelectTime = Time.time + selectCooldown;
        for (int i = 0; i < overlays.Count; i++)
        {
            if (overlays[i] != null && overlays[i].tool == tool && overlays[i].button != null)
            {
                overlays[i].button.TriggerPress();
                return;
            }
        }
        toolController.TransformHand(tool);
    }

    private void UpdateKeycapOverlay(KeycapOverlay ov)
    {
        if (ov == null || ov.button == null || ov.root == null)
            return;

        bool isActive = toolController != null && toolController.currentTool == ov.tool && ov.tool != ProstheticTool.None;
        bool isHighlighted = highlightedTool != ProstheticTool.None && ov.tool == highlightedTool;
        bool isHovering = ov.button.IsHovering;
        bool isButtonPressed = ov.button.IsPressed;
        bool isFlashing = Time.time < ov.flashUntil;
        float pulse = isHighlighted ? (0.5f + 0.5f * Mathf.Sin(Time.time * 7.5f)) : 0f;

        float liftExtra = (isHighlighted ? pulse * 0.003f : 0f) + (isHovering && !isButtonPressed ? 0.002f : 0f);
        ov.canvasRect.localPosition = ov.button.transform.localPosition + Vector3.up * (ov.button.transform.localScale.y + 0.0025f + liftExtra);
        ov.canvasRect.localRotation = Quaternion.Euler(90f, 0f, 0f);

        float targetScale = 1f + (isHighlighted ? pulse * 0.16f : 0f) + (isHovering && !isButtonPressed ? 0.12f : 0f) + (isFlashing ? 0.12f : 0f);
        ov.canvasRect.localScale = Vector3.Lerp(ov.canvasRect.localScale, Vector3.one * (0.00050f * targetScale), Time.deltaTime * 16f);

        ov.group.alpha = highlightedTool != ProstheticTool.None && !isHighlighted && !isHovering && !isButtonPressed && !isFlashing ? 0.42f : 1f;

        Color bgTarget;
        if (isFlashing)
            bgTarget = Color.Lerp(ov.accentColor, Color.white, 0.55f);
        else if (isHovering && !isButtonPressed)
            bgTarget = Color.Lerp(new Color(0.04f, 0.09f, 0.14f, 0.94f), new Color(0.28f, 0.96f, 1f, 0.95f), 0.22f);
        else if (isHighlighted)
            bgTarget = Color.Lerp(new Color(0.03f, 0.07f, 0.12f, 0.92f), ov.accentColor, 0.34f * pulse);
        else if (isActive)
            bgTarget = Color.Lerp(new Color(0.02f, 0.05f, 0.09f, 0.92f), ov.accentColor, 0.22f);
        else
            bgTarget = new Color(0.02f, 0.045f, 0.08f, 0.86f);
        ov.background.color = Color.Lerp(ov.background.color, bgTarget, Time.deltaTime * 16f);

        Color rimColor = isHighlighted || isFlashing || isButtonPressed
            ? Color.Lerp(ov.accentColor, Color.white, isFlashing ? 0.85f : (isButtonPressed ? 0.55f : 0.65f * pulse))
            : (isHovering ? Color.Lerp(ov.accentColor, Color.white, 0.45f) : ov.accentColor);
        ov.topStrip.color = rimColor;
        ov.bottomStrip.color = new Color(rimColor.r, rimColor.g, rimColor.b, isActive || isHighlighted || isHovering || isButtonPressed || isFlashing ? 0.95f : 0.45f);

        if (ov.icon != null)
            ov.icon.color = isHighlighted || isHovering || isButtonPressed || isFlashing || isActive ? Color.Lerp(ov.accentColor, Color.white, 0.72f) : Color.Lerp(ov.accentColor, Color.white, 0.38f);
    }

    private Texture2D GetOrCreateIcon(ProstheticTool tool)
    {
        if (iconCache.TryGetValue(tool, out Texture2D cached) && cached != null)
            return cached;

        Texture2D tex = BuildToolIcon(tool);
        iconCache[tool] = tex;
        generatedTextures.Add(tex);
        return tex;
    }

    private static string GetToolLabel(ProstheticTool tool)
    {
        if (tool == ProstheticTool.Scissors) return "SCISSORS";
        if (tool == ProstheticTool.Hammer) return "HAMMER";
        if (tool == ProstheticTool.Knife) return "KNIFE";
        if (tool == ProstheticTool.Torch) return "TORCH";
        return "HAND";
    }

    private static Color GetToolAccent(ProstheticTool tool)
    {
        if (tool == ProstheticTool.Scissors) return new Color(0.32f, 0.92f, 0.48f, 1f);
        if (tool == ProstheticTool.Knife) return new Color(1f, 0.32f, 0.38f, 1f);
        if (tool == ProstheticTool.Hammer) return new Color(0.24f, 0.72f, 1f, 1f);
        if (tool == ProstheticTool.Torch) return new Color(1f, 0.62f, 0.18f, 1f);
        return new Color(0.75f, 0.85f, 0.95f, 1f);
    }

    private static Texture2D BuildToolIcon(ProstheticTool tool)
    {
        const int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color[] px = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            float ny = (y + 0.5f) / size;
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f) / size;
                float a = SampleToolShape(tool, nx, ny);
                px[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }

        tex.SetPixels(px);
        tex.Apply(false, true);
        return tex;
    }

    private static float SampleToolShape(ProstheticTool tool, float x, float y)
    {
        if (tool == ProstheticTool.Scissors)
        {
            float b1 = SegmentDist(x, y, 0.36f, 0.34f, 0.78f, 0.78f);
            float b2 = SegmentDist(x, y, 0.64f, 0.34f, 0.22f, 0.78f);
            float h1 = Mathf.Abs(Vector2.Distance(new Vector2(x, y), new Vector2(0.30f, 0.24f)) - 0.11f);
            float h2 = Mathf.Abs(Vector2.Distance(new Vector2(x, y), new Vector2(0.70f, 0.24f)) - 0.11f);
            float d = Mathf.Min(Mathf.Min(b1, b2) - 0.045f, Mathf.Min(h1, h2) - 0.035f);
            return SmoothMask(d);
        }

        if (tool == ProstheticTool.Knife)
        {
            float handle = SegmentDist(x, y, 0.26f, 0.22f, 0.44f, 0.40f) - 0.055f;
            float guard = SegmentDist(x, y, 0.37f, 0.47f, 0.51f, 0.33f) - 0.03f;
            float blade = SegmentDist(x, y, 0.46f, 0.42f, 0.80f, 0.80f) - Mathf.Lerp(0.068f, 0.018f, Mathf.Clamp01((x - 0.44f) / 0.36f));
            return SmoothMask(Mathf.Min(handle, Mathf.Min(guard, blade)));
        }

        if (tool == ProstheticTool.Hammer)
        {
            float handle = SegmentDist(x, y, 0.50f, 0.16f, 0.50f, 0.72f) - 0.052f;
            float head = BoxDist(x - 0.50f, y - 0.71f, 0.27f, 0.115f);
            return SmoothMask(Mathf.Min(handle, head));
        }

        if (tool == ProstheticTool.Torch)
        {
            float nozzle = BoxDist(x - 0.50f, y - 0.24f, 0.08f, 0.10f);
            Vector2 p = new Vector2((x - 0.50f) * 1.15f, y - 0.52f);
            float outerFlame = (p.magnitude - 0.25f) + Mathf.Max(0f, y - 0.55f) * 0.45f;
            float tipPull = SegmentDist(x, y, 0.50f, 0.50f, 0.50f, 0.84f) - Mathf.Lerp(0.14f, 0.015f, Mathf.Clamp01((y - 0.50f) / 0.34f));
            float outer = Mathf.Min(nozzle, Mathf.Min(outerFlame, tipPull));
            float innerHollow = Vector2.Distance(new Vector2(x, y), new Vector2(0.50f, 0.50f)) - 0.075f;
            float shape = Mathf.Max(outer, -innerHollow);
            return SmoothMask(shape);
        }

        float palm = BoxDist(x - 0.51f, y - 0.35f, 0.15f, 0.16f) - 0.04f;
        float thumb = SegmentDist(x, y, 0.36f, 0.32f, 0.22f, 0.50f) - 0.036f;
        float f1 = SegmentDist(x, y, 0.39f, 0.50f, 0.37f, 0.78f) - 0.032f;
        float f2 = SegmentDist(x, y, 0.47f, 0.52f, 0.47f, 0.84f) - 0.033f;
        float f3 = SegmentDist(x, y, 0.56f, 0.51f, 0.57f, 0.81f) - 0.032f;
        float f4 = SegmentDist(x, y, 0.64f, 0.49f, 0.67f, 0.71f) - 0.029f;
        float handShape = Mathf.Min(palm, Mathf.Min(thumb, Mathf.Min(f1, Mathf.Min(f2, Mathf.Min(f3, f4)))));
        return SmoothMask(handShape);
    }

    private static float SegmentDist(float px, float py, float ax, float ay, float bx, float by)
    {
        Vector2 p = new Vector2(px, py);
        Vector2 a = new Vector2(ax, ay);
        Vector2 b = new Vector2(bx, by);
        Vector2 pa = p - a;
        Vector2 ba = b - a;
        float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(0.00001f, Vector2.Dot(ba, ba)));
        return (pa - ba * h).magnitude;
    }

    private static float BoxDist(float px, float py, float hx, float hy)
    {
        float dx = Mathf.Abs(px) - hx;
        float dy = Mathf.Abs(py) - hy;
        Vector2 outer = new Vector2(Mathf.Max(dx, 0f), Mathf.Max(dy, 0f));
        return outer.magnitude + Mathf.Min(Mathf.Max(dx, dy), 0f);
    }

    private static float SmoothMask(float sdf)
    {
        return Mathf.Clamp01(1f - Mathf.InverseLerp(-0.015f, 0.015f, sdf));
    }
}
