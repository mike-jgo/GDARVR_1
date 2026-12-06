using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using UnityEngine;

// Something the controller ray can tap (press and let go of the trigger on it): a free slot of the
// selected part, a loose screw, or a station marker on the floor. TapPlacer decides what a tap does.
public class TapTarget : MonoBehaviour
{
    public PCPart part;
    public Transform socket;
    public PCScrew screw;
    [Tooltip("Stage 5: the paste on the CPU, wiped with this cloth.")]
    public CleaningCloth wipe;
    [Tooltip("A station: where the player stands, facing the work.")]
    public Transform station;

    public bool IsHovered => ray != null && (ray.State == InteractableState.Hover || ray.State == InteractableState.Select);

    private RayInteractable ray;
    private bool wasSelected;

    private void Awake() => ray = GetComponent<RayInteractable>();

    private void OnDisable() => wasSelected = false;

    private void Update()
    {
        bool selected = ray != null && ray.State == InteractableState.Select;
        if (wasSelected && !selected && TapPlacer.Instance != null) TapPlacer.Instance.Tap(this);
        wasSelected = selected;
    }

    // A trigger box the ray can hit. It is built inactive so the interactable gets its surface
    // before it wakes up; the caller sets the fields and activates it.
    public static TapTarget Create(string name, Transform parent, Vector3 center, Vector3 size)
    {
        var go = new GameObject(name);
        go.SetActive(false);
        go.transform.SetParent(parent, false);
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = center;
        box.size = size;
        var surface = go.AddComponent<ColliderSurface>();
        surface.InjectCollider(box);
        var rayInteractable = go.AddComponent<RayInteractable>();
        rayInteractable.InjectSurface(surface);
        return go.AddComponent<TapTarget>();
    }
}
