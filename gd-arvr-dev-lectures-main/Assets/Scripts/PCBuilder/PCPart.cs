using System;
using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;

// A PC component on the bench. It is picked up like any grabbable (hand or controller grip),
// highlights teal when pointed at or held, green when lined up with one of its slots and red
// near a slot meant for another part, when a part it needs is missing, or when held the wrong
// way. Letting go while lined up (and with nothing wrong) installs it. A tap with the ray picks it
// instead and tapping a slot flies it in (TapPlacer).
// Loose parts are real rigidbodies: they fall, tumble and can be thrown. Installed parts are
// held kinematic in their socket, and follow it if it moves. A part that falls off the desk goes
// back to its mat spot. Tools (the screwdriver) are picked up and used, never installed.
// Run after the SDK's grab updates so snapping wins on the release frame.
[DefaultExecutionOrder(1000)]
public class PCPart : MonoBehaviour
{
    public static readonly List<PCPart> All = new List<PCPart>();
    // Every part that has woken, also while switched off (the Stage 1 parts riding on the carried
    // board are disabled but still fill their slots).
    static readonly List<PCPart> Registered = new List<PCPart>();
    static readonly Dictionary<Transform, PCPart> Hosts = new Dictionary<Transform, PCPart>();

    [Header("Info panel")]
    public string partName = "Part";
    public string fullName;
    public string company;
    [TextArea] public string specs;
    [TextArea] public string functions;
    [TextArea] public string connections;
    [Tooltip("Shown on the guide when this is the next part to install.")]
    [TextArea] public string guideHint;
    public Texture2D preview;

    [Header("Installation")]
    [Tooltip("Poses the part can be installed at, e.g. both DIMM slots for a RAM stick.")]
    public Transform[] sockets;
    [Tooltip("Slot renderers that light up, one per socket. Sockets may share one.")]
    public Renderer[] socketIndicators;
    [Tooltip("The indicators are see-through copies of the part, shown only while lit.")]
    public bool ghostIndicators;
    public float snapDistance = 0.06f;
    public float snapAngle = 30f;
    [Tooltip("Only match the forward axis when snapping (a syringe may roll around its nozzle).")]
    public bool ignoreSnapRoll;
    [Tooltip("Parts that must be installed before this one fits (build order; Leisure mode skips it).")]
    public PCPart[] requires;
    [Tooltip("Parts that must physically be in place first, in every mode (the CPU under the paste).")]
    public PCPart[] needs;
    [Tooltip("Screws that hold the part once installed. When they are all tight it cannot be picked up.")]
    public PCScrew[] screws;
    [Tooltip("Shown instead of the part once it is installed (the paste on the CPU); the part itself hides.")]
    public GameObject installedVisual;
    [Tooltip("A tool: picked up and used, never installed.")]
    public bool isTool;
    [Tooltip("Cannot be picked up (the motherboard, until the Stage 1 parts are on it).")]
    public bool locked;

    [Header("Leisure shelf")]
    [Tooltip("A shelf part: it shares a build part's slots and counts as that part once installed.")]
    public bool isAlternative;
    [Tooltip("Why this part never fits the board (another CPU socket, DDR5 in DDR4 slots). Empty if it fits.")]
    [TextArea] public string incompatible;
    [Tooltip("Sockets on this part (the graphics card's ports) take plugs only while it is installed.")]
    public bool portsNeedInstall;

    [Header("Physics")]
    [Tooltip("Extra gravity so falls look right in a scaled-up room (the bench's scale - 1 when zero).")]
    public float extraGravity = 0f;
    [Tooltip("Seconds a part may lie off the desk before it returns to the mat.")]
    public float returnDelay = 1.5f;
    [Tooltip("Benches the part may lie on; empty means its own bench.")]
    public Transform[] restAreas;

    [Header("Inspect (ray + trigger drag)")]
    [Tooltip("Metres the part lifts while it is being turned.")]
    public float inspectLift = 0.05f;
    [Tooltip("Degrees the part turns per degree the ray moves.")]
    public float inspectTurn = 3f;
    [Tooltip("Seconds it takes to spring back when the trigger is let go.")]
    public float springSeconds = 0.35f;
    [Tooltip("A trigger press shorter than this, with the ray moving less than tapDegrees, is a tap (pick the part).")]
    public float tapSeconds = 0.3f;
    public float tapDegrees = 2f;

