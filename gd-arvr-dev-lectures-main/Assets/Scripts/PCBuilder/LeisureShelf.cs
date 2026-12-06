using UnityEngine;

// The parts shelf beside the Stage 1 desk: it shows only in Leisure, with other CPUs, RAM and a
// bigger graphics card to build with. Some fit the board, some do not (PCPart.incompatible). A
// shelf part that falls off goes back to its spot on the shelf. Starting Story or a Challenge puts
// the shelf parts back and hides the shelf; the start menu leaves it as it is.
public class LeisureShelf : MonoBehaviour
{
    [Tooltip("The rack itself (boards, legs, labels).")]
    public GameObject rack;
    public PCPart[] parts;

    private bool? shown;

    private void Update()
    {
        bool show = GameSession.Mode == GameMode.Leisure || (GameSession.Mode == GameMode.None && shown == true);
        if (show == shown) return;
        shown = show;
        if (rack != null) rack.SetActive(show);
        foreach (var part in parts)
        {
            if (part == null) continue;
            if (!show && part.gameObject.activeSelf) part.ResetToStart();
            part.gameObject.SetActive(show);
        }
    }
}
