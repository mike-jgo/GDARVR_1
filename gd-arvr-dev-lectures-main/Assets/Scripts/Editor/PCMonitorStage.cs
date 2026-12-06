using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// Stage 3, built by Add PC Bench at the case table: cables and power-on. Once the PSU is in, its
// 24-pin, CPU and GPU power cables lie in the case; our monitor stands behind the case with its
// HDMI cable loose; a power strip feeds the PC's and the monitor's power cords. With everything
// plugged in, the PSU switch and the case's power button start the PC: the fans spin and the
// monitor shows the boot screen (Stage 4, PCOsStage.cs, runs it). Also swaps the office's own monitors for our model.
public static partial class PCBenchSetup
{
    const string RoomObjectsPath = "ROOM/Objects";
    const string RoomMonitorPrefix = "PC Monitor";

    // A plug model (Tools/Blender/pc_part_models.py): its tip front is `tip` in front of the origin
    // (-z), its cable leaves the back `back` behind it (+z).
    struct PlugModel { public string model; public float tip, back; }
    static readonly PlugModel HdmiPlug = new PlugModel { model = "HDMI Plug", tip = 0.028f, back = 0.035f };
    static readonly PlugModel AtxPlug = new PlugModel { model = "ATX Plug", tip = 0.011f, back = 0.03f };
    static readonly PlugModel EightPinPlug = new PlugModel { model = "8-pin Plug", tip = 0.010f, back = 0.029f };
    static readonly PlugModel MainsPlug = new PlugModel { model = "Power Plug", tip = 0.015f, back = 0.033f };

    // Where a plug's origin goes for a port opening at `port`, facing `outward`, with the tip pushed
    // `depth` in (or over the header).
    static Vector3 PlugOrigin(PlugModel plug, Vector3 port, Vector3 outward, float depth) => port + outward * (plug.tip - depth);

