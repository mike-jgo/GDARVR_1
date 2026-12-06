using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;

// Touching a part with a fingertip (hand or controller poke point) shows its info, like pointing
// at it with the ray; touching furniture that has a FlavorText shows its line on the FlavorPanel.
// Only the moment of touching counts, and each object waits `repeatSeconds` before it reacts again.
// Nothing reacts while a part is held, nor a chair while it is being moved.
public class FingerPoke : MonoBehaviour
{
    [Tooltip("Radius of the fingertip, in world units (the room is 6x real size).")]
    public float touchRadius = 0.06f;
    public float repeatSeconds = 1.5f;

    private readonly List<PokeInteractor> pokers = new List<PokeInteractor>();
    private readonly Dictionary<PokeInteractor, HashSet<Object>> touching = new Dictionary<PokeInteractor, HashSet<Object>>();
    private readonly Dictionary<Object, float> lastPoke = new Dictionary<Object, float>();
    private readonly Collider[] hits = new Collider[8];
    private int partMask;

    private void Start()
    {
        int layer = LayerMask.NameToLayer(PCBuildController.PartLayer);
        partMask = layer >= 0 ? 1 << layer : ~0;
        pokers.AddRange(FindObjectsByType<PokeInteractor>(FindObjectsInactive.Include));
    }

    private void LateUpdate()
    {
        // While a part is held its fingers press it against the board, which is not a poke.
        bool holding = false;
        foreach (var part in PCPart.All) if (part.IsHeld) { holding = true; break; }
        foreach (var poker in pokers)
        {
            if (poker == null) continue;
            if (!touching.TryGetValue(poker, out var was)) touching[poker] = was = new HashSet<Object>();
            var now = new HashSet<Object>();
            if (poker.isActiveAndEnabled && !holding) Touched(poker.Origin, now);
            foreach (var thing in now)
                if (!was.Contains(thing)) Poke(thing, poker.Origin);
            touching[poker] = now;
        }
    }

    private void Touched(Vector3 point, HashSet<Object> into)
    {
        int n = Physics.OverlapSphereNonAlloc(point, touchRadius, hits, partMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var part = hits[i].GetComponentInParent<PCPart>();
            if (part != null && part.enabled && !part.IsHeld && !part.IsFlying) into.Add(part);
        }
        foreach (var flavor in FlavorText.All)
            if (flavor.Contains(point, touchRadius) && !flavor.IsHeld) into.Add(flavor);
    }

    private void Poke(Object thing, Vector3 point)
    {
        if (lastPoke.TryGetValue(thing, out float t) && Time.time - t < repeatSeconds) return;
        lastPoke[thing] = Time.time;
        if (thing is PCPart part) part.Poke();
        else if (thing is FlavorText flavor) flavor.Show(point);
    }
}
