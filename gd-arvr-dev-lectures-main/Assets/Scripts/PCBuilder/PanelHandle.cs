using Oculus.Interaction;
using UnityEngine;

// The grab bar under a floating panel: grab it (hand, grip or ray + trigger) to drag the panel and
// turn it. The panel stays upright. `followers` (panels that share its spot, like the case table's
// checklists) keep their place relative to it. `PlacedByPlayer` is set once the player has moved it.
[DefaultExecutionOrder(1000)]
public class PanelHandle : MonoBehaviour
{
    [Tooltip("The panel this bar moves (the Grabbable's target).")]
    public Transform panel;
    public Transform[] followers;

    public bool PlacedByPlayer { get; set; }

    private Grabbable grabbable;
    private bool wasHeld;
    private Vector3[] followerPositions;
    private Quaternion[] followerRotations;
    private Vector3 restPosition;
    private Quaternion restRotation = Quaternion.identity;

    private void Awake() => grabbable = GetComponent<Grabbable>();

    private void OnEnable()
    {
        if (panel == null) return;
        restPosition = panel.position;
        restRotation = panel.rotation;
    }

    private void LateUpdate()
    {
        bool held = grabbable != null && grabbable.GrabPoints.Count > 0;
        if (held && !wasHeld && followers != null)
        {
            followerPositions = new Vector3[followers.Length];
            followerRotations = new Quaternion[followers.Length];
            // Relative to where the panel was before the grab: it may already have moved this frame.
            var before = Matrix4x4.TRS(restPosition, restRotation, Vector3.one).inverse;
            for (int i = 0; i < followers.Length; i++)
            {
                followerPositions[i] = before.MultiplyPoint3x4(followers[i].position);
                followerRotations[i] = Quaternion.Inverse(restRotation) * followers[i].rotation;
            }
        }
        // Also on the release frame: the release itself can still turn the panel.
        if ((held || wasHeld) && panel != null)
        {
            Vector3 forward = Vector3.ProjectOnPlane(panel.forward, Vector3.up);
            if (forward.sqrMagnitude > 0.0001f) panel.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
            if (followerPositions != null && followerPositions.Length == followers.Length)
                for (int i = 0; i < followers.Length; i++)
                    followers[i].SetPositionAndRotation(panel.position + panel.rotation * followerPositions[i], panel.rotation * followerRotations[i]);
        }
        else if (panel != null)
        {
            restPosition = panel.position;
            restRotation = panel.rotation;
        }
        if (wasHeld && !held) PlacedByPlayer = true;
        wasHeld = held;
    }
}
