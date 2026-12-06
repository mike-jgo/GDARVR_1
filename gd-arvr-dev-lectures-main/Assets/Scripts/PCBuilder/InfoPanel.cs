using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Spatial information panel. It pops up when a part is grabbed,
// selected with the ray, or picked in the inventory, and its Close button hides it again.
public class InfoPanel : MonoBehaviour
{
    public GameObject content;
    public TMP_Text title;
    public TMP_Text specs;
    public TMP_Text functions;
    public TMP_Text connections;
    public RawImage image;
    public Button backButton;

    public PCPart Shown { get; private set; }
    private string lastTitle;

    private void Awake()
    {
        if (backButton != null) backButton.onClick.AddListener(Hide);
        if (content != null) content.SetActive(false);
    }

    public void Show(PCPart part)
    {
        Shown = part;
        if (content != null) content.SetActive(true);
        if (specs != null)
        {
            string header = string.IsNullOrEmpty(part.fullName) ? "" : $"<b>{part.fullName}</b>\n";
            if (!string.IsNullOrEmpty(part.company)) header += $"<size=80%>{part.company}</size>\n";
            specs.text = header + part.specs;
        }
        if (functions != null) functions.text = part.functions;
        if (connections != null) connections.text = part.connections;
        if (image != null)
        {
            image.texture = part.preview;
            image.enabled = part.preview != null;
        }
        lastTitle = null;
        Refresh();
    }

    public void Hide()
    {
        Shown = null;
        if (content != null) content.SetActive(false);
    }

    // Keeps the INSTALLED tag on the title in step with the part.
    public void Refresh()
    {
        if (Shown == null || title == null) return;
        string text = Shown.partName + (Shown.IsInstalled ? "  (installed)" : "");
        if (text == lastTitle) return;
        lastTitle = text;
        title.text = text;
    }
}
