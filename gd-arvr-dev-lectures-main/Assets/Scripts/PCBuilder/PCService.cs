using System.Collections.Generic;
using TMPro;
using UnityEngine;

// Stage 5, servicing the finished PC: three jobs one after another. The board stays screwed in the
// case, but the parts on it can be taken out again (BoardAssembly.Open), so the player finds the fault.
// 1. Won't boot: one hidden fault (a RAM stick or the graphics card not pushed all the way in, or the
//    CPU power cable out). Power on shows its symptom: no picture, and a beep code or none.
// 2. Overheating: the old thermal paste has dried out; the CPU heats up and the PC switches itself off
//    at 95 C. Cooler off, wipe the paste with the cloth, new paste, cooler back.
// 3. Failing SSD: swap it for the new one on the shelf, then install the OS again from the USB stick.
// Parts inside the case cannot come out while the PSU switch is on.
public class PCService : MonoBehaviour
{
    public static PCService Instance { get; private set; }
    public static bool Active { get; private set; }

    public PCBuildController stage;
    [Tooltip("Stage 1: the parts on the board (and the shelf ones that can stand in for them).")]
    public PCBuildController hardware;
    public PCPower power;
    public OsInstaller os;
    public BoardAssembly assembly;
    public PCPart atx, cpuPower, gpuPower, hdmi, pcCord, monitorCord;
    public PCPart paste, cooler;
    public CleaningCloth cloth;
    [Tooltip("The new SSD for job 3, on the tool shelf.")]
    public PCPart spareSsd;
    [Tooltip("Parts that cannot come out while the PSU switch is on.")]
    public PCPart[] inside;
    [Tooltip("Where parts taken out of the board are laid down (the case mat).")]
    public Transform tray;
    public Vector3[] traySpots;
    [Header("Monitor")]
    public GameObject statusWindow;
    public TMP_Text statusText;
    [Tooltip("Seconds after the OS install before job 1 starts (Story).")]
    public float startDelay = 4f;
    public string blockMessage = "Switch the PSU off first.";

    enum Job { Boot, Heat, Drive, Done }
    enum Symptom { None, Dead, Memory, Graphics, NoSignal }

    public bool Done => job == Job.Done;
    // Testing: the fault for the next job 1 (0 RAM, 1 graphics card, 2 CPU power), -1 random.
    [System.NonSerialized] public int nextFault = -1;

    private Job job;
    private int fault;
    private Symptom lastSymptom;
    private bool tried, overheated, wasOn;
    private float temperature = 30f, goodTime, beepAt, waitUntil = -1f;
    private PCPart failingDrive;
    private readonly HashSet<PCPart> insideSet = new HashSet<PCPart>();
    private Renderer pasteDot;
    private Color pasteColor;
    private bool pasteDried;
    private string shownStep, shownStatus;
    private AudioClip memoryBeeps, graphicsBeeps;

    private void Awake()
    {
        Instance = this;
        if (paste.installedVisual != null)
        {
            pasteDot = paste.installedVisual.GetComponent<Renderer>();
            pasteColor = PCPart.GetColor(pasteDot.sharedMaterial);
        }
        memoryBeeps = Beeps(0.45f, 0.45f, 0.45f);
        graphicsBeeps = Beeps(0.45f, 0.12f, 0.12f, 0.12f);
        if (statusWindow != null) statusWindow.SetActive(false);
        if (cloth != null) cloth.Wiped += OnWiped;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (Active) PCPart.ServiceBlock = null;
        Active = false;
    }

    public string[] StepNames => new[] { "Fix: won't start", "Fix: overheating", "Replace the SSD", $"Reinstall {os.osName}" };

    public bool StepDone(int i) =>
        i == 0 ? job > Job.Boot
        : i == 1 ? job > Job.Heat
        : i == 2 ? job == Job.Done || (job == Job.Drive && spareSsd.IsInstalled)
        : job == Job.Done;

    // Story, and Challenge Stage 5: the jobs start once the OS is installed.
    private bool ShouldBegin => stage.previousStage != null && stage.previousStage.IsComplete
        && (GameSession.Mode == GameMode.Story || (GameSession.Mode == GameMode.Challenge && GameSession.Current != null && GameSession.Current.ChallengeStage == 5));

