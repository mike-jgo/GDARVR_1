using UnityEngine;
using UnityEngine.UI;

// Powering the finished PC on (end of Stage 3): the PSU's rocker switch at the back and the case's
// power button on top. Both are pokeable / ray buttons. Pressing the power button with something
// missing shows a red hint instead; otherwise the fans spin up, the power LED lights and the monitor
// shows the boot screen.
public class PCPower : MonoBehaviour
{
    [Tooltip("The stage whose parts must all be in (cables and cords) before the PC starts.")]
    public PCBuildController stage;
    public PCPart psu;
    public HintPanel hintPanel;

    [Header("Controls")]
    [Tooltip("Invisible pokeable buttons over the switch and the power button.")]
    public Button switchButton;
    public Button powerButtonUI;
    public Transform psuSwitch;
    [Tooltip("Degrees the rocker turns about its x axis from O to I.")]
    public float switchAngle = -28f;
    public Transform powerButton;
    [Tooltip("Metres the button travels when pressed.")]
    public float buttonTravel = 0.0015f;

    [Header("Running PC")]
    public Renderer powerLed;
    public Material ledOn;
    public Transform[] fans;
    public float fanRpm = 900f;
    [Tooltip("The monitor's boot screen, shown while the PC is on.")]
    public GameObject bootScreen;

    [Header("Messages")]
    [TextArea] public string switchStep = "Everything is plugged in. Turn the PSU switch at the back of the case to I (on).";
    [TextArea] public string buttonStep = "Now press the power button on top of the case.";
    [TextArea] public string noPowerMessage = "Nothing happens: the PSU switch at the back is off.";
    [TextArea] public string missingMessage = "Nothing happens: the {0} is not plugged in.";

    public bool SwitchOn { get; private set; }
    public bool IsOn { get; private set; }
    [Tooltip("Stage 5: decides why the PC does not start and whether it shows a picture.")]
    public PCService service;

    public string Step => SwitchOn ? buttonStep : switchStep;

    private Quaternion switchOff;
    private Vector3 buttonUp;
    private float buttonDownUntil, fanSpeed, hideHintAt = -1f;
    private Material ledOff;
    private Vector3[] fanAxes;
    private PCPart[] fanOwners;
    private AudioClip clickClip, startClip, failClip;

    private void Awake()
    {
        if (psuSwitch != null) switchOff = psuSwitch.localRotation;
        if (powerButton != null) buttonUp = powerButton.localPosition;
        if (powerLed != null) ledOff = powerLed.sharedMaterial;
        // Each rotor spins about its thinnest axis (the fan's axle).
        fanAxes = new Vector3[fans.Length];
        fanOwners = new PCPart[fans.Length];
        for (int i = 0; i < fans.Length; i++)
        {
            // A fan on a part that is taken out (the cooler, Stage 5) stays still.
            fanOwners[i] = fans[i] != null ? fans[i].GetComponentInParent<PCPart>(true) : null;
            var filter = fans[i] != null ? fans[i].GetComponent<MeshFilter>() : null;
            Vector3 size = filter != null && filter.sharedMesh != null ? filter.sharedMesh.bounds.size : Vector3.one;
            fanAxes[i] = size.x <= size.y && size.x <= size.z ? Vector3.right : size.y <= size.z ? Vector3.up : Vector3.forward;
        }
        const int rate = 44100;
        clickClip = Tone(rate, 0.03f, 0.4f, 2400f, 1800f);
        startClip = Tone(rate, 0.6f, 0.35f, 220f, 440f);
        failClip = Tone(rate, 0.25f, 0.35f, 160f, 150f);
        if (switchButton != null) switchButton.onClick.AddListener(ToggleSwitch);
        if (powerButtonUI != null) powerButtonUI.onClick.AddListener(PressButton);
        Apply();
    }

    // The PSU's rocker: O and I. Turning it off also turns the PC off.
    public void ToggleSwitch()
    {
        SwitchOn = !SwitchOn;
        if (!SwitchOn) IsOn = false;
        Play(clickClip, psuSwitch);
        Apply();
        if (stage != null) stage.RefreshProgress();
    }

