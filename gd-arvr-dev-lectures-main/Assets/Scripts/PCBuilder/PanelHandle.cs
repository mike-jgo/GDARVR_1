using Oculus.Interaction;
using UnityEngine;

// One solver owns the pose: follow the held point, stay upright and face the player.
// Applying the grab offset after rotation keeps wrist tilt from pulling the handle away.
[DefaultExecutionOrder(1000)]
public class PanelHandle : MonoBehaviour, ITransformer
{
    [Tooltip("The panel this bar moves (the Grabbable's target).")]
    public Transform panel;
    public Transform[] followers;

    [Header("Look (Quest-style pill)")]
    public Color restColor = new Color32(0x9c, 0xa7, 0xa7, 0xff);
    public Color hoverColor = new Color32(0xe2, 0xea, 0xe9, 0xff);
    public Color heldColor = new Color32(0x1a, 0xcc, 0xcc, 0xff);
    public float hoverScale = 1.15f;
    // Fade distances in handle lengths (12 cm real): fully shown within about 2.5 cm, hidden beyond
    // about 7 cm, so hands at rest beside a panel do not light its handles.
    private const float showNear = 0.2f, showFar = 0.6f;

    public bool PlacedByPlayer { get; set; }

    private Grabbable grab;
    private Renderer bar;
    private MaterialPropertyBlock block;
    private Vector3 restScale;
    private readonly System.Collections.Generic.HashSet<int> hovering = new System.Collections.Generic.HashSet<int>();
    private Color shownColor;
    private float shownAlpha, shownScale = 1;
    private float halfLength;

    private IGrabbable grabbable;
    private Transform head;
    private bool held;
    private Vector3 localGrab, targetPoint, followedPoint;
    private Vector3[] followerPositions;
    private Quaternion[] followerRotations;

    private void Awake()
    {
        grab = GetComponent<Grabbable>();
        grab.InjectOptionalOneGrabTransformer(this);
        grab.InjectOptionalTwoGrabTransformer(this);
        grab.MaxGrabPoints = 1;
        var body = GetComponent<Rigidbody>();
        body.interpolation = RigidbodyInterpolation.None;
        body.isKinematic = true;
        body.useGravity = false;
        // Without a movement provider a ray grab reports the ray's hit on the bar, and Pose.identity
        // (the world origin) on any frame the ray slips off it: the panel jumped to the middle of the room.
        // This keeps the grab point fixed relative to the controller instead.
        var ray = GetComponent<RayInteractable>();
        if (ray != null)
            ray.InjectOptionalMovementProvider(gameObject.AddComponent<MoveRelativeToTargetProvider>());
        bar = GetComponent<Renderer>();
        block = new MaterialPropertyBlock();
        restScale = transform.localScale;
        var mesh = GetComponent<MeshFilter>();
        halfLength = mesh != null && mesh.sharedMesh != null ? mesh.sharedMesh.bounds.extents.x * transform.lossyScale.x : 0.1f;
        shownColor = restColor;
        ShowState();
    }

    private void OnEnable() => grab.WhenPointerEventRaised += OnPointer;

    // Hover and grab light the pill up, like the Quest's window grabber.
    private void OnPointer(PointerEvent evt)
    {
        if (evt.Type == PointerEventType.Hover) hovering.Add(evt.Identifier);
        else if (evt.Type == PointerEventType.Unhover || evt.Type == PointerEventType.Cancel) hovering.Remove(evt.Identifier);
    }

    // Hidden until a hand, fingertip, controller or ray end comes near this side; hover and grab
    // light it up, like the Quest's window grabbers.
    private void Update()
    {
        bool active = held || hovering.Count > 0;
        Color color = held ? heldColor : active ? hoverColor : restColor;
        float alpha = active ? 1 : Proximity();
        float scale = active ? hoverScale : 1;
        if (color == shownColor && alpha == shownAlpha && scale == shownScale) return;
        float t = 1f - Mathf.Exp(-Time.unscaledDeltaTime / 0.05f);   // about 150 ms to settle
        shownColor = Color.Lerp(shownColor, color, t);
        shownAlpha = Mathf.Lerp(shownAlpha, alpha, t);
        shownScale = Mathf.Lerp(shownScale, scale, t);
        if (Mathf.Abs(shownScale - scale) < 0.002f && Mathf.Abs(shownAlpha - alpha) < 0.005f
            && ((Vector4)(shownColor - color)).sqrMagnitude < 0.00001f)
        {
            shownColor = color;
            shownAlpha = alpha;
            shownScale = scale;
        }
        ShowState();
    }

    private void ShowState()
    {
        transform.localScale = restScale * shownScale;
        if (bar == null) return;
        bar.enabled = shownAlpha > 0.01f;
        bar.GetPropertyBlock(block);
        Color c = shownColor;
        c.a = shownAlpha;
        block.SetColor("_BaseColor", c);
        bar.SetPropertyBlock(block);
    }