    // In the case bench's real-metre space (before the x6 scale), +z away from the player. `pc` is
    // the case model, whose own coordinates are the Blender case's (x, z, y).
    static void BuildStage3(Transform root, float backEdge, float shelfTop, Transform pc, PCBuildController stage1, PCBuildController stage2)
    {
        Vector3 P(float x, float y, float z) => root.InverseTransformPoint(pc.TransformPoint(new Vector3(x, z, y)));
        PCPart Part(PCBuildController stage, string name) => System.Array.Find(stage.parts, p => p.partName == name);
        var stage1Root = stage1.transform;
        var cpuSocket = stage1.parts[0].sockets[0];
        var gpu = Part(stage1, "GPU");
        var board = Part(stage2, "Motherboard");
        var psu = Part(stage2, "PSU");
        var cooler = Part(stage2, "CPU Cooler");
        var caseFan = Part(stage2, "Case Fan");
        var cableMat = Mat("Power Cable", new Color(0.03f, 0.03f, 0.035f));
        var parts = new List<PCPart>();

        // Monitor on the back of the desk, behind the case, screen to the player.
        var monitor = InstantiateModel("Monitor", root);
        monitor.name = "Monitor";
        monitor.transform.localPosition = new Vector3(0, 0, backEdge - 0.14f);
        var monitorBounds = LocalBounds(root, monitor);
        monitor.transform.localPosition += Vector3.up * (-monitorBounds.min.y);
        MonitorColliders(monitor);

        // HDMI: one plug fixed in the monitor's port (Blender x 0.05, y 0.038, z 0.17); the loose one
        // goes into the graphics card's port (Blender x -0.1075, z 0.058, opening towards -x, out of
        // the case's top expansion slot), so its socket rides along with the board.
        var fixedPlug = InstantiateModel(HdmiPlug.model, monitor.transform);
        fixedPlug.name = "HDMI Plug (monitor)";
        fixedPlug.transform.localPosition = PlugOrigin(HdmiPlug, new Vector3(0.05f, 0.17f, 0.038f), Vector3.forward, 0.008f);
        var hdmiSocket = PlugSocket(gpu.transform, "HDMI Socket", PlugOrigin(HdmiPlug, new Vector3(-0.109f, 0.058f, 0f), Vector3.left, 0.008f),
            Quaternion.LookRotation(Vector3.left, Vector3.up));
        var hdmi = PlugPart(root, "HDMI Cable", HdmiPlug, hdmiSocket,
            "HDMI 2.0 cable (1.5 m)", "HDMI 2.0, up to 4K at 60 Hz\n19-pin Type A plugs\n1.5 m",
            "Carries the picture (and sound) from the graphics card to the monitor.",
            "One end is in the monitor's HDMI port; the other plugs into an HDMI port on the graphics card.",
            "Plug the monitor's cable into the graphics card's HDMI port, on the back of the case.",
            new Vector3(0.34f, 0, -0.2f), Quaternion.Euler(0, -90, 0));
        hdmi.needs = new[] { board };
        // A shelf card (Leisure) has its ports in the same places, so the plugs fit it too.
        var cards = stage1.alternatives != null ? System.Array.FindAll(stage1.alternatives, p => p.partName == "GPU") : new PCPart[0];
        foreach (var card in cards)
            AddSocket(hdmi, PlugSocket(card.transform, "HDMI Socket", hdmiSocket.localPosition, hdmiSocket.localRotation));
        // Down behind the monitor, under the screen beside its base, along the case's right side to
        // the front corner: the plug reaches the back panel from there without crossing the case.
        CableLine(root, "Cable Line", FixedEnd(fixedPlug.transform, "Cable End", new Vector3(0, 0, HdmiPlug.back), Vector3.forward),
            hdmi, 0.0055f, Mat("HDMI Cable", new Color(0.03f, 0.03f, 0.035f)), 0.06f,
            new Vector3(0.07f, 0, backEdge - 0.01f), new Vector3(0.17f, 0, backEdge - 0.13f), new Vector3(0.27f, 0, 0.2f), new Vector3(0.27f, 0, -0.2f));

        // Power cables from the PSU's modular sockets (its model's x, y 0.016, z 0.073, facing +z).
        // Once the PSU is in, each drops to the tray and runs along its own lane in the open strip in
        // front of the board (bench z 0 to 0.22, tray top y 0.01), its plug lying at the lane's end;
        // from there it reaches up to its socket, so no cable crosses the board.
        const float Tray = 0.005f;   // route height: the tray top (0.01), less the mat's 5 mm the cable line adds
        var tipLeft = Quaternion.Euler(0, 90, 0);   // plug tip towards -x, cable back towards the PSU

        // 24-pin: the team board's ATX connector (its long side along the bench's z).
        var atxTop = Top(stage1Root, Find(board.gameObject, "Cube/Ports/Cube (1)"));
        var atxSocket = StageSocket(stage1Root, cpuSocket, "24-pin Socket", PlugOrigin(AtxPlug, atxTop, Vector3.up, 0.006f),
            Quaternion.LookRotation(Vector3.up, Vector3.right));
        var atx = PlugPart(root, "24-pin Cable", AtxPlug, atxSocket,
            "24-pin ATX power cable", "24 pins: 3.3 V, 5 V and 12 V\nFixed to the PSU",
            "Powers the motherboard and, through it, the RAM, the SSD and the fans.",
            "From the PSU to the long 24-pin socket on the motherboard's front edge.",
            "Plug the wide 24-pin cable from the PSU into the long socket on the board's front edge, beside the RAM.",
            new Vector3(-0.05f, Tray, 0.045f), tipLeft, Flipped(atxSocket));
        atx.needs = new[] { board };
        // Lane along the board's front edge, ending in front of the RAM.
        CableLine(root, "24-pin Cable Line", FixedEnd(psu.transform, "24-pin Cable End", new Vector3(-0.045f, 0.016f, 0.073f), Vector3.forward),
            atx, 0.012f, cableMat, 0.015f, new Vector3(0.175f, Tray, 0.015f), new Vector3(0f, Tray, 0.015f));

        // CPU 8-pin: our header on the board's top edge (PCBenchBuilder puts it there).
        var eps = stage1Root.Find("EPS Header");
        var epsSocket = StageSocket(stage1Root, cpuSocket, "CPU Power Socket",
            PlugOrigin(EightPinPlug, eps.localPosition + Vector3.up * 0.0118f, Vector3.up, 0.008f), Quaternion.LookRotation(Vector3.up, Vector3.forward));
        var cpuPower = PlugPart(root, "CPU Power Cable", EightPinPlug, epsSocket,
            "8-pin EPS CPU power cable", "8 pins, 12 V\nUp to 235 W\nFixed to the PSU",
            "Feeds the CPU its own 12 V power through the board's voltage regulators.",
            "From the PSU to the 8-pin CPU power header at the top of the motherboard, beside the I/O ports.",
            "Plug an 8-pin cable into the CPU power header at the top corner of the board, near the I/O ports.",
            new Vector3(-0.2f, Tray, 0.02f), Quaternion.identity, Flipped(epsSocket));
        cpuPower.needs = new[] { board };
        // Lane near the case's front, across to the top of the case, then up beside the board's top
        // edge (past the cooler) to the header.
        CableLine(root, "CPU Power Cable Line", FixedEnd(psu.transform, "CPU Power Cable End", new Vector3(0f, 0.016f, 0.073f), Vector3.forward),
            cpuPower, 0.008f, cableMat, 0.015f, new Vector3(0.145f, Tray, 0.12f), new Vector3(-0.2f, Tray, 0.12f), new Vector3(-0.212f, Tray, 0.075f));

        // GPU 8-pin: the socket on the card's top edge (Blender x 0.085, z 0.055), so it rides along.
        var gpuPowerSocket = PlugSocket(gpu.transform, "GPU Power Socket", PlugOrigin(EightPinPlug, new Vector3(0.085f, 0.055f, 0.002f), Vector3.up, 0.003f),
            Quaternion.LookRotation(Vector3.up, Vector3.forward));
        var gpuPower = PlugPart(root, "GPU Power Cable", EightPinPlug, gpuPowerSocket,
            "8-pin PCIe power cable", "6+2 pins, 12 V\nUp to 150 W\nModular",
            "Gives the graphics card the extra power the PCIe slot cannot supply.",
            "From the PSU's modular PCIe socket to the 8-pin socket on the graphics card's top edge.",
            "Plug the other 8-pin cable into the socket on the graphics card's top edge.",
            new Vector3(0.03f, Tray, 0.075f), tipLeft, Flipped(gpuPowerSocket));
        gpuPower.needs = new[] { board };
        foreach (var card in cards)
        {
            var socket = PlugSocket(card.transform, "GPU Power Socket", gpuPowerSocket.localPosition, gpuPowerSocket.localRotation);
            AddSocket(gpuPower, socket);
            AddSocket(gpuPower, Flipped(socket));
        }
        // Lane between the other two, ending under the card's front end.
        CableLine(root, "GPU Power Cable Line", FixedEnd(psu.transform, "GPU Power Cable End", new Vector3(0.022f, 0.016f, 0.073f), Vector3.forward),
            gpuPower, 0.008f, cableMat, 0.015f, new Vector3(0.16f, Tray, 0.045f), new Vector3(0.05f, Tray, 0.045f));

        // Power strip at the back left of the desk; two of its plugs feed the cords (model x 0.06
        // and 0.11, cords up from y 0.074). Its own cord drops behind the desk.
        var strip = InstantiateModel("Power Strip", root);
        strip.name = "Power Strip";
        strip.transform.localPosition = new Vector3(-0.33f, 0, 0.32f);
        var stripBox = strip.AddComponent<BoxCollider>();
        stripBox.center = new Vector3(-0.01f, 0.019f, 0);
        stripBox.size = new Vector3(0.32f, 0.038f, 0.055f);
        var wall = new GameObject("Wall Socket").transform;
        wall.SetParent(root, false);
        wall.localPosition = new Vector3(-0.5f, -0.3f, backEdge - 0.005f);
        wall.localRotation = Quaternion.LookRotation(Vector3.up);
        StaticCable(root, "Strip Cord Line", FixedEnd(strip.transform, "Strip Cord End", new Vector3(-0.17f, 0.012f, 0), Vector3.left),
            wall, 0.007f, cableMat, new Vector3(-0.5f, 0, backEdge - 0.02f));

        // PC power cord: into the PSU's inlet (its model's x 0.045, y 0.006, z -0.07, facing -z), out
        // through the back panel.
        var inletSocket = PlugSocket(psu.transform, "PSU Inlet Socket", PlugOrigin(MainsPlug, new Vector3(0.045f, 0.006f, -0.07f), Vector3.back, 0.002f),
            Quaternion.LookRotation(Vector3.back, Vector3.up));
        var pcCord = PlugPart(root, "PC Power Cord", MainsPlug, inletSocket,
            "IEC C13 power cord (1.8 m)", "IEC C13 to wall plug\n250 V, 10 A\n1.8 m",
            "Brings mains power from the wall to the PSU.",
            "From the power strip to the AC inlet on the back of the PSU.",
            "Plug the PC's power cord into the PSU's socket on the back of the case.",
            new Vector3(0.45f, 0, -0.12f), Quaternion.Euler(0, -90, 0), Flipped(inletSocket));
        pcCord.needs = new[] { psu };
        CableLine(root, "PC Power Cord Line", FixedEnd(strip.transform, "PC Power Cord End", new Vector3(0.11f, 0.074f, 0), Vector3.up),
            pcCord, 0.007f, cableMat, 0.06f,
            new Vector3(-0.15f, 0, 0.28f), new Vector3(0.24f, 0, 0.28f), new Vector3(0.31f, 0, 0.26f), new Vector3(0.31f, 0, 0.15f), new Vector3(0.31f, 0, -0.2f));

        // Monitor power cord: into the monitor's AC port (Blender x -0.09, y 0.038, z 0.17).
        var monitorInlet = PlugSocket(monitor.transform, "Monitor Power Socket", PlugOrigin(MainsPlug, new Vector3(-0.09f, 0.17f, 0.038f), Vector3.forward, 0.002f),
            Quaternion.LookRotation(Vector3.forward, Vector3.up));
        var monitorCord = PlugPart(root, "Monitor Power Cord", MainsPlug, monitorInlet,
            "IEC C13 power cord (1.5 m)", "IEC C13 to wall plug\n250 V, 10 A\n1.5 m",
            "Powers the monitor.",
            "From the power strip to the AC port on the back of the monitor.",
            "Plug the monitor's power cord into the AC port on the back of the monitor, beside the HDMI cable.",
            new Vector3(-0.38f, -MatTop, 0.45f), Quaternion.Euler(0, 180, 0), Flipped(monitorInlet));
        CableLine(root, "Monitor Power Cord Line", FixedEnd(strip.transform, "Monitor Power Cord End", new Vector3(0.06f, 0.074f, 0), Vector3.up),
            monitorCord, 0.007f, cableMat, 0.04f, new Vector3(-0.3f, 0, 0.40f));

        parts.AddRange(new[] { atx, cpuPower, gpuPower, hdmi, pcCord, monitorCord });
        foreach (var part in parts)
        {
            part.requires = stage2.parts;
            part.restAreas = new[] { root };
            part.preview = RenderPreview(part.gameObject);
        }

        // Stage 3 controller and the power controls.
        var stage = new GameObject("Stage 3");
        stage.transform.SetParent(root, false);
        var controller = stage.AddComponent<PCBuildController>();
        controller.parts = parts.ToArray();
        controller.revealed = new[] { atx, cpuPower, gpuPower };
        controller.revealWith = psu;
        controller.previousStage = stage2;
        stage2.nextStage = controller;
        controller.infoPanel = stage2.infoPanel;
        controller.hintPanel = stage2.hintPanel;
        controller.phone = stage1.phone;
        controller.stageName = "Stage 3, cables and power.";
        controller.completeMessage = "The PC is on! Next up: installing the operating system.";

        var power = stage.AddComponent<PCPower>();
        controller.power = power;
        power.stage = controller;
        power.psu = psu;
        power.hintPanel = stage2.hintPanel;
        power.psuSwitch = Child(psu.transform, "Switch");
        power.powerButton = Child(pc, "Power Button");
        power.powerLed = Child(pc, "Power LED").GetComponent<Renderer>();
        var ledOn = Mat("Power LED On", new Color(0.1f, 0.8f, 1f));
        ledOn.EnableKeyword("_EMISSION");
        ledOn.SetColor("_EmissionColor", new Color(0.1f, 0.8f, 1f) * 3f);
        ledOn.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        power.ledOn = ledOn;
        var fans = new List<Transform>();
        foreach (var owner in new[] { psu, cooler, caseFan, gpu })
            foreach (var t in owner.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("Rotor")) fans.Add(t);
        power.fans = fans.ToArray();
        // Invisible round buttons over the PSU's rocker (its model's x 0.045, y -0.024, z -0.068,
        // facing -z) and the case's power button (top panel, facing up).
        power.switchButton = HitButton(psu.transform, "PSU Switch Button", new Vector3(0.045f, -0.024f, -0.075f), Quaternion.LookRotation(Vector3.forward, Vector3.up), 0.024f);
        Vector3 buttonAt = power.powerButton.parent.InverseTransformPoint(power.powerButton.position);
        power.powerButtonUI = HitButton(power.powerButton.parent, "Power Button Hit", buttonAt + Vector3.up * 0.003f, Quaternion.LookRotation(Vector3.down, Vector3.forward), 0.03f);
        controller.inventory = CaseTableInventory(root, controller, parts, stage2.inventory);
        BuildStage4(root, shelfTop, backEdge - 0.01f, pc, monitor.transform, controller, power);
    }

