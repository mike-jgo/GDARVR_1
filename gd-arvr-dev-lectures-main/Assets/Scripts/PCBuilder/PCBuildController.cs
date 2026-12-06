using UnityEngine;
using UnityEngine.Events;
using CharacterController = Oculus.Interaction.Locomotion.CharacterController;

// Runs one stage of the build (Stage 1 the motherboard, Stage 2 the case, Stage 3 cables and
// power-on, Stage 4 the operating system, Stage 5 servicing): shows part info, the
// fits / wrong-slot / problem hints, the inventory checklist and the guide, and plays a
// sound for each event. The parts array is in the suggested build order; the guide (one, shared by
// the stages, showing the first stage not done yet) points at the
// first part that is not in yet, or not screwed down yet. A later stage waits for the one before.
[DefaultExecutionOrder(1001)]
public class PCBuildController : MonoBehaviour
{
    public PCPart[] parts;
    [Tooltip("Tools used in this stage: they show their info but are not part of the progress.")]
    public PCPart[] tools;
    [Tooltip("Leisure shelf parts that can stand in for this stage's parts.")]
    public PCPart[] alternatives;
    public Screwdriver screwdriver;
    public InfoPanel infoPanel;
    public HintPanel hintPanel;
    public InventoryPanel inventory;
    public PhoneGuide phone;
    [Range(0, 1)] public float volume = 0.6f;
    [TextArea] public string completeMessage =
        "You did it! Every part is on the board. Now take the board to the case on the table behind you: tap the board, tap the Case table marker on the floor, then tap the glowing spot in the case.";
    [TextArea] public string screwMessage =
        "Screw the {0} down: tap the screwdriver on the shelf, then each glowing screw. Or touch its tip to them.";
    [TextArea] public string leisureMessage = "Free build: put the parts in any order, or try others from the shelf on your right. Point at a part to read about it.";
    [TextArea] public string challengeMessage = "Challenge: {0} The clock stops when the stage is done.";
    [Tooltip("What this stage is, for the challenge message.")]
    public string stageName = "Stage 1, the motherboard.";
    [Tooltip("The stage that must be complete before this one starts.")]
    public PCBuildController previousStage;
    public PCBuildController nextStage;
    [Tooltip("Stage 1: makes the finished board one carryable piece.")]
    public BoardAssembly assembly;
    [Tooltip("Parts that only appear once revealWith is installed (the PSU's cables).")]
    public PCPart[] revealed;
    public PCPart revealWith;
    [Tooltip("Stage 3: after its parts are in, the PC still has to be switched on.")]
    public PCPower power;
    [Tooltip("Stage 4: done once the operating system is installed.")]
    public OsInstaller os;
    [Tooltip("Stage 5: done once the service jobs are.")]
    public PCService service;

    public UnityEvent onBuildComplete;
    public bool IsComplete { get; private set; }

    // Checklist steps after the parts: Stage 3 the switch and the power button, Stage 4 Setup.
    public string[] StepNames => service != null ? service.StepNames : power != null ? new[] { "PSU switch on", "Power button" }
        : os != null ? new[] { "Boot from USB", $"Install {os.osName}" } : new string[0];

    public bool StepDone(int i) => service != null ? service.StepDone(i) : power != null ? (i == 0 ? power.SwitchOn || power.IsOn : power.IsOn)
        : os != null && (i == 0 ? os.SetupStarted : os.Installed);

    // The stage being worked on: the first one not complete, or the last once all are.
    public PCBuildController CurrentStage
    {
        get
        {
            var stage = this;
            while (stage.previousStage != null) stage = stage.previousStage;
            // Stage 5 (servicing) is not current until its jobs start.
            while (stage.IsComplete && stage.nextStage != null && (stage.nextStage.service == null || PCService.Active)) stage = stage.nextStage;
            return stage;
        }
    }

    private AudioClip selectClip, fitClip, wrongClip, installClip, removeClip, messageClip, completeClip;

    // Loose parts fall through the room's coarse furniture bounds and land on the real desk top.
    public const string PartLayer = "PC Part", RoomBoundsLayer = "Room Bounds";
    // The room's walls: the only thing that greys the view when the head goes into it.
    public const string WallLayer = "Room Walls";
    private float hideHintAt = -1f;

