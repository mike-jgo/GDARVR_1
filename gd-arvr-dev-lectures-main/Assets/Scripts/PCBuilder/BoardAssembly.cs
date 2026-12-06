using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;

// Turns the finished Stage 1 motherboard into one piece the player carries to the case: the
// installed parts, their sockets and the board's extra slots are parented to the board and stop
// being separate grabbables, and the board itself becomes grabbable.
// While carried it must be held by its edges or the I/O ports: a grab over a part (CPU, RAM,
// SSD, GPU, cooler) is a bad grip, which turns it red and stops it installing.
public class BoardAssembly : MonoBehaviour
{
    public PCPart board;
    [Tooltip("The Stage 1 parts that ride on the board, once installed.")]
    public PCPart[] parts;
    [Tooltip("Leisure shelf parts that ride on the board if they are installed instead.")]
    public PCPart[] alternatives;
    [Tooltip("Sockets and slot pieces that move with the board.")]
    public Transform[] carried;
    [Tooltip("Later parts that sit on the board once installed (the CPU cooler).")]
    public PCPart[] mountedParts;
    [Tooltip("The bare board, for its outline.")]
    public Renderer outline;
    [Tooltip("The I/O port block, a good place to hold the board.")]
    public Renderer[] ports;
    [Tooltip("Metres in from the board's outline that count as its edge.")]
    public float edgeBand = 0.04f;
    [Tooltip("Metres around a part that count as grabbing the part.")]
    public float margin = 0.01f;
    public string badGripMessage = "Hold the board by its edges or the I/O ports, not by the parts on it.";

    public bool IsAttached { get; private set; }
    public bool IsOpen { get; private set; }

    private struct Saved { public Transform t; public Transform parent; public Vector3 position; public Quaternion rotation; public Vector3 scale; }
    private readonly List<Saved> saved = new List<Saved>();
    private readonly List<Behaviour> switchedOff = new List<Behaviour>();
    private readonly List<Collider> collidersOff = new List<Collider>();
    // The parts riding on the board: the installed ones (a part left on the mat stays there).
    private readonly List<PCPart> riding = new List<PCPart>();
    private BoxCollider box;
    private Vector3 boxCenter, boxSize, wholeCenter, wholeSize;
    private bool wholeBox;

    private void Awake()
    {
        board.badGrip = IsBadGrip;
        board.badGripMessage = badGripMessage;
        box = board.GetComponent<BoxCollider>();
    }

    public void Attach()
    {
        if (IsAttached) return;
        IsAttached = true;
        saved.Clear();
        switchedOff.Clear();
        collidersOff.Clear();
        riding.Clear();
        foreach (var part in parts) if (part != null && part.IsInstalled) riding.Add(part);
        if (alternatives != null) foreach (var part in alternatives) if (part != null && part.IsInstalled) riding.Add(part);
        foreach (var part in riding)
        {
            part.enabled = false;
            foreach (var behaviour in part.GetComponentsInChildren<MonoBehaviour>())
                if (behaviour.enabled && behaviour is IInteractable) { behaviour.enabled = false; switchedOff.Add(behaviour); }
            foreach (var c in part.GetComponentsInChildren<Collider>())
                if (c.enabled) { c.enabled = false; collidersOff.Add(c); }
            var body = part.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.isKinematic = true;
                body.detectCollisions = false;
                body.interpolation = RigidbodyInterpolation.None;
            }
            Carry(part.transform);
        }
        foreach (var t in carried) Carry(t);