    // A later stage's checklist in the Stage 2 list's place (only the current stage's one shows), its
    // bottom edge level with that one's.
    static InventoryPanel CaseTableInventory(Transform root, PCBuildController controller, List<PCPart> parts, InventoryPanel stage2List)
    {
        var inventory = BuildInventory(root, controller, parts);
        var spot = stage2List.transform;
        float BottomOffset(Transform t) => ((RectTransform)t).sizeDelta.y / 2 * t.localScale.y;
        inventory.transform.localRotation = spot.localRotation;
        inventory.transform.localPosition = spot.localPosition + Vector3.up * (BottomOffset(inventory.transform) - BottomOffset(spot));
        inventory.sharesSpot = true;
        inventory.gameObject.SetActive(false);
        return inventory;
    }

    // A plug socket under `parent` (a part that carries it along).
    static Transform PlugSocket(Transform parent, string name, Vector3 position, Quaternion rotation)
    {
        var socket = new GameObject(name).transform;
        socket.SetParent(parent, false);
        socket.localPosition = position;
        socket.localRotation = rotation;
        return socket;
    }

    // Another socket for a plug, lit by the same ghost as its first one.
    static void AddSocket(PCPart part, Transform socket)
    {
        part.sockets = new List<Transform>(part.sockets) { socket }.ToArray();
        part.socketIndicators = new List<Renderer>(part.socketIndicators) { part.socketIndicators[0] }.ToArray();
    }