    private void Awake()
    {
        int partLayer = LayerMask.NameToLayer(PartLayer), boundsLayer = LayerMask.NameToLayer(RoomBoundsLayer);
        if (partLayer >= 0 && boundsLayer >= 0) Physics.IgnoreLayerCollision(partLayer, boundsLayer, true);
        IgnorePlayerPartCollisions();
        const int rate = 44100;
        selectClip = Tones(rate, 0.07f, 0.35f, 880f);
        fitClip = Tones(rate, 0.09f, 0.4f, 660f, 990f);
        wrongClip = Buzz(rate, 0.28f, 0.35f, 150f);
        installClip = Tones(rate, 0.06f, 0.5f, 1320f, 1760f);
        removeClip = Tones(rate, 0.06f, 0.35f, 990f, 660f);
        messageClip = Tones(rate, 0.08f, 0.35f, 1200f, 0f, 1200f);
        completeClip = Tones(rate, 0.12f, 0.45f, 523.25f, 659.25f, 783.99f, 1046.5f);
    }

    // Meta's movement queries and its physical capsule both need to ignore loose parts. The head
    // check that greys the view looks only at the walls, so leaning over the bench stays clear.
    public static void IgnorePlayerPartCollisions()
    {
        int layer = LayerMask.NameToLayer(PartLayer), walls = LayerMask.NameToLayer(WallLayer);
        if (layer < 0) return;
        foreach (var player in FindObjectsByType<CharacterController>(FindObjectsInactive.Include))
        {
            player.LayerMask &= ~(1 << layer);
            if (walls >= 0) player.LayerMask |= 1 << walls;
            foreach (var collider in player.GetComponents<Collider>()) collider.excludeLayers |= 1 << layer;
        }
        if (walls >= 0)
            foreach (var tunneling in FindObjectsByType<Oculus.Interaction.Locomotion.WallPenetrationTunneling>(FindObjectsInactive.Include))
                tunneling.LayerMask = 1 << walls;
    }

    private System.Collections.Generic.IEnumerable<PCPart> AllParts()
    {
        foreach (var part in parts) if (part != null) yield return part;
        if (tools != null) foreach (var tool in tools) if (tool != null) yield return tool;
        if (alternatives != null) foreach (var part in alternatives) if (part != null) yield return part;
    }

    private void OnEnable()
    {
        foreach (var part in AllParts())
        {
            part.PickedUp += OnPickedUp;
            part.Selected += OnSelected;
            part.Installed += OnInstalled;
            part.Removed += OnRemoved;
            part.AlignmentChanged += OnHintChanged;
            part.WrongSlotChanged += OnHintChanged;
            part.ProblemChanged += OnHintChanged;
            part.Returned += OnReturned;
        }
        if (phone != null && previousStage == null) phone.MessageChanged += OnPhoneMessage;   // one sound for the shared phone
        if (screwdriver != null) screwdriver.ScrewDriven += OnScrewDriven;
        if (revealWith != null)
        {
            revealWith.Installed += OnRevealChanged;
            revealWith.Removed += OnRevealChanged;
        }
    }

    private void OnDisable()
    {
        foreach (var part in AllParts())
        {
            part.PickedUp -= OnPickedUp;
            part.Selected -= OnSelected;
            part.Installed -= OnInstalled;
            part.Removed -= OnRemoved;
            part.AlignmentChanged -= OnHintChanged;
            part.WrongSlotChanged -= OnHintChanged;
            part.ProblemChanged -= OnHintChanged;
            part.Returned -= OnReturned;
        }
        if (phone != null && previousStage == null) phone.MessageChanged -= OnPhoneMessage;
        if (screwdriver != null) screwdriver.ScrewDriven -= OnScrewDriven;
        if (revealWith != null)
        {
            revealWith.Installed -= OnRevealChanged;
            revealWith.Removed -= OnRevealChanged;
        }
    }

    private void Start()
    {
        UpdateRevealed();
        RefreshProgress();
        UpdateInventories();
    }

    private void OnRevealChanged(PCPart part) => UpdateRevealed();

    // The revealed parts show only while revealWith is installed; hiding puts them back first.
    private void UpdateRevealed()
    {
        if (revealWith == null || revealed == null) return;
        bool show = revealWith.IsInstalled;
        foreach (var part in revealed)
        {
            if (part == null || part.gameObject.activeSelf == show) continue;
            if (!show) part.ResetToStart();
            part.gameObject.SetActive(show);
        }
    }

    private void LateUpdate()
    {
        if (infoPanel != null) infoPanel.Refresh();
        if (hideHintAt > 0f && Time.time > hideHintAt)
        {
            hideHintAt = -1f;
            if (hintPanel != null) hintPanel.Hide();
        }
    }

