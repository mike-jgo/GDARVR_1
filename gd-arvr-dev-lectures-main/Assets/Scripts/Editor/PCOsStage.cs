using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Stage 4, built after Stage 3: the operating system. A USB stick with the installer lies on the tool
// shelf; it plugs into either USB port on top of the case. The monitor's screen (OsInstaller) runs
// the BIOS check, Setup from the stick and the desktop.
public static partial class PCBenchSetup
{
    const string OsName = "Lumen OS";
    static readonly PlugModel UsbStick = new PlugModel { model = "USB Stick", tip = 0.012f, back = 0.034f };

    static void BuildStage4(Transform root, float shelfTop, float wallZ, Transform pc, Transform monitor, PCBuildController stage3, PCPower power)
    {
        // The stick: either top USB port (case model x 0.012 and 0.034, 35 mm from the front, on the
        // top panel at 0.225), connector straight down, either way round.
        var go = NewPart(root, "USB Stick");
        InstantiateModel(UsbStick.model, go.transform);
        var sockets = new List<Transform>();
        foreach (float x in new[] { 0.012f, 0.034f })
        {
            var socket = PlugSocket(pc, $"USB Socket {sockets.Count / 2 + 1}", PlugOrigin(UsbStick, new Vector3(x, 0.225f, -0.19f), Vector3.up, 0.011f),
                Quaternion.LookRotation(Vector3.up, Vector3.forward));
            sockets.Add(socket);
            sockets.Add(Flipped(socket));
        }
        var usb = Finish(go, sockets.ToArray(), new Renderer[0], 0.03f, 35f,
            "USB Stick", $"{OsName} Setup USB stick (16 GB)", "Lumen",
            $"16 GB USB 3.0 flash drive\nHolds {OsName} Setup",
            "Starts the PC from the installer, which copies the operating system onto the SSD.",
            "Plugs into a USB port on top of the case. It can come out once the OS is installed.",
            "Plug the USB stick from the shelf into a USB port on top of the case, next to the power button.",
            new Vector3(-0.12f, shelfTop - MatTop, wallZ - 0.09f), Quaternion.Euler(0, 90, 0));
        var ghost1 = Ghost(sockets[0], go);
        var ghost2 = Ghost(sockets[2], go);
        usb.socketIndicators = new[] { ghost1, ghost1, ghost2, ghost2 };
        usb.ghostIndicators = true;
        usb.requires = stage3.parts;
        usb.restAreas = new[] { root };
        usb.preview = RenderPreview(go);

        var stage = new GameObject("Stage 4");
        stage.transform.SetParent(root, false);
        var controller = stage.AddComponent<PCBuildController>();
        controller.parts = new[] { usb };
        controller.previousStage = stage3;
        stage3.nextStage = controller;
        controller.infoPanel = stage3.infoPanel;
        controller.hintPanel = stage3.hintPanel;
        controller.phone = stage3.phone;
        controller.stageName = "Stage 4, the operating system.";
        controller.completeMessage = $"{OsName} is installed. The PC is built and ready to use!";

        var os = stage.AddComponent<OsInstaller>();
        controller.os = os;
        os.stage = controller;
        os.power = power;
        os.usb = usb;
        os.osName = OsName;
        os.hardware = stage3.previousStage != null ? stage3.previousStage.previousStage : null;
        power.bootScreen = BuildOsScreen(monitor, os);
        controller.inventory = CaseTableInventory(root, controller, new List<PCPart> { usb }, stage3.inventory);
        BuildStage5(root, shelfTop, wallZ, controller, os);
    }