    private void Update()
    {
        if (!Active)
        {
            if (!ShouldBegin) { waitUntil = -1f; return; }
            if (waitUntil < 0f) waitUntil = Time.time + (GameSession.Mode == GameMode.Challenge ? 0f : startDelay);
            if (Time.time >= waitUntil) Begin();
            return;
        }

        bool on = power.IsOn;
        if (on && PowerProblem() != null) { power.Shutdown(); on = false; }
        if (on && !wasOn)
        {
            tried = true;
            lastSymptom = Current();
            beepAt = Time.time + 1.2f;
        }
        wasOn = on;
        var symptom = on ? Current() : Symptom.None;
        if (on && (symptom == Symptom.Memory || symptom == Symptom.Graphics) && Time.time >= beepAt)
        {
            beepAt = Time.time + 4f;
            Play(symptom == Symptom.Memory ? memoryBeeps : graphicsBeeps);
        }

        UpdateTemperature(on && symptom != Symptom.Dead);
        on = power.IsOn;
        switch (job)
        {
            case Job.Boot:
                if (on && symptom == Symptom.None && os.OnDesktop) StartHeat();
                break;
            case Job.Heat:
                goodTime = on && os.OnDesktop && Cooling && temperature < 60f ? goodTime + Time.deltaTime : 0f;
                if (goodTime > 6f) StartDrive();
                break;
            case Job.Drive:
                if (on && os.OnDesktop && os.HasOs && os.CurrentDrive() == spareSsd) job = Job.Done;
                break;
        }
        UpdateStatus(on);
        string step = Step;
        if (step != shownStep)
        {
            shownStep = step;
            stage.RefreshProgress();
        }
    }

    private void Begin()
    {
        Active = true;
        waitUntil = -1f;
        insideSet.Clear();
        foreach (var part in inside) if (part != null) insideSet.Add(part);
        PCPart.ServiceBlock = Block;
        assembly.Open();
        cloth.part.gameObject.SetActive(true);
        power.Shutdown();
        temperature = 30f;
        job = Job.Boot;
        tried = overheated = false;
        lastSymptom = Symptom.None;
        fault = nextFault >= 0 ? nextFault : Random.Range(0, 3);
        nextFault = -1;
        ApplyFault();
        stage.RefreshProgress();
        stage.UpdateInventories();
    }

    // The hidden fault for job 1.
    private void ApplyFault()
    {
        float unit = tray.lossyScale.x;
        Vector3 up = assembly.board.transform.up;
        if (fault == 0)
        {
            var sticks = Installed("RAM");
            if (sticks.Count == 0) return;
            var stick = sticks[Random.Range(0, sticks.Count)];
            stick.UnseatShift = up * 0.004f * unit;
            stick.Unseated = true;
        }
        else if (fault == 1)
        {
            var cards = Installed("GPU");
            if (cards.Count == 0) return;
            cards[0].UnseatShift = up * 0.003f * unit;
            cards[0].Unseated = true;
        }
        else cpuPower.ResetToStart();
    }

    private void StartHeat()
    {
        job = Job.Heat;
        goodTime = 0f;
        overheated = false;
        SetDried(true);
    }

    private void StartDrive()
    {
        job = Job.Drive;
        failingDrive = os.CurrentDrive();
        spareSsd.gameObject.SetActive(true);
    }

    private void OnWiped() => SetDried(false);

    private void SetDried(bool dried)
    {
        pasteDried = dried;
        if (pasteDot != null) PCPart.SetColor(pasteDot.material, dried ? new Color(0.36f, 0.33f, 0.29f) : pasteColor);
    }

    // Cooler on and fresh paste under it.
    private bool Cooling => cooler.IsInstalled && paste.IsInstalled && !pasteDried;

    private void UpdateTemperature(bool running)
    {
        float target = !running ? 25f : Cooling ? 42f : cooler.IsInstalled ? 100f : 110f;
        float rate = target < temperature ? 2.5f : Cooling ? 3f : cooler.IsInstalled ? 4f : 9f;
        temperature = Mathf.MoveTowards(temperature, target, rate * Time.deltaTime);
        if (!running || temperature < 95f) return;
        overheated = true;
        power.Shutdown();
        stage.Warn(power.powerButton, "The PC switched itself off: the CPU reached 95 °C.");
    }

    private void UpdateStatus(bool on)
    {
        bool show = on && os.OnDesktop && job != Job.Boot;
        if (statusWindow != null && statusWindow.activeSelf != show) statusWindow.SetActive(show);
        if (!show || statusText == null) return;
        int t = Mathf.RoundToInt(temperature);
        string temp = t >= 80 ? $"<color=#E03020>{t} °C  Too hot!</color>" : $"{t} °C";
        var drive = os.CurrentDrive();
        bool failing = job == Job.Drive && drive != null && drive == failingDrive;
        string health = failing ? "<color=#E03020>Failing: bad sectors found. Replace the drive.</color>" : "Good";
        string text = $"<b>System</b>\nCPU temperature   {temp}\nDrive health   {health}";
        if (text == shownStatus) return;
        shownStatus = text;
        statusText.text = text;
    }