        // One box around the whole assembly, so it can be grabbed and rests on its bottom.
        if (box != null)
        {
            boxCenter = box.center;
            boxSize = box.size;
            var b = BoundsIn(board.transform, board.GetComponentsInChildren<Renderer>());
            wholeCenter = b.center;
            wholeSize = b.size;
            SetWholeBox(true);
        }
        board.RefreshMaterials();
        board.locked = false;
    }

    // Stage 5: the board stays screwed in the case, but the parts on it become separate parts again,
    // held in their slots (which stay on the board), so they can be taken out and put back.
    public void Open()
    {
        if (!IsAttached || IsOpen) return;
        IsOpen = true;
        foreach (var part in riding)
        {
            var s = saved.Find(x => x.t == part.transform);
            if (s.t != null) part.transform.SetParent(s.parent, true);
            part.transform.localScale = s.t != null ? s.scale : part.transform.localScale;
            foreach (var behaviour in part.GetComponentsInChildren<MonoBehaviour>(true))
                if (switchedOff.Contains(behaviour)) behaviour.enabled = true;
            foreach (var c in part.GetComponentsInChildren<Collider>(true))
                if (collidersOff.Contains(c)) c.enabled = true;
            var body = part.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.position = part.transform.position;
                body.rotation = part.transform.rotation;
                body.detectCollisions = true;
                body.interpolation = RigidbodyInterpolation.Interpolate;
            }
            part.enabled = true;
        }
        if (box != null) SetWholeBox(false);
        board.RefreshMaterials();
    }

    // Screwed into the case the board is not carried any more: its own box, so the parts that go on
    // it (paste, cooler, fan) are not stopped by a box around the whole assembly.
    private void LateUpdate()
    {
        if (box != null && IsAttached && !IsOpen && wholeBox == board.IsInstalled) SetWholeBox(!board.IsInstalled);
    }

    private void SetWholeBox(bool whole)
    {
        wholeBox = whole;
        box.center = whole ? wholeCenter : boxCenter;
        box.size = whole ? wholeSize : boxSize;
    }

    public void Detach()
    {
        if (!IsAttached) return;
        IsAttached = false;
        IsOpen = false;
        // The board stops being a physics body first, so nothing restored around it can push it.
        board.locked = true;
        var boardBody = board.GetComponent<Rigidbody>();
        if (boardBody != null) boardBody.isKinematic = true;
        if (box != null) SetWholeBox(false);
        foreach (var s in saved)
        {
            s.t.SetParent(s.parent, false);
            s.t.localPosition = s.position;
            s.t.localRotation = s.rotation;
            s.t.localScale = s.scale;
        }
        foreach (var behaviour in switchedOff) behaviour.enabled = true;
        foreach (var c in collidersOff) c.enabled = true;
        foreach (var part in riding)
        {
            var body = part.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.position = part.transform.position;
                body.rotation = part.transform.rotation;
                body.detectCollisions = true;
                body.interpolation = RigidbodyInterpolation.Interpolate;
            }
            part.enabled = true;
        }
        board.RefreshMaterials();
    }

    private void Carry(Transform t)
    {
        saved.Add(new Saved { t = t, parent = t.parent, position = t.localPosition, rotation = t.localRotation, scale = t.localScale });
        t.SetParent(board.transform, true);
    }

    // Grip rule, worked out on the board's own plane: over a part is bad, over the I/O ports or
    // within the edge band is fine, the bare middle of the board is bad too.
    public bool IsBadGrip(Vector3 world)
    {
        if (!IsAttached) return false;
        var t = board.transform;
        Vector3 p = t.InverseTransformPoint(world);
        float unit = Mathf.Max(0.0001f, t.localScale.x);   // board units to metres
        float m = margin / unit, e = edgeBand / unit;

        foreach (var part in riding)
            if (Over(part.GetComponentsInChildren<Renderer>(), p, m)) return true;
        if (mountedParts != null)
            foreach (var part in mountedParts)
                if (part != null && part.IsInstalled && part.InstalledSocket.IsChildOf(t) && Over(part.GetComponentsInChildren<Renderer>(), p, m)) return true;
        if (Over(ports, p, m)) return false;

        var o = BoundsIn(t, new[] { outline });
        float dx = Mathf.Max(o.min.x - p.x, p.x - o.max.x), dz = Mathf.Max(o.min.z - p.z, p.z - o.max.z);
        if (dx > 0 || dz > 0) return Mathf.Max(dx, dz) > e;             // outside: fine if close to the edge
        return Mathf.Min(-dx, -dz) > e;                                  // inside: fine within the band
    }

    private bool Over(Renderer[] renderers, Vector3 p, float m)
    {
        foreach (var r in renderers)
        {
            if (r == null) continue;
            var b = BoundsIn(board.transform, new[] { r });
            if (p.x > b.min.x - m && p.x < b.max.x + m && p.z > b.min.z - m && p.z < b.max.z + m) return true;
        }
        return false;
    }

    // Renderer bounds in `space`'s local coordinates, from each renderer's own mesh bounds.
    private static Bounds BoundsIn(Transform space, Renderer[] renderers)
    {
        bool any = false;
        var result = new Bounds();
        foreach (var r in renderers)
        {
            if (r == null) continue;
            var local = r.localBounds;
            var m = space.worldToLocalMatrix * r.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                var corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = m.MultiplyPoint3x4(corner);
                if (!any) { result = new Bounds(p, Vector3.zero); any = true; }
                else result.Encapsulate(p);
            }
        }
        return result;
    }
}
