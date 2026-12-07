using System.Collections.Generic;
using Oculus.Interaction;
using Oculus.Interaction.Editor.QuickActions;
using Oculus.Interaction.Surfaces;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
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
                GrabBar(info.transform, info.content.transform, visible != null ? visible : (RectTransform)info.content.transform, null);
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

    // A Quest-style handle on each side of the panel's visible rect, hidden until a hand or ray comes
    // near that side (PanelHandle). Grabbing one (hand, grip, or ray + trigger) moves `panel`. They sit
    // under `content`, so they hide with the panel. On the Room Bounds layer, so the player does not
    // bump into them and parts pass through them.
    static void GrabBar(Transform panel, Transform content, RectTransform visible, Transform[] followers)
    {
        var c = new Vector3[4];
        visible.GetWorldCorners(c);   // bottom left, top left, top right, bottom right
        Quaternion across = visible.rotation, upright = visible.rotation * Quaternion.Euler(0, 0, 90);
        GrabBar(panel, content, followers, "Bottom", (c[0] + c[3]) / 2, (c[0] - c[1]).normalized, across);
        GrabBar(panel, content, followers, "Top", (c[1] + c[2]) / 2, (c[1] - c[0]).normalized, across);
        GrabBar(panel, content, followers, "Left", (c[0] + c[1]) / 2, (c[0] - c[3]).normalized, upright);
        GrabBar(panel, content, followers, "Right", (c[2] + c[3]) / 2, (c[3] - c[0]).normalized, upright);
    }

    static void GrabBar(Transform panel, Transform content, Transform[] followers, string side, Vector3 edge, Vector3 outward, Quaternion rotation)
    {
        float s = WorldScale;
        var bar = new GameObject("Grab Bar " + side, typeof(MeshFilter), typeof(MeshRenderer), typeof(BoxCollider));
        bar.transform.SetParent(content, false);
        bar.transform.SetPositionAndRotation(edge + outward * 0.025f * s, rotation);
        int bounds = LayerMask.NameToLayer(PCBuildController.RoomBoundsLayer);
        if (bounds >= 0) bar.layer = bounds;
        StyleGrabHandle(bar);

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
        surface.InjectCollider(bar.GetComponent<BoxCollider>());
        var ray = bar.AddComponent<RayInteractable>();
        ray.InjectSurface(surface);
        ray.InjectOptionalPointableElement(grabbable);

        var handle = bar.AddComponent<PanelHandle>();
        handle.panel = panel;
        handle.followers = followers;
        grabbable.InjectOptionalOneGrabTransformer(handle);
        grabbable.InjectOptionalTwoGrabTransformer(handle);
        grabbable.MaxGrabPoints = 1;
        SetHandleColors(handle);
    }

    // Quest-style grabber: one flat-shaded pill, the same size under every panel (12 x 1.2 cm real).
    const float HandleLength = 0.12f, HandleRadius = 0.006f;
    const string HandleMeshPath = "Assets/Models/PCBuilder/Grab Handle.asset";

    static void StyleGrabHandle(GameObject bar)
    {
        float s = WorldScale;
        bar.GetComponent<MeshFilter>().sharedMesh = HandleMesh();
        var renderer = bar.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = HandleMaterial();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        // The mesh is in world units: undo the parent's scale.
        Vector3 parentScale = bar.transform.parent.lossyScale;
        bar.transform.localScale = new Vector3(1 / parentScale.x, 1 / parentScale.y, 1 / parentScale.z);
        // A larger invisible target leaves the visible pill slim and clears the panel edge.
        var collider = bar.GetComponent<BoxCollider>();
        collider.center = Vector3.zero;
        collider.size = new Vector3((HandleLength + 0.02f) * s, 0.04f * s, 0.04f * s);
    }

    static void SetHandleColors(PanelHandle handle)
    {
        handle.restColor = UIMuted;
        handle.hoverColor = UIInk;
        handle.heldColor = UIAccent;
    }

    static Material HandleMaterial()
    {
        EnsureFolder(MaterialFolder);
        string path = $"{MaterialFolder}/Grab Handle.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(material, path);
        }
        // Transparent, so PanelHandle can fade it in through the colour's alpha.
        material.SetFloat("_Surface", 1);
        material.SetFloat("_Blend", 0);
        material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0);
        material.SetOverrideTag("RenderType", "Transparent");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        material.SetColor("_BaseColor", UILine);
        EditorUtility.SetDirty(material);
        return material;
    }

    // A capsule along x: two hemispheres joined by a cylinder.
    static Mesh HandleMesh()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(HandleMeshPath);
        if (mesh != null) return mesh;
        float s = WorldScale, r = HandleRadius * s, half = (HandleLength / 2 - HandleRadius) * s;
        const int capRings = 6, sides = 20;
        var profile = new List<Vector2>();   // (x, ring radius) from the left tip to the right tip
        var centres = new List<float>();
        for (int k = 0; k <= capRings; k++)
        {
            float a = Mathf.PI / 2 * k / capRings;
            profile.Add(new Vector2(-half - r * Mathf.Cos(a), r * Mathf.Sin(a)));
            centres.Add(-half);
        }
        for (int k = 0; k <= capRings; k++)
        {
            float a = Mathf.PI / 2 * k / capRings;
            profile.Add(new Vector2(half + r * Mathf.Sin(a), r * Mathf.Cos(a)));
            centres.Add(half);
        }
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        for (int i = 0; i < profile.Count; i++)
            for (int j = 0; j <= sides; j++)
            {
                float b = 2 * Mathf.PI * j / sides;
                var v = new Vector3(profile[i].x, profile[i].y * Mathf.Cos(b), profile[i].y * Mathf.Sin(b));
                vertices.Add(v);
                normals.Add((v - new Vector3(centres[i], 0, 0)).normalized);
            }
        var triangles = new List<int>();
        for (int i = 0; i < profile.Count - 1; i++)
            for (int j = 0; j < sides; j++)
            {
                int a = i * (sides + 1) + j, b = a + sides + 1;
                triangles.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
            }
        // Make every face point outwards whichever way the loops above wind.
        Vector3 p0 = vertices[triangles[6 * sides * capRings]], p1 = vertices[triangles[6 * sides * capRings + 1]], p2 = vertices[triangles[6 * sides * capRings + 2]];
        if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), p0) < 0)
            for (int t = 0; t < triangles.Count; t += 3) (triangles[t + 1], triangles[t + 2]) = (triangles[t + 2], triangles[t + 1]);
        mesh = new Mesh { name = "Grab Handle" };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        EnsureFolder("Assets/Models/PCBuilder");
        AssetDatabase.CreateAsset(mesh, HandleMeshPath);
        return mesh;
    }

    [MenuItem("VR PC Builder/Refresh Grab Handles")]
    public static void RefreshGrabHandles()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogError("Stop Play Mode before refreshing the grab handles.");
            return;
        }
        var root = GameObject.Find(RootName);
        if (root == null) return;
        // One entry per panel (its old bar tells us the content and followers), then rebuild all four sides.
        var panels = new Dictionary<Transform, PanelHandle>();
        foreach (var handle in root.GetComponentsInChildren<PanelHandle>(true))
            if (!panels.ContainsKey(handle.panel)) panels.Add(handle.panel, handle);
        foreach (var pair in panels)
        {
            Transform panel = pair.Key, content = pair.Value.transform.parent;
            var followers = pair.Value.followers;
            foreach (var old in panel.GetComponentsInChildren<PanelHandle>(true))
                Undo.DestroyObjectImmediate(old.gameObject);
            var visible = panel.GetComponent<InfoPanel>() != null ? content.Find("Panel") as RectTransform : null;
            if (visible == null) visible = (RectTransform)content;
            GrabBar(panel, content, visible, followers);
        }
        int count = root.GetComponentsInChildren<PanelHandle>(true).Length;
        EditorSceneManager.MarkSceneDirty(root.scene);
        EditorSceneManager.SaveScene(root.scene);
        AssetDatabase.SaveAssets();
        Debug.Log($"PC_GRAB_HANDLES_OK: {panels.Count} panels, {count} handles; scene saved.");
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
