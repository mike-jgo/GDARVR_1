using System.Collections.Generic;
using UnityEngine;

// Stage 2 work area, built by Add PC Bench under the PC Build Bench: a second mat on the table
// behind the player with the case lying on its side (open side up, back panel towards the player),
// the Stage 2 parts (PSU, case fan, CPU cooler, thermal paste) and a wall shelf with the
// screwdriver. The finished Stage 1 board is carried here and screwed onto the standoffs.
// Laid out in real metres, then scaled x6 like the Stage 1 bench.
public static partial class PCBenchSetup
{
    const string CaseRootName = "PC Case Bench";
    const string CaseDeskPath = "ROOM/Furniture/Table2 (1)";
    const string StoragePrefabs = "Assets/Imported/TDG Storage Solutions/Prefabs/";
    const float CaseMatWidth = 1.1f, CaseMatDepth = 0.5f;

    // Builds the case area on the table behind the player (after the rig has been placed) and
    // parents it to the Stage 1 bench, so both are saved in one prefab with their links.
    static void AddCaseArea(Transform bench, PCBuildController stage1)
    {
        var rig = Object.FindAnyObjectByType<OVRCameraRig>();
        var desk = GameObject.Find(CaseDeskPath);
        if (desk == null)
        {
            Debug.LogError($"No table for the case bench: '{CaseDeskPath}' not found. Stage 2 was not built.");
            return;
        }
        var deskBounds = DesktopBounds(desk);
        Vector3 toDesk = deskBounds.center - rig.transform.position;
        toDesk.y = 0;
        Vector3 forward = ClosestAxis(desk.transform, toDesk.sqrMagnitude > 0.0001f ? toDesk.normalized : Vector3.forward);
        float halfDepth = Mathf.Abs(forward.x) * deskBounds.extents.x + Mathf.Abs(forward.z) * deskBounds.extents.z;
        Vector3 top = new Vector3(deskBounds.center.x, deskBounds.max.y, deskBounds.center.z);
        Vector3 position = top - forward * Mathf.Max(0f, halfDepth - 0.25f * WorldScale);
        // Distance from the mat centre to the desk's back edge, in real metres.
        float backEdge = (halfDepth + Vector3.Dot(top - position, forward)) / WorldScale;

        var root = new GameObject(CaseRootName);
        root.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up));
        BuildCaseBench(root.transform, backEdge, stage1);
        root.transform.localScale = Vector3.one * WorldScale;
        ClearMat(root.transform, desk, forward, 0.2f, CaseMatWidth / 2 + 0.03f);
        root.transform.SetParent(bench, true);
        Debug.Log($"PC_CASE_BENCH_OK: built on '{desk.name}'");
    }

    static void BuildCaseBench(Transform root, float backEdge, PCBuildController stage1)
    {
        var mat = Box(root, "Work Mat", new Vector3(0, MatTop / 2, 0), new Vector3(CaseMatWidth, MatTop, CaseMatDepth), Mat("Mat", new Color(0.12f, 0.13f, 0.14f)));
        mat.AddComponent<BoxCollider>().sharedMaterial = PartPhysics();

        // The case lies on its right side, open side up, back panel (I/O, PSU and fan screws)
        // towards the player, so the board goes in from above like on the Stage 1 bench.
        var pc = InstantiateModel("Case", root);
        pc.transform.localRotation = Quaternion.Euler(0, 180, 0) * Quaternion.Euler(0, 0, -90);
        PlaceOn(root, pc, new Vector3(0, MatTop, 0));
        // Static colliders on the panels so loose parts rest in and on the case.
        foreach (var r in pc.GetComponentsInChildren<Renderer>())
            if (r.name.StartsWith("Panel")) r.gameObject.AddComponent<BoxCollider>().sharedMaterial = PartPhysics();
        float shelfTop = BuildToolShelf(root, backEdge);
        float wallZ = backEdge - 0.01f;

        // A point given in the Blender case model's coordinates (Tools/Blender/pc_part_models.py:
        // x tray (+) to open side, y front to back, z bottom to top), in bench space.
        Quaternion pcRot = pc.transform.localRotation;
        Vector3 P(float x, float y, float z) => root.InverseTransformPoint(pc.transform.TransformPoint(new Vector3(x, z, y)));
        // Rotations that turn a part's or screw's up axis into the case's directions.
        Quaternion outOfTray = pcRot * Quaternion.Euler(0, 0, 90);    // case -x: up from the tray
        Quaternion outOfBack = pcRot * Quaternion.Euler(90, 0, 0);    // case +y: out of the back panel

        var stage1Root = stage1.transform;
        var assembly = stage1.assembly;
        var board = assembly.board;
        var parts = new List<PCPart>();

        // Motherboard: its bottom on the four standoff tops (case x 0.094), centred at y 0.1145, z 0.035,
        // standing like in a real tower: I/O edge (its -x on the Stage 1 bench) against the back panel,
        // CPU at the top, the graphics card's bracket in the top expansion slot.
        const float boardY = 0.1145f, boardZ = 0.035f;
        var plate = LocalBounds(stage1Root, assembly.outline);
        Vector3 boardOffset = board.transform.localPosition - new Vector3(plate.center.x, plate.min.y, plate.center.z);
        Quaternion boardRot = pcRot * Quaternion.LookRotation(Vector3.up, Vector3.left);   // bench -x -> case back, y -> out of the tray, z -> case top
        var boardSocket = new GameObject("Motherboard Socket").transform;
        boardSocket.SetParent(root, false);
        boardSocket.localRotation = boardRot;
        boardSocket.localPosition = P(0.094f, boardY, boardZ) + boardRot * boardOffset;
        board.sockets = new[] { boardSocket };
        // Where the board goes: a plate the board's size on the tray under the standoff tops, which
        // glows like the other slots while the board is held, and a light band along its I/O edge so
        // it shows which way the board faces. Socket space is the board's own (no rotation on it).
        Vector3 boardPos = board.transform.localPosition;
        var footprint = Box(boardSocket, "Motherboard Footprint", new Vector3(plate.center.x, plate.min.y - 0.0055f, plate.center.z) - boardPos,
            new Vector3(plate.size.x, 0.0005f, plate.size.z), Mat("Board Footprint", new Color(0.2f, 0.22f, 0.25f)));
        var io = LocalBounds(stage1Root, assembly.ports);
        Box(boardSocket, "Motherboard Footprint I/O", new Vector3(plate.min.x + 0.008f, plate.min.y - 0.0052f, io.center.z) - boardPos,
            new Vector3(0.016f, 0.0005f, io.size.z), Mat("Board Footprint IO", new Color(0.72f, 0.74f, 0.78f)));
        // The I/O band is under the case's back edge from above, so the CPU socket is marked too.
        Vector3 cpuAt = stage1Root.InverseTransformPoint(stage1.parts[0].sockets[0].position);
        Box(boardSocket, "Motherboard Footprint CPU", new Vector3(cpuAt.x, plate.min.y - 0.0052f, cpuAt.z) - boardPos,
            new Vector3(0.04f, 0.0005f, 0.04f), Mat("Board Footprint IO", new Color(0.72f, 0.74f, 0.78f)));
        board.socketIndicators = new[] { footprint.GetComponent<Renderer>() };
        board.restAreas = new[] { root };
        float boardThickness = plate.size.y;
        var boardScrews = new List<PCScrew>();
        foreach (var (dy, dz) in new[] { (-0.088f, -0.138f), (0.088f, -0.138f), (-0.088f, 0.138f), (0.088f, 0.138f) })
            boardScrews.Add(Screw(root, board, P(0.094f - boardThickness, boardY + dy, boardZ + dz), outOfTray));
        board.screws = boardScrews.ToArray();
        parts.Add(board);

        // Thermal paste: held nozzle-down just above the CPU; then a dot of paste stays on the CPU.
        var cpu = stage1.parts[0];
        var cpuSocket = cpu.sockets[0];
        var cpuOwn = LocalBounds(cpu.transform, cpu.gameObject);
        Vector3 cpuTop = cpuSocket.localPosition + new Vector3(cpuOwn.center.x, cpuOwn.max.y, cpuOwn.center.z);

        var paste = NewPart(root, "Thermal Paste");
        InstantiateModel("Thermal Paste", paste.transform);
        var pasteOwn = LocalBounds(paste.transform, paste);
        var nozzleDown = Quaternion.Euler(90, 0, 0);
        var pasteSocket = StageSocket(stage1Root, cpuSocket, "Paste Socket",
            cpuTop + Vector3.up * 0.012f - nozzleDown * new Vector3(pasteOwn.center.x, pasteOwn.center.y, pasteOwn.max.z), nozzleDown);
        var blob = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Object.DestroyImmediate(blob.GetComponent<Collider>());
        blob.name = "Thermal Paste Dot";
        blob.transform.SetParent(stage1Root, false);
        blob.transform.localPosition = cpuTop + Vector3.up * 0.0008f;
        blob.transform.localScale = new Vector3(0.012f, 0.003f, 0.012f);
        blob.GetComponent<Renderer>().sharedMaterial = Mat("Thermal Paste Dot", new Color(0.55f, 0.56f, 0.58f));
        blob.transform.SetParent(cpuSocket, true);
        blob.SetActive(false);
        var pastePart = Finish(paste, new[] { pasteSocket }, new Renderer[0], 0.04f, 40f,
            "Thermal Paste", "Polar PX-4 (4 g)", "Polar Cooling",
            "4 g syringe\n8.5 W/mK thermal conductivity\nNon-conductive, does not cure",
            "Fills the tiny gaps between the CPU and the cooler so heat moves into the cooler instead of getting stuck.",
            "A pea-sized dot goes on the middle of the CPU's lid, under the cooler.",
            "Put thermal paste on the CPU: hold the syringe nozzle-down just above the CPU and let go.",
            new Vector3(0.40f, 0, 0.13f), Quaternion.identity);
        pastePart.installedVisual = blob;
        pastePart.ignoreSnapRoll = true;
        pastePart.requires = new[] { board };
        pastePart.needs = new[] { cpu };
        GhostSlots(pastePart);
        parts.Add(pastePart);

        // CPU cooler: flat on the CPU, any of the four quarter turns.
        var cooler = NewPart(root, "CPU Cooler");
        InstantiateModel("CPU Cooler", cooler.transform);
        var coolerOwn = LocalBounds(cooler.transform, cooler);
        var coolerSockets = new Transform[4];
        for (int i = 0; i < 4; i++)
        {
            var q = Quaternion.Euler(0, 90 * i, 0);
            coolerSockets[i] = StageSocket(stage1Root, cpuSocket, $"Cooler Socket {i + 1}",
                cpuTop + Vector3.up * 0.0005f - q * new Vector3(coolerOwn.center.x, coolerOwn.min.y, coolerOwn.center.z), q);
        }
        var coolerPart = Finish(cooler, coolerSockets, new Renderer[0], 0.04f, 30f,
            "CPU Cooler", "Arvex Wisp Stealth", "Arvex",
            "Low-profile down-draft cooler, 76 x 76 mm\n70 mm fan\nFor AX4 CPUs up to 65 W",
            "Pulls heat out of the CPU through its metal fins and blows it away with its fan.",
            "Sits on the CPU with thermal paste between them; its spring screws hold it to the board. The fan plugs into the CPU_FAN header.",
            "Now the CPU cooler: set it flat on the CPU, fan side up.",
            new Vector3(0.40f, 0, -0.07f), Quaternion.identity);
        coolerPart.requires = new[] { pastePart };
        coolerPart.needs = new[] { cpu };
        assembly.mountedParts = new[] { coolerPart };
        GhostSlots(coolerPart);
        parts.Add(coolerPart);

        // PSU: in the bay at the bottom of the case, power socket out through the back panel.
        var psu = NewPart(root, "PSU");
        InstantiateModel("PSU", psu.transform);
        var psuSocket = new GameObject("PSU Socket").transform;
        psuSocket.SetParent(root, false);
        psuSocket.localRotation = pcRot * Quaternion.Euler(180, 0, 0);   // fan towards the case bottom
        psuSocket.localPosition = P(0f, 0.22f - 0.0727f, -0.17f);
        var psuPart = Finish(psu, new[] { psuSocket }, new Renderer[0], 0.06f, 30f,
            "PSU", "Corvan CV650M", "Corvan",
            "650 W, 80 PLUS Bronze\nSemi-modular cables\nATX, 150 x 140 x 86 mm",
            "Turns the wall's AC power into the steady DC voltages every part of the PC needs.",
            "Mounts in the bay at the bottom back of the case. Powers the motherboard (24-pin), CPU (8-pin), graphics card (8-pin) and drives.",
            "Slide the PSU into the bay at the bottom of the case, power socket facing you through the back panel.",
            new Vector3(-0.40f, 0, -0.08f), Quaternion.identity);
        var psuScrews = new List<PCScrew>();
        foreach (var (dx, dz) in new[] { (-0.066f, -0.034f), (0.066f, -0.034f), (-0.066f, 0.034f), (0.066f, 0.034f) })
            psuScrews.Add(Screw(root, psuPart, P(dx, 0.225f, -0.17f + dz), outOfBack));
        psuPart.screws = psuScrews.ToArray();
        GhostSlots(psuPart);
        parts.Add(psuPart);

        // Case fan: behind the honeycomb grille on the back panel, blowing out.
        var fan = NewPart(root, "Case Fan");
        InstantiateModel("Case Fan", fan.transform);
        var fanSocket = new GameObject("Case Fan Socket").transform;
        fanSocket.SetParent(root, false);
        fanSocket.localRotation = pcRot;
        fanSocket.localPosition = P(-0.035f, 0.22f - 0.0125f, 0.145f);
        var fanPart = Finish(fan, new[] { fanSocket }, new Renderer[0], 0.05f, 30f,
            "Case Fan", "Polar F12 PWM", "Polar Cooling",
            "120 mm, up to 1,800 RPM\n4-pin PWM\n25 mm thick",
            "Moves air through the case. At the back it blows the hot air out.",
            "Screws onto the 120 mm mount on the case's back panel and plugs into a SYS_FAN header on the motherboard.",
            "Mount the case fan inside the back panel, against the round honeycomb grille.",
            new Vector3(-0.40f, 0, 0.13f), Quaternion.Euler(90, 0, 0));
        var fanScrews = new List<PCScrew>();
        foreach (var (dx, dz) in new[] { (-0.0525f, -0.0525f), (0.0525f, -0.0525f), (-0.0525f, 0.0525f), (0.0525f, 0.0525f) })
            fanScrews.Add(Screw(root, fanPart, P(-0.035f + dx, 0.225f, 0.145f + dz), outOfBack));
        fanPart.screws = fanScrews.ToArray();
        GhostSlots(fanPart);
        parts.Add(fanPart);

        // Screwdriver: on the shelf. Its tip is the model's +z end.
        var driver = NewPart(root, "Screwdriver");
        InstantiateModel("Screwdriver", driver.transform);
        var driverOwn = LocalBounds(driver.transform, driver);
        var tip = new GameObject("Tip").transform;
        tip.SetParent(driver.transform, false);
        tip.localPosition = new Vector3(driverOwn.center.x, driverOwn.center.y, driverOwn.max.z);
        var driverPart = Finish(driver, new Transform[0], new Renderer[0], 0f, 0f,
            "Screwdriver", "Phillips #2 screwdriver", "Tool",
            "Phillips #2 magnetic tip\n22 cm long",
            "Drives the screws that hold the motherboard, power supply and fans in the case.",
            "Fits the Phillips screws used in PC cases (6-32 and M3).",
            "", new Vector3(0.12f, shelfTop - MatTop, wallZ - 0.09f), Quaternion.Euler(0, 90, 0));
        driverPart.isTool = true;
        var screwdriver = driver.AddComponent<Screwdriver>();
        screwdriver.part = driverPart;
        screwdriver.tip = tip;
        screwdriver.caseModel = pc.transform;
        screwdriver.ignore = new Collider[] { board.GetComponent<BoxCollider>() };

        foreach (var part in new[] { pastePart, coolerPart, psuPart, fanPart, driverPart }) part.preview = RenderPreview(part.gameObject);

        // Stage 2 controller and panels.
        var controller = root.gameObject.AddComponent<PCBuildController>();
        controller.parts = parts.ToArray();
        controller.tools = new[] { driverPart };
        controller.screwdriver = screwdriver;
        controller.previousStage = stage1;
        controller.completeMessage = "The case is built! Board, cooler, power supply and fan are in and screwed down. Next up: cables and powering it on.";
        stage1.nextStage = controller;
        controller.infoPanel = BuildInfoPanel(root, new Vector3(0.62f, 0.42f, 0.02f), 0.38f, 30f);
        controller.hintPanel = BuildHintPanel(root);
        var listed = new List<PCPart>(parts) { driverPart };
        controller.inventory = BuildInventory(root, controller, listed);
        controller.inventory.transform.localPosition = new Vector3(-0.66f, 0.36f, -0.02f);
        controller.inventory.transform.localRotation = Quaternion.Euler(0, -30, 0);
        controller.inventory.sharesSpot = true;   // Stages 3 and 4 put theirs in the same place
        controller.phone = stage1.phone;   // one phone for both stages
        BuildStage3(root, backEdge, shelfTop, pc.transform, stage1, controller);
    }

    // A socket under the Stage 1 CPU socket, so it rides along when the board is carried.
    static Transform StageSocket(Transform stage1Root, Transform cpuSocket, string name, Vector3 position, Quaternion rotation)
    {
        var socket = new GameObject(name).transform;
        socket.SetParent(stage1Root, false);
        socket.localPosition = position;
        socket.localRotation = rotation;
        socket.SetParent(cpuSocket, true);
        return socket;
    }

    // A screw whose head sits on `position` when driven, its up axis along `rotation`.
    static PCScrew Screw(Transform root, PCPart owner, Vector3 position, Quaternion rotation)
    {
        var go = new GameObject($"{owner.partName} Screw");
        go.transform.SetParent(root, false);
        go.transform.localPosition = position;
        go.transform.localRotation = rotation;
        var model = InstantiateModel("Screw", go.transform);
        model.SetActive(false);
        var screw = go.AddComponent<PCScrew>();
        screw.owner = owner;
        screw.model = model;
        return screw;
    }

    // Two wall rails standing on the back of the desk, a shelf across them above the monitor,
    // and two brackets under it. Tools rest on the shelf. Returns the shelf's top.
    static float BuildToolShelf(Transform root, float backEdge)
    {
        var shelfRoot = new GameObject("Tool Shelf").transform;
        shelfRoot.SetParent(root, false);
        const float shelfHeight = 0.52f, shelfDepth = 0.18f, shelfWidth = 0.7f, railX = 0.28f;
        float wallZ = backEdge - 0.01f;

        for (int i = 0; i < 2; i++)
        {
            float x = i == 0 ? -railX : railX;
            var rail = Storage("Wall Rack Rail", shelfRoot, $"Rail {i + 1}");
            FitAxis(root, rail, 1, 0.7f);
            PlaceAt(root, rail, new Vector3(x, MatTop, wallZ), new Vector3(0.5f, 0, 1));

            var bracket = Storage("Wall Rack Support", shelfRoot, $"Bracket {i + 1}");
            bracket.transform.localRotation = Quaternion.Euler(0, 90, 0);
            FitAxis(root, bracket, 2, shelfDepth * 0.9f);
            PlaceAt(root, bracket, new Vector3(x, shelfHeight, wallZ), new Vector3(0.5f, 1, 1));
        }

        var shelf = Storage("Wall Rack Shelf", shelfRoot, "Shelf");
        shelf.transform.localRotation = Quaternion.Euler(0, 90, 0);
        var b = LocalBounds(root, shelf);
        shelf.transform.localScale = Vector3.Scale(shelf.transform.localScale,
            new Vector3(shelfDepth / b.size.z, 0.6f, shelfWidth / b.size.x));
        PlaceAt(root, shelf, new Vector3(0, shelfHeight, wallZ), new Vector3(0.5f, 0, 1));
        var collider = shelf.AddComponent<BoxCollider>();
        collider.sharedMaterial = PartPhysics();

        // The storage pack's materials use a built-in shader (magenta in URP), so use our own.
        var frame = Mat("Shelf Frame", new Color(0.18f, 0.19f, 0.21f));
        var board = Mat("Shelf Board", new Color(0.45f, 0.47f, 0.5f));
        foreach (var r in shelfRoot.GetComponentsInChildren<Renderer>())
        {
            var materials = r.sharedMaterials;
            for (int i = 0; i < materials.Length; i++) materials[i] = r.transform.IsChildOf(shelf.transform) ? board : frame;
            r.sharedMaterials = materials;
        }
        return LocalBounds(root, shelf).max.y;
    }

    static GameObject Storage(string prefab, Transform parent, string name)
    {
        var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(StoragePrefabs + prefab + ".prefab");
        if (asset == null) throw new System.Exception($"Prefab not found: {StoragePrefabs}{prefab}.prefab");
        var go = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(asset, parent);
        go.name = name;
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        return go;
    }

    // Scales a model evenly so its size along `axis` (0 x, 1 y, 2 z, in `space`) is `size` metres.
    static void FitAxis(Transform space, GameObject go, int axis, float size)
    {
        var b = LocalBounds(space, go);
        if (b.size[axis] > 0.0001f) go.transform.localScale *= size / b.size[axis];
    }

    // Moves a model so its bottom centre is at `point`.
    static void PlaceOn(Transform space, GameObject go, Vector3 point) => PlaceAt(space, go, point, new Vector3(0.5f, 0, 0.5f));

    // Moves a model so the point of its bounds at `pivot` (0..1 per axis) lands on `point`.
    static void PlaceAt(Transform space, GameObject go, Vector3 point, Vector3 pivot)
    {
        var b = LocalBounds(space, go);
        var at = b.min + Vector3.Scale(b.size, pivot);
        go.transform.localPosition += point - at;
    }
}
