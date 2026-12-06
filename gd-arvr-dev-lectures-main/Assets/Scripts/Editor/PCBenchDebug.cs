using UnityEditor;
using UnityEngine;

// Play Mode helpers for testing the PC bench without a headset.
public static class PCBenchDebug
{
    // The Stage 1 controller: the one with no stage before it.
    static PCBuildController FirstStage()
    {
        foreach (var controller in Object.FindObjectsByType<PCBuildController>(FindObjectsInactive.Exclude))
            if (controller.previousStage == null) return controller;
        return null;
    }

    // Installs the next part, or tightens its screws, going through the stages in order.
    [MenuItem("VR PC Builder/Debug/Install Next Part")]
    static void InstallNext()
    {
        for (var stage = FirstStage(); stage != null; stage = stage.nextStage)
            if (stage.DebugAdvance())
            {
                Debug.Log($"PC bench debug: advanced {stage.name}");
                return;
            }
        Debug.Log("PC bench debug: every part is already installed.");
    }

    [MenuItem("VR PC Builder/Debug/Reset Build")]
    static void ResetBuild()
    {
        var first = FirstStage();
        if (first != null) first.ResetBuild();
    }

    [MenuItem("VR PC Builder/Debug/Show Info for Next Part")]
    static void ShowInfoNext()
    {
        for (var controller = FirstStage(); controller != null; controller = controller.nextStage)
            foreach (var part in controller.parts)
                if (part != null && !part.IsInstalled)
                {
                    controller.ShowPart(part, true);
                    return;
                }
    }

    // Renders the bench from roughly where the player stands to Logs/bench_view_*.png.
    [MenuItem("VR PC Builder/Debug/Capture Bench Views")]
    static void CaptureViews()
    {
        var first = FirstStage();
        if (first == null) return;
        var root = first.transform;
        Capture(root, "front", new Vector3(0, 0.8f, -0.75f), new Vector3(0, 0.15f, 0.05f), 75);
        Capture(root, "left", new Vector3(-0.45f, 0.7f, -0.6f), new Vector3(-0.45f, 0.2f, 0f), 60);
        Capture(root, "right", new Vector3(0.45f, 0.7f, -0.6f), new Vector3(0.5f, 0.2f, 0f), 60);
        Capture(root, "mat", new Vector3(-0.1f, 0.55f, -0.4f), new Vector3(-0.05f, 0f, 0f), 55);
        if (first.nextStage != null)
        {
            var area = first.nextStage.transform;
            Capture(area, "case_front", new Vector3(0, 0.75f, -0.75f), new Vector3(0, 0.15f, 0.05f), 75);
            Capture(area, "case_top", new Vector3(0, 0.55f, -0.3f), new Vector3(0, 0.05f, 0.02f), 55);
        }
        Debug.Log("PC_CAPTURE_DONE");
    }

