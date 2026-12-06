using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Stage 4: installing the operating system from the USB stick. Runs the monitor's screen while the PC
// is on: the BIOS check, "No operating system found" (with a Restart button) when there is nothing to
// boot, then Setup from the stick (language, pick the drive, progress) and the desktop. Picking the
// USB stick as the drive shows a red warning. Turning the PC off or pulling the stick out before
// Setup is done loses the install.
public class OsInstaller : MonoBehaviour
{
    public PCBuildController stage;
    public PCPower power;
    [Tooltip("The installer stick: Setup boots only while it is plugged in.")]
    public PCPart usb;
    public string osName = "Lumen OS";
    public float installSeconds = 10f;
    [Tooltip("Stage 1: the BIOS lists the parts installed on its board (the shelf ones too, in Leisure).")]
    public PCBuildController hardware;

    [Header("Screens")]
    public GameObject postPage;
    public GameObject noOsPage;
    public GameObject logoPage;
    public GameObject setupPage;
    public GameObject diskPage;
    public GameObject installPage;
    public GameObject desktopPage;
    public TMP_Text noOsText;
    [Tooltip("The BIOS pages' part lists; the page's own text follows the list.")]
    public TMP_Text[] biosTexts;
    public string[] biosTails;
    public TMP_Text logoText;
    public TMP_Text diskWarning;
    public TMP_Text installStatus;
    public RectTransform progressFill;

    [Header("Buttons")]
    public Button restartButton;
    public Button nextButton;
    public Button ssdRow;
    public Button usbRow;
    public Button installButton;

    [Header("Messages")]
    [TextArea] public string bootStep = "The PC is checking its parts.";
    [TextArea] public string restartStep = "The PC started without the USB stick. Press Restart on the monitor.";
    [TextArea] public string setupStep = "Setup is on the monitor. Point at it and press Next.";
    [TextArea] public string diskStep = "Pick the 1 TB SSD as the drive, then press Install.";
    [TextArea] public string installStep = "Installing. Leave the PC on and the USB stick in until it finishes.";
    [TextArea] public string usbWarning = "That is the USB stick Setup runs from. Installing there would erase it. Pick the 1 TB SSD.";
    [TextArea] public string noDiskWarning = "Pick a drive first.";

    enum Page { Off, Post, NoOs, Logo, Setup, Disk, Installing, Restarting, Desktop }

    public bool Installed { get; private set; }
    // The OS is on the drive that is in now (Stage 5 swaps the SSD for an empty one).
    public bool HasOs => Installed && (osDrive == null || osDrive.IsInstalled);
    public bool OnDesktop => page == Page.Desktop;
    // Setup is running from the stick (or has finished).
    public bool SetupStarted => Installed || page == Page.Setup || page == Page.Disk || page == Page.Installing || page == Page.Restarting;

    private Page page;
    private float pageStart;
    private PCPart osDrive;
    private int chosenDisk = -1;   // 0 the SSD, 1 the USB stick
    private bool wasOn, usbPulled, shownUsb;
    private Color rowColor;
    private AudioClip clickClip, failClip, doneClip;

    public string Step
    {
        get
        {
            if (power != null && !power.IsOn) return power.Step;
            switch (page)
            {
                case Page.NoOs: return restartStep;
                case Page.Setup: return setupStep;
                case Page.Disk: return diskStep;
                case Page.Installing: case Page.Restarting: return installStep;
                default: return bootStep;
            }
        }
    }

    private void Awake()
    {
        const int rate = 44100;
        clickClip = PCPower.Tone(rate, 0.03f, 0.4f, 2400f, 1800f);
        failClip = PCPower.Tone(rate, 0.25f, 0.35f, 160f, 150f);
        doneClip = PCPower.Tone(rate, 0.5f, 0.3f, 440f, 880f);
        if (ssdRow != null) rowColor = ssdRow.image.color;
        if (restartButton != null) restartButton.onClick.AddListener(Restart);
        if (nextButton != null) nextButton.onClick.AddListener(() => { Click(); Show(Page.Disk); });
        if (ssdRow != null) ssdRow.onClick.AddListener(() => Choose(0));
        if (usbRow != null) usbRow.onClick.AddListener(() => Choose(1));
        if (installButton != null) installButton.onClick.AddListener(Install);
        Show(Page.Off, false);
    }

