using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The guide and the item catalogue on a floating panel, opened with Guide on the settings panel
// and shown in its place. Two tabs: the guide (next step) and the catalogue (every part and tool,
// paged with < and >). Settings goes back, Main menu and Close work as on the settings panel.
// In Story it also pops up in front of the player on the guide tab when the step changes, or where
// the player last dragged it by its grab bar while they are still within 1 m of that spot.
public class GuidePanel : MonoBehaviour
{
    public GameObject content;
    public SettingsPanel settings;
    public GameObject guidePage, cataloguePage;
    public Button guideTab, catalogueTab, settingsButton, menuButton, closeButton;

    [Header("Catalogue")]
    public PCPart[] items;
    public TMP_Text itemTitle, itemBody, itemPage;
    public RawImage itemImage;
    public Button previousButton, nextButton;

    public bool IsOpen => content.activeSelf;

    private int index;
    private PhoneGuide guideText;
    private GameMode lastMode;
    private PanelHandle[] handles;

    private void Awake()
    {
        guideText = GetComponent<PhoneGuide>();
        handles = GetComponentsInChildren<PanelHandle>(true);
        guideTab.onClick.AddListener(() => ShowPage(guidePage));
        catalogueTab.onClick.AddListener(() => ShowPage(cataloguePage));
        previousButton.onClick.AddListener(() => Page(-1));
        nextButton.onClick.AddListener(() => Page(1));
        settingsButton.onClick.AddListener(() =>
        {
            Hide();
            settings.transform.SetPositionAndRotation(transform.position, transform.rotation);
            settings.Show();
        });
        menuButton.onClick.AddListener(settings.MainMenu);
        closeButton.onClick.AddListener(settings.Close);
        content.SetActive(false);
    }

    private void OnEnable()
    {
        if (guideText != null) guideText.MessageChanged += PopUp;
        GameSession.Changed += OnSessionChanged;
    }

    private void OnDisable()
    {
        if (guideText != null) guideText.MessageChanged -= PopUp;
        GameSession.Changed -= OnSessionChanged;
    }

    private void OnSessionChanged()
    {
        if (GameSession.Mode == GameMode.Story && lastMode != GameMode.Story) PopUp();
        lastMode = GameSession.Mode;
    }

    // Story only, and not over the settings panel.
    private void PopUp()
    {
        if (GameSession.Mode != GameMode.Story || settings.content.activeSelf) return;
        if (!KeepPlayerSpot()) StartMenu.PlaceInFront(transform, settings.distance, settings.drop);
        ShowPage(guidePage);
        content.SetActive(true);
    }

    // The player dragged it somewhere and is still within 1 m (real) of it.
    private bool KeepPlayerSpot()
    {
        if (!System.Array.Exists(handles, h => h.PlacedByPlayer)) return false;
        var rig = FindAnyObjectByType<OVRCameraRig>();
        if (rig == null) return false;
        float scale = transform.parent != null ? transform.parent.lossyScale.y : 1f;
        Vector3 d = transform.position - rig.centerEyeAnchor.position;
        d.y = 0;
        return d.magnitude < 1f * scale;
    }

    // Opens on the guide tab where `at` (the settings panel) is.
    public void Open(Transform at)
    {
        transform.SetPositionAndRotation(at.position, at.rotation);
        ShowPage(guidePage);
        content.SetActive(true);
    }

    public void Hide() => content.SetActive(false);

    private void ShowPage(GameObject page)
    {
        guidePage.SetActive(page == guidePage);
        cataloguePage.SetActive(page == cataloguePage);
        // The open tab cannot be pressed, which also marks it.
        guideTab.interactable = page != guidePage;
        catalogueTab.interactable = page != cataloguePage;
        if (page == cataloguePage) ShowItem();
    }

    private void Page(int step)
    {
        if (items == null || items.Length == 0) return;
        index = (index + step + items.Length) % items.Length;
        ShowItem();
    }

    private void ShowItem()
    {
        if (items == null || items.Length == 0) return;
        var part = items[index];
        itemTitle.text = (part.isTool ? "Tool: " : "") + part.partName;
        string body = "";
        if (!string.IsNullOrEmpty(part.fullName)) body += $"<b>{part.fullName}</b>\n";
        if (!string.IsNullOrEmpty(part.company)) body += $"<size=85%>{part.company}</size>\n";
        body += $"\n{part.specs}\n\n<color=#9FE8E8>Uses</color>\n{part.functions}";
        itemBody.text = body;
        itemPage.text = $"{index + 1} / {items.Length}";
        itemImage.texture = part.preview;
        itemImage.enabled = part.preview != null;
    }
}
