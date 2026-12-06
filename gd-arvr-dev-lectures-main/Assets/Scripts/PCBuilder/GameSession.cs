using System;
using Oculus.Interaction.Locomotion;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public enum GameMode { None, Story, Challenge, Leisure }

// The game mode and the player's settings. Story walks through the stages with every hint;
// Challenge times one stage with fewer hints (no slot glow, no step-by-step guide); Leisure lets
// the parts go in any order with no timer. Until a mode is picked on the start menu the parts
// cannot be picked up.
[DefaultExecutionOrder(1002)]
public class GameSession : MonoBehaviour
{
    public static GameSession Current { get; private set; }
    public static GameMode Mode { get; private set; } = GameMode.None;

    // Settings, kept between sessions.
    public static bool HintsSetting { get; private set; } = true;
    public static float EffectsVolume { get; private set; } = 1f;
    public static float MasterVolume => AudioListener.volume;
    public static bool SmoothTurn { get; private set; }
    public static float SnapAngle { get; private set; } = 45f;
    public static int Comfort { get; private set; }          // vignette: 0 off, 1 low, 2 medium, 3 high
    public static int Graphics { get; private set; } = 1;    // 0 low, 1 medium, 2 high

    public static readonly float[] SnapAngles = { 30f, 45f, 90f };
    public static readonly string[] ComfortNames = { "Off", "Low", "Medium", "High" };
    public static readonly string[] GraphicsNames = { "Low", "Medium", "High" };

    // Rules the parts and stages read.
    public static bool Playing => Current == null || Mode != GameMode.None;
    public static bool ShowHints => HintsSetting && Mode != GameMode.Challenge;
    public static bool OrderRules => Mode != GameMode.Leisure;

    public static event Action Changed;

    [Tooltip("Stage 1 (motherboard), Stage 2 (case), Stage 3 (cables and power), Stage 4 (OS).")]
    public PCBuildController[] stages;
    public StartMenu menu;

    public int ChallengeStage { get; private set; }
    public bool TimerRunning { get; private set; }
    public float Elapsed => TimerRunning ? Time.time - startTime : elapsed;

    private float startTime, elapsed;
    private string shownTime;

    const string MasterKey = "PCBuilder.MasterVolume", EffectsKey = "PCBuilder.EffectsVolume", HintsKey = "PCBuilder.Hints",
        TurnKey = "PCBuilder.SmoothTurn", AngleKey = "PCBuilder.SnapAngle", ComfortKey = "PCBuilder.Comfort", GraphicsKey = "PCBuilder.Graphics";

    // The render pipeline's own values, put back when play stops in the editor (the asset is shared).
    private static float baseScale, baseShadows;
    private static int baseMsaa;
    private static UniversalRenderPipelineAsset pipeline;

    private void Awake()
    {
        Current = this;
        Mode = GameMode.None;
        AudioListener.volume = PlayerPrefs.GetFloat(MasterKey, 1f);
        EffectsVolume = PlayerPrefs.GetFloat(EffectsKey, 1f);
        HintsSetting = PlayerPrefs.GetInt(HintsKey, 1) == 1;
        // Until the player picks, turning and comfort keep what the rig was set up with.
        var turning = FindAnyObjectByType<TurningSetting>();
        SmoothTurn = PlayerPrefs.HasKey(TurnKey) ? PlayerPrefs.GetInt(TurnKey) == 1
            : turning != null && turning.ControllerTurn.Value == TurningSetting.RotationStyle.Smooth;
        SnapAngle = PlayerPrefs.GetFloat(AngleKey, turning != null ? turning.RotationSnapAngle.Value : 45f);
        var comfort = FindAnyObjectByType<ComfortVignetteSetting>();
        Comfort = PlayerPrefs.GetInt(ComfortKey, comfort != null ? (int)comfort.ComfortLevel.Value : 0);
        Graphics = PlayerPrefs.GetInt(GraphicsKey, 1);
        pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (pipeline != null)
        {
            baseScale = pipeline.renderScale;
            baseMsaa = pipeline.msaaSampleCount;
            baseShadows = pipeline.shadowDistance;
        }
        ApplyTurning();
        ApplyGraphics();
    }

    private void OnDestroy()
    {
        if (Current == this) Current = null;
#if UNITY_EDITOR
        if (pipeline != null)
        {
            pipeline.renderScale = baseScale;
            pipeline.msaaSampleCount = baseMsaa;
            pipeline.shadowDistance = baseShadows;
        }
#endif
    }

    public void StartStory() => Begin(GameMode.Story, 0);
    public void StartChallenge(int stage) => Begin(GameMode.Challenge, stage);
    public void StartLeisure() => Begin(GameMode.Leisure, 0);