    // Set by TapPlacer: picked by a tap (lifted, slots lit) and the slot the ray is on.
    [NonSerialized] public bool Picked;
    [NonSerialized] public Transform PreviewSocket;

    // Set at run time: true when holding the part at this world point is the wrong way to hold it.
    [NonSerialized] public Func<Vector3, bool> badGrip;
    [NonSerialized] public string badGripMessage;
    // Set every frame by a tool on this part: a red warning, or a green confirm.
    [NonSerialized] public string toolProblem;
    [NonSerialized] public bool toolGood;
    // Stage 5: in its slot but not pushed all the way in (a fault to find), raised by this much (world).
    [NonSerialized] public bool Unseated;
    [NonSerialized] public Vector3 UnseatShift;
    // Stage 5: why an installed part may not come out now (the PSU is on), or null.
    public static Func<PCPart, string> ServiceBlock;

    public Transform InstalledSocket { get; private set; }
    public bool IsInstalled => InstalledSocket != null;
    public bool IsHeld { get; private set; }
    public bool IsHovered { get; private set; }
    public Transform AlignedSocket { get; private set; }
    public bool IsAligned => AlignedSocket != null;
    public bool IsFlying { get; private set; }
    // The part whose slot this one is being held against, if it is the wrong slot.
    public PCPart WrongSlotOwner { get; private set; }
    // Why the held part shows red other than a wrong slot (bad grip, missing part, tool warning).
    public string Problem { get; private set; }
    public bool HasScrews => screws != null && screws.Length > 0;
    // How it lay on its mat at the start (a part taken out in Stage 5 is laid down like this).
    public Quaternion StartRotation => startRotation;
    public Vector3 StartPosition => startPosition;
    public bool IsSecured => IsInstalled && HasScrews && Array.TrueForAll(screws, s => s != null && s.IsDriven);
    public int DrivenScrews
    {
        get
        {
            int n = 0;
            if (screws != null) foreach (var s in screws) if (s != null && s.IsDriven) n++;
            return n;
        }
    }

    public event Action<PCPart> PickedUp, Selected, Installed, Removed, AlignmentChanged, WrongSlotChanged, ProblemChanged, Returned;

    public static readonly Color Teal = new Color(0.1f, 0.8f, 0.8f);
    public static readonly Color Green = new Color(0.25f, 0.95f, 0.4f);
    public static readonly Color Red = new Color(1f, 0.25f, 0.2f);
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    static readonly Dictionary<Renderer, Color> SlotColors = new Dictionary<Renderer, Color>();

    private Grabbable grabbable;
    private Rigidbody body;
    // What a held part or chair cannot pass through: the room and bench (Default), parts, walls.
    private Vector3 freePosition;
    private bool hadFreePose;
    public static int SolidMask => 1 | LayerMask.GetMask(PCBuildController.PartLayer, PCBuildController.WallLayer);
    private float offDeskTime;
    private int stillSteps;
    private RayInteractable ray;
    private readonly List<IInteractableView> views = new List<IInteractableView>();
    private readonly List<MonoBehaviour> grabInteractables = new List<MonoBehaviour>();
    private Material[] materials;
    private Color[] baseColors;
    private Vector3 startPosition;
    private Quaternion startRotation;
    private bool wasHeld, wasRaySelected;
    private Color? shownTint;
    private bool slotsLit;
    private float flashUntil;
    private bool lifted, inspecting, springing;
    private Vector3 inspectPosition, inspectStartDirection;
    private Quaternion inspectRotation, inspectStartRotation, springFromRotation;
    private float liftBlend, springTime;
    private float pressTime;
    private Vector3 pressDirection;
    private bool pressTurning, pressAimed;
    private Vector3 flyFromPosition, flyToPosition;
    private Quaternion flyFromRotation, flyToRotation;
    private float flyTime, flySeconds, flyArc;
    private Action flyDone;
    private bool? grabOff;
    private bool hidden;
    private bool awake;

    private void Awake()
    {
        startPosition = transform.position;
        startRotation = transform.rotation;
        if (!Registered.Contains(this)) Registered.Add(this);
        awake = true;
        body = GetComponent<Rigidbody>();
        if (extraGravity <= 0f && transform.parent != null) extraGravity = Mathf.Max(0f, transform.parent.lossyScale.x - 1f);
    }