    // What the PC does when it starts, from what is in it.
    private Symptom Current()
    {
        if (Installed("CPU").Count == 0 || !cpuPower.IsInstalled) return Symptom.Dead;
        var sticks = Installed("RAM");
        if (sticks.Count == 0 || sticks.Exists(p => p.Unseated)) return Symptom.Memory;
        var cards = Installed("GPU");
        if (cards.Count == 0 || cards[0].Unseated || !gpuPower.IsInstalled) return Symptom.Graphics;
        if (!hdmi.IsInstalled || !monitorCord.IsInstalled) return Symptom.NoSignal;
        return Symptom.None;
    }

    public bool ShowsPicture => !Active || Current() == Symptom.None;

    // Why the power button does nothing at all (no power reaches the board), or null.
    public string PowerProblem() => !pcCord.IsInstalled || !atx.IsInstalled ? "Nothing happens at all." : null;

    private string Block(PCPart part) => Active && power.SwitchOn && insideSet.Contains(part) ? blockMessage : null;

    // The installed parts on the board of a kind (the build's and the shelf's that stand in). The
    // build's sticks are "RAM 1" and "RAM 2".
    private List<PCPart> Installed(string kind)
    {
        var list = new List<PCPart>();
        void Add(PCPart part)
        {
            if (part != null && part.IsInstalled && (part.partName == kind || part.partName.StartsWith(kind + " "))) list.Add(part);
        }
        foreach (var part in hardware.parts) Add(part);
        if (hardware.alternatives != null) foreach (var part in hardware.alternatives) Add(part);
        return list;
    }

    // A tap on an installed part: out it comes, onto the mat (a plug back to where it lay), or a red
    // hint says why not.
    public void TapInstalled(PCPart part)
    {
        string problem = part.TakeOutProblem;
        if (problem != null)
        {
            stage.Warn(part.transform, problem);
            return;
        }
        float unit = tray.lossyScale.x;
        if (Vector3.Distance(part.StartPosition, tray.position) < 1.2f * unit)
            part.TakeOut(part.StartPosition, part.StartRotation);
        else
            part.TakeOut(TraySpot(unit), part.StartRotation);
    }

    // The first spot on the mat with no loose part on it.
    private Vector3 TraySpot(float unit)
    {
        foreach (var spot in traySpots)
        {
            Vector3 at = tray.TransformPoint(spot);
            bool taken = false;
            foreach (var other in PCPart.All)
                if (!other.IsInstalled && Vector3.Distance(other.transform.position, at) < 0.06f * unit) { taken = true; break; }
            if (!taken) return at + Vector3.up * 0.02f * unit;
        }
        return tray.TransformPoint(traySpots[0]) + Vector3.up * 0.05f * unit;
    }

    // The guide's line for the job at hand.
    public string Step
    {
        get
        {
            if (!Active) return stage.previousStage != null ? stage.previousStage.completeMessage : "";
            bool hints = GameSession.ShowHints;
            string prefix = GameSession.Mode == GameMode.Challenge ? $"Challenge: {stage.stageName} " : "";
            switch (job)
            {
                case Job.Boot:
                    if (!hints) return prefix + "Job 1 of 3: the PC won't start properly. Find the fault." + (tried ? " " + SymptomText(lastSymptom) : "");
                    if (!tried) return "Job 1 of 3: this PC won't start properly. Press the power button on top of the case, then watch the monitor and listen.";
                    return SymptomText(lastSymptom) + " " + Advice(lastSymptom) + " " + PowerAdvice();
                case Job.Heat:
                    if (!hints) return prefix + "Job 2 of 3: the PC overheats. Fix it.";
                    return HeatStep();
                case Job.Drive:
                    if (!hints) return prefix + $"Job 3 of 3: replace the failing SSD and reinstall {os.osName}.";
                    if (!spareSsd.IsInstalled)
                        return "Job 3 of 3: the monitor says the SSD is failing. Swap it for the new SSD on the shelf." + (power.SwitchOn ? " Switch the PSU off first." : "");
                    if (power.IsOn) return os.Step;
                    return $"The new SSD is empty. Switch the PSU on, start the PC and install {os.osName} from the USB stick again.";
                default:
                    return stage.completeMessage;
            }
        }
    }

    static string SymptomText(Symptom s) =>
        s == Symptom.Dead ? "The fans spin, but no beeps and no picture."
        : s == Symptom.Memory ? "Long beeps and no picture."
        : s == Symptom.Graphics ? "One long and three short beeps, no picture."
        : s == Symptom.NoSignal ? "The PC runs, but the monitor shows nothing."
        : "It starts.";

