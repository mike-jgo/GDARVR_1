using System.Collections.Generic;
using System.IO;
using Oculus.Interaction;
using Oculus.Interaction.Editor.QuickActions;
using Oculus.Interaction.Surfaces;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// Builds the Stage 1 (motherboard) bench: the team's Motherboard with CPU, two DDR sticks,
// an M.2 SSD and a graphics card, plus the info, hint, inventory and guide panels. The board is
// a part too, locked until Stage 1 is done; then it carries everything on it to the case.
// Everything is laid out in real-world metres relative to the desk top; AddBench scales the
// finished bench to the office.
public static partial class PCBenchSetup
{
    const string TeamPrefabs = "Assets/Prefabs/Objects/Motherboard/";
    const string PreviewFolder = "Assets/Textures/PCBuilder";

    static readonly Color PanelColor = new Color(0, 0, 0, 0.392f);
    static readonly Color ButtonColor = new Color(1, 1, 1, 0.12f);

    static void BuildBench(Transform root)
    {
        var dark = Mat("Dark", new Color(0.08f, 0.08f, 0.09f));
        var gold = Mat("Gold", new Color(0.85f, 0.65f, 0.25f));
        var slot = Mat("Slot", new Color(0.15f, 0.15f, 0.17f));

        var mat = Box(root, "Work Mat", new Vector3(0, MatTop / 2, 0), new Vector3(0.75f, MatTop, 0.4f), Mat("Mat", new Color(0.12f, 0.13f, 0.14f)));
        mat.AddComponent<BoxCollider>().sharedMaterial = PartPhysics();

        // The team's motherboard: 2 x 3 units, so 0.1 scale makes it 20 x 30 cm.
        var board = InstantiateTeam("Motherboard", root);
        board.name = "Motherboard";
        board.transform.localPosition = new Vector3(0.17f, MatTop + 0.0075f, 0);
        board.transform.localRotation = Quaternion.identity;
        board.transform.localScale = Vector3.one * 0.1f;
        var boardOutline = Find(board, "Cube");
        var ioPorts = new[] { Find(board, "Cube/BackPanel/Cube (1)"), Find(board, "Cube/BackPanel/Cube (2)") };
        // Sockets are set by the case bench; until Stage 1 is done the board cannot be picked up.
        var boardPart = Finish(board, new Transform[0], new Renderer[0], 0.06f, 25f,
            "Motherboard", "Ironrock B520M-HD", "Ironrock",
            "Socket AX4, Arvex B520 chipset\n2 x DDR4 DIMM, up to 64 GB\n1 x M.2 (PCIe 3.0 x4), 1 x PCIe x16",
            "The main circuit board. Every other part plugs into it, and it carries power and data between them.",
            "Screws onto the standoffs in the case, with the I/O ports at the back. Takes the 24-pin and 8-pin power plugs from the PSU.",
            "Tap the board, tap the Case table marker on the floor, then tap the glowing spot in the case. Or carry it by its edges or I/O ports onto the four brass standoffs.",
            new Vector3(0.17f, 0, 0), Quaternion.identity);
        boardPart.locked = true;
        board.GetComponent<Rigidbody>().mass = 0.8f;
        float boardTop = Top(root, Find(board, "Cube")).y;
        Renderer cpuPort = Find(board, "Cube/CPU/CPUPort");
        var carried = new List<Transform>();
        Renderer dimm1 = Find(board, "Cube/SSD/Cube (1)");
        Renderer dimm2 = Find(board, "Cube/SSD/Cube (2)");
        Renderer pcie = Find(board, "Cube/CardPorts/Cube (1)");

        // The team board has no M.2 slot yet, so add one between the CPU and the PCIe slot.
        var m2 = Box(root, "M.2 Slot", new Vector3(0.19f, boardTop + 0.001f, 0.01f), new Vector3(0.085f, 0.002f, 0.026f), slot).GetComponent<Renderer>();
        carried.Add(m2.transform);
        carried.Add(Box(root, "M.2 Connector", new Vector3(0.145f, boardTop + 0.003f, 0.01f), new Vector3(0.006f, 0.006f, 0.024f), dark).transform);
        // Nor an 8-pin CPU power header: ours goes on the top edge beside the I/O, as on a real board.
        var eps = InstantiateModel("EPS Header", root);
        eps.name = "EPS Header";
        eps.transform.localPosition = new Vector3(0.118f, boardTop, 0.139f);
        carried.Add(eps.transform);
        // Pin 1 marker on the socket's near-left corner; the CPU carries a matching one.
        var portBounds = LocalBounds(root, cpuPort.gameObject);
        carried.Add(Box(root, "CPU Socket Marker", new Vector3(portBounds.min.x + 0.004f, portBounds.max.y + 0.0005f, portBounds.min.z + 0.004f),
            new Vector3(0.005f, 0.001f, 0.005f), gold).transform);

        var parts = new List<PCPart>();

        // CPU: the team's model, scaled to the socket.
        var cpu = NewPart(root, "CPU");
        var cpuModel = InstantiateTeam("CPU", cpu.transform);
        float cpuSize = Mathf.Min(portBounds.size.x, portBounds.size.z) * 0.92f;
        cpuModel.transform.localScale = Vector3.one * cpuSize;
        var cpuBounds = LocalBounds(cpu.transform, cpuModel);
        Box(cpu.transform, "Pin 1 Marker", new Vector3(cpuBounds.min.x + 0.0035f, cpuBounds.max.y + 0.0003f, cpuBounds.min.z + 0.0035f),
            new Vector3(0.004f, 0.0006f, 0.004f), gold);
        var cpuSocket = Socket(root, "CPU Socket", cpu, Quaternion.identity, Top(root, cpuPort), Vector3.zero, 0.001f);
        parts.Add(Finish(cpu, new[] { cpuSocket }, new[] { cpuPort }, 0.04f, 25f,
            "CPU", "Arvex Kyron 5 5600X", "Arvex",
            "6 cores / 12 threads\n3.7 GHz base, up to 4.6 GHz boost\nSocket AX4, 65 W",
            "The central processing unit runs every program's instructions. It is the brain of the PC.",
            "Sits in the AX4 CPU socket on the motherboard. Match the gold corner on the CPU with the one on the socket. A CPU cooler goes on top of it.",
            "Start with the CPU. Turn it so its gold corner matches the socket's, then let go over the socket.",
            new Vector3(-0.34f, 0, -0.01f), Quaternion.Euler(0, 90, 0)));

        // RAM: two of the team's DDR sticks; either one fits either DIMM slot.
        var dimmSockets = new Transform[2];
        for (int i = 0; i < 2; i++)
        {
            var ram = NewPart(root, $"RAM {i + 1}");
            var ramModel = InstantiateTeam("DDR", ram.transform);
            ramModel.transform.localScale = Vector3.one * 0.1f;
            if (i == 0)
            {
                // Upright, gold contacts (the model's -x edge) down, sunk 3 mm into the slot.
                var upright = Quaternion.Euler(0, 0, 90);
                dimmSockets[0] = Socket(root, "DIMM Slot 1", ram, upright, Top(root, dimm1), Vector3.zero, -0.003f);
                dimmSockets[1] = Socket(root, "DIMM Slot 2", ram, upright, Top(root, dimm2), Vector3.zero, -0.003f);
            }
            parts.Add(Finish(ram, dimmSockets, new[] { dimm1, dimm2 }, 0.05f, 30f,
                $"RAM {i + 1}", "Crestline 16GB DDR4-3200 UDIMM", "Crestline Memory",
                "16 GB DDR4\n3200 MT/s, CL22\n288-pin DIMM, 1.2 V",
                "Memory holds the programs and data the CPU is working on right now. It is cleared when the PC turns off.",
                "Goes into a DDR4 DIMM slot on the motherboard, gold contacts down. Two sticks run in dual channel.",
                i == 0 ? "Now the memory. Stand a RAM stick upright, gold edge down, and push it into a DIMM slot beside the CPU."
                       : "Put the second RAM stick in the other DIMM slot so the two run in dual channel.",
                new Vector3(i == 0 ? -0.15f : -0.04f, 0, -0.015f), Quaternion.Euler(0, 90, 0)));
        }

        // SSD: our Blender model, gold fingers at -x towards the M.2 connector.
        var ssd = NewPart(root, "SSD");
        InstantiateModel("SSD", ssd.transform);
        var ssdSocket = Socket(root, "M.2 Socket", ssd, Quaternion.identity, Top(root, m2), Vector3.zero, 0f);
        parts.Add(Finish(ssd, new[] { ssdSocket }, new[] { m2 }, 0.04f, 25f,
            "SSD", "Solgen S980 1TB NVMe M.2", "Solgen",
            "1 TB NVMe SSD\nM.2 2280, PCIe 3.0 x4\nUp to 3,500 MB/s read",
            "Stores the operating system, programs and files, and keeps them when the power is off.",
            "Slides into the M.2 slot on the motherboard and lies flat against the board.",
            "Next, storage. Lay the SSD flat on the M.2 slot between the CPU and the graphics card slot.",
            new Vector3(-0.26f, 0, -0.015f), Quaternion.identity));

        // Graphics card: our Blender model (the team's GraphicsCard prefab is still empty).
        var gpu = NewPart(root, "GPU");
        InstantiateModel("GPU", gpu.transform);
        // The contacts sit 5 cm right of the card's centre; put them over the slot.
        var gpuSocket = Socket(root, "PCIe Socket", gpu, Quaternion.identity, Top(root, pcie), new Vector3(0.0005f, 0, 0), -0.004f);
        parts.Add(Finish(gpu, new[] { gpuSocket }, new[] { pcie }, 0.06f, 30f,
            "GPU", "Novix VForce NX 4060 8GB", "Novix (board partner card)",
            "8 GB GDDR6\nPCIe 4.0 x8, fits an x16 slot\n115 W, one 8-pin power plug",
            "The graphics card draws the 3D graphics and sends the picture to the monitor.",
            "Plugs into the top PCIe x16 slot on the motherboard. Needs 8-pin power from the PSU.",
            "Last one: the graphics card. Stand it on its edge, fans facing you, and press it into the long PCIe slot.",
            new Vector3(-0.22f, 0, -0.12f), Quaternion.Euler(90, 0, 0)));

        foreach (var part in parts) part.preview = RenderPreview(part.gameObject);
        boardPart.preview = RenderPreview(board);
        foreach (var part in parts)
            foreach (var socket in part.sockets)
                if (!carried.Contains(socket)) carried.Add(socket);   // the RAM sticks share their slots

        // Controller and panels.
        root.gameObject.AddComponent<PlayerStartFacing>();
        var controller = root.gameObject.AddComponent<PCBuildController>();
        controller.parts = parts.ToArray();
        controller.infoPanel = BuildInfoPanel(root, new Vector3(0f, 0.40f, 0f), 0.45f, 0f);
        controller.hintPanel = BuildHintPanel(root);
        controller.inventory = BuildInventory(root, controller, parts);
        controller.phone = BuildGuidePanel(root);

        var assembly = root.gameObject.AddComponent<BoardAssembly>();
        assembly.board = boardPart;
        assembly.parts = parts.ToArray();
        assembly.carried = carried.ToArray();
        assembly.outline = boardOutline;
        assembly.ports = ioPorts;
        controller.assembly = assembly;

        BuildLeisureShelf(root, controller, assembly, cpuSocket, dimmSockets, gpuSocket, cpuPort, new[] { dimm1, dimm2 }, pcie);
    }