    // The same socket turned half a turn about the cable, so a plug fits either way up.
    static Transform Flipped(Transform socket)
    {
        var flipped = new GameObject(socket.name + " (flipped)").transform;
        flipped.SetParent(socket.parent, false);
        flipped.localPosition = socket.localPosition;
        flipped.localRotation = socket.localRotation * Quaternion.Euler(0, 0, 180);
        flipped.localScale = socket.localScale;   // a socket on the board is scaled to undo the board's 0.1
        return flipped;
    }

    // A loose plug as a part, with a "Cable End" where its cable leaves the back.
    static PCPart PlugPart(Transform root, string name, PlugModel plug, Transform socket, string fullName, string specs,
        string functions, string connections, string hint, Vector3 rest, Quaternion restRotation, Transform flipped = null)
    {
        var go = NewPart(root, name);
        InstantiateModel(plug.model, go.transform);
        FixedEnd(go.transform, "Cable End", new Vector3(0, 0, plug.back), Vector3.forward);
        var sockets = flipped != null ? new[] { socket, flipped } : new[] { socket };
        var part = Finish(go, sockets, new Renderer[0], 0.03f, 35f, name, fullName, "Cable", specs, functions, connections, hint, rest, restRotation);
        GhostSlots(part);
        return part;
    }