    private void FixedUpdate()
    {
        if (body == null) return;
        if (stillSteps > 0)
        {
            stillSteps--;
            StopBody();
        }
        if (IsInstalled && !IsHeld) Hold(InstalledSocket);
        else if (!body.isKinematic && extraGravity > 0f)
            body.AddForce(Physics.gravity * extraGravity, ForceMode.Acceleration);
    }

    private void OnEnable()
    {
        // OnEnable runs again after a Play Mode script reload; Awake does not.
        if (!All.Contains(this)) All.Add(this);
        grabbable = GetComponent<Grabbable>();
        ray = GetComponent<RayInteractable>();
        views.Clear();
        grabInteractables.Clear();
        foreach (var behaviour in GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour is IInteractableView view) views.Add(view);
            if (behaviour is IInteractable && !(behaviour is RayInteractable)) grabInteractables.Add(behaviour);
        }
        if (sockets == null) sockets = new Transform[0];
        if (grabbable == null || (sockets.Length == 0 && !isTool))
        {
            Debug.LogError($"{name}: PCPart needs a Grabbable and at least one socket.", this);
            enabled = false;
            return;
        }
        if (materials == null) CollectMaterials();
        shownTint = null;
        grabOff = null;
    }

    private void OnDisable()
    {
        All.Remove(this);
        SetTint(null);
        LightSlots(false);
    }

    // Instances this part's materials (renderers under it, including parts carried on it) so the
    // shared assets are never modified.
    private void CollectMaterials()
    {
        var list = new List<Material>();
        foreach (var r in GetComponentsInChildren<Renderer>(true))
            list.AddRange(r.materials);
        materials = list.ToArray();
        baseColors = new Color[materials.Length];
        for (int i = 0; i < materials.Length; i++) baseColors[i] = GetColor(materials[i]);
    }

    // Call after renderers were added under the part or taken away, so its tint covers them.
    public void RefreshMaterials()
    {
        SetTint(null);
        CollectMaterials();
        shownTint = null;
    }

    public static bool Fits(Vector3 position, Quaternion rotation, Vector3 target, Quaternion orientation,
        float distance, float angle, bool ignoreRoll = false) => Vector3.Distance(position, target) <= distance
            && (ignoreRoll ? Vector3.Angle(rotation * Vector3.forward, orientation * Vector3.forward)
                : Quaternion.Angle(rotation, orientation)) <= angle;

    // Coming down onto a slot it can go into: within the part's own size (plus its snap distance)
    // of it, and within half that sideways, so pushing in from the side through a wall still stops.
    // Measured from where it stands (not where the hand is: that may be past a wall already).
    private bool NearFreeSlot(Collider[] colliders, Vector3 at)
    {
        float reach = 0f;
        foreach (var c in colliders)
            if (c.enabled && !c.isTrigger) reach = Mathf.Max(reach, c.bounds.extents.magnitude);
        foreach (var socket in sockets)
        {
            if (!CanUse(socket)) continue;
            float snap = snapDistance * socket.lossyScale.x;
            Vector3 d = at - socket.position;
            if (d.magnitude < reach + snap && new Vector2(d.x, d.z).magnitude < reach * 0.5f + snap) return true;
        }
        return false;
    }

    public static bool IsOccupied(Transform socket)
    {
        foreach (var part in Registered)
            if (part != null && part.InstalledSocket == socket) return true;
        return false;
    }

    // A socket this part can go into now: free, and if it is on another part that must be installed
    // first (the graphics card's ports), that part is in.
    public bool CanUse(Transform socket)
    {
        if (socket == null || IsOccupied(socket)) return false;
        if (!Hosts.TryGetValue(socket, out var host))
        {
            host = socket.parent != null ? socket.parent.GetComponentInParent<PCPart>(true) : null;
            Hosts[socket] = host;
        }
        return host == null || host == this || !host.portsNeedInstall || host.IsInstalled;
    }

    // In place: installed, or its slot taken by a shelf part standing in for it (Leisure). Shelf
    // parts in a group of shared slots (the RAM) stand in for the group's missing parts in turn.
    public bool IsFilled
    {
        get
        {
            if (IsInstalled) return true;
            if (isAlternative || sockets == null || sockets.Length == 0) return false;
            // This part's place among the group's missing build parts, against the stand-ins in its slots.
            int rank = 0, standIns = 0;
            foreach (var part in Registered)
            {
                if (part == null || part == this || part.sockets == null || Array.IndexOf(part.sockets, sockets[0]) < 0) continue;
                if (part.isAlternative) { if (part.IsInstalled && Array.IndexOf(sockets, part.InstalledSocket) >= 0) standIns++; }
                else if (!part.IsInstalled && Registered.IndexOf(part) < Registered.IndexOf(this)) rank++;
            }
            return rank < standIns;
        }
    }

    // The first part this one needs that is not in place yet.
    public PCPart MissingRequirement
    {
        get
        {
            if (needs != null)
                foreach (var part in needs)
                    if (part != null && !part.IsFilled) return part;
            if (requires != null && GameSession.OrderRules)
                foreach (var part in requires)
                    if (part != null && !part.IsFilled) return part;
            return null;
        }
    }

    // Installed with something installed on top of it (the CPU under the paste or cooler), also
    // when this is a shelf part standing in for the part the top one needs.
    public bool IsCovered => CoveredBy != null;

    // The first plug in one of this card's ports (a card cannot come out with cables in it).
    public PCPart PlugIn
    {
        get
        {
            if (!portsNeedInstall) return null;
            foreach (var part in Registered)
                if (part != null && part != this && part.IsInstalled && part.InstalledSocket.IsChildOf(transform)) return part;
            return null;
        }
    }

    // The part on top of this one (the paste or cooler on the CPU), or null.
    public PCPart CoveredBy
    {
        get
        {
            if (!IsInstalled) return null;
            foreach (var part in Registered)
            {
                if (part == null || !part.IsInstalled || part.needs == null) continue;
                foreach (var need in part.needs)
                    if (need == this || (need != null && need.sockets != null && Array.IndexOf(need.sockets, InstalledSocket) >= 0)) return part;
            }
            return null;
        }
    }

    // Why this installed part cannot be taken out now, or null.
    public string TakeOutProblem
    {
        get
        {
            string block = ServiceBlock?.Invoke(this);
            if (block != null) return block;
            if (locked || IsSecured) return $"The {partName} is screwed in.";
            var top = CoveredBy;
            if (top != null) return $"Take the {top.partName} off first.";
            var plug = PlugIn;
            if (plug != null) return $"Unplug the {plug.partName} first.";
            return null;
        }
    }

    // Takes an installed part out of its slot and lays it at a pose (Stage 5, by a tap).
    public void TakeOut(Vector3 position, Quaternion rotation)
    {
        if (!IsInstalled) return;
        InstalledSocket = null;
        Unseated = false;
        Removed?.Invoke(this);
        FlyTo(position, rotation, () => { if (body != null && !IsHeld) body.isKinematic = false; });
    }

    private void LateUpdate()
    {
        IsHeld = grabbable.GrabPoints.Count > 0;
        bool raySelected = ray != null && ray.State == InteractableState.Select;
        IsHovered = false;
        foreach (var view in views)
            if (view.State == InteractableState.Hover || view.State == InteractableState.Select) { IsHovered = true; break; }

        if (IsFlying)
        {
            if (IsHeld)
            {
                // A grab takes it out of the air.
                IsFlying = false;
                flyDone = null;
            }
            else
            {
                UpdateFlight();
                SetTint(Teal);
                LightSlots(false);
                wasHeld = false;
                wasRaySelected = raySelected;
                return;
            }
        }
        // A held part stops at solids (case, desk, shelves, other parts), except within its own size of
        // a free slot it fits, where it is guided in (the board's I/O ports go through the case's
        // cut-out); tools keep going, they show red when they touch the wrong thing.
        // Also on the release frame: the release itself moves the part to the hand once more.
        if ((IsHeld || wasHeld) && !isTool && AlignedSocket == null && body != null)
        {
            var colliders = GetComponentsInChildren<Collider>();
            if (!NearFreeSlot(colliders, hadFreePose ? freePosition : transform.position))
            {
                if (hadFreePose) HeldCollision.Sweep(body, freePosition, transform.position, SolidMask, false);
                HeldCollision.PushOut(transform, colliders, SolidMask, false);
            }
        }
        hadFreePose = IsHeld;
        freePosition = transform.position;
        string lastProblem = Problem;
        // The slot it lined up with on the last held frame: physics runs between the release and
        // this check, so on a long frame the part can fall out of range of the slot it showed green on.
        Transform lastAligned = AlignedSocket;

        if (IsHeld && !wasHeld)
        {
            if (IsInstalled)
            {
                InstalledSocket = null;
                Unseated = false;
                Removed?.Invoke(this);
            }
            PickedUp?.Invoke(this);
        }
        if (raySelected && !wasRaySelected) Selected?.Invoke(this);
        UpdateTap(raySelected);

        // Closest free slot this part lines up with. snapDistance is in the bench's own units.
        Transform aligned = null;
        bool nearOwnSlot = false;
        var missing = MissingRequirement;
        float best = float.MaxValue;
        foreach (var socket in sockets)
        {
            if (socket != InstalledSocket && !CanUse(socket)) continue;
            float d = Vector3.Distance(transform.position, socket.position);
            if (d < snapDistance * 1.2f * socket.lossyScale.x) nearOwnSlot = true;
            if (missing == null && string.IsNullOrEmpty(incompatible) && d < best && Fits(transform.position, transform.rotation, socket.position, socket.rotation,
                    snapDistance * socket.lossyScale.x, snapAngle, ignoreSnapRoll))
            {
                best = d;
                aligned = socket;
            }
        }
        if (aligned != AlignedSocket)
        {
            AlignedSocket = aligned;
            if (IsHeld) AlignmentChanged?.Invoke(this);
        }

        PCPart wrong = null;
        if (IsHeld && aligned == null && !nearOwnSlot)
            foreach (var other in All)
            {
                if (other == this) continue;
                foreach (var socket in other.sockets)
                    if (Array.IndexOf(sockets, socket) < 0 && Vector3.Distance(transform.position, socket.position) < snapDistance * 1.2f * socket.lossyScale.x)
                        wrong = other;
            }
        if (wrong != WrongSlotOwner)
        {
            WrongSlotOwner = wrong;
            WrongSlotChanged?.Invoke(this);
        }

        string problem = null;
        if (IsHeld)
        {
            if (badGrip != null)
                foreach (var point in grabbable.GrabPoints)
                    if (badGrip(point.position)) { problem = badGripMessage; break; }
            if (problem == null && !string.IsNullOrEmpty(incompatible) && nearOwnSlot) problem = incompatible;
            if (problem == null && missing != null && nearOwnSlot) problem = $"The {missing.partName} has to go in first.";
            if (problem == null) problem = toolProblem;
        }
        if (problem != Problem)
        {
            Problem = problem;
            ProblemChanged?.Invoke(this);
        }

        if (wasHeld && !IsHeld)
        {
            // A bad grip on the last held frame blocks the install.
            var target = aligned != null ? aligned : lastAligned;
            if (target != null && lastProblem == null && !IsOccupied(target)) Install(target);
            else if (body != null) body.isKinematic = false;
        }
        // The SDK can release its kinematic lock after this runs; keep installed parts in place,
        // also when the socket moves (the cooler on a carried motherboard).
        if (IsInstalled && !IsHeld) Hold(InstalledSocket);
        CheckOffDesk();
        ApplyLock();
        // While a part or tool is picked, installed parts let the ray pass through to the screws
        // and slots on and behind them. With nothing picked, pointing at them shows their info.
        bool rayOff = IsInstalled && TapPlacer.Instance != null && TapPlacer.Instance.Selected != null;
        if (ray != null && ray.enabled == rayOff) ray.enabled = !rayOff;
        UpdateInspect(raySelected);

        Color? tint = null;
        if (IsHeld) tint = Problem != null || WrongSlotOwner != null ? Red : IsAligned || toolGood ? Green : Teal;
        // Untinted while turned for inspection (and springing back), so its own colours show.
        else if (!inspecting && !springing && (IsHovered || raySelected || Picked || Time.time < flashUntil)) tint = Teal;
        SetTint(tint);
        LightSlots(IsHeld || IsHovered || raySelected || Picked || Time.time < flashUntil);

        wasHeld = IsHeld;
        wasRaySelected = raySelected;
    }

    // Locked parts, parts screwed down or covered, and every part while the start menu is up cannot
    // be grabbed; pointing at them still works.
    private void ApplyLock()
    {
        bool off = locked || IsSecured || IsCovered || !GameSession.Playing
            || (IsInstalled && (PlugIn != null || ServiceBlock?.Invoke(this) != null));
        if (grabOff == off) return;
        grabOff = off;
        foreach (var behaviour in grabInteractables) behaviour.enabled = !off;
        if (body != null && !IsInstalled) body.isKinematic = off;
    }

    // Snaps the part into a socket (the first free one if none is given).
    public void Install(Transform socket = null)
    {
        if (socket == null)
            foreach (var s in sockets)
                if (CanUse(s)) { socket = s; break; }
        if (socket == null) return;
        IsFlying = false;
        flyDone = null;
        lifted = inspecting = springing = false;
        liftBlend = 0f;
        Unseated = false;
        InstalledSocket = socket;
        AlignedSocket = null;
        Hold(socket);
        if (installedVisual != null) SetHidden(true);
        Installed?.Invoke(this);
    }

    // Puts the part back where it started, uninstalled.
    public void ResetToStart()
    {
        // A part that has never been switched on (a hidden shelf part) is still where it started.
        if (!awake) return;
        bool was = IsInstalled;
        IsFlying = false;
        flyDone = null;
        lifted = inspecting = springing = false;
        liftBlend = 0f;
        InstalledSocket = null;
        Unseated = false;
        offDeskTime = 0f;
        if (screws != null) foreach (var s in screws) if (s != null) s.ResetScrew();
        if (installedVisual != null) SetHidden(false);
        transform.SetPositionAndRotation(startPosition, startRotation);
        if (body != null)
        {
            // Leaving a socket must not turn the teleport into speed, so the part is held still
            // for the next couple of physics steps.
            if (!IsHeld) body.isKinematic = locked;
            body.position = startPosition;
            body.rotation = startRotation;
            StopBody();
            stillSteps = 2;
        }
        grabOff = null;
        if (was) Removed?.Invoke(this);
    }

    // Swaps the part for its installed look (the paste blob) or back.
    private void SetHidden(bool hide)
    {
        if (hide == hidden) return;
        hidden = hide;
        foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = !hide;
        foreach (var c in GetComponents<Collider>()) c.enabled = !hide;
        installedVisual.SetActive(hide);
    }

    private void StopBody()
    {
        if (body == null || body.isKinematic) return;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
    }

    // Freezes the part at a pose (its socket).
    private void Hold(Transform socket)
    {
        if (body != null)
        {
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.isKinematic = true;
        }
        transform.SetPositionAndRotation(socket.position + (Unseated ? UnseatShift : Vector3.zero), socket.rotation);
    }

    // A short trigger press on the part (the ray hardly moving) is a tap: TapPlacer picks the part.
    // Holding the trigger longer, or moving the ray, turns it instead (UpdateInspect).
    private void UpdateTap(bool raySelected)
    {
        if (raySelected && !wasRaySelected)
        {
            pressTime = Time.time;
            pressAimed = false;
            pressTurning = false;
        }
        if (raySelected && !pressTurning)
        {
            // The selecting ray may only show up a frame after the press.
            var direction = RayDirection();
            if (direction.HasValue && !pressAimed)
            {
                pressDirection = direction.Value;
                pressAimed = true;
            }
            if (Time.time - pressTime > tapSeconds || (direction.HasValue && Vector3.Angle(direction.Value, pressDirection) > tapDegrees))
                pressTurning = true;
        }
        if (!raySelected && wasRaySelected && !pressTurning && TapPlacer.Instance != null) TapPlacer.Instance.TapPart(this);
    }

    // A loose part lifts a little while it is picked by a tap or turned with the ray. Holding the
    // ray's trigger turns it (left and right spin it, up and down tip it); letting go springs it back
    // to how it lay. Once neither picked nor turned it settles back down. The ray never carries the
    // part anywhere: a picked part flies only to a slot that is tapped.
    private void UpdateInspect(bool raySelected)
    {
        if (body == null) return;
        if (IsHeld || IsInstalled)
        {
            // A grab (or the install) takes over.
            lifted = inspecting = springing = false;
            liftBlend = 0f;
            return;
        }
        bool can = !locked && GameSession.Playing;
        Vector3? direction = can && raySelected && pressTurning ? RayDirection() : null;
        bool turn = direction.HasValue;
        bool up = can && (turn || Picked);
        if (!lifted)
        {
            if (!up) return;
            lifted = true;
            inspectPosition = transform.position;
            inspectRotation = transform.rotation;
            liftBlend = 0f;
            StopBody();
            body.isKinematic = true;
        }
        if (turn && !inspecting)
        {
            inspecting = true;
            springing = false;
            inspectStartDirection = direction.Value;
            inspectStartRotation = transform.rotation;
        }
        else if (!turn && inspecting)
        {
            inspecting = false;
            springing = true;
            springTime = 0f;
            springFromRotation = transform.rotation;
        }

        float scale = transform.parent != null ? transform.parent.lossyScale.y : 1f;
        liftBlend = Mathf.MoveTowards(liftBlend, up ? 1f : 0f, Time.deltaTime / (up ? 0.15f : Mathf.Max(0.01f, springSeconds)));
        Quaternion rotation = inspectRotation;
        if (inspecting)
        {
            Vector3 from = Vector3.ProjectOnPlane(inspectStartDirection, Vector3.up);
            Vector3 to = Vector3.ProjectOnPlane(direction.Value, Vector3.up);
            float yaw = Vector3.SignedAngle(from, to, Vector3.up);
            float pitch = (Mathf.Asin(Mathf.Clamp(direction.Value.y, -1f, 1f)) - Mathf.Asin(Mathf.Clamp(inspectStartDirection.y, -1f, 1f))) * Mathf.Rad2Deg;
            Vector3 right = Vector3.Cross(Vector3.up, from.sqrMagnitude > 0.0001f ? from.normalized : Vector3.forward);
            rotation = Quaternion.AngleAxis(yaw * inspectTurn, Vector3.up) * Quaternion.AngleAxis(-pitch * inspectTurn, right) * inspectStartRotation;
        }
        else if (springing)
        {
            springTime += Time.deltaTime / Mathf.Max(0.01f, springSeconds);
            rotation = Quaternion.Slerp(springFromRotation, inspectRotation, Mathf.SmoothStep(0f, 1f, springTime));
            if (springTime >= 1f) springing = false;
        }
        Place(inspectPosition + Vector3.up * inspectLift * scale * Mathf.SmoothStep(0f, 1f, liftBlend), rotation);
        if (!up && !springing && liftBlend <= 0f)
        {
            lifted = false;
            body.isKinematic = grabOff == true;
        }
    }

    // Flies the part to a pose in a short arc (longer trips take longer and arc higher), then calls
    // done. A grab takes it out of the air. Used for a tapped slot and the screwdriver.
    public void FlyTo(Vector3 position, Quaternion rotation, Action done, float seconds = -1f)
    {
        if (body == null) return;
        StopBody();
        body.isKinematic = true;
        float scale = transform.parent != null ? transform.parent.lossyScale.y : 1f;
        float distance = Vector3.Distance(transform.position, position) / scale;
        flySeconds = seconds > 0f ? seconds : Mathf.Clamp(0.35f + distance * 0.4f, 0.35f, 1.2f);
        flyArc = Mathf.Min(0.03f + distance * 0.25f, 0.4f) * scale;
        flyFromPosition = transform.position;
        flyFromRotation = transform.rotation;
        flyToPosition = position;
        flyToRotation = rotation;
        flyTime = 0f;
        flyDone = done;
        IsFlying = true;
    }

    private void UpdateFlight()
    {
        flyTime += Time.deltaTime / flySeconds;
        float t = Mathf.SmoothStep(0f, 1f, flyTime);
        Place(Vector3.Lerp(flyFromPosition, flyToPosition, t) + Vector3.up * flyArc * Mathf.Sin(Mathf.PI * Mathf.Clamp01(flyTime)),
            Quaternion.Slerp(flyFromRotation, flyToRotation, t));
        if (flyTime < 1f) return;
        IsFlying = false;
        var done = flyDone;
        flyDone = null;
        done?.Invoke();
    }

    private Vector3? RayDirection()
    {
        if (ray == null) return null;
        foreach (var view in ray.SelectingInteractorViews)
            if (view is RayInteractor interactor) return interactor.Ray.direction;
        return null;
    }

    private void Place(Vector3 position, Quaternion rotation)
    {
        transform.SetPositionAndRotation(position, rotation);
        body.position = position;
        body.rotation = rotation;
    }

    // Sends a loose part back to the mat once it has been lying off every desk it may use.
    private void CheckOffDesk()
    {
        if (transform.parent == null || IsHeld || IsInstalled || locked) { offDeskTime = 0f; return; }
        bool off = !OnArea(transform.parent);
        if (off && restAreas != null)
            foreach (var area in restAreas)
                if (area != null && OnArea(area)) { off = false; break; }
        offDeskTime = off ? offDeskTime + Time.deltaTime : 0f;
        if (offDeskTime < returnDelay) return;
        ResetToStart();
        Flash();
        Returned?.Invoke(this);
    }

    private bool OnArea(Transform bench)
    {
        Vector3 local = bench.InverseTransformPoint(transform.position);
        return local.y >= -0.04f && Mathf.Abs(local.x) <= 1.2f && Mathf.Abs(local.z) <= 0.9f;
    }

    // Briefly highlights the part and its slots, e.g. when it is picked in the inventory.
    public void Flash(float seconds = 2f) => flashUntil = Time.time + seconds;

    // Touched with a fingertip (FingerPoke): teal for a moment and its info, like the ray.
    public void Poke()
    {
        Flash(1f);
        Selected?.Invoke(this);
    }

    private void SetTint(Color? tint)
    {
        if (tint == shownTint || materials == null) return;
        shownTint = tint;
        for (int i = 0; i < materials.Length; i++)
        {
            var m = materials[i];
            if (m == null) continue;
            SetColor(m, tint.HasValue ? Color.Lerp(baseColors[i], tint.Value, 0.55f) : baseColors[i]);
            if (!m.HasProperty(EmissionId)) continue;
            m.EnableKeyword("_EMISSION");
            m.SetColor(EmissionId, tint.HasValue ? tint.Value * 0.6f : Color.black);
        }
    }

    // Lights this part's free slots teal and the one it lines up with green.
    private void LightSlots(bool on)
    {
        if (!on && !slotsLit) return;
        slotsLit = on;
        if (socketIndicators == null) return;
        for (int i = 0; i < socketIndicators.Length && i < sockets.Length; i++)
        {
            var r = socketIndicators[i];
            if (r == null) continue;
            if (!SlotColors.ContainsKey(r)) SlotColors[r] = GetColor(r.sharedMaterial);
            var m = r.material;
            // Free slots glow teal only with hints on; the slot it lines up with is always green.
            // Sockets sharing an indicator (a plug that fits either way up) light it once.
            if (Array.IndexOf(socketIndicators, r) < i) continue;
            bool aligned = false, free = false;
            for (int j = i; j < socketIndicators.Length && j < sockets.Length; j++)
                if (socketIndicators[j] == r)
                {
                    aligned |= sockets[j] == AlignedSocket || (sockets[j] == PreviewSocket && PreviewSocket != null);
                    free |= CanUse(sockets[j]);
                }
            bool lit = on && (aligned || (GameSession.ShowHints && free));
            Color c = !lit ? SlotColors[r] : aligned ? Green : Teal;
            c.a = SlotColors[r].a;   // a see-through indicator stays see-through
            SetColor(m, c);
            if (ghostIndicators) r.enabled = lit;
            if (!m.HasProperty(EmissionId)) continue;
            m.EnableKeyword("_EMISSION");
            m.SetColor(EmissionId, lit ? c * 0.7f : Color.black);
        }
    }

    public static Color GetColor(Material m) =>
        m == null ? Color.white : m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId) : m.HasProperty(ColorId) ? m.GetColor(ColorId) : Color.white;

    public static void SetColor(Material m, Color c)
    {
        if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, c);
        else if (m.HasProperty(ColorId)) m.SetColor(ColorId, c);
    }

    private void OnDestroy()
    {
        Registered.Remove(this);
        if (materials != null)
            foreach (var m in materials) Destroy(m);
    }
}