    // ---------- parts ----------

    static GameObject NewPart(Transform root, string name)
    {
        var part = new GameObject(name);
        part.transform.SetParent(root, false);
        return part;
    }

    // Makes a socket pose: the part in installRotation, its lowest point `sink` above the slot top
    // (negative sinks it in), centred on the slot plus `offset`.
    static Transform Socket(Transform root, string name, GameObject part, Quaternion installRotation,
        Vector3 slotTop, Vector3 offset, float sink)
    {
        part.transform.localPosition = Vector3.zero;
        part.transform.localRotation = installRotation;
        var b = LocalBounds(root, part);
        var socket = new GameObject(name).transform;
        socket.SetParent(root, false);
        Vector3 centre = new Vector3(b.center.x, 0, b.center.z);
        socket.localPosition = slotTop - centre + offset + Vector3.up * (sink - b.min.y);
        socket.localRotation = installRotation;
        return socket;
    }

    // Collider, Meta grab (as on the props), ray hover/select, and the PCPart itself; then puts the
    // part on the mat at restPosition (x, z) with its bottom on the mat.
    static PCPart Finish(GameObject go, Transform[] sockets, Renderer[] indicators, float distance, float angle,
        string partName, string fullName, string company, string specs, string functions, string connections,
        string guideHint, Vector3 restPosition, Quaternion restRotation)
    {
        // One box collider around the visuals; the models' own colliders are switched off so the
        // ray hits the part's surface.
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        foreach (var c in go.GetComponentsInChildren<Collider>()) c.enabled = false;
        var own = LocalBounds(go.transform, go);
        var collider = go.AddComponent<BoxCollider>();
        collider.center = own.center;
        collider.size = own.size;

        QuickActionsAPI.AddGrabInteraction(go);
        collider.sharedMaterial = PartPhysics();
        // Loose parts fall and can be thrown; the grab holds them kinematic, and PCPart freezes
        // them in their socket once installed.
        var body = go.GetComponent<Rigidbody>();
        body.isKinematic = false;
        body.useGravity = true;
        body.mass = partName == "GPU" ? 1.5f : 0.4f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var grabSettings = new SerializedObject(go.GetComponent<Grabbable>());
        grabSettings.FindProperty("_kinematicWhileSelected").boolValue = true;
        grabSettings.FindProperty("_throwWhenUnselected").boolValue = true;
        grabSettings.FindProperty("_forceKinematicDisabled").boolValue = true;
        grabSettings.ApplyModifiedPropertiesWithoutUndo();
        int partLayer = LayerMask.NameToLayer(PCBuildController.PartLayer);
        if (partLayer >= 0)
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = partLayer;
        var surface = go.AddComponent<ColliderSurface>();
        surface.InjectCollider(collider);
        var ray = go.AddComponent<RayInteractable>();
        ray.InjectSurface(surface);

        var p = go.AddComponent<PCPart>();
        p.partName = partName;
        p.fullName = fullName;
        p.company = company;
        p.specs = specs;
        p.functions = functions;
        p.connections = connections;
        p.guideHint = guideHint;
        p.sockets = sockets;
        p.socketIndicators = indicators;
        p.snapDistance = distance;
        p.snapAngle = angle;

        go.transform.localRotation = restRotation;
        var root = go.transform.parent;
        var b = LocalBounds(root, go);
        // restPosition.y lifts the part above the mat (a part resting on a shelf).
        go.transform.localPosition = new Vector3(restPosition.x, MatTop + restPosition.y + 0.0005f - b.min.y, restPosition.z);
        return p;
    }