    // The case's power button: starts the PC if everything is ready, turns it off if it is running.
    public void PressButton()
    {
        buttonDownUntil = Time.time + 0.2f;
        Play(clickClip, powerButton);
        if (IsOn)
        {
            IsOn = false;
        }
        else
        {
            string problem = Problem();
            if (problem != null)
            {
                Play(failClip, powerButton);
                if (hintPanel != null)
                {
                    hintPanel.Show(powerButton, problem, PCPart.Red);
                    hideHintAt = Time.time + 3f;
                }
                return;
            }
            IsOn = true;
            Play(startClip, powerButton);
        }
        Apply();
        if (stage != null) stage.RefreshProgress();
    }

    // Why the PC would not start: the first part not plugged in, or the switch.
    private string Problem()
    {
        // While servicing, a missing part does not stop the fans: the symptoms tell what is wrong.
        if (service != null && PCService.Active) return SwitchOn ? service.PowerProblem() : noPowerMessage;
        if (stage != null)
            foreach (var part in stage.parts)
                if (part != null && !part.IsInstalled) return string.Format(missingMessage, part.partName);
        if (psu != null && !psu.IsInstalled) return string.Format(missingMessage, psu.partName);
        return SwitchOn ? null : noPowerMessage;
    }

    // Debug and Challenge: switch on and start.
    public void TurnOn()
    {
        SwitchOn = true;
        IsOn = true;
        Apply();
    }

    // Off with the switch left as it is (the PC shut itself down, or the service job starts).
    public void Shutdown()
    {
        if (!IsOn) return;
        IsOn = false;
        Apply();
        if (stage != null) stage.RefreshProgress();
    }

    public void ResetPower()
    {
        SwitchOn = false;
        IsOn = false;
        fanSpeed = 0f;
        Apply();
    }

    private void Apply()
    {
        if (psuSwitch != null) psuSwitch.localRotation = SwitchOn ? switchOff * Quaternion.Euler(switchAngle, 0, 0) : switchOff;
        if (powerLed != null) powerLed.sharedMaterial = IsOn && ledOn != null ? ledOn : ledOff;
        if (bootScreen != null) bootScreen.SetActive(IsOn && (service == null || service.ShowsPicture));
    }

    private void Update()
    {
        if (powerButton != null)
        {
            // The button's parent (the case model) is in real metres.
            bool down = Time.time < buttonDownUntil;
            powerButton.localPosition = down ? buttonUp - powerButton.localRotation * Vector3.up * buttonTravel : buttonUp;
        }
        if (bootScreen != null && service != null && bootScreen.activeSelf != (IsOn && service.ShowsPicture)) Apply();
        // Fans spin up over a second and run down over three.
        fanSpeed = Mathf.MoveTowards(fanSpeed, IsOn ? 1f : 0f, Time.deltaTime * (IsOn ? 1f : 0.33f));
        if (fanSpeed > 0f)
            for (int i = 0; i < fans.Length; i++)
                if (fans[i] != null && (fanOwners[i] == null || fanOwners[i].IsInstalled)) fans[i].localRotation *=Quaternion.AngleAxis(fanRpm * 6f * fanSpeed * Time.deltaTime, fanAxes[i]);
        if (hideHintAt > 0f && Time.time > hideHintAt)
        {
            hideHintAt = -1f;
            if (hintPanel != null) hintPanel.Hide();
        }
    }

    private void Play(AudioClip clip, Transform at)
    {
        if (clip != null && at != null) AudioSource.PlayClipAtPoint(clip, at.position, 0.6f * GameSession.EffectsVolume);
    }

    // A tone gliding from one pitch to another, with a short fade in and out.
    public static AudioClip Tone(int rate, float length, float level, float from, float to)
    {
        int count = Mathf.CeilToInt(rate * length);
        var data = new float[count];
        float phase = 0f;
        for (int i = 0; i < count; i++)
        {
            float f = (float)i / count;
            float hz = Mathf.Lerp(from, to, f);
            phase += 2 * Mathf.PI * hz / rate;
            float envelope = Mathf.Min(1f, i / (rate * 0.005f)) * Mathf.Min(1f, (count - i) / (rate * 0.03f));
            data[i] = Mathf.Sin(phase) * envelope * level;
        }
        var clip = AudioClip.Create("PCPower Tone", count, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
