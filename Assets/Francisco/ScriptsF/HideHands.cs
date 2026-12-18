using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using VRPrototype;

// Hides the player's hands, arms, controllers, tools and forearm button panel (e.g. during the elevator ride).
// The camera and the tutorial HUD (blackout + text) stay visible.
public static class HideHands
{
    static readonly List<Renderer> hidden = new List<Renderer>();
    static readonly List<Canvas> hiddenCanvases = new List<Canvas>();

    public static void Set(bool hide)
    {
        foreach (var r in hidden) if (r) r.forceRenderingOff = false;
        foreach (var c in hiddenCanvases) if (c) c.enabled = true;
        hidden.Clear(); hiddenCanvases.Clear();
        if (!hide) return;
        var cam = Camera.main ? Camera.main.transform : null;
        var roots = new List<Transform>();
        var origin = Object.FindAnyObjectByType<XROrigin>(); if (origin) roots.Add(origin.transform);
        var arms = GameObject.Find("TrackedArms (runtime)"); if (arms) roots.Add(arms.transform);
        foreach (var h in Object.FindObjectsByType<HandTransformationController>(FindObjectsSortMode.None)) roots.Add(h.transform);
        foreach (var root in roots)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                if (!r.forceRenderingOff && !(cam && r.transform.IsChildOf(cam))) { r.forceRenderingOff = true; hidden.Add(r); }
            foreach (var c in root.GetComponentsInChildren<Canvas>(true))
                if (c.enabled && !(cam && c.transform.IsChildOf(cam)) && !c.GetComponentInParent<BoltTutorialUI>(true)) { c.enabled = false; hiddenCanvases.Add(c); }
        }
    }
}