    private void Update()
    {
        bool on = power != null && power.IsOn;
        if (on != wasOn)
        {
            wasOn = on;
            if (on) Boot();
            else Show(Page.Off);   // an install in progress is lost
        }
        if (!on) return;

        float t = Time.time - pageStart;
        bool usbIn = usb != null && usb.IsInstalled;
        switch (page)
        {
            case Page.NoOs:
                if (usbIn != shownUsb) ShowNoOsText();   // the stick went in or out on this page
                break;
            case Page.Post:
                if (t > 1.5f) Show(HasOs ? Page.Logo : usbIn ? Page.Logo : Page.NoOs);
                break;
            case Page.Logo:
                if (t > 2f) Show(HasOs ? Page.Desktop : usbIn ? Page.Setup : Page.NoOs);
                break;
            case Page.Setup:
            case Page.Disk:
            case Page.Installing:
                if (!usbIn)
                {
                    usbPulled = true;
                    Play(failClip);
                    Show(Page.NoOs);
                    break;
                }
                if (page == Page.Installing)
                {
                    float f = Mathf.Clamp01(t / installSeconds);
                    if (progressFill != null) progressFill.anchorMax = new Vector2(f, 1f);
                    if (installStatus != null)
                        installStatus.text = f < 0.35f ? "Copying files..." : f < 0.7f ? "Installing features..." : f < 1f ? "Finishing up..." : "Done.";
                    if (f >= 1f)
                    {
                        Installed = true;
                        osDrive = CurrentDrive();
                        Show(Page.Restarting);
                    }
                }
                break;
            case Page.Restarting:
                if (t > 2f) Show(Page.Logo);
                break;
        }
    }

    // Power on (or Restart): the BIOS check first.
    private void Boot()
    {
        usbPulled = false;
        Show(Page.Post);
    }

    private void Restart()
    {
        Click();
        Boot();
    }

    private void Choose(int disk)
    {
        Click();
        chosenDisk = disk;
        if (diskWarning != null) diskWarning.text = "";
        PaintRows();
    }

    private void Install()
    {
        if (chosenDisk == 0)
        {
            Click();
            Show(Page.Installing);
            return;
        }
        Play(failClip);
        if (diskWarning != null) diskWarning.text = chosenDisk == 1 ? usbWarning : noDiskWarning;
    }

    private void PaintRows()
    {
        var picked = new Color(0.1f, 0.55f, 0.6f, 1f);
        if (ssdRow != null) ssdRow.image.color = chosenDisk == 0 ? picked : rowColor;
        if (usbRow != null) usbRow.image.color = chosenDisk == 1 ? new Color(0.6f, 0.15f, 0.12f, 1f) : rowColor;
    }

    private void Show(Page next, bool refresh = true)
    {
        page = next;
        pageStart = Time.time;
        if (next == Page.Disk || next == Page.Off)
        {
            chosenDisk = -1;
            if (diskWarning != null) diskWarning.text = "";
            PaintRows();
        }
        if (next == Page.Installing && progressFill != null) progressFill.anchorMax = new Vector2(0f, 1f);
        if (next == Page.Post || next == Page.NoOs) ShowBios();
        if (next == Page.NoOs) ShowNoOsText();
        if (logoText != null && next == Page.Logo) logoText.text = HasOs ? $"<b>{osName}</b>\n<size=60%>Starting...</size>" : $"<b>{osName} Setup</b>\n<size=60%>Loading...</size>";
        if (logoText != null && next == Page.Restarting) logoText.text = $"<b>{osName}</b>\n<size=60%>Restarting...</size>";

        Set(postPage, next == Page.Post);
        Set(noOsPage, next == Page.NoOs);
        Set(logoPage, next == Page.Logo || next == Page.Restarting);
        Set(setupPage, next == Page.Setup);
        Set(diskPage, next == Page.Disk);
        Set(installPage, next == Page.Installing);
        Set(desktopPage, next == Page.Desktop);
        if (next == Page.Desktop) Play(doneClip);
        if (refresh && stage != null) stage.RefreshProgress();
    }