    // 1 within showNear handle lengths of the nearest point, 0 beyond showFar.
    private float Proximity()
    {
        var points = Points();
        if (points.Count == 0) return 0;
        Vector3 axis = transform.right * halfLength, center = transform.position;
        float best = float.MaxValue;
        foreach (var p in points)
        {
            float along = Mathf.Clamp(Vector3.Dot(p - center, axis) / axis.sqrMagnitude, -1, 1);
            best = Mathf.Min(best, Vector3.Distance(p, center + axis * along));
        }
        float length = 2 * halfLength;
        return 1 - Mathf.Clamp01((best / length - showNear) / (showFar - showNear));
    }

    // Where the player is reaching from, gathered once a frame for every handle.
    private static readonly System.Collections.Generic.List<Vector3> points = new System.Collections.Generic.List<Vector3>();
    private static int pointsFrame = -1;
    private static RayInteractor[] rays;
    private static GrabInteractor[] grabs;
    private static Oculus.Interaction.HandGrab.HandGrabInteractor[] handGrabs;
    private static PokeInteractor[] pokes;

    private static System.Collections.Generic.List<Vector3> Points()
    {
        if (pointsFrame == Time.frameCount) return points;
        pointsFrame = Time.frameCount;
        points.Clear();
        if (rays == null)
        {
            rays = FindObjectsByType<RayInteractor>(FindObjectsInactive.Include);
            grabs = FindObjectsByType<GrabInteractor>(FindObjectsInactive.Include);
            handGrabs = FindObjectsByType<Oculus.Interaction.HandGrab.HandGrabInteractor>(FindObjectsInactive.Include);
            pokes = FindObjectsByType<PokeInteractor>(FindObjectsInactive.Include);
        }
        foreach (var r in rays)
            if (r != null && r.isActiveAndEnabled && r.CollisionInfo.HasValue) points.Add(r.End);
        // Grab interactors' own transforms stay at the rig root: use the parts that follow the
        // controller (its grab sphere) and the hand (palm and pinch points).
        foreach (var g in grabs)
            if (g != null && g.isActiveAndEnabled && g.Rigidbody != null) points.Add(g.Rigidbody.position);
        foreach (var h in handGrabs)
            if (h != null && h.isActiveAndEnabled)
            {
                if (h.PalmPoint != null) points.Add(h.PalmPoint.position);
                if (h.PinchPoint != null) points.Add(h.PinchPoint.position);
            }
        foreach (var p in pokes)
            if (p != null && p.isActiveAndEnabled) points.Add(p.Origin);
        return points;
    }

    // A ray that lost its hit still reports Pose.identity; never follow that.
    private static bool Valid(Pose pose) => pose.position != Vector3.zero || pose.rotation != Quaternion.identity;

    public void Initialize(IGrabbable target) => grabbable = target;

    public void BeginTransform()
    {
        if (!Valid(grabbable.GrabPoints[0])) return;
        held = true;
        targetPoint = followedPoint = grabbable.GrabPoints[0].position;
        localGrab = panel.InverseTransformPoint(targetPoint);
        var rig = FindAnyObjectByType<OVRCameraRig>();
        head = rig != null ? rig.centerEyeAnchor : Camera.main != null ? Camera.main.transform : null;
        int count = followers != null ? followers.Length : 0;
        followerPositions = new Vector3[count];
        followerRotations = new Quaternion[count];
        for (int i = 0; i < count; i++)
        {
            followerPositions[i] = Quaternion.Inverse(panel.rotation) * (followers[i].position - panel.position);
            followerRotations[i] = Quaternion.Inverse(panel.rotation) * followers[i].rotation;
        }
    }

    public void UpdateTransform()
    {
        if (held && Valid(grabbable.GrabPoints[0])) targetPoint = grabbable.GrabPoints[0].position;
    }

    public void EndTransform()
    {
        if (held) PlacedByPlayer = true;
        held = false; // Keep the last displayed pose, without a release-frame jump.
    }

    private void OnDisable()
    {
        grab.WhenPointerEventRaised -= OnPointer;
        hovering.Clear();
        EndTransform();
        shownColor = restColor;
        shownAlpha = 0;
        shownScale = 1;
        ShowState();
    }

    private void LateUpdate()
    {
        if (!held) return;
        followedPoint = Vector3.Lerp(followedPoint, targetPoint, 1f - Mathf.Exp(-Time.unscaledDeltaTime / 0.025f));
        Vector3 center = followedPoint - panel.TransformVector(localGrab);
        Vector3 forward = head != null ? center - head.position : panel.forward;
        forward.y = 0;
        if (forward.sqrMagnitude > 0.0001f)
            panel.rotation = Quaternion.Slerp(panel.rotation, Quaternion.LookRotation(forward, Vector3.up),
                1f - Mathf.Exp(-Time.unscaledDeltaTime / 0.05f));
        panel.position += followedPoint - panel.TransformPoint(localGrab);
        for (int i = 0; i < followerPositions.Length; i++)
            followers[i].SetPositionAndRotation(panel.position + panel.rotation * followerPositions[i], panel.rotation * followerRotations[i]);
    }
}