    // A point where a cable leaves something, +z along the cable.
    static Transform FixedEnd(Transform parent, string name, Vector3 position, Vector3 forward)
    {
        var end = new GameObject(name).transform;
        end.SetParent(parent, false);
        end.localPosition = position;
        end.localRotation = Quaternion.LookRotation(forward, Mathf.Abs(forward.y) > 0.9f ? Vector3.forward : Vector3.up);
        return end;
    }

    // The drawn cable from `fixedEnd` through `route` (points on the desk) to the plug part.
    static DisplayCable CableLine(Transform root, string name, Transform fixedEnd, PCPart plug, float width, Material material,
        float sag, params Vector3[] route) =>
        StaticCable(root, name, fixedEnd, plug.transform.Find("Cable End"), width, material, route, sag);

    static DisplayCable StaticCable(Transform root, string name, Transform fixedEnd, Transform plugEnd, float width, Material material,
        params Vector3[] route) => StaticCable(root, name, fixedEnd, plugEnd, width, material, route, 0.06f);

    static DisplayCable StaticCable(Transform root, string name, Transform fixedEnd, Transform plugEnd, float width, Material material,
        Vector3[] route, float sag)
    {
        var line = new GameObject(name);
        line.transform.SetParent(root, false);
        line.AddComponent<MeshFilter>();
        line.AddComponent<MeshRenderer>().sharedMaterial = material;
        var drawn = line.AddComponent<DisplayCable>();
        drawn.radius = width / 2;
        drawn.monitorEnd = fixedEnd;
        drawn.plugEnd = plugEnd;
        drawn.sag = sag;
        drawn.straight = 0.02f;   // short, so a plug in the back panel does not push its cable off the desk
        drawn.route = new Transform[route.Length];
        for (int i = 0; i < route.Length; i++)
        {
            drawn.route[i] = new GameObject($"Route {i + 1}").transform;
            drawn.route[i].SetParent(line.transform, false);
            // Lying on the surface: route y is above the desk; on the mat add its 5 mm, and the radius.
            // Points just past the mat's edge count as on it, so a cable crosses the edge on top of
            // the mat and drops to the desk after it, instead of cutting into the step.
            const float edge = 0.015f;
            bool onMat = Mathf.Abs(route[i].x) < CaseMatWidth / 2 + edge && Mathf.Abs(route[i].z) < CaseMatDepth / 2 + edge;
            drawn.route[i].localPosition = route[i] + Vector3.up * ((onMat ? MatTop : 0f) + width / 2);
        }
        return drawn;
    }

