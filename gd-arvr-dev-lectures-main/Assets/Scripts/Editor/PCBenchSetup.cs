using System.Collections.Generic;
using System.IO;
using Oculus.Interaction;
using Oculus.Interaction.Editor.QuickActions;
using Oculus.Interaction.Surfaces;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Builds the PC building bench (motherboard, sockets, CPU/RAM/GPU/SSD, component + status panels)
// on a desk in the open scene and saves it as Assets/Prefabs/PCBuilder/PCBuildBench.prefab.
// Parts are set up like the office props: Meta "Add Grab Interaction" for hands/controllers,
// plus a RayInteractable that drives Selectfeedback.
public static partial class PCBenchSetup
{
    const string RootName = "PC Build Bench";
    const string MaterialFolder = "Assets/Materials/PCBuilder";
    const string PrefabFolder = "Assets/Prefabs/PCBuilder";
    const string PrefabPath = PrefabFolder + "/PCBuildBench.prefab";
    const string ComponentPanelPath = "Assets/Prefabs/UI/SceneUI/ComponentUI_Sample.prefab";

    // The office is modelled about 6x real size, so the player rig and the bench are scaled to match.
    const float WorldScale = 6f;

    // Bench layout, in real-world metres (before WorldScale), relative to the desk top.
    // +z points away from the player.
    const float MatTop = 0.005f;