    // The cooler stands next to RAM 1 and hides it from the front: say to take it off first.
    private string Advice(Symptom s) =>
        s == Symptom.Dead ? "The CPU is not getting power: check the power cables on the board."
        : s == Symptom.Memory ? "That beep code means memory: check that both RAM sticks are pushed all the way into their slots."
            + (cooler.IsInstalled ? " The CPU cooler is in the way: take it off first." : "")
        : s == Symptom.Graphics ? "That beep code means graphics: check that the graphics card is pushed all the way into its slot."
        : s == Symptom.NoSignal ? "Check the HDMI cable and the monitor's power cord."
        : "";

    private string PowerAdvice() =>
        power.IsOn ? "Press the power button to turn it off, then switch the PSU off at the back."
        : power.SwitchOn ? "Switch the PSU off at the back before you touch anything inside."
        : "Tap a part to take it out; tap it again, then its slot, to put it back. Then switch on and try again.";

    private string HeatStep()
    {
        if (!overheated) return "Job 2 of 3: the PC is running hot. Watch the CPU temperature on the monitor.";
        if (Cooling) return power.IsOn ? "Watch the temperature: it should stay low now." : "Switch the PSU on and start the PC.";
        if (power.SwitchOn && (cooler.IsInstalled || paste.IsInstalled))
            return "It overheated: the old thermal paste has dried out. Switch the PSU off at the back first.";
        if (cooler.IsInstalled && pasteDried) return "The old thermal paste has dried out. Take the CPU cooler off: tap it.";
        if (paste.IsInstalled && pasteDried) return "Wipe the old paste off: tap the cleaning cloth on the shelf, then the CPU.";
        if (!paste.IsInstalled) return "Put new thermal paste on the CPU.";
        return "Put the CPU cooler back on.";
    }

    // Debug: one step of the jobs at a time. False when they are done.
    public bool DebugAdvance()
    {
        if (!Active)
        {
            if (stage.previousStage == null || !stage.previousStage.IsComplete) return false;
            Begin();
            return true;
        }
        switch (job)
        {
            case Job.Boot:
                if (!cpuPower.IsInstalled) cpuPower.Install();
                foreach (var kind in new[] { "RAM", "GPU" })
                    foreach (var part in Installed(kind))
                        if (part.Unseated) part.Install(part.InstalledSocket);
                os.CompleteInstantly();
                StartHeat();
                return true;
            case Job.Heat:
                SetDried(false);
                temperature = 42f;
                StartDrive();
                return true;
            case Job.Drive:
                var old = os.CurrentDrive();
                if (old != null && old != spareSsd) old.ResetToStart();
                if (!spareSsd.IsInstalled) spareSsd.Install();
                os.CompleteInstantly();
                job = Job.Done;
                return true;
        }
        return false;
    }

    public void ResetService()
    {
        if (Active) PCPart.ServiceBlock = null;
        Active = false;
        waitUntil = -1f;
        job = Job.Boot;
        tried = overheated = wasOn = false;
        temperature = 30f;
        failingDrive = null;
        SetDried(false);
        if (statusWindow != null) statusWindow.SetActive(false);
        cloth.part.gameObject.SetActive(false);
        spareSsd.ResetToStart();
        spareSsd.gameObject.SetActive(false);
        shownStep = shownStatus = null;
    }

    private void Play(AudioClip clip)
    {
        if (clip != null) AudioSource.PlayClipAtPoint(clip, power.powerButton.position, 0.6f * GameSession.EffectsVolume);
    }

    // A motherboard speaker's beep code: square-ish 1 kHz beeps of these lengths with short gaps.
    static AudioClip Beeps(params float[] lengths)
    {
        const int rate = 44100;
        const float gap = 0.2f;
        float total = 0f;
        foreach (var l in lengths) total += l + gap;
        var data = new float[Mathf.CeilToInt(total * rate)];
        int at = 0;
        foreach (var l in lengths)
        {
            int n = Mathf.CeilToInt(l * rate);
            for (int i = 0; i < n && at + i < data.Length; i++)
            {
                float t = (float)i / rate;
                float edge = Mathf.Min(1f, i / (rate * 0.004f)) * Mathf.Min(1f, (n - i) / (rate * 0.004f));
                data[at + i] = Mathf.Clamp(Mathf.Sin(2 * Mathf.PI * 1000f * t) * 3f, -1f, 1f) * 0.25f * edge;
            }
            at += n + Mathf.CeilToInt(gap * rate);
        }
        var clip = AudioClip.Create("PC Beeps", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
