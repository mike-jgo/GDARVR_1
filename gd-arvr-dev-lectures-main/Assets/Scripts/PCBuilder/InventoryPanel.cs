using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Inventory checklist. One row per part, ticked off when the part is installed (and screwed down,
// if it has screws), then a row per step of the stage that is not a part (power on, OS install).
// Tools get a row without a box. Poking or pointing at a part's row shows that part's information
// and highlights it on the bench. Menu opens the settings panel (like the left Menu button).
public class InventoryPanel : MonoBehaviour
{
    public PCBuildController controller;
    public PCPart[] parts;
    public Button[] rows;
    public TMP_Text[] rowLabels;
    public TMP_Text footer;
    [Tooltip("The challenge clock, set by GameSession.")]
    public TMP_Text timer;
    public Button resetButton, menuButton;
    public SettingsPanel settings;
    [Tooltip("Shares its spot with other stages' lists: shown only while its stage is the current one (the first of them before that).")]
    public bool sharesSpot;

    private string[] shown;

    private void Awake()
    {
        for (int i = 0; i < rows.Length && i < parts.Length; i++)
        {
            int index = i;
            rows[i].onClick.AddListener(() => controller.ShowPart(parts[index], true));
        }
        if (resetButton != null) resetButton.onClick.AddListener(() => controller.ResetBuild());
        if (menuButton != null) menuButton.onClick.AddListener(() => settings.Toggle());
    }

    public void Refresh()
    {
        // A list that starts hidden has not run Awake yet.
        if (shown == null || shown.Length != rowLabels.Length) shown = new string[rowLabels.Length];
        int done = 0, total = 0;
        for (int i = 0; i < parts.Length && i < rowLabels.Length; i++)
        {
            var part = parts[i];
            string text;
            if (part == null) continue;
            if (part.isTool) text = $"<color=#9FE8E8>Tool:</color>  {part.partName}";
            else
            {
                total++;
                bool finished = PCBuildController.IsDone(part);
                if (finished) done++;
                text = finished ? $"<color=#4CFF73>[x]</color>  {part.partName}"
                    : part.IsInstalled ? $"[~]  {part.partName}  <size=80%>screws {part.DrivenScrews}/{part.screws.Length}</size>"
                    : $"[  ]  {part.partName}";
            }
            if (text == shown[i]) continue;
            shown[i] = text;
            rowLabels[i].text = text;
        }
        var steps = controller.StepNames;
        for (int i = 0; i < steps.Length && parts.Length + i < rowLabels.Length; i++)
        {
            total++;
            bool finished = controller.StepDone(i);
            if (finished) done++;
            string text = finished ? $"<color=#4CFF73>[x]</color>  {steps[i]}" : $"[  ]  {steps[i]}";
            int row = parts.Length + i;
            if (text == shown[row]) continue;
            shown[row] = text;
            rowLabels[row].text = text;
        }
        if (footer != null)
            footer.text = done == total ? (steps.Length > 0 ? "<color=#4CFF73>All done!</color>" : "<color=#4CFF73>All parts installed!</color>")
                : $"{done} / {total} " + (steps.Length > 0 ? "done" : "installed");
    }

    public void UpdateVisibility()
    {
        if (!sharesSpot) return;
        var current = controller.CurrentStage;
        bool show;
        if (current.inventory != null && current.inventory.sharesSpot) show = current == controller;
        else
        {
            // Before the shared spot's stages: the first of them.
            var stage = controller;
            while (stage.previousStage != null && stage.previousStage.inventory != null && stage.previousStage.inventory.sharesSpot) stage = stage.previousStage;
            show = stage == controller;
        }
        if (gameObject.activeSelf != show) gameObject.SetActive(show);
    }
}