    static Transform Child(Transform t, string name)
    {
        foreach (var c in t.GetComponentsInChildren<Transform>(true))
            if (c.name == name) return c;
        throw new System.Exception($"'{name}' not found under {t.name}. Run Build Part Models first.");
    }

    // An invisible round button `size` metres across, facing along `rotation`'s forward, that can be
    // poked or pointed at; it shows a teal disc while hovered.
    static Button HitButton(Transform parent, string name, Vector3 position, Quaternion rotation, float size)
    {
        var canvas = WorldCanvas(parent, name, new Vector2(100, 100), size / 100f);
        canvas.transform.localPosition = position;
        canvas.transform.localRotation = rotation;
        var go = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(canvas.transform, false);
        Stretch((RectTransform)go.transform, 0);
        var image = go.GetComponent<Image>();
        image.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
        var button = go.GetComponent<Button>();
        var colors = button.colors;
        colors.normalColor = new Color(1, 1, 1, 0);
        colors.highlightedColor = new Color(0.1f, 0.8f, 0.8f, 0.45f);
        colors.pressedColor = new Color(0.25f, 0.95f, 0.4f, 0.7f);
        colors.selectedColor = new Color(1, 1, 1, 0);
        button.colors = colors;
        AddCanvasInteraction(canvas.gameObject);
        return button;
    }

