using UnityEngine;

// A held part or chair is moved straight to the hand, so physics does not stop it going through
// things. Each frame it travels from where it last stood free towards the hand and stops (and
// slides) at the first solid on the way: the case, desks, shelves, other parts, walls.
public static class HeldCollision
{
    // More than the two colliders' contact offsets (0.01 each): closer than that, a sweep misses.
    private const float Skin = 0.03f;
    private static readonly Collider[] nearby = new Collider[32];

    // The free position on the way from `from` to `to` for the body (at its current rotation).
    // `flat` keeps the move horizontal (chairs slide on the floor).
    public static Vector3 Sweep(Rigidbody body, Vector3 from, Vector3 to, int mask, bool flat)
    {
        var root = body.transform;
        // A sweep does not see what it already touches: start from a free spot.
        Place(body, from);
        PushOut(root, root.GetComponentsInChildren<Collider>(), mask, flat);
        Vector3 position = root.position;
        Vector3 remaining = to - from;
        if (flat) remaining.y = 0f;
        for (int i = 0; i < 3 && remaining.sqrMagnitude > 1e-8f; i++)
        {
            Place(body, position);
            float length = remaining.magnitude;
            Vector3 direction = remaining / length;
            RaycastHit nearest = default;
            bool hit = false;
            foreach (var h in body.SweepTestAll(direction, length, QueryTriggerInteraction.Ignore))
                if (Solid(h.collider, root, mask) && (!hit || h.distance < nearest.distance)) { nearest = h; hit = true; }
            if (!hit) { position += remaining; break; }
            // Up to the contact, then back off along the surface's normal, so the gap holds even
            // after slides that run at a slant to it.
            float travel = nearest.distance;
            position += direction * travel + nearest.normal * Skin;
            // Slide along what it hit with the rest of the move.
            remaining = Vector3.ProjectOnPlane(remaining - direction * travel, nearest.normal);
            if (flat) remaining.y = 0f;
        }
        Place(body, position);
        return position;
    }

    // Moves `root` out of every solid collider on `mask` that its colliders overlap (after a turn).
    // `flat` pushes sideways out of the other's whole footprint and ignores what it stands on.
    public static void PushOut(Transform root, Collider[] own, int mask, bool flat)
    {
        Physics.SyncTransforms();
        for (int pass = 0; pass < 3; pass++)
        {
            bool moved = false;
            foreach (var mine in own)
            {
                if (mine == null || !mine.enabled || mine.isTrigger || !mine.gameObject.activeInHierarchy) continue;
                var box = mine.bounds;
                int count = Physics.OverlapBoxNonAlloc(box.center, box.extents, nearby, Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    var other = nearby[i];
                    if (!Solid(other, root, mask)) continue;
                    // A chair stands on the floor (and rugs, mats): only things that rise above its feet stop it.
                    if (flat && other.bounds.max.y < box.min.y + 0.1f * box.size.y) continue;
                    if (!Physics.ComputePenetration(mine, mine.transform.position, mine.transform.rotation,
                            other, other.transform.position, other.transform.rotation, out Vector3 direction, out float distance)) continue;
                    Vector3 move = flat ? Sideways(mine.bounds, other.bounds) : direction * distance;
                    if (move.sqrMagnitude < 1e-10f) continue;
                    root.position += move;
                    moved = true;
                }
            }
            if (!moved) return;
            Physics.SyncTransforms();
        }
    }

    private static bool Solid(Collider other, Transform root, int mask)
    {
        return ((1 << other.gameObject.layer) & mask) != 0 && !other.isTrigger
            && !other.transform.IsChildOf(root) && !other.CompareTag("Player");
    }

    private static void Place(Rigidbody body, Vector3 position)
    {
        body.transform.position = position;
        body.position = position;
        Physics.SyncTransforms();
    }

    // The shortest move along x or z that takes box a out of box b's footprint.
    private static Vector3 Sideways(Bounds a, Bounds b)
    {
        float x = Mathf.Min(a.max.x, b.max.x) - Mathf.Max(a.min.x, b.min.x);
        float z = Mathf.Min(a.max.z, b.max.z) - Mathf.Max(a.min.z, b.min.z);
        if (x <= 0f || z <= 0f) return Vector3.zero;
        return x < z ? new Vector3(a.center.x < b.center.x ? -x : x, 0, 0) : new Vector3(0, 0, a.center.z < b.center.z ? -z : z);
    }
}
