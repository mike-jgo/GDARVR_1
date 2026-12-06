using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The settings: a floating panel that opens in front of the player with the left controller's Menu
// button (or Settings on the start menu) and stays where it opened. Volumes, hints, turning, the
// comfort vignette, graphics quality, the guide panel and the way back to the start menu. Values
// live in GameSession.
public class SettingsPanel : MonoBehaviour
{
    public GameObject content;
    public StartMenu menu;
    public GuidePanel guide;
    public Slider masterSlider, effectsSlider;
    public Button hintsButton, turnButton, angleButton, comfortButton, graphicsButton, menuButton, guideButton, closeButton;
    public TMP_Text hintsLabel, turnLabel, angleLabel, comfortLabel, graphicsLabel;
    [Tooltip("Metres in front of the player's eyes, before the room scale.")]
    public float distance = 0.45f;
    [Tooltip("Metres below eye height, before the room scale.")]
    public float drop = 0.12f;

    // Open while it or the guide panel shown in its place is up.
    public bool IsOpen => content.activeSelf || (guide != null && guide.IsOpen);

    private bool fromMenu;

    private void Awake()
    {
        masterSlider.onValueChanged.AddListener(GameSession.SetMasterVolume);
        effectsSlider.onValueChanged.AddListener(GameSession.SetEffectsVolume);
        hintsButton.onClick.AddListener(() => GameSession.SetHints(!GameSession.HintsSetting));
        turnButton.onClick.AddListener(() => GameSession.SetSmoothTurn(!GameSession.SmoothTurn));
        angleButton.onClick.AddListener(() =>
        {
            int i = System.Array.IndexOf(GameSession.SnapAngles, GameSession.SnapAngle);
            GameSession.SetSnapAngle(GameSession.SnapAngles[(i + 1) % GameSession.SnapAngles.Length]);
        });
        comfortButton.onClick.AddListener(() => GameSession.SetComfort((GameSession.Comfort + 1) % GameSession.ComfortNames.Length));
        graphicsButton.onClick.AddListener(() => GameSession.SetGraphics((GameSession.Graphics + 1) % GameSession.GraphicsNames.Length));
        menuButton.onClick.AddListener(MainMenu);
        guideButton.onClick.AddListener(() =>
        {
            content.SetActive(false);
            guide.Open(transform);
        });
        closeButton.onClick.AddListener(Close);
        content.SetActive(false);
    }

    private void OnEnable() => GameSession.Changed += Sync;
    private void OnDisable() => GameSession.Changed -= Sync;

    private void Update()
    {
        if (OVRInput.GetDown(OVRInput.Button.Start)) Toggle();
    }

    public void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    public void Open()
    {
        // From the start menu, the panel takes the menu's place and gives it back on Close.
        fromMenu = menu != null && menu.content.activeSelf;
        if (fromMenu) menu.Hide();
        StartMenu.PlaceInFront(transform, distance, drop);
        Sync();
        content.SetActive(true);
    }

    // Back from the guide panel, in the same spot.
    public void Show()
    {
        Sync();
        content.SetActive(true);
    }

    public void MainMenu()
    {
        Close();
        if (GameSession.Current != null) GameSession.Current.OpenMenu();
    }

    public void Close()
    {
        content.SetActive(false);
        if (guide != null) guide.Hide();
        if (fromMenu && GameSession.Mode == GameMode.None) menu.content.SetActive(true);
        fromMenu = false;
    }

    private void Sync()
    {
        masterSlider.SetValueWithoutNotify(GameSession.MasterVolume);
        effectsSlider.SetValueWithoutNotify(GameSession.EffectsVolume);
        hintsLabel.text = $"Hints: {(GameSession.HintsSetting ? "On" : "Off")}";
        turnLabel.text = $"Turning: {(GameSession.SmoothTurn ? "Smooth" : "Snap")}";
        angleLabel.text = $"Snap angle: {GameSession.SnapAngle:0}°";
        angleButton.interactable = !GameSession.SmoothTurn;
        comfortLabel.text = $"Comfort vignette: {GameSession.ComfortNames[GameSession.Comfort]}";
        graphicsLabel.text = $"Graphics: {GameSession.GraphicsNames[GameSession.Graphics]}";
    }
}
