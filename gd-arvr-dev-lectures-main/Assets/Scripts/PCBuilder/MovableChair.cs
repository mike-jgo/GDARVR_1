using Oculus.Interaction;
using UnityEngine;

// A chair or stool the player can grab and slide around the floor: while it is held it keeps its
// starting tilt and only turns about y, stays at its floor height, and stays inside the room.
[DefaultExecutionOrder(1000)]
public class MovableChair : MonoBehaviour
{
    public float floorY;
    [Tooltip("Room floor area the pivot stays in (x, z).")]
    public Vector2 roomMin, roomMax;

    private Grabbable grabbable;
    private Quaternion startRotation;
    private Vector3 levelAxis;
    private bool wasHeld, freeKnown;
    private Vector3 freePosition;
    private Rigidbody body;

    private void Awake()
    {
        grabbable = GetComponent<Grabbable>();
        body = GetComponent<Rigidbody>();
        startRotation = transform.rotation;
        // The local axis that lies flattest; its turn about y is the chair's turn.
        levelAxis = Vector3.forward;
        float flattest = float.MaxValue;
        foreach (var axis in new[] { Vector3.right, Vector3.up, Vector3.forward })
        {
            float y = Mathf.Abs((startRotation * axis).y);
            if (y < flattest) { flattest = y; levelAxis = axis; }
        }
    }

    private void LateUpdate()
    {
        bool held = grabbable != null && grabbable.GrabPoints.Count > 0;
        // Also on the release frame: the release itself can still move the chair.
        bool level = held || wasHeld;
        wasHeld = held;
        if (!level) return;
        Vector3 from = Vector3.ProjectOnPlane(startRotation * levelAxis, Vector3.up);
        Vector3 to = Vector3.ProjectOnPlane(transform.rotation * levelAxis, Vector3.up);
        float yaw = to.sqrMagnitude > 0.0001f ? Vector3.SignedAngle(from, to, Vector3.up) : 0f;
        Vector3 p = transform.position;
        p.x = Mathf.Clamp(p.x, roomMin.x, roomMax.x);
        p.z = Mathf.Clamp(p.z, roomMin.y, roomMax.y);
        p.y = floorY;
        transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f) * startRotation);
        // Desks, cabinets and the other chairs stop it; loose parts on the floor do not.
        int solids = PCPart.SolidMask & ~LayerMask.GetMask(PCBuildController.PartLayer);
        if (body != null && freeKnown) HeldCollision.Sweep(body, freePosition, p, solids, true);
        HeldCollision.PushOut(transform, GetComponentsInChildren<Collider>(), solids, true);
        p = transform.position;
        p.x = Mathf.Clamp(p.x, roomMin.x, roomMax.x);
        p.z = Mathf.Clamp(p.z, roomMin.y, roomMax.y);
        transform.position = p;
        freePosition = p;
        freeKnown = held;
    }
}