    // The BIOS header: the CPU, the memory (all sticks, run at the slowest one's speed), the SSD and
    // the graphics card that are in.
    private void ShowBios()
    {
        if (biosTexts == null || hardware == null) return;
        string cpu = null, ssd = null, gpu = null, ramType = null;
        int ramGb = 0, ramSpeed = int.MaxValue;
        var parts = new System.Collections.Generic.List<PCPart>(hardware.parts);
        if (hardware.alternatives != null) parts.AddRange(hardware.alternatives);
        foreach (var part in parts)
        {
            if (part == null || !part.IsInstalled) continue;
            switch (part.partName)
            {
                case "CPU": cpu = part.fullName; break;
                case "SSD": ssd = part.fullName.Replace(" M.2", ""); break;
                case "GPU": gpu = part.fullName; break;
                default:
                    var m = System.Text.RegularExpressions.Regex.Match(part.fullName, @"(\d+)GB (DDR\d)-(\d+)");
                    if (!m.Success) break;
                    ramGb += int.Parse(m.Groups[1].Value);
                    ramType = m.Groups[2].Value;
                    ramSpeed = Mathf.Min(ramSpeed, int.Parse(m.Groups[3].Value));
                    break;
            }
        }
        string list = "<b>PC BUILDER BIOS</b>\n\n" + string.Join("\n", new[] { cpu, ramGb > 0 ? $"{ramGb} GB {ramType}-{ramSpeed}" : null, ssd, gpu }
            .Where(line => line != null)) + "\n\n";
        for (int i = 0; i < biosTexts.Length; i++)
            if (biosTexts[i] != null) biosTexts[i].text = list + (biosTails != null && i < biosTails.Length ? biosTails[i] : "");
    }

    private void ShowNoOsText()
    {
        shownUsb = usb != null && usb.IsInstalled;
        if (noOsText == null) return;
        noOsText.text = shownUsb
            ? "USB stick found. Press Restart to start from it."
            : usbPulled
                ? "<color=#FF6050>Setup stopped: the USB stick was pulled out.</color>\nPlug it back in and press Restart."
                : "<color=#FFB040>No operating system found.</color>\nPlug in a USB stick with an installer and press Restart.";
    }

    private static void Set(GameObject go, bool on)
    {
        if (go != null && go.activeSelf != on) go.SetActive(on);
    }

    // Debug and Install Next Part: straight to the desktop.
    public void CompleteInstantly()
    {
        if (power != null && !power.IsOn) power.TurnOn();
        wasOn = true;
        Installed = true;
        osDrive = CurrentDrive();
        Show(Page.Desktop);
    }

    public void ResetOs()
    {
        Installed = false;
        osDrive = null;
        wasOn = power != null && power.IsOn;
        if (wasOn) Boot();
        else Show(Page.Off);
    }

    // The SSD in the board now (the build's, a shelf one or Stage 5's new one).
    public PCPart CurrentDrive()
    {
        if (hardware == null) return null;
        foreach (var part in hardware.parts) if (part != null && part.partName == "SSD" && part.IsInstalled) return part;
        if (hardware.alternatives != null)
            foreach (var part in hardware.alternatives) if (part != null && part.partName == "SSD" && part.IsInstalled) return part;
        return null;
    }

    private void Click() => Play(clickClip);

    private void Play(AudioClip clip)
    {
        if (clip != null) AudioSource.PlayClipAtPoint(clip, transform.position, 0.6f * GameSession.EffectsVolume);
    }
}
