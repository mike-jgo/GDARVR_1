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

    public bool PlacedByPlayer { get; set; }

    private IGrabbable grabbable;
    private Transform head;
    private bool held;
    private Vector3 localGrab, targetPoint, followedPoint;
    private Vector3[] followerPositions;
    private Quaternion[] followerRotations;

    private void Awake()
    {
        var grab = GetComponent<Grabbable>();
        grab.InjectOptionalOneGrabTransformer(this);
        grab.InjectOptionalTwoGrabTransformer(this);
        grab.MaxGrabPoints = 1;
        var body = GetComponent<Rigidbody>();
        body.interpolation = RigidbodyInterpolation.None;
        body.isKinematic = true;
        body.useGravity = false;
    }

    public void Initialize(IGrabbable target) => grabbable = target;

    public void BeginTransform()
    {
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

    public void UpdateTransform() => targetPoint = grabbable.GrabPoints[0].position;

    public void EndTransform()
    {
        if (held) PlacedByPlayer = true;
        held = false; // Keep the last displayed pose, without a release-frame jump.
    }

    private void OnDisable() => EndTransform();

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