    private void OnReturned(PCPart part)
    {
        Play(messageClip, part.transform.position);
        if (hintPanel == null) return;
        hintPanel.Show(part.transform, $"The {part.partName} fell off the desk, so it is back on the mat.", PCPart.Teal);
        hideHintAt = Time.time + 2.5f;
    }

    // Shows a part's information. From the inventory it also highlights the part on the bench.
    public void ShowPart(PCPart part, bool fromInventory = false)
    {
        if (infoPanel != null) infoPanel.Show(part);
        if (fromInventory) part.Flash();
        Play(selectClip, part.transform.position);
    }

    public bool Owns(PCPart part) => part != null && (System.Array.IndexOf(parts, part) >= 0 || (tools != null && System.Array.IndexOf(tools, part) >= 0)
        || (alternatives != null && System.Array.IndexOf(alternatives, part) >= 0));

    // A red hint with the mistake sound (a tapped slot whose part needs another one first).
    public void Warn(Transform at, string text)
    {
        Play(wrongClip, at.position);
        if (hintPanel == null) return;
        hintPanel.Show(at, text, PCPart.Red);
        hideHintAt = Time.time + 2.5f;
    }

    // Puts this stage's parts and tools back. Resetting a stage also resets the stages after it,
    // and Stage 1 takes its parts off the carried board again.
    public void ResetBuild()
    {
        if (nextStage != null) nextStage.ResetBuild();
        if (TapPlacer.Instance != null) TapPlacer.Instance.Deselect();
        if (assembly != null) assembly.Detach();
        foreach (var part in AllParts()) part.ResetToStart();
        if (power != null) power.ResetPower();
        if (os != null) os.ResetOs();
        if (service != null) service.ResetService();
        if (hintPanel != null) hintPanel.Hide();
        UpdateRevealed();
        RefreshProgress();
    }

    // Installed, and screwed down if it has screws; or a shelf part is in its place (Leisure).
    public static bool IsDone(PCPart part) => part.IsInstalled ? !part.HasScrews || part.IsSecured : part.IsFilled;

    private void OnPickedUp(PCPart part)
    {
        if (infoPanel != null) infoPanel.Show(part);
        Play(selectClip, part.transform.position);
    }

    private void OnSelected(PCPart part) => ShowPart(part);

    private void OnHintChanged(PCPart part)
    {
        if (hintPanel == null) return;
        if (!part.IsHeld)
        {
            // Let go: leave the last hint up for a moment.
            if (hideHintAt < 0f && part.Problem == null) hideHintAt = Time.time + 1.5f;
            return;
        }
        hideHintAt = -1f;
        if (part.Problem != null)
        {
            hintPanel.Show(part.transform, part.Problem, PCPart.Red);
            Play(wrongClip, part.transform.position);
        }
        else if (part.IsAligned)
        {
            hintPanel.Show(part.transform, $"Fits! Let go to install the {part.partName}.", PCPart.Green);
            Play(fitClip, part.transform.position);
        }
        else if (part.WrongSlotOwner != null)
        {
            hintPanel.Show(part.transform,
                $"Wrong slot: that one is for the {part.WrongSlotOwner.partName}. Look for the teal slot.", PCPart.Red);
            Play(wrongClip, part.transform.position);
        }
        else hintPanel.Hide();
    }

    private void OnInstalled(PCPart part)
    {
        if (hintPanel != null) hintPanel.Hide();
        Play(installClip, part.transform.position);
        RefreshProgress();
    }

    private void OnRemoved(PCPart part)
    {
        Play(removeClip, part.transform.position);
        RefreshProgress();
    }

    private void OnScrewDriven(PCScrew screw)
    {
        Play(installClip, screw.transform.position);
        var part = screw.owner;
        if (hintPanel != null && part != null)
        {
            string text = part.IsSecured ? $"The {part.partName} is screwed down." : $"Tight! {part.DrivenScrews} of {part.screws.Length} screws in the {part.partName}.";
            hintPanel.Show(screwdriver.part.transform, text, PCPart.Green);
            hideHintAt = Time.time + 2f;
        }
        RefreshProgress();
    }

    private void OnPhoneMessage()
    {
        if (phone != null) Play(messageClip, phone.transform.position);
    }

