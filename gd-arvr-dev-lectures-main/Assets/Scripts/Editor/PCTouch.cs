using System.Collections.Generic;
using Oculus.Interaction;
using Oculus.Interaction.Editor.QuickActions;
using Oculus.Interaction.Surfaces;
using TMPro;
using UnityEditor;
using UnityEngine;

// The spec's touch interactions: fingertip poke on parts and furniture (FingerPoke, FlavorPanel),
// and a grab bar under each floating panel so it can be dragged and turned (PanelHandle).
public static partial class PCBenchSetup
{
    // Called at the end of BuildModes, once every panel exists.
    static void BuildTouch(Transform root, PCBuildController[] stages, StartMenu menu)
    {
        var poke = root.gameObject.AddComponent<FingerPoke>();
        poke.touchRadius = 0.01f * WorldScale;
        BuildFlavorPanel(root);

        GrabBar(menu.transform, menu.content.transform, (RectTransform)menu.content.transform, null);
        GrabBar(menu.settings.transform, menu.settings.content.transform, (RectTransform)menu.settings.content.transform, null);
        var guide = menu.settings.guide;
        GrabBar(guide.transform, guide.content.transform, (RectTransform)guide.content.transform, null);

        var infoPanels = new HashSet<InfoPanel>();
        foreach (var stage in stages)
            if (stage.infoPanel != null && infoPanels.Add(stage.infoPanel))
            {
                var info = stage.infoPanel;
                var visible = info.content.transform.Find("Panel") as RectTransform;
                // The info panels stand low on the desks, so their bar goes on top, away from the parts.
                GrabBar(info.transform, info.content.transform, visible != null ? visible : (RectTransform)info.content.transform, null, true);
            }

        // Inventories: the case table's lists share one spot, so dragging one takes the others along.
        var shared = new List<InventoryPanel>();
        foreach (var stage in stages)
            if (stage.inventory != null && stage.inventory.sharesSpot) shared.Add(stage.inventory);
        foreach (var stage in stages)
        {
            var inventory = stage.inventory;
            if (inventory == null) continue;
            var followers = new List<Transform>();
            if (inventory.sharesSpot)
                foreach (var other in shared) if (other != inventory) followers.Add(other.transform);
            GrabBar(inventory.transform, inventory.transform, (RectTransform)inventory.transform, followers.ToArray());
        }
    }

    // A bar under the panel's visible rect (or over it, `onTop`). Grabbing it (hand, grip, or ray +
    // trigger) moves `panel`. It sits under `content`, so it hides with the panel. On the Room Bounds
    // layer, so the player does not bump into it and parts pass through it.
    static void GrabBar(Transform panel, Transform content, RectTransform visible, Transform[] followers, bool onTop = false)
    {
        var corners = new Vector3[4];
        visible.GetWorldCorners(corners);   // bottom left, top left, top right, bottom right
        Vector3 bottom = onTop ? (corners[1] + corners[2]) / 2 : (corners[0] + corners[3]) / 2;
        Vector3 down = (onTop ? corners[1] - corners[0] : corners[0] - corners[1]).normalized;
        float width = Vector3.Distance(corners[0], corners[3]);
        float s = WorldScale;

        var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.name = "Grab Bar";
        bar.transform.SetParent(content, false);
        bar.transform.SetPositionAndRotation(bottom + down * 0.025f * s, visible.rotation);
        Vector3 size = new Vector3(Mathf.Min(width * 0.4f, 0.16f * s), 0.012f * s, 0.012f * s);
        Vector3 parentScale = content.lossyScale;
        bar.transform.localScale = new Vector3(size.x / parentScale.x, size.y / parentScale.y, size.z / parentScale.z);
        var renderer = bar.GetComponent<Renderer>();
        renderer.sharedMaterial = Mat("Grab Bar", new Color(0.85f, 0.88f, 0.9f));
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        int bounds = LayerMask.NameToLayer(PCBuildController.RoomBoundsLayer);
        if (bounds >= 0) bar.layer = bounds;
        var collider = bar.GetComponent<BoxCollider>();
        // A larger invisible target leaves the visible bar slim and clears the panel edge.
        collider.size = new Vector3(1, 0.04f * s / size.y, 0.04f * s / size.z);

        QuickActionsAPI.AddGrabInteraction(bar);
        var body = bar.GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.None;
        var grabbable = bar.GetComponent<Grabbable>();
        var grabSettings = new SerializedObject(grabbable);
        grabSettings.FindProperty("_targetTransform").objectReferenceValue = panel;
        grabSettings.FindProperty("_kinematicWhileSelected").boolValue = true;
        grabSettings.FindProperty("_throwWhenUnselected").boolValue = false;
        grabSettings.ApplyModifiedPropertiesWithoutUndo();
        var surface = bar.AddComponent<ColliderSurface>();
        surface.InjectCollider(collider);
        var ray = bar.AddComponent<RayInteractable>();
        ray.InjectSurface(surface);
        ray.InjectOptionalPointableElement(grabbable);

        var handle = bar.AddComponent<PanelHandle>();
        handle.panel = panel;
        handle.followers = followers;
        grabbable.InjectOptionalOneGrabTransformer(handle);
        grabbable.InjectOptionalTwoGrabTransformer(handle);
        grabbable.MaxGrabPoints = 1;
    }

    static void BuildFlavorPanel(Transform root)
    {
        var go = new GameObject("Flavor Panel");
        go.transform.SetParent(root, false);
        var canvas = WorldCanvas(go.transform, "Canvas", new Vector2(360, 120), 0.0008f);
        Panel(canvas.transform, "Background", PanelColor);
        var label = Text(canvas.transform, "Label", "", 18, TextAlignmentOptions.Center, 12);
        label.enableAutoSizing = true;
        label.fontSizeMin = 12;
        label.fontSizeMax = 18;
        var panel = go.AddComponent<FlavorPanel>();
        panel.content = canvas.gameObject;
        panel.label = label;
        canvas.gameObject.SetActive(false);
    }

    // Lets the furniture's line be shown when the player touches it. The touch area is the box
    // round its meshes in its own space.
    static void AddFlavor(GameObject go, string title, string text)
    {
        if (go == null) return;
        var flavor = go.GetComponent<FlavorText>();
        if (flavor == null) flavor = go.AddComponent<FlavorText>();
        flavor.title = title;
        flavor.text = text;
        flavor.localBounds = MeshBounds(go.transform, go);
        EditorUtility.SetDirty(flavor);
    }

    // The box round go's meshes in `space`, from the meshes' own boxes: tighter than the renderers'
    // world boxes, which grow when a mesh is turned (a monitor at an angle reached the mat).
    static Bounds MeshBounds(Transform space, GameObject go)
    {
        bool any = false;
        var b = new Bounds();
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var filter = r.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) continue;
            var m = filter.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = m.center + Vector3.Scale(m.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = space.InverseTransformPoint(r.transform.TransformPoint(corner));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                else b.Encapsulate(p);
            }
        }
        return any ? b : LocalBounds(space, go);
    }
}
