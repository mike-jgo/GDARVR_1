using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Stage 5, built after Stage 4: servicing the finished PC (PCService). A cleaning cloth and a new SSD
// on the tool shelf (shown only while the jobs need them), a spot on the case mat where parts taken
// off the board are laid, a status window on the monitor's desktop, and the stage's checklist.
public static partial class PCBenchSetup
{
    static void BuildStage5(Transform root, float shelfTop, float wallZ, PCBuildController stage4, OsInstaller os)
    {
        var stage1 = os.hardware;
        var stage2 = stage1.nextStage;
        var stage3 = stage4.previousStage;
        var power = stage3.power;
        PCPart Cable(string name) => System.Array.Find(stage3.parts, p => p.partName == name);
        PCPart Stage2(string name) => System.Array.Find(stage2.parts, p => p.partName == name);

        // Cleaning cloth: on the shelf, right of the screwdriver.
        var clothGo = NewPart(root, "Cleaning Cloth");
        InstantiateModel("Cleaning Cloth", clothGo.transform);
        var clothPart = Finish(clothGo, new Transform[0], new Renderer[0], 0f, 0f,
            "Cleaning Cloth", "Lint-free cleaning cloth", "Tool",
            "Microfibre, lint-free\n9 x 7 cm, folded",
            "Wipes old thermal paste off the CPU and the cooler before new paste goes on.",
            "Use it with the cooler off. Wipe until the CPU's lid is clean.",
            "", new Vector3(0.25f, shelfTop - MatTop, wallZ - 0.09f), Quaternion.Euler(0, 90, 0));
        clothPart.isTool = true;
        clothPart.restAreas = new[] { root };
        var cloth = clothGo.AddComponent<CleaningCloth>();
        cloth.part = clothPart;
        cloth.paste = Stage2("Thermal Paste");
        cloth.cooler = Stage2("CPU Cooler");
        clothPart.preview = RenderPreview(clothGo);
        clothGo.SetActive(false);

        // The new SSD: the build's SSD model and slot, on the shelf left of the USB stick.
        var ssd = System.Array.Find(stage1.parts, p => p.partName == "SSD");
        var spareGo = NewPart(root, "SSD (new)");
        InstantiateModel("SSD", spareGo.transform);
        var spare = Finish(spareGo, ssd.sockets, ssd.socketIndicators, ssd.snapDistance, ssd.snapAngle,
            "SSD", ssd.fullName, ssd.company, ssd.specs, ssd.functions, ssd.connections,
            "", new Vector3(-0.25f, shelfTop - MatTop, wallZ - 0.09f), Quaternion.Euler(0, 90, 0));
        spare.isAlternative = true;
        spare.restAreas = new[] { root };
        spare.preview = ssd.preview;
        spareGo.SetActive(false);
        stage1.alternatives = new List<PCPart>(stage1.alternatives ?? new PCPart[0]) { spare }.ToArray();

        // Parts taken off the board may lie on the case mat too.
        foreach (var part in stage1.alternatives)
            if (part != spare) part.restAreas = new List<Transform>(part.restAreas ?? new Transform[0]) { root }.ToArray();
        foreach (var part in stage1.parts)
            part.restAreas = new List<Transform>(part.restAreas ?? new Transform[0]) { root }.ToArray();

        // Where they are laid: the mat's left end, where the PSU and fan were.
        var tray = new GameObject("Service Tray").transform;
        tray.SetParent(root, false);
        tray.localPosition = new Vector3(-0.42f, MatTop, 0);

        var stage = new GameObject("Stage 5");
        stage.transform.SetParent(root, false);
        var controller = stage.AddComponent<PCBuildController>();
        controller.parts = new PCPart[0];
        controller.tools = new[] { clothPart };
        controller.previousStage = stage4;
        stage4.nextStage = controller;
        controller.infoPanel = stage4.infoPanel;
        controller.hintPanel = stage4.hintPanel;
        controller.phone = stage4.phone;
        controller.stageName = "Stage 5, servicing.";
        controller.completeMessage = "All three jobs done: the PC starts, stays cool and has a healthy drive. Well done!";

        var service = stage.AddComponent<PCService>();
        controller.service = service;
        power.service = service;
        service.stage = controller;
        service.hardware = stage1;
        service.power = power;
        service.os = os;
        service.assembly = stage1.assembly;
        service.atx = Cable("24-pin Cable");
        service.cpuPower = Cable("CPU Power Cable");
        service.gpuPower = Cable("GPU Power Cable");
        service.hdmi = Cable("HDMI Cable");
        service.pcCord = Cable("PC Power Cord");
        service.monitorCord = Cable("Monitor Power Cord");
        service.paste = cloth.paste;
        service.cooler = cloth.cooler;
        service.cloth = cloth;
        service.spareSsd = spare;
        var inside = new List<PCPart>(stage1.parts);
        inside.AddRange(stage1.alternatives);
        inside.AddRange(stage2.parts);
        inside.AddRange(new[] { service.atx, service.cpuPower, service.gpuPower });
        service.inside = inside.ToArray();
        service.tray = tray;
        service.traySpots = new[] { new Vector3(0, 0, -0.17f), new Vector3(0, 0, -0.06f), new Vector3(0, 0, 0.05f), new Vector3(0, 0, 0.16f) };

        // The desktop's status window: CPU temperature and drive health, top left.
        var window = new GameObject("Status", typeof(RectTransform), typeof(Image));
        window.transform.SetParent(os.desktopPage.transform, false);
        var rect = (RectTransform)window.transform;
        rect.sizeDelta = new Vector2(560, 170);
        rect.anchoredPosition = new Vector2(-220, 170);
        window.GetComponent<Image>().color = new Color(0.93f, 0.95f, 0.96f, 1f);
        var status = OsText(window.transform, "Text", "", 30, TextAlignmentOptions.TopLeft, Vector2.zero, new Vector2(520, 140));
        status.color = new Color(0.05f, 0.1f, 0.15f);
        service.statusWindow = window;
        service.statusText = status;
        window.SetActive(false);

        controller.inventory = CaseTableInventory(root, controller, new List<PCPart> { clothPart }, stage4.inventory);
    }
}