    private void Begin(GameMode mode, int challengeStage)
    {
        Mode = mode;
        ChallengeStage = challengeStage;
        if (menu != null) menu.Hide();
        stages[0].ResetBuild();
        // A later stage on its own starts with the stages before it done (Stage 3: the case built;
        // Stage 4: the PC on).
        if (mode == GameMode.Challenge)
            for (int i = 0; i < challengeStage - 1 && i < stages.Length; i++) stages[i].CompleteInstantly();
        TimerRunning = mode == GameMode.Challenge;
        startTime = Time.time;
        elapsed = 0f;
        Changed?.Invoke();
        foreach (var stage in stages) stage.RefreshProgress();
    }

    // Back to the start menu (Main menu on the settings or guide panel): the clock stops and the parts stay put until a mode
    // is picked again (which resets the build).
    public void OpenMenu()
    {
        TimerRunning = false;
        Mode = GameMode.None;
        Changed?.Invoke();
        if (menu != null) menu.Show(menu.welcome);
    }

    private void Update()
    {
        if (TimerRunning && stages[ChallengeStage - 1].IsComplete) FinishChallenge();
        string text = Mode == GameMode.Challenge ? FormatTime(Elapsed) : "";
        if (text == shownTime) return;
        shownTime = text;
        foreach (var stage in stages)
            if (stage.inventory != null && stage.inventory.timer != null) stage.inventory.timer.text = text;
    }

    private void FinishChallenge()
    {
        elapsed = Time.time - startTime;
        TimerRunning = false;
        float best = BestTime(ChallengeStage);
        bool record = best <= 0f || elapsed < best;
        if (record) PlayerPrefs.SetFloat(BestKey(ChallengeStage), elapsed);
        PlayerPrefs.Save();
        Mode = GameMode.None;
        Changed?.Invoke();
        if (menu != null)
            menu.Show($"Stage {ChallengeStage} done in <b>{FormatTime(elapsed)}</b>" +
                      (record ? "  <color=#4CFF73>New best!</color>" : $"  (best {FormatTime(best)})"));
    }

    public static float BestTime(int stage) => PlayerPrefs.GetFloat(BestKey(stage), 0f);
    static string BestKey(int stage) => $"PCBuilder.BestStage{stage}";

    public static string FormatTime(float seconds)
    {
        int minutes = Mathf.FloorToInt(seconds / 60f);
        return $"{minutes}:{seconds - minutes * 60f:00.0}";
    }

    public static void SetMasterVolume(float value)
    {
        AudioListener.volume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(MasterKey, AudioListener.volume);
        Changed?.Invoke();
    }

    public static void SetEffectsVolume(float value)
    {
        EffectsVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(EffectsKey, EffectsVolume);
        Changed?.Invoke();
    }

    public static void SetHints(bool on)
    {
        HintsSetting = on;
        PlayerPrefs.SetInt(HintsKey, on ? 1 : 0);
        Changed?.Invoke();
        if (Current != null) foreach (var stage in Current.stages) stage.RefreshProgress();
    }

    public static void SetSmoothTurn(bool on)
    {
        SmoothTurn = on;
        PlayerPrefs.SetInt(TurnKey, on ? 1 : 0);
        ApplyTurning();
        Changed?.Invoke();
    }

    public static void SetSnapAngle(float degrees)
    {
        SnapAngle = degrees;
        PlayerPrefs.SetFloat(AngleKey, degrees);
        ApplyTurning();
        Changed?.Invoke();
    }

    public static void SetComfort(int level)
    {
        Comfort = Mathf.Clamp(level, 0, ComfortNames.Length - 1);
        PlayerPrefs.SetInt(ComfortKey, Comfort);
        ApplyTurning();
        Changed?.Invoke();
    }

    public static void SetGraphics(int level)
    {
        Graphics = Mathf.Clamp(level, 0, GraphicsNames.Length - 1);
        PlayerPrefs.SetInt(GraphicsKey, Graphics);
        ApplyGraphics();
        Changed?.Invoke();
    }

    // The Meta rig's own settings: turn style and snap angle, and the tunnel vignette while turning
    // and moving.
    private static void ApplyTurning()
    {
        foreach (var turning in FindObjectsByType<TurningSetting>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            turning.ControllerTurn.Value = SmoothTurn ? TurningSetting.RotationStyle.Smooth : TurningSetting.RotationStyle.Snap;
            turning.RotationSnapAngle.Value = SnapAngle;
        }
        foreach (var comfort in FindObjectsByType<ComfortVignetteSetting>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            comfort.ComfortLevel.Value = (ComfortVignetteSetting.ComfortAssistance)Comfort;
    }

    // Low: 80 % resolution, no anti-aliasing, no shadows. Medium: full resolution, 2x MSAA. High:
    // 120 % resolution, 4x MSAA.
    private static void ApplyGraphics()
    {
        if (pipeline == null) return;
        pipeline.renderScale = Graphics == 0 ? 0.8f : Graphics == 1 ? 1f : 1.2f;
        pipeline.msaaSampleCount = Graphics == 0 ? 1 : Graphics == 1 ? 2 : 4;
        pipeline.shadowDistance = Graphics == 0 ? 0f : baseShadows;
    }

    public static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