    public void RefreshProgress()
    {
        if (inventory != null) inventory.Refresh();
        PCPart next = null;
        foreach (var part in parts)
            if (!IsDone(part)) { next = part; break; }
        bool partsDone = next == null;
        // Once the OS is in, the USB stick may come out again.
        bool complete = service != null ? service.Done : os != null ? os.Installed : partsDone && (power == null || power.IsOn);
        // While the PC is serviced (Stage 5), the earlier stages stay done when parts come out.
        if (IsComplete && service == null && PCService.Active) complete = true;
        if (phone != null && ShowsOnPhone(complete))
            phone.SetObjective(complete ? completeMessage : service != null ? service.Step : partsDone ? (os != null ? os.Step : power.Step) : NextStep(next));
        bool wasComplete = IsComplete;
        IsComplete = complete;
        if (complete && !wasComplete)
        {
            Play(completeClip, transform.position);
            if (assembly != null) assembly.Attach();
            onBuildComplete?.Invoke();
        }
        if (complete != wasComplete && nextStage != null) nextStage.RefreshProgress();
        if (complete != wasComplete) UpdateInventories();
    }

    // Stages whose lists share one spot (the case table) show only the current one's.
    public void UpdateInventories()
    {
        var stage = this;
        while (stage.previousStage != null) stage = stage.previousStage;
        for (; stage != null; stage = stage.nextStage)
            if (stage.inventory != null) stage.inventory.UpdateVisibility();
    }

    // The guide shows the first stage that is not done, or the last one once all are.
    private bool ShowsOnPhone(bool thisComplete)
    {
        var stage = this;
        while (stage.previousStage != null) stage = stage.previousStage;
        for (; stage != null; stage = stage.nextStage)
        {
            bool done = stage == this ? thisComplete : stage.IsComplete;
            if (!done || stage.nextStage == null) return stage == this;
        }
        return false;
    }

    // The guide's goal for the next part: the full guide with hints on, a short line without.
    private string NextStep(PCPart next)
    {
        if (GameSession.Mode == GameMode.Leisure) return leisureMessage;
        if (GameSession.Mode == GameMode.Challenge) return string.Format(challengeMessage, stageName);
        if (!GameSession.ShowHints)
            return next.IsInstalled ? $"Next: screw down the {next.partName}." : $"Next: the {next.partName}.";
        return next.IsInstalled ? string.Format(screwMessage, next.partName) : next.guideHint;
    }

    // Puts every part of this stage in and screws it down (Challenge Stage 2 starts this way).
    public void CompleteInstantly()
    {
        for (int i = 0; i < 50 && DebugAdvance(); i++) { }
    }

    // Debug: installs the next part, or drives its screws if it is in but loose. False when done.
    public bool DebugAdvance()
    {
        foreach (var part in parts)
        {
            if (IsDone(part)) continue;
            if (!part.IsInstalled) part.Install();
            else foreach (var screw in part.screws) screw.Drive();
            RefreshProgress();
            return true;
        }
        if (power != null && !power.IsOn)
        {
            power.TurnOn();
            RefreshProgress();
            return true;
        }
        if (os != null && !os.Installed)
        {
            os.CompleteInstantly();
            RefreshProgress();
            return true;
        }
        if (service != null && service.DebugAdvance())
        {
            RefreshProgress();
            return true;
        }
        return false;
    }

    private void Play(AudioClip clip, Vector3 at)
    {
        if (clip != null) AudioSource.PlayClipAtPoint(clip, at, volume * GameSession.EffectsVolume);
    }

    // Short sine notes one after another (0 Hz is a rest), with a quick fade on each note.
    private static AudioClip Tones(int rate, float noteLength, float level, params float[] notes)
    {
        int perNote = Mathf.CeilToInt(rate * noteLength);
        var data = new float[perNote * notes.Length];
        for (int n = 0; n < notes.Length; n++)
            for (int i = 0; i < perNote; i++)
            {
                float t = (float)i / rate;
                float envelope = Mathf.Min(1f, i / (rate * 0.005f)) * (1f - (float)i / perNote);
                data[n * perNote + i] = notes[n] <= 0 ? 0 : Mathf.Sin(2 * Mathf.PI * notes[n] * t) * envelope * level;
            }
        var clip = AudioClip.Create("PCBench Tone", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // A low, rough tone for mistakes.
    private static AudioClip Buzz(int rate, float length, float level, float frequency)
    {
        int count = Mathf.CeilToInt(rate * length);
        var data = new float[count];
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / rate;
            float wave = Mathf.Sign(Mathf.Sin(2 * Mathf.PI * frequency * t)) * 0.6f + Mathf.Sin(2 * Mathf.PI * frequency * 1.5f * t) * 0.4f;
            data[i] = wave * level * (1f - (float)i / count);
        }
        var clip = AudioClip.Create("PCBench Buzz", count, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