    // Switches off grab/ray/poke interactions (and their hover feedback) on everything outside the PC bench.
    // Components are disabled, not removed, and only in the open scene, so prefabs are untouched.
    [MenuItem("VR PC Builder/Make Only PC Parts Interactable")]
    public static void MakeOnlyPartsInteractable()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogError("Stop Play Mode first.");
            return;
        }
        var parts = Object.FindObjectsByType<PCPart>(FindObjectsInactive.Include);
        int count = 0;
        foreach (var behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
        {
            if (!behaviour.enabled) continue;
            bool interaction = behaviour is IInteractable || behaviour is Grabbable
                || behaviour is InteractableUnityEventWrapper || behaviour is Selectfeedback || behaviour is GrabFeedback;
            if (!interaction) continue;
            // The bench keeps its parts, its panels' buttons and grab bars.
            bool onBench = false;
            foreach (var bench in Object.FindObjectsByType<PCBuildController>(FindObjectsInactive.Include))
                if (behaviour.transform.IsChildOf(bench.transform)) { onBench = true; break; }
            if (onBench) continue;
            // So do the chairs the player can move.
            if (behaviour.GetComponentInParent<MovableChair>(true) != null) continue;
            Undo.RecordObject(behaviour, "Disable non-PC interactions");
            behaviour.enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(behaviour);
            count++;
        }
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"PC_ONLY_INTERACTION_OK: disabled {count} interaction components outside the {parts.Length} PC parts in {scene.path}");
    }

    [MenuItem("VR PC Builder/Add PC Bench to Open Scene")]
    public static void AddBench()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogError("Stop Play Mode before adding the PC bench.");
            return;
        }
        var rig = Object.FindAnyObjectByType<OVRCameraRig>();
        if (rig == null)
        {
            Debug.LogError("No OVRCameraRig in the open scene.");
            return;
        }
        var existing = GameObject.Find(RootName);
        if (existing != null) Undo.DestroyObjectImmediate(existing);
        // The case area used to be its own root object; it is now built inside the bench.
        var oldCase = GameObject.Find(CaseRootName);
        if (oldCase != null && oldCase.transform.parent == null) Undo.DestroyObjectImmediate(oldCase);

        var desk = FindDesk(rig.transform.position, out Bounds deskBounds);
        if (desk == null)
        {
            Debug.LogError("No desk found. Select the table to build on, then run this again.");
            return;
        }
        var whole = deskBounds;
        deskBounds = DesktopBounds(desk);
        Debug.Log($"PC bench desk '{desk.name}': whole bounds {whole.min} to {whole.max}, desktop {deskBounds.min} to {deskBounds.max}, player {rig.transform.position}");
        EnsurePointableCanvasModule();

        // Face the bench along whichever desk axis points most directly away from the player.
        Vector3 toDesk = deskBounds.center - rig.transform.position;
        toDesk.y = 0;
        Vector3 forward = ClosestAxis(desk.transform, toDesk.sqrMagnitude > 0.0001f ? toDesk.normalized : Vector3.forward);
        float halfDepth = Mathf.Abs(forward.x) * deskBounds.extents.x + Mathf.Abs(forward.z) * deskBounds.extents.z;
        Vector3 top = new Vector3(deskBounds.center.x, deskBounds.max.y, deskBounds.center.z);
        // Keep the mat close to the near edge so every part is within reach.
        Vector3 benchPosition = top - forward * Mathf.Max(0f, halfDepth - 0.25f * WorldScale);

        SetUpPhysicsLayers();
        var root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Add PC Bench");
        root.transform.SetPositionAndRotation(benchPosition, Quaternion.LookRotation(forward, Vector3.up));

        BuildBench(root.transform);
        root.transform.localScale = Vector3.one * WorldScale;
        ClearMat(root.transform, desk, forward);

        // Scale the player to the room and stand them on the floor at the near edge of the desk.
        Undo.RecordObject(rig.transform, "Move player to PC bench");
        Vector3 player = benchPosition - forward * 0.55f * WorldScale;
        rig.transform.localScale = Vector3.one * WorldScale;
        rig.transform.SetPositionAndRotation(new Vector3(player.x, whole.min.y, player.z),
            Quaternion.LookRotation(forward, Vector3.up));
        ClearStandingSpot(player, forward);
        AddCaseArea(root.transform, root.GetComponent<PCBuildController>());
        ReplaceRoomMonitors(root.transform);
        BuildRoom();
        BuildModes(root.transform);

        EnsureFolder(PrefabFolder);
        PrefabUtility.SaveAsPrefabAssetAndConnect(root, PrefabPath, InteractionMode.UserAction);
        var scene = root.scene;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = root;
        Debug.Log($"PC_BENCH_OK: built on '{desk.name}', saved {PrefabPath} and {scene.path}");
        MakeOnlyPartsInteractable();
    }

    // The selected object if it has renderers, otherwise the "Table..." object nearest the player.
    static GameObject FindDesk(Vector3 player, out Bounds bounds)
    {
        bounds = default;
        var selected = Selection.activeGameObject;
        if (selected != null && selected.GetComponentInChildren<Renderer>() != null && selected.GetComponentInParent<OVRCameraRig>() == null)
        {
            // Only table-sized selections count, so a stray selected prop is ignored.
            var b = RendererBounds(selected);
            if (b.size.x >= 0.5f && b.size.z >= 0.5f)
            {
                bounds = b;
                return selected;
            }
        }
        GameObject best = null;
        float bestDistance = float.MaxValue;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
        {
            if (!t.name.StartsWith("Table") && !t.name.StartsWith("Desk")) continue;
            if (t.parent != null && (t.parent.name.StartsWith("Table") || t.parent.name.StartsWith("Desk"))) continue;
            if (t.GetComponentInChildren<Renderer>() == null) continue;
            var b = RendererBounds(t.gameObject);
            Vector3 offset = b.center - player;
            offset.y = 0;
            if (offset.magnitude < bestDistance)
            {
                bestDistance = offset.magnitude;
                best = t.gameObject;
                bounds = b;
            }
        }
        return best;
    }

    static Bounds RendererBounds(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>();
        var b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        return b;
    }

    // The desktop is the desk's flattest, widest mesh; its top is where the bench goes.
    static Bounds DesktopBounds(GameObject desk)
    {
        Bounds best = RendererBounds(desk);
        float bestScore = 0;
        foreach (var r in desk.GetComponentsInChildren<MeshRenderer>())
        {
            var b = r.bounds;
            float area = b.size.x * b.size.z;
            if (b.size.y > 0.25f * Mathf.Sqrt(area)) continue; // not slab-like
            if (area > bestScore) { bestScore = area; best = b; }
        }
        return best;
    }

    // Slides desk props (keyboard, mousepad, ...) that sit on the work mat out to the side.
    // matHalfWidth is in real metres, margin included (the Stage 1 mat is 0.75 m wide).
    static void ClearMat(Transform bench, GameObject desk, Vector3 forward, float maxPropHeight = 0.12f, float matHalfWidth = 0.4f)
    {
        Vector3 side = Vector3.Cross(Vector3.up, forward);
        float halfWidth = matHalfWidth * WorldScale, halfDepth = 0.22f * WorldScale;
        float top = bench.position.y;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
        {
            if (t == bench || t.IsChildOf(bench) || t.gameObject == desk || t.IsChildOf(desk.transform)) continue;
            if (t.GetComponentInParent<OVRCameraRig>() != null) continue;
            // Only move whole props: objects with renderers whose parent is a plain grouping object.
            if (t.GetComponent<Renderer>() == null && t.GetComponentInChildren<Renderer>() == null) continue;
            if (t.parent == null || t.parent.GetComponent<Renderer>() != null || t.parent.GetComponent<Rigidbody>() != null) continue;
            if (t.GetComponentsInParent<Renderer>().Length > t.GetComponentsInChildren<Renderer>().Length) continue;
            var b = RendererBounds(t.gameObject);
            if (b.min.y > top + 0.3f * WorldScale || b.max.y < top - 0.02f * WorldScale) continue;
            if (b.size.x > 2 * halfWidth && b.size.z > 2 * halfWidth) continue; // furniture, not a prop
            if (b.size.y > maxPropHeight * WorldScale) continue; // tall things like monitors stay put
            Vector3 local = b.center - bench.position;
            float along = Vector3.Dot(local, forward), across = Vector3.Dot(local, side);
            float extentAcross = Mathf.Abs(side.x) * b.extents.x + Mathf.Abs(side.z) * b.extents.z;
            float extentAlong = Mathf.Abs(forward.x) * b.extents.x + Mathf.Abs(forward.z) * b.extents.z;
            if (Mathf.Abs(along) >= halfDepth + extentAlong - 0.01f || Mathf.Abs(across) >= halfWidth + extentAcross - 0.01f) continue;
            float push = halfWidth + extentAcross - Mathf.Abs(across);
            Undo.RecordObject(t, "Move prop off the PC bench");
            t.position += side * (across >= 0 ? push : -push);
            Debug.Log($"PC bench: moved '{t.name}' off the work mat.");
        }
    }

    // Meta's locomotor grounds the player on whatever is below them at start, so slide any chair
    // that covers the standing spot out to the side.
    static void ClearStandingSpot(Vector3 spot, Vector3 forward)
    {
        Vector3 side = Vector3.Cross(Vector3.up, forward);
        float clearance = 0.35f * WorldScale;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
        {
            if (!t.name.Contains("Chair") || (t.parent != null && t.parent.name.Contains("Chair"))) continue;
            if (t.GetComponentInChildren<Renderer>() == null) continue;
            var b = RendererBounds(t.gameObject);
            Vector3 closest = b.ClosestPoint(new Vector3(spot.x, b.center.y, spot.z));
            Vector3 gap = closest - spot;
            gap.y = 0;
            if (gap.magnitude >= clearance - 0.001f) continue;
            float sideExtent = Mathf.Abs(side.x) * b.extents.x + Mathf.Abs(side.z) * b.extents.z;
            float offset = Vector3.Dot(b.center - spot, side);
            float push = sideExtent + clearance - Mathf.Abs(offset);
            Undo.RecordObject(t, "Move chair out of the way");
            t.position += side * (offset >= 0 ? push : -push);
            Debug.Log($"PC bench: moved '{t.name}' aside so the player can stand at the desk.");
        }
    }

    static void EnsurePointableCanvasModule()
    {
        if (Object.FindAnyObjectByType<PointableCanvasModule>() != null) return;
        var eventSystem = Object.FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>();
        if (eventSystem == null)
        {
            var go = new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem));
            Undo.RegisterCreatedObjectUndo(go, "Add EventSystem");
            eventSystem = go.GetComponent<UnityEngine.EventSystems.EventSystem>();
        }
        Undo.AddComponent<PointableCanvasModule>(eventSystem.gameObject);
    }

    static Vector3 ClosestAxis(Transform t, Vector3 direction)
    {
        Vector3 best = Vector3.forward;
        float bestDot = float.MinValue;
        foreach (var axis in new[] { t.forward, -t.forward, t.right, -t.right })
        {
            var flat = new Vector3(axis.x, 0, axis.z);
            if (flat.sqrMagnitude < 0.0001f) continue;
            flat.Normalize();
            float dot = Vector3.Dot(flat, direction);
            if (dot > bestDot) { bestDot = dot; best = flat; }
        }
        return best;
    }

    static Material Mat(string name, Color color)
    {
        EnsureFolder(MaterialFolder);
        string path = $"{MaterialFolder}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }
        material.color = color;
        material.SetFloat("_Smoothness", 0.2f);
        EditorUtility.SetDirty(material);
        return material;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