    // Two boxes, the panel and the base, so parts and the player bump into the monitor but can
    // still lie under the screen.
    static void MonitorColliders(GameObject monitor)
    {
        foreach (var (center, size) in new[] { (new Vector3(0, 0.26f, 0.012f), new Vector3(0.54f, 0.32f, 0.05f)),
                                               (new Vector3(0, 0.006f, 0.03f), new Vector3(0.24f, 0.012f, 0.18f)) })
        {
            var box = monitor.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
        }
    }

    // Hides the office's monitors (ROOM/Objects/Display...) and puts one of ours in each spot,
    // facing the Stage 1 bench, screen on.
    static void ReplaceRoomMonitors(Transform bench)
    {
        var objects = GameObject.Find(RoomObjectsPath);
        if (objects == null) return;
        var screenOn = Mat("Monitor Screen On", new Color(0f, 0.45f, 1f));
        screenOn.EnableKeyword("_EMISSION");
        screenOn.SetColor("_EmissionColor", new Color(0f, 0.3f, 0.75f));
        screenOn.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        // Backwards: destroying a child while walking forwards skipped the next one, so a copy
        // of a monitor survived every rebuild.
        for (int i = objects.transform.childCount - 1; i >= 0; i--)
        {
            var old = objects.transform.GetChild(i);
            if (old.name.StartsWith(RoomMonitorPrefix)) Undo.DestroyObjectImmediate(old.gameObject);
        }
        foreach (Transform t in objects.transform)
        {
            if (!t.name.StartsWith("Display")) continue;
            Undo.RecordObject(t.gameObject, "Hide office monitor");
            t.gameObject.SetActive(true);
            var renderers = t.GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length == 0) continue;
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            t.gameObject.SetActive(false);

            Vector3 toBench = bench.position - b.center;
            toBench.y = 0;
            Vector3 facing = ClosestAxis(t, toBench.normalized);
            var monitor = InstantiateModel("Monitor", objects.transform);
            Undo.RegisterCreatedObjectUndo(monitor, "Add office monitor");
            monitor.name = $"{RoomMonitorPrefix} ({t.name})";
            monitor.transform.localScale = Vector3.one * WorldScale / objects.transform.lossyScale.x;
            monitor.transform.SetPositionAndRotation(new Vector3(b.center.x, b.min.y, b.center.z), Quaternion.LookRotation(-facing, Vector3.up));
            MonitorColliders(monitor);
            foreach (var r in monitor.GetComponentsInChildren<Renderer>())
            {
                var materials = r.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i] != null && materials[i].name == "Monitor Screen") materials[i] = screenOn;
                r.sharedMaterials = materials;
            }
        }
    }
}