    static void Capture(Transform root, string name, Vector3 eye, Vector3 target, float fov)
    {
        var go = new GameObject("Capture Camera");
        var cam = go.AddComponent<Camera>();
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.05f;
        go.transform.position = root.TransformPoint(eye);
        go.transform.LookAt(root.TransformPoint(target));
        var rt = new RenderTexture(1280, 800, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 800, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
        tex.Apply();
        System.IO.File.WriteAllBytes($"Logs/bench_view_{name}.png", tex.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(go);
    }

    // Lists every interactable on each part that is not idle, and the interactors involved.
    [MenuItem("VR PC Builder/Debug/Log Part Interaction State")]
    static void LogState()
    {
        var log = new System.Text.StringBuilder("PC bench debug: interaction state\n");
        foreach (var part in Object.FindObjectsByType<PCPart>(FindObjectsInactive.Exclude))
        {
            log.Append($"{part.partName}: held={part.IsHeld} hovered={part.IsHovered} installed={part.IsInstalled}\n");
            foreach (var behaviour in part.GetComponentsInChildren<MonoBehaviour>())
            {
                if (!(behaviour is Oculus.Interaction.IInteractableView view)) continue;
                if (view.State == Oculus.Interaction.InteractableState.Normal) continue;
                log.Append($"   {behaviour.GetType().Name} on {behaviour.name}: {view.State}");
                foreach (var interactor in view.InteractorViews)
                    log.Append($" <- {(interactor as Component)?.name} ({interactor.GetType().Name})");
                log.Append('\n');
            }
        }
        Debug.Log(log.ToString());
    }

    [MenuItem("VR PC Builder/Debug/Install Next Part", true)]
    [MenuItem("VR PC Builder/Debug/Reset Build", true)]
    [MenuItem("VR PC Builder/Debug/Show Info for Next Part", true)]
    [MenuItem("VR PC Builder/Debug/Log Part Interaction State", true)]
    static bool PlayModeOnly() => EditorApplication.isPlaying;

    // Same regression check vr-pc-builder ran on its RAM snap rule.
    // Lists scene renderers whose bounds intersect a bench panel or a resting part.
    [MenuItem("VR PC Builder/Debug/Check Overlaps")]
    public static void CheckOverlaps()
    {
        var bench = FirstStage();
        if (bench == null) { Debug.LogWarning("PC_OVERLAP: no bench"); return; }
        var targets = new System.Collections.Generic.List<(string, Bounds)>();
        foreach (var canvas in bench.GetComponentsInChildren<Canvas>(true))
        {
            if (canvas.transform.parent != null && canvas.transform.parent.GetComponentInParent<Canvas>(true) != null) continue;
            var rect = (RectTransform)canvas.transform;
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            var b = new Bounds(corners[0], Vector3.zero);
            foreach (var c in corners) b.Encapsulate(c);
            b.Expand(0.05f);
            targets.Add((canvas.name + "/" + canvas.transform.parent.name, b));
        }
        foreach (var part in bench.parts)
        {
            var r = part.GetComponentsInChildren<Renderer>();
            if (r.Length == 0) continue;
            var b = r[0].bounds;
            foreach (var x in r) b.Encapsulate(x.bounds);
            targets.Add(("part " + part.partName, b));
        }
        int hits = 0;
        var log = new System.Text.StringBuilder();
        foreach (var renderer in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
        {
            if (renderer.transform.IsChildOf(bench.transform)) continue;   // includes the case area
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer) continue;
            if (renderer.GetComponent<DisplayCable>() != null) continue;   // cables lie on things on purpose
            if (renderer.bounds.size.magnitude > 30f) continue; // walls, floor
            foreach (var (name, b) in targets)
                if (b.Intersects(renderer.bounds))
                {
                    hits++;
                    log.AppendLine($"PC_OVERLAP: {name} intersects {GetPath(renderer.transform)} (bounds {renderer.bounds.center} size {renderer.bounds.size})");
                }
        }
        // Resting parts against each other and the board (bench-internal).
        var board = bench.transform.Find("Motherboard");
        for (int i = 0; i < bench.parts.Length; i++)
        {
            var (ni, bi) = targets[targets.Count - bench.parts.Length + i];
            if (bench.parts[i].IsInstalled) continue;
            for (int j = i + 1; j < bench.parts.Length; j++)
            {
                var (nj, bj) = targets[targets.Count - bench.parts.Length + j];
                if (!bench.parts[j].IsInstalled && bi.Intersects(bj)) { hits++; log.AppendLine($"PC_OVERLAP: {ni} intersects {nj}"); }
            }
            if (board != null)
                foreach (var r in board.GetComponentsInChildren<Renderer>())
                    if (bi.Intersects(r.bounds)) { hits++; log.AppendLine($"PC_OVERLAP: {ni} intersects board {r.name}"); break; }
        }
        foreach (var (name, b) in targets)
            log.AppendLine($"PC_OVERLAP target {name}: center {b.center} size {b.size}");
        log.AppendLine($"PC_OVERLAP_DONE {hits} hits");
        System.IO.File.WriteAllText("Logs/pc_overlap.txt", log.ToString());
        Debug.Log(log.ToString());
    }

    static string GetPath(Transform t) => t.parent == null ? t.name : GetPath(t.parent) + "/" + t.name;

    [MenuItem("VR PC Builder/Debug/Check Snap Rules")]
    public static void CheckSnapRules()
    {
        var o = Vector3.zero;
        var r = Quaternion.identity;
        bool ok = PCPart.Fits(o, r, o, r, 0.06f, 30f)
            && !PCPart.Fits(Vector3.right, r, o, r, 0.06f, 30f)
            && !PCPart.Fits(o, Quaternion.Euler(0, 90, 0), o, r, 0.06f, 30f)
            && PCPart.Fits(new Vector3(0.04f, 0, 0), Quaternion.Euler(0, 20, 0), o, r, 0.06f, 30f);
        if (ok) Debug.Log("PC_SNAP_CHECKS_OK: correct pose, too far, wrong rotation, forgiving alignment");
        else Debug.LogError("PC snap rule regression check failed.");
    }

    [MenuItem("VR PC Builder/Debug/Check Thermal Paste Alignment")]
    public static void CheckThermalPasteAlignment()
    {
        var bench = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/PCBuilder/PCBuildBench.prefab");
        var paste = System.Array.Find(bench.GetComponentsInChildren<PCPart>(true), p => p.partName == "Thermal Paste");
        var socket = paste.sockets[0];
        foreach (var frame in new[] { Quaternion.identity, Quaternion.Euler(0, 90, 0), Quaternion.Euler(35, -20, 75) })
        {
            var target = frame * socket.rotation;
            for (int roll = 0; roll < 360; roll += 15)
            {
                var rotation = target * Quaternion.AngleAxis(roll, Vector3.forward);
                if (!PCPart.Fits(Vector3.zero, rotation, Vector3.zero, target, paste.snapDistance, paste.snapAngle, paste.ignoreSnapRoll))
                    throw new System.Exception($"Paste rejected nozzle-down roll {roll}.");
            }
            foreach (float tilt in new[] { 30f, 60f, 90f, 180f })
            {
                bool fits = PCPart.Fits(Vector3.zero, target * Quaternion.Euler(tilt, 0, 0), Vector3.zero,
                    target, paste.snapDistance, paste.snapAngle, paste.ignoreSnapRoll);
                if (fits != (tilt <= paste.snapAngle)) throw new System.Exception($"Paste tilt check failed at {tilt}.");
            }
            if (PCPart.Fits(Vector3.one, target, Vector3.zero, target, paste.snapDistance, paste.snapAngle, paste.ignoreSnapRoll))
                throw new System.Exception("Paste accepted a position outside its snap distance.");
        }
        if (PCPart.Fits(Vector3.zero, Quaternion.Euler(0, 0, 90), Vector3.zero, Quaternion.identity, 0.06f, 30f))
            throw new System.Exception("Keyed parts must still reject incorrect roll.");
        Debug.Log("PC_PASTE_CHECKS_OK: all rolls, rotated boards, tilt and distance limits, keyed parts");
    }

    [MenuItem("VR PC Builder/Debug/Check Player Part Collisions")]
    public static void CheckPlayerPartCollisions()
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
        var physics = scene.GetPhysicsScene();
        var player = new GameObject("Part collision regression player");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(player, scene);
        try
        {
            var capsule = player.AddComponent<CapsuleCollider>();
            capsule.height = 1.4f;
            capsule.radius = 0.25f;
            player.transform.position = Vector3.up;
            player.AddComponent<Rigidbody>().isKinematic = true;
            var controller = player.AddComponent<Oculus.Interaction.Locomotion.CharacterController>();
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(part, scene);
            part.layer = LayerMask.NameToLayer(PCBuildController.PartLayer);
            part.transform.localScale = Vector3.one * 0.1f;
            Vector3 start = new Vector3(0.2f, 1, 0);
            part.transform.position = start;
            var body = part.AddComponent<Rigidbody>();
            body.useGravity = false;
            Physics.SyncTransforms();
            for (int i = 0; i < 20; i++) physics.Simulate(0.02f);
            if (Vector3.Distance(body.position, start) < 0.01f)
                throw new System.Exception("Collision check did not reproduce the capsule pushing a loose part.");

            // Include inactive locomotion bodies, which may be enabled after a game mode is picked.
            player.SetActive(false);
            // Preview-scene objects are excluded from Unity's scene-wide object searches.
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(player, UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            int parts = 1 << LayerMask.NameToLayer(PCBuildController.PartLayer);
            int room = 1 << LayerMask.NameToLayer(PCBuildController.RoomBoundsLayer);
            controller.LayerMask = ~0;
            capsule.excludeLayers = 1 << 2;
            PCBuildController.IgnorePlayerPartCollisions();
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(player, scene);
            if (controller.LayerMask != ~parts || capsule.excludeLayers != ((1 << 2) | parts))
                throw new System.Exception("Player queries and capsule must exclude only the parts layer, preserving other masks.");
            if ((controller.LayerMask & room) == 0 || (capsule.excludeLayers & room) != 0)
                throw new System.Exception("The player must still collide with room bounds.");
            if (Physics.GetIgnoreLayerCollision(LayerMask.NameToLayer(PCBuildController.PartLayer), 0))
                throw new System.Exception("Loose parts must still collide with desk and floor surfaces.");

            player.SetActive(true);
            body.position = start;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            for (int i = 0; i < 20; i++) physics.Simulate(0.02f);
            if (Vector3.Distance(body.position, start) > 0.001f)
                throw new System.Exception("The player capsule still pushed the loose part.");

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(floor, scene);
            floor.transform.position = Vector3.down * 0.5f;
            floor.transform.localScale = new Vector3(10, 1, 10);
            body.useGravity = true;
            Physics.SyncTransforms();
            for (int i = 0; i < 100; i++) physics.Simulate(0.02f);
            if (Mathf.Abs(body.position.y - 0.05f) > 0.01f)
                throw new System.Exception("Loose parts must still fall and land on solid surfaces.");
            Debug.Log("PC_PLAYER_COLLISION_CHECKS_OK: reproduced capsule push, prevented push, preserved falling and surface contact");
        }
        finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
    }

    [MenuItem("VR PC Builder/Debug/Check Bench Clearance")]
    public static void CheckBenchClearance()
    {
        var root = GameObject.Find("PC Build Bench");
        if (root == null) throw new System.Exception("Open the workshop scene first.");
        const float tolerance = 0.003f; // Half a real millimetre at the room's scale.
        int mats = 0, parts = 0;
        foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
            if (renderer.name == "Work Mat" && DeskTopAt(renderer.bounds.center, out float top))
            {
                if (Mathf.Abs(renderer.bounds.min.y - top) > tolerance)
                    throw new System.Exception($"{renderer.transform.parent.name}: mat is not on its tabletop.");
                mats++;
            }
        if (mats != 2) throw new System.Exception("Expected two work mats supported by tables.");
        foreach (var part in root.GetComponentsInChildren<PCPart>())
        {
            if (part.IsInstalled) continue;
            foreach (var renderer in part.GetComponentsInChildren<MeshRenderer>())
            {
                if (!renderer.enabled || renderer.GetComponentInParent<PCPart>() != part) continue;
                if (DeskTopAt(renderer.bounds.center, out float top) && renderer.bounds.min.y < top - tolerance)
                    throw new System.Exception($"{part.partName}: visual mesh is below the tabletop.");
            }
            parts++;
        }
        Debug.Log($"PC_BENCH_CLEARANCE_CHECKS_OK: {mats} mats on tabletops; {parts} loose parts clear of tables.");
    }

    static bool DeskTopAt(Vector3 point, out float top)
    {
        foreach (Transform desk in GameObject.Find("ROOM/Furniture").transform)
        {
            if (!desk.name.StartsWith("Table") && !desk.name.StartsWith("Desk")) continue;
            var bounds = PCBenchSetup.DesktopBounds(desk.gameObject);
            if (point.x < bounds.min.x || point.x > bounds.max.x || point.z < bounds.min.z || point.z > bounds.max.z) continue;
            top = bounds.max.y;
            return true;
        }
        top = 0;
        return false;
    }

    public static void CheckPartInteractions()
    {
        CheckSnapRules();
        CheckThermalPasteAlignment();
        CheckPlayerPartCollisions();
    }
}