    // Grippy, barely bouncy surface for the parts and the mat.
    static PhysicsMaterial PartPhysics()
    {
        EnsureFolder(MaterialFolder);
        string path = $"{MaterialFolder}/PCPart Physics.asset";
        var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
        if (material == null)
        {
            material = new PhysicsMaterial("PCPart");
            AssetDatabase.CreateAsset(material, path);
        }
        material.dynamicFriction = 0.6f;
        material.staticFriction = 0.8f;
        material.bounciness = 0.05f;
        material.frictionCombine = PhysicsMaterialCombine.Average;
        material.bounceCombine = PhysicsMaterialCombine.Minimum;
        EditorUtility.SetDirty(material);
        return material;
    }

    // Parts get their own layer, and the furniture's coarse "Collider" boxes (which stand well
    // above the desk tops) move to a layer the parts pass through, so parts land on the real top.
    static void SetUpPhysicsLayers()
    {
        int partLayer = EnsureLayer(PCBuildController.PartLayer);
        int boundsLayer = EnsureLayer(PCBuildController.RoomBoundsLayer);
        EnsureLayer(PCBuildController.WallLayer);
        if (partLayer < 0 || boundsLayer < 0) return;
        Physics.IgnoreLayerCollision(partLayer, boundsLayer, true);
        int moved = 0;
        foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include))
        {
            if (c.name != "Collider" || c.isTrigger || c.gameObject.layer == boundsLayer) continue;
            bool furniture = false;
            for (var t = c.transform.parent; t != null; t = t.parent)
                if (t.name == "Furniture") { furniture = true; break; }
            if (!furniture) continue;
            Undo.RecordObject(c.gameObject, "Move furniture bounds layer");
            c.gameObject.layer = boundsLayer;
            moved++;
        }
        Debug.Log($"PC_PHYSICS_LAYERS_OK: parts on '{PCBuildController.PartLayer}', {moved} furniture bounds on '{PCBuildController.RoomBoundsLayer}'");
    }

    static int EnsureLayer(string name)
    {
        int existing = LayerMask.NameToLayer(name);
        if (existing >= 0) return existing;
        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tagManager.FindProperty("layers");
        for (int i = 8; i < layers.arraySize; i++)
        {
            var slot = layers.GetArrayElementAtIndex(i);
            if (!string.IsNullOrEmpty(slot.stringValue)) continue;
            slot.stringValue = name;
            tagManager.ApplyModifiedPropertiesWithoutUndo();
            return i;
        }
        Debug.LogError($"No free layer for '{name}'.");
        return -1;
    }

    static GameObject InstantiateTeam(string prefab, Transform parent)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(TeamPrefabs + prefab + ".prefab");
        if (asset == null) throw new System.Exception($"Team prefab not found: {TeamPrefabs}{prefab}.prefab");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        return go;
    }

    static Renderer Find(GameObject go, string path)
    {
        var t = go.transform.Find(path);
        var r = t != null ? t.GetComponent<Renderer>() : null;
        if (r == null) throw new System.Exception($"'{path}' not found in {go.name}. Has the team prefab changed?");
        return r;
    }

    // Bounds of a renderer set in `space`'s local coordinates (exact for the bench's 90-degree turns).
    static Bounds LocalBounds(Transform space, GameObject go) => LocalBounds(space, go.GetComponentsInChildren<Renderer>());

    static Bounds LocalBounds(Transform space, params Renderer[] renderers)
    {
        bool any = false;
        var b = new Bounds();
        foreach (var r in renderers)
        {
            var w = r.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? w.min.x : w.max.x, (i & 2) == 0 ? w.min.y : w.max.y, (i & 4) == 0 ? w.min.z : w.max.z);
                var p = space.InverseTransformPoint(corner);
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                else b.Encapsulate(p);
            }
        }
        return b;
    }

    static Vector3 Top(Transform space, Renderer r)
    {
        var b = LocalBounds(space, r.gameObject);
        return new Vector3(b.center.x, b.max.y, b.center.z);
    }

    static GameObject Box(Transform parent, string name, Vector3 position, Vector3 size, Material material)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(box.GetComponent<Collider>());
        box.name = name;
        box.transform.SetParent(parent, false);
        box.transform.localPosition = position;
        box.transform.localScale = size;
        box.GetComponent<Renderer>().sharedMaterial = material;
        return box;
    }

    // A see-through box the size of the part, at its socket: the part's slot indicator where there is no
    // slot on a model to light (PCPart.ghostIndicators shows it only while lit). The socket's space
    // is the part's own space once installed, so the part's own bounds line up.
    static Renderer Ghost(Transform socket, GameObject part)
    {
        var own = LocalBounds(part.transform, part);
        var box = Box(socket, part.name + " Ghost", own.center, own.size, GhostMaterial());
        var r = box.GetComponent<Renderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.enabled = false;
        // A socket on another part (the GPU's ports): the ghost goes under that part's own socket at
        // the same pose, so it is not part of the GPU (its tint, bounds and the board's grip check).
        var host = socket.GetComponentInParent<PCPart>();
        if (host != null && host.sockets.Length > 0)
        {
            box.transform.SetParent(host.transform, true);
            Vector3 position = box.transform.localPosition, scale = box.transform.localScale;
            Quaternion rotation = box.transform.localRotation;
            box.transform.SetParent(host.sockets[0], false);
            box.transform.localPosition = position;
            box.transform.localRotation = rotation;
            box.transform.localScale = scale;
        }
        return r;
    }

    // One ghost at the part's first socket, lit for all of them (the cooler's quarter turns, a plug
    // either way up).
    static void GhostSlots(PCPart part)
    {
        var ghost = Ghost(part.sockets[0], part.gameObject);
        part.socketIndicators = System.Array.ConvertAll(part.sockets, s => ghost);
        part.ghostIndicators = true;
    }

    static Material GhostMaterial()
    {
        var m = Mat("Slot Ghost", new Color(0.1f, 0.8f, 0.8f, 0.35f));
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject Cylinder(Transform parent, string name, Vector3 position, Vector3 size, Material material)
    {
        var c = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Object.DestroyImmediate(c.GetComponent<Collider>());
        c.name = name;
        c.transform.SetParent(parent, false);
        c.transform.localPosition = position;
        c.transform.localRotation = Quaternion.Euler(90, 0, 0);
        c.transform.localScale = size;
        c.GetComponent<Renderer>().sharedMaterial = material;
        return c;
    }

    // Renders a part on its own and saves it as the info panel's picture.
    static Texture2D RenderPreview(GameObject part)
    {
        const int layer = 31, size = 256;
        EnsureFolder(PreviewFolder);
        string path = $"{PreviewFolder}/{part.name.Replace(' ', '_')}.png";
        var clone = Object.Instantiate(part);
        clone.transform.SetPositionAndRotation(new Vector3(0, -500, 0), Quaternion.Euler(-35, 30, 0) * part.transform.rotation);
        clone.transform.localScale = part.transform.lossyScale;
        foreach (var t in clone.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        var bounds = RendererBounds(clone);
        var camGo = new GameObject("Preview Camera");
        var lightGo = new GameObject("Preview Light");
        var rt = new RenderTexture(size, size, 24);
        try
        {
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.cullingMask = 1 << layer;
            light.intensity = 1.3f;
            lightGo.transform.rotation = Quaternion.Euler(50, -30, 0);
            var cam = camGo.AddComponent<Camera>();
            cam.cullingMask = 1 << layer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.1f, 0.11f, 0.13f, 1);
            cam.fieldOfView = 30;
            float radius = bounds.extents.magnitude;
            cam.nearClipPlane = radius * 0.05f;
            cam.farClipPlane = radius * 10f;
            camGo.transform.position = bounds.center + new Vector3(0, 0, -1) * radius / Mathf.Sin(15 * Mathf.Deg2Rad);
            camGo.transform.LookAt(bounds.center);
            cam.targetTexture = rt;
            cam.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
        finally
        {
            Object.DestroyImmediate(clone);
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(lightGo);
            rt.Release();
            Object.DestroyImmediate(rt);
        }
        AssetDatabase.ImportAsset(path);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ---------- panels ----------

    static InfoPanel BuildInfoPanel(Transform root, Vector3 center, float width, float yaw)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ComponentPanelPath);
        if (prefab == null) throw new System.Exception("ComponentUI_Sample prefab not found.");
        var panel = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
        panel.name = "Info Panel";
        FitCanvas(panel, root.TransformPoint(center), width, yaw);
        var info = panel.AddComponent<InfoPanel>();
        info.content = panel.transform.Find("Canvas").gameObject;
        info.title = FindText(panel, "Canvas/Panel/NamePanel/Text (TMP)");
        info.specs = FindText(panel, "Canvas/Panel/SpecsPanel/Specs");
        info.functions = FindText(panel, "Canvas/Panel/FunctionsPanel/Scroll View/Viewport/Content/Uses");
        info.connections = FindText(panel, "Canvas/Panel/ConnectionsPanel/Scroll View/Viewport/Content/Connections");
        if (info.specs != null)
        {
            // Long spec sheets shrink to fit the specs box instead of spilling into Functions.
            info.specs.enableAutoSizing = true;
            info.specs.fontSizeMax = 36;
            info.specs.fontSizeMin = 24;
            info.specs.alignment = TextAlignmentOptions.TopLeft;
            // Fill the whole SPECS box (the sample's text rect is only 200 x 50).
            var specsRect = (RectTransform)info.specs.transform;
            specsRect.anchoredPosition = new Vector2(0, -35);
            specsRect.sizeDelta = new Vector2(820, 310);
            info.specs.overflowMode = TextOverflowModes.Truncate;
        }
        info.image = panel.transform.Find("Canvas/Panel/Panel/RawImage")?.GetComponent<RawImage>();
        info.backButton = panel.transform.Find("Canvas/Button")?.GetComponent<Button>();
        return info;
    }

    static HintPanel BuildHintPanel(Transform root)
    {
        var go = new GameObject("Hint Panel");
        go.transform.SetParent(root, false);
        var canvas = WorldCanvas(go.transform, "Canvas", new Vector2(320, 70), 0.0008f);
        canvas.transform.localPosition = Vector3.zero;
        var bg = Panel(canvas.transform, "Background", PanelColor);
        var text = Text(canvas.transform, "Label", "", 20, TextAlignmentOptions.Center, 10);
        var hint = go.AddComponent<HintPanel>();
        hint.content = canvas.gameObject;
        hint.background = bg;
        hint.label = text;
        return hint;
    }

    static InventoryPanel BuildInventory(Transform root, PCBuildController controller, List<PCPart> parts)
    {
        // Rows: the parts, then the stage's steps that are not parts (power on, OS install).
        var steps = controller.StepNames;
        int rowCount = parts.Count + steps.Length;
        float rowHeight = 44, top = 70;
        float height = top + rowCount * (rowHeight + 6) + 100;
        var canvas = WorldCanvas(root, "Inventory", new Vector2(300, height), 0.0011f);
        canvas.transform.localPosition = new Vector3(-0.58f, 0.34f, -0.06f);
        canvas.transform.localRotation = Quaternion.Euler(0, -30, 0);
        Panel(canvas.transform, "Background", PanelColor);
        var title = Text(canvas.transform, "Title", "<b>INVENTORY</b>", 26, TextAlignmentOptions.Top, 14);
        var timer = Text(canvas.transform, "Timer", "", 18, TextAlignmentOptions.TopRight, 16);
        timer.color = new Color(0.62f, 0.91f, 0.91f);

        var inventory = canvas.gameObject.AddComponent<InventoryPanel>();
        inventory.controller = controller;
        inventory.timer = timer;
        inventory.parts = parts.ToArray();
        inventory.rows = new Button[rowCount];
        inventory.rowLabels = new TMP_Text[rowCount];
        for (int i = 0; i < rowCount; i++)
        {
            string label = i < parts.Count ? parts[i].partName : steps[i - parts.Count];
            var row = UIButton(canvas.transform, $"Row {label}", new Vector2(260, rowHeight),
                new Vector2(0, height / 2 - top - i * (rowHeight + 6) - rowHeight / 2), label, 22, TextAlignmentOptions.Left);
            if (i >= parts.Count) row.transition = Selectable.Transition.None;   // a step: nothing to show
            inventory.rows[i] = row;
            inventory.rowLabels[i] = row.GetComponentInChildren<TMP_Text>();
        }
        var footer = Text(canvas.transform, "Footer", "", 18, TextAlignmentOptions.Center, 0);
        var footerRect = (RectTransform)footer.transform;
        footerRect.anchorMin = footerRect.anchorMax = new Vector2(0.5f, 0);
        footerRect.sizeDelta = new Vector2(280, 30);
        footerRect.anchoredPosition = new Vector2(0, 75);
        inventory.footer = footer;
        inventory.resetButton = UIButton(canvas.transform, "Reset", new Vector2(128, 40), new Vector2(-62, -height / 2 + 32), "Reset build", 20, TextAlignmentOptions.Center);
        inventory.menuButton = UIButton(canvas.transform, "Menu", new Vector2(110, 40), new Vector2(68, -height / 2 + 32), "Menu", 20, TextAlignmentOptions.Center);
        AddCanvasInteraction(canvas.gameObject);
        return inventory;
    }

    // The guide panel: the guide (the next step) and the item catalogue, switched with the tabs at
    // the top. Floats where the settings panel was (Guide on the settings panel opens it).
    static PhoneGuide BuildGuidePanel(Transform root)
    {
        var go = new GameObject("Guide Panel");
        go.transform.SetParent(root, false);
        go.transform.localPosition = new Vector3(0, 0.45f, -0.3f);
        var canvas = WorldCanvas(go.transform, "Canvas", new Vector2(460, 760), 0.0009f);
        Panel(canvas.transform, "Background", new Color(0.03f, 0.05f, 0.07f, 0.92f));
        var panel = go.AddComponent<GuidePanel>();
        panel.content = canvas.gameObject;
        panel.guideTab = UIButton(canvas.transform, "Tab Guide", new Vector2(190, 52), Vector2.zero, "Guide", 22, TextAlignmentOptions.Center);
        AnchorTopCentre(panel.guideTab.transform, -105, 18);
        panel.catalogueTab = UIButton(canvas.transform, "Tab Catalogue", new Vector2(190, 52), Vector2.zero, "Catalogue", 22, TextAlignmentOptions.Center);
        AnchorTopCentre(panel.catalogueTab.transform, 105, 18);
        const float top = 84, bottom = 96;

        // Guide.
        var guide = Page(canvas.transform, "Guide", bottom, top);
        panel.guidePage = guide.gameObject;
        var phone = go.AddComponent<PhoneGuide>();
        Text(guide, "Heading", "Next step", 30, TextAlignmentOptions.Top, 18);
        var bubble = Panel(guide, "Bubble", new Color(0.1f, 0.55f, 0.55f, 0.9f));
        var bubbleRect = (RectTransform)bubble.transform;
        bubbleRect.offsetMin = new Vector2(24, 12);
        bubbleRect.offsetMax = new Vector2(-24, -66);
        phone.message = Text(bubble.transform, "Message", "", 26, TextAlignmentOptions.TopLeft, 18);

        // Item catalogue.
        var catalogue = Page(canvas.transform, "Catalogue", bottom, top);
        panel.cataloguePage = catalogue.gameObject;
        panel.itemTitle = Text(catalogue, "Title", "", 28, TextAlignmentOptions.Center, 0);
        AnchorTop(panel.itemTitle.transform, 8, 36, 24);
        var imageGo = new GameObject("Image", typeof(RectTransform), typeof(RawImage));
        imageGo.transform.SetParent(catalogue, false);
        var imageRect = (RectTransform)imageGo.transform;
        imageRect.anchorMin = imageRect.anchorMax = new Vector2(0.5f, 1);
        imageRect.pivot = new Vector2(0.5f, 1);
        imageRect.sizeDelta = new Vector2(150, 150);
        imageRect.anchoredPosition = new Vector2(0, -50);
        panel.itemImage = imageGo.GetComponent<RawImage>();
        panel.itemBody = Text(catalogue, "Body", "", 20, TextAlignmentOptions.TopLeft, 0);
        var bodyRect = (RectTransform)panel.itemBody.transform;
        bodyRect.offsetMin = new Vector2(30, 64);
        bodyRect.offsetMax = new Vector2(-30, -210);
        panel.itemBody.enableAutoSizing = true;
        panel.itemBody.fontSizeMin = 12;
        panel.itemBody.fontSizeMax = 20;
        panel.previousButton = UIButton(catalogue, "Back", new Vector2(80, 48), Vector2.zero, "<", 28, TextAlignmentOptions.Center);
        AnchorBottom(panel.previousButton.transform, -120, 30);
        panel.nextButton = UIButton(catalogue, "Forward", new Vector2(80, 48), Vector2.zero, ">", 28, TextAlignmentOptions.Center);
        AnchorBottom(panel.nextButton.transform, 120, 30);
        panel.itemPage = Text(catalogue, "Page", "", 22, TextAlignmentOptions.Center, 0);
        AnchorBottom(panel.itemPage.transform, 0, 30);
        ((RectTransform)panel.itemPage.transform).sizeDelta = new Vector2(120, 48);
        catalogue.gameObject.SetActive(false);

        panel.settingsButton = UIButton(canvas.transform, "Settings", new Vector2(136, 52), Vector2.zero, "Settings", 22, TextAlignmentOptions.Center);
        AnchorBottom(panel.settingsButton.transform, -146, 46);
        panel.menuButton = UIButton(canvas.transform, "Main Menu", new Vector2(136, 52), Vector2.zero, "Main menu", 22, TextAlignmentOptions.Center);
        AnchorBottom(panel.menuButton.transform, 0, 46);
        panel.closeButton = UIButton(canvas.transform, "Close", new Vector2(136, 52), Vector2.zero, "Close", 22, TextAlignmentOptions.Center);
        AnchorBottom(panel.closeButton.transform, 146, 46);
        AddCanvasInteraction(canvas.gameObject);
        canvas.gameObject.SetActive(false);
        return phone;
    }

    // A page filling the panel between `top` and `bottom` units from its edges.
    static RectTransform Page(Transform screen, string name, float bottom, float top)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(screen, false);
        var rect = (RectTransform)go.transform;
        Stretch(rect, 0);
        rect.offsetMin = new Vector2(0, bottom);
        rect.offsetMax = new Vector2(0, -top);
        return rect;
    }

    static Slider SettingsSlider(Transform parent, string name, float top)
    {
        var sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        var go = DefaultControls.CreateSlider(new DefaultControls.Resources
        {
            standard = sprite,
            background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd"),
            knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd"),
        });
        go.name = name;
        go.transform.SetParent(parent, false);
        AnchorTop(go.transform, top, 30, 30);
        var fill = go.transform.Find("Fill Area/Fill").GetComponent<Image>();
        fill.color = new Color(0.1f, 0.8f, 0.8f);
        var handle = (RectTransform)go.transform.Find("Handle Slide Area/Handle");
        handle.sizeDelta = new Vector2(34, 0);
        var slider = go.GetComponent<Slider>();
        slider.minValue = 0;
        slider.maxValue = 1;
        slider.value = 1;
        return slider;
    }

    // Stretches across the parent at `top` units from its top edge, `inset` in from each side.
    static void AnchorTop(Transform t, float top, float height, float inset)
    {
        var rect = (RectTransform)t;
        rect.anchorMin = new Vector2(0, 1);
        rect.anchorMax = new Vector2(1, 1);
        rect.pivot = new Vector2(0.5f, 1);
        rect.offsetMin = new Vector2(inset, -top - height);
        rect.offsetMax = new Vector2(-inset, -top);
    }

    // Hangs from the top edge, `x` from the centre, its top `top` units down.
    static void AnchorTopCentre(Transform t, float x, float top)
    {
        var rect = (RectTransform)t;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1);
        rect.pivot = new Vector2(0.5f, 1);
        rect.anchoredPosition = new Vector2(x, -top);
    }

    static void AnchorBottom(Transform t, float x, float y)
    {
        var rect = (RectTransform)t;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0);
        rect.anchoredPosition = new Vector2(x, y);
    }

    // The start menu (it moves in front of the player when shown) and the mode/settings session.
    static void BuildModes(Transform root)
    {
        var stages = root.GetComponentsInChildren<PCBuildController>();
        var session = root.gameObject.AddComponent<GameSession>();
        session.stages = stages;
        stages[0].stageName = "Stage 1, the motherboard.";
        if (stages.Length > 1) stages[1].stageName = "Stage 2, the case.";

        var items = new List<PCPart>();
        foreach (var stage in stages) items.AddRange(stage.parts);
        foreach (var stage in stages) if (stage.tools != null) items.AddRange(stage.tools);
        foreach (var stage in stages) if (stage.alternatives != null) items.AddRange(stage.alternatives);
        var guide = stages[0].phone.GetComponent<GuidePanel>();
        guide.items = items.ToArray();

        var go = new GameObject("Start Menu");
        go.transform.SetParent(root, false);
        go.transform.localPosition = new Vector3(0, 0.45f, -0.3f);
        // Two challenge buttons to a row; the panel grows by a row's height for each row past two.
        int challengeRows = (stages.Length + 1) / 2;
        var canvas = WorldCanvas(go.transform, "Canvas", new Vector2(440, 626 + Mathf.Max(0, challengeRows - 2) * 60), 0.0009f);
        Panel(canvas.transform, "Background", new Color(0.03f, 0.05f, 0.07f, 0.92f));
        AnchorTop(Text(canvas.transform, "Title", "<b>PC BUILDER</b>", 40, TextAlignmentOptions.Center, 0).transform, 22, 48, 0);
        var menu = go.AddComponent<StartMenu>();
        menu.session = session;
        menu.content = canvas.gameObject;
        menu.message = Text(canvas.transform, "Message", "", 20, TextAlignmentOptions.Center, 0);
        AnchorTop(menu.message.transform, 108, 70, 24);
        menu.storyButton = MenuButton(canvas.transform, "Story", "Story", 196);
        // Challenge: one button per stage, two to a row.
        AnchorTop(Text(canvas.transform, "Challenge Label", "Challenge", 22, TextAlignmentOptions.Center, 0).transform, 258, 28, 30);
        menu.challengeButtons = new Button[stages.Length];
        menu.challengeLabels = new TMP_Text[stages.Length];
        for (int i = 0; i < stages.Length; i++)
        {
            var button = UIButton(canvas.transform, $"Challenge {i + 1}", new Vector2(184, 52), Vector2.zero, $"Stage {i + 1}", 24, TextAlignmentOptions.Center);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1);
            // A last button on its own is centred.
            float x = i % 2 == 1 ? 95 : i == stages.Length - 1 ? 0 : -95;
            rect.anchoredPosition = new Vector2(x, -(290 + 26 + (i / 2) * 60));
            menu.challengeButtons[i] = button;
            menu.challengeLabels[i] = button.GetComponentInChildren<TMP_Text>();
        }
        float below = 290 + challengeRows * 60 + 6;
        menu.leisureButton = MenuButton(canvas.transform, "Leisure", "Leisure", below);
        menu.settingsButton = MenuButton(canvas.transform, "Settings", "Settings", below + 66);
        menu.exitButton = UIButton(canvas.transform, "Exit", new Vector2(160, 44), Vector2.zero, "Exit", 22, TextAlignmentOptions.Center);
        AnchorBottom(menu.exitButton.transform, 0, 40);
        AddCanvasInteraction(canvas.gameObject);
        session.menu = menu;
        menu.settings = BuildSettingsPanel(root, menu);
        menu.settings.guide = guide;
        foreach (var stage in stages) if (stage.inventory != null) stage.inventory.settings = menu.settings;
        guide.settings = menu.settings;
        BuildTapping(root, stages);
        BuildTouch(root, stages, menu);
    }

    // Point-and-tap building (TapPlacer) and a floor marker in front of each table that the ray can
    // tap to jump there, facing the work.
    static void BuildTapping(Transform root, PCBuildController[] stages)
    {
        var placer = root.gameObject.AddComponent<TapPlacer>();
        var rig = Object.FindAnyObjectByType<OVRCameraRig>();
        float floor = rig != null ? rig.transform.position.y : root.position.y;
        var stations = new List<TapTarget> { Station(root, root, "Motherboard desk", floor) };
        if (stages.Length > 1) stations.Add(Station(root, stages[1].transform, "Case table", floor));
        placer.stations = stations.ToArray();
    }

    // A see-through disc on the floor where the player stands at a table, with its name above it.
    static TapTarget Station(Transform root, Transform table, string label, float floor)
    {
        Vector3 spot = table.TransformPoint(new Vector3(0, 0, -0.55f));
        Vector3 forward = Vector3.ProjectOnPlane(table.forward, Vector3.up).normalized;
        var target = TapTarget.Create($"Station {label}", root, new Vector3(0, 0.25f, 0), new Vector3(0.5f, 0.5f, 0.5f));
        target.transform.SetPositionAndRotation(new Vector3(spot.x, floor, spot.z), Quaternion.LookRotation(forward, Vector3.up));
        target.station = target.transform;

        var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Object.DestroyImmediate(disc.GetComponent<Collider>());
        disc.name = "Disc";
        disc.transform.SetParent(target.transform, false);
        disc.transform.localPosition = new Vector3(0, 0.003f, 0);
        disc.transform.localScale = new Vector3(0.44f, 0.002f, 0.44f);
        var discRenderer = disc.GetComponent<Renderer>();
        discRenderer.sharedMaterial = GhostMaterial();
        discRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var text = new GameObject("Label").AddComponent<TextMeshPro>();
        text.transform.SetParent(target.transform, false);
        text.transform.localPosition = new Vector3(0, 0.3f, 0);
        text.rectTransform.sizeDelta = new Vector2(1.2f, 0.2f);
        text.text = label;
        text.fontSize = 0.9f;
        text.alignment = TextAlignmentOptions.Center;
        text.color = new Color(0.6f, 1f, 1f);
        target.gameObject.SetActive(true);
        return target;
    }

    // The settings panel: opens in front of the player (left Menu button, or Settings on the start
    // menu). Guide at the top swaps it for the guide panel.
    static SettingsPanel BuildSettingsPanel(Transform root, StartMenu menu)
    {
        var go = new GameObject("Settings Panel");
        go.transform.SetParent(root, false);
        go.transform.localPosition = new Vector3(0, 0.45f, -0.3f);
        var canvas = WorldCanvas(go.transform, "Canvas", new Vector2(460, 760), 0.0009f);
        Panel(canvas.transform, "Background", new Color(0.03f, 0.05f, 0.07f, 0.92f));
        var panel = go.AddComponent<SettingsPanel>();
        panel.content = canvas.gameObject;
        panel.menu = menu;
        AnchorTop(Text(canvas.transform, "Title", "<b>SETTINGS</b>", 34, TextAlignmentOptions.Center, 0).transform, 18, 44, 0);
        panel.guideButton = MenuButton(canvas.transform, "Guide", "Guide", 72);
        AnchorTop(Text(canvas.transform, "Master Label", "Master volume", 22, TextAlignmentOptions.Left, 0).transform, 142, 28, 30);
        panel.masterSlider = SettingsSlider(canvas.transform, "Master Volume", 174);
        AnchorTop(Text(canvas.transform, "Effects Label", "Effects volume", 22, TextAlignmentOptions.Left, 0).transform, 216, 28, 30);
        panel.effectsSlider = SettingsSlider(canvas.transform, "Effects Volume", 248);
        TMP_Text label;
        panel.hintsButton = SettingButton(canvas.transform, "Hints", 302, out label); panel.hintsLabel = label;
        panel.turnButton = SettingButton(canvas.transform, "Turning", 366, out label); panel.turnLabel = label;
        panel.angleButton = SettingButton(canvas.transform, "Snap Angle", 430, out label); panel.angleLabel = label;
        panel.comfortButton = SettingButton(canvas.transform, "Comfort", 494, out label); panel.comfortLabel = label;
        panel.graphicsButton = SettingButton(canvas.transform, "Graphics", 558, out label); panel.graphicsLabel = label;
        panel.menuButton = UIButton(canvas.transform, "Main Menu", new Vector2(190, 52), Vector2.zero, "Main menu", 22, TextAlignmentOptions.Center);
        AnchorBottom(panel.menuButton.transform, -105, 46);
        panel.closeButton = UIButton(canvas.transform, "Close", new Vector2(190, 52), Vector2.zero, "Close", 22, TextAlignmentOptions.Center);
        AnchorBottom(panel.closeButton.transform, 105, 46);
        AddCanvasInteraction(canvas.gameObject);
        canvas.gameObject.SetActive(false);
        return panel;
    }

    // A button whose label shows the setting's value; each press steps to the next value.
    static Button SettingButton(Transform parent, string name, float top, out TMP_Text label)
    {
        var button = UIButton(parent, name, new Vector2(0, 52), Vector2.zero, name, 24, TextAlignmentOptions.Center);
        AnchorTop(button.transform, top, 52, 30);
        label = button.GetComponentInChildren<TMP_Text>();
        return button;
    }

    static Button MenuButton(Transform parent, string name, string label, float top)
    {
        var button = UIButton(parent, name, new Vector2(0, 56), Vector2.zero, label, 24, TextAlignmentOptions.Center);
        AnchorTop(button.transform, top, 56, 30);
        return button;
    }

    static Canvas WorldCanvas(Transform parent, string name, Vector2 size, float scale)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(parent, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var rect = (RectTransform)go.transform;
        rect.sizeDelta = size;
        rect.localScale = Vector3.one * scale;
        return canvas;
    }

    static Image Panel(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Stretch((RectTransform)go.transform, 0);
        var image = go.GetComponent<Image>();
        image.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        image.type = Image.Type.Sliced;
        image.color = color;
        return image;
    }

    static TMP_Text Text(Transform parent, string name, string text, float size, TextAlignmentOptions align, float margin)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        Stretch((RectTransform)go.transform, margin);
        var t = go.GetComponent<TextMeshProUGUI>();
        t.text = text;
        t.fontSize = size;
        t.color = Color.white;
        t.alignment = align;
        t.richText = true;
        t.raycastTarget = false;
        return t;
    }

    static Button UIButton(Transform parent, string name, Vector2 size, Vector2 position, string label, float fontSize, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        var image = go.GetComponent<Image>();
        image.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        image.type = Image.Type.Sliced;
        image.color = ButtonColor;
        var button = go.GetComponent<Button>();
        var colors = button.colors;
        colors.highlightedColor = new Color(0.4f, 1f, 1f, 1f);
        colors.pressedColor = new Color(0.2f, 0.8f, 0.8f, 1f);
        colors.selectedColor = Color.white;
        button.colors = colors;
        Text(go.transform, "Label", label, fontSize, align, 12);
        return button;
    }

    // Lets the panel's buttons be pointed at (ray + trigger) and poked with a finger or controller.
    static void AddCanvasInteraction(GameObject canvas)
    {
        QuickActionsAPI.AddRayCanvasInteraction(canvas);
        QuickActionsAPI.AddPokeCanvasInteraction(canvas);
    }

    static void Stretch(RectTransform rect, float margin)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(margin, margin);
        rect.offsetMax = new Vector2(-margin, -margin);
    }

    // Scales and moves a world-space UI prefab so its visible panel is `width` wide, centred on `center`.
    static void FitCanvas(GameObject panel, Vector3 center, float width, float yaw = 0f)
    {
        var visible = panel.transform.Find("Canvas/Panel") as RectTransform;
        if (visible == null) return;
        panel.transform.localRotation = Quaternion.Euler(0, yaw, 0);
        float current = visible.rect.width * visible.lossyScale.x;
        float target = width * panel.transform.parent.lossyScale.x;
        if (current > 0.0001f) panel.transform.localScale *= target / current;
        panel.transform.position += center - visible.TransformPoint(visible.rect.center);
    }

    static TMP_Text FindText(GameObject panel, string path)
    {
        var t = panel.transform.Find(path);
        var text = t != null ? t.GetComponent<TMP_Text>() : null;
        if (text == null) Debug.LogWarning($"Info panel text not found: {path}");
        return text;
    }
}