    // The monitor's picture while the PC is on: one page per OsInstaller step.
    static GameObject BuildOsScreen(Transform monitor, OsInstaller os)
    {
        // The glass is 526 x 294 mm, centred at the model's (0, 0.266), its face at z -0.0117.
        var canvas = WorldCanvas(monitor, "Boot Screen", new Vector2(1052, 588), 0.0005f);
        canvas.transform.localPosition = new Vector3(0, 0.266f, -0.0125f);
        var bios = new Color(0.01f, 0.02f, 0.05f, 1f);
        var setupBlue = new Color(0.03f, 0.12f, 0.22f, 1f);
        var row = new Color(0.12f, 0.2f, 0.3f, 1f);
        const string biosHeader = "<b>PC BUILDER BIOS</b>\n\nArvex Kyron 5 5600X 6-Core\n32 GB DDR4-3200\nSolgen S980 1TB NVMe\nNovix VForce NX 4060\n\n";

        var post = OsPage(canvas.transform, "POST", bios);
        var postText = Text(post, "Text", biosHeader + "Checking boot devices...", 40, TextAlignmentOptions.TopLeft, 50);
        os.postPage = post.gameObject;

        var noOs = OsPage(canvas.transform, "No OS", bios);
        var noOsHeader = Text(noOs, "Header", biosHeader, 40, TextAlignmentOptions.TopLeft, 50);
        // OsInstaller rewrites the part list from what is installed (Leisure's shelf parts).
        os.biosTexts = new[] { postText, noOsHeader };
        os.biosTails = new[] { "Checking boot devices...", "" };
        os.noOsText = OsText(noOs, "Message", "", 34, TextAlignmentOptions.TopLeft, new Vector2(-40, -175), new Vector2(892, 110));
        os.restartButton = UIButton(noOs, "Restart", new Vector2(220, 64), new Vector2(355, -230), "Restart", 32, TextAlignmentOptions.Center);
        os.noOsPage = noOs.gameObject;

        var logo = OsPage(canvas.transform, "Logo", setupBlue);
        os.logoText = OsText(logo, "Text", OsName, 80, TextAlignmentOptions.Center, Vector2.zero, new Vector2(900, 300));
        os.logoPage = logo.gameObject;

        var setup = OsPage(canvas.transform, "Setup", setupBlue);
        OsText(setup, "Title", $"<b>{OsName} Setup</b>", 48, TextAlignmentOptions.TopLeft, new Vector2(0, 220), new Vector2(940, 70));
        OsText(setup, "Body", "Language:  English (United States)\nTime and currency:  English (United States)\nKeyboard:  US",
            34, TextAlignmentOptions.TopLeft, new Vector2(0, 40), new Vector2(940, 220));
        os.nextButton = UIButton(setup, "Next", new Vector2(200, 64), new Vector2(370, -230), "Next", 32, TextAlignmentOptions.Center);
        os.setupPage = setup.gameObject;

        var disk = OsPage(canvas.transform, "Drive", setupBlue);
        OsText(disk, "Title", $"<b>Where do you want to install {OsName}?</b>", 40, TextAlignmentOptions.TopLeft, new Vector2(0, 220), new Vector2(940, 70));
        os.ssdRow = UIButton(disk, "SSD Row", new Vector2(940, 80), new Vector2(0, 110), "Drive 0   Solgen S980 1TB NVMe   931.5 GB   Empty", 32, TextAlignmentOptions.Left);
        os.usbRow = UIButton(disk, "USB Row", new Vector2(940, 80), new Vector2(0, 15), $"Drive 1   USB stick   14.9 GB   {OsName} Setup", 32, TextAlignmentOptions.Left);
        os.ssdRow.image.color = row;
        os.usbRow.image.color = row;
        os.diskWarning = OsText(disk, "Warning", "", 30, TextAlignmentOptions.TopLeft, new Vector2(-130, -140), new Vector2(680, 140));
        os.diskWarning.color = new Color(1f, 0.45f, 0.38f);
        os.installButton = UIButton(disk, "Install", new Vector2(200, 64), new Vector2(370, -230), "Install", 32, TextAlignmentOptions.Center);
        os.diskPage = disk.gameObject;

        var install = OsPage(canvas.transform, "Installing", setupBlue);
        OsText(install, "Title", $"<b>Installing {OsName}</b>", 48, TextAlignmentOptions.Center, new Vector2(0, 120), new Vector2(940, 80));
        var bar = new GameObject("Progress Bar", typeof(RectTransform), typeof(Image));
        bar.transform.SetParent(install, false);
        var barRect = (RectTransform)bar.transform;
        barRect.sizeDelta = new Vector2(800, 36);
        bar.GetComponent<Image>().color = row;
        var fill = Panel(bar.transform, "Fill", new Color(0.2f, 0.75f, 0.8f, 1f));
        os.progressFill = fill.rectTransform;
        os.progressFill.anchorMax = new Vector2(0, 1);
        os.installStatus = OsText(install, "Status", "", 32, TextAlignmentOptions.Center, new Vector2(0, -70), new Vector2(800, 60));
        os.installPage = install.gameObject;

        var desktop = OsPage(canvas.transform, "Desktop", new Color(0.05f, 0.33f, 0.42f, 1f));
        var taskbar = new GameObject("Taskbar", typeof(RectTransform), typeof(Image));
        taskbar.transform.SetParent(desktop, false);
        var taskRect = (RectTransform)taskbar.transform;
        taskRect.anchorMin = Vector2.zero;
        taskRect.anchorMax = new Vector2(1, 0);
        taskRect.pivot = new Vector2(0.5f, 0);
        taskRect.sizeDelta = new Vector2(0, 56);
        taskbar.GetComponent<Image>().color = new Color(0.02f, 0.05f, 0.08f, 0.95f);
        Text(taskbar.transform, "Start", "<b>Lumen</b>", 28, TextAlignmentOptions.Left, 8);
        Text(taskbar.transform, "Clock", "10:24", 28, TextAlignmentOptions.Right, 8);
        var window = new GameObject("Welcome", typeof(RectTransform), typeof(Image));
        window.transform.SetParent(desktop, false);
        ((RectTransform)window.transform).sizeDelta = new Vector2(600, 240);
        window.GetComponent<Image>().color = new Color(0.93f, 0.95f, 0.96f, 1f);
        var welcome = Text(window.transform, "Text", $"<b>Welcome to {OsName}</b>\n<size=75%>Setup is done. Your PC is ready.</size>", 40, TextAlignmentOptions.Center, 20);
        welcome.color = new Color(0.05f, 0.1f, 0.15f);
        os.desktopPage = desktop.gameObject;

        AddCanvasInteraction(canvas.gameObject);
        canvas.gameObject.SetActive(false);
        return canvas.gameObject;
    }

    static RectTransform OsPage(Transform canvas, string name, Color background)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(canvas, false);
        var rect = (RectTransform)go.transform;
        Stretch(rect, 0);
        Panel(rect, "Background", background);
        go.SetActive(false);
        return rect;
    }

    // Text in a box of `size` at `position` from the parent's centre.
    static TMP_Text OsText(Transform parent, string name, string text, float fontSize, TextAlignmentOptions align, Vector2 position, Vector2 size)
    {
        var t = Text(parent, name, text, fontSize, align, 0);
        var rect = t.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return t;
    }
}
