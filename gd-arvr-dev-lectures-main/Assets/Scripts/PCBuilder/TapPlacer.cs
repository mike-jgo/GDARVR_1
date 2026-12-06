using System.Collections;
using System.Collections.Generic;
using Oculus.Interaction.Locomotion;
using UnityEngine;

// Point-and-tap building, next to grabbing. Tap a loose part with the ray to pick it (it lifts and
// its free slots light up), then tap one of those slots and it flies in. Tap the screwdriver, then a
// glowing screw, and it drives the screw. Tap a station marker on the floor to jump to that table.
// Holding the trigger on a part still turns it for inspection (PCPart tells a tap from a hold).
[DefaultExecutionOrder(998)]
public class TapPlacer : MonoBehaviour
{
    public static TapPlacer Instance { get; private set; }

    [Tooltip("Floor markers, one per table; each is where the player lands, facing the work.")]
    public TapTarget[] stations;
    [Tooltip("A marker hides while the player stands within this many metres of it (before the room scale).")]
    public float stationHideDistance = 0.6f;
    [Tooltip("Smallest slot box, in metres before the room scale, so small plugs are easy to hit.")]
    public float minSlotSize = 0.03f;
    public float screwTargetSize = 0.025f;
    public string screwdriverFirst = "Tap the screwdriver on the shelf first, then the screw.";
    public string missingMessage = "The {0} has to go in first.";

    public PCPart Selected { get; private set; }

    // Keyed by part and socket: the two RAM sticks share both slots.
    private readonly Dictionary<(PCPart, Transform), TapTarget> slotTargets = new Dictionary<(PCPart, Transform), TapTarget>();
    private readonly Dictionary<PCScrew, TapTarget> screwTargets = new Dictionary<PCScrew, TapTarget>();
    private PCBuildController[] controllers;
    private FirstPersonLocomotor locomotor;
    private OVRCameraRig rig;
    private bool driving;

    private void Awake()
    {
        Instance = this;
        controllers = FindObjectsByType<PCBuildController>(FindObjectsInactive.Include);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // A tap on a part (PCPart calls this on a short trigger press without much ray movement).
    public void TapPart(PCPart part)
    {
        if (!GameSession.Playing || driving) return;
        if (part == Selected)
        {
            Deselect();
            return;
        }
        // Stage 5: a tap on an installed part takes it out (or says why it cannot come out).
        if (part.IsInstalled && PCService.Instance != null && PCService.Active)
        {
            Deselect();
            PCService.Instance.TapInstalled(part);
            return;
        }
        // Installed, locked or busy parts only show their info.
        if (part.IsInstalled || part.locked || part.IsHeld || part.IsFlying) return;
        Deselect();
        Selected = part;
        part.Picked = true;
    }

    public void Deselect()
    {
        if (Selected == null) return;
        Selected.Picked = false;
        Selected.PreviewSocket = null;
        Selected = null;
    }

    public void Tap(TapTarget target)
    {
        if (target.station != null)
        {
            Teleport(target.station);
            return;
        }
        if (!GameSession.Playing || driving) return;
        if (target.screw != null) TapScrew(target.screw);
        else if (target.wipe != null) TapPaste(target.wipe);
        else if (target.socket != null && target.part == Selected) Place(Selected, target.socket);
    }

    private void Place(PCPart part, Transform socket)
    {
        if (!part.CanUse(socket)) return;
        if (!string.IsNullOrEmpty(part.incompatible))
        {
            Warn(part, socket, part.incompatible);
            return;
        }
        var missing = part.MissingRequirement;
        if (missing != null)
        {
            Warn(part, socket, string.Format(missingMessage, missing.partName));
            return;
        }
        Deselect();
        part.FlyTo(socket.position, socket.rotation, () => { if (!PCPart.IsOccupied(socket)) part.Install(socket); });
    }

    private void TapScrew(PCScrew screw)
    {
        var driver = Selected != null ? Selected.GetComponent<Screwdriver>() : null;
        if (driver == null)
        {
            Warn(screw.owner, screw.transform, screwdriverFirst);
            return;
        }
        StartCoroutine(Drive(driver, screw));
    }

    // The screwdriver flies to the screw with its tip on the head, drives it and flies back.
    private IEnumerator Drive(Screwdriver driver, PCScrew screw)
    {
        driving = true;
        var tool = driver.part;
        Vector3 homePosition = tool.transform.position;
        Quaternion homeRotation = tool.transform.rotation;
        Vector3 offset = driver.tip.position - tool.transform.position;
        Vector3 up = screw.transform.up;
        Quaternion turn = Quaternion.FromToRotation(offset.normalized, -up);
        Vector3 position = screw.HeadPosition - turn * offset;
        tool.FlyTo(position, turn * homeRotation, null, 0.45f);
        while (tool.IsFlying) yield return null;
        if (!tool.IsHeld && screw.IsLoose)
        {
            driver.DriveScrew(screw);
            yield return new WaitForSeconds(screw.driveSeconds);
        }
        if (!tool.IsHeld) tool.FlyTo(homePosition, homeRotation, null, 0.45f);
        while (tool.IsFlying) yield return null;
        driving = false;
    }

    // The cloth flies to the paste on the CPU, rubs it off and flies back.
    private void TapPaste(CleaningCloth cloth)
    {
        if (Selected == null || Selected.GetComponent<CleaningCloth>() != cloth) return;
        if (!cloth.CanWipe)
        {
            Warn(cloth.part, cloth.transform, cloth.coolerMessage);
            return;
        }
        StartCoroutine(Wipe(cloth));
    }

    private IEnumerator Wipe(CleaningCloth cloth)
    {
        driving = true;
        var tool = cloth.part;
        Vector3 homePosition = tool.transform.position;
        Quaternion homeRotation = tool.transform.rotation;
        float scale = tool.transform.lossyScale.x;
        Vector3 over = cloth.PastePosition + Vector3.up * 0.008f * scale;
        tool.FlyTo(over, homeRotation, null, 0.45f);
        while (tool.IsFlying) yield return null;
        // Two quick rubs, then the paste is gone.
        for (int i = 0; i < 4 && !tool.IsHeld; i++)
        {
            tool.FlyTo(over + homeRotation * Vector3.right * ((i % 2 == 0 ? 1 : -1) * 0.012f * scale), homeRotation, null, 0.12f);
            while (tool.IsFlying) yield return null;
        }
        if (!tool.IsHeld) cloth.Wipe();
        if (!tool.IsHeld) tool.FlyTo(homePosition, homeRotation, null, 0.45f);
        while (tool.IsFlying) yield return null;
        driving = false;
    }

    private void Warn(PCPart part, Transform at, string text)
    {
        foreach (var controller in controllers)
            if (controller.Owns(part))
            {
                controller.Warn(at, text);
                return;
            }
    }

    private void Teleport(Transform station)
    {
        if (locomotor == null) locomotor = FindAnyObjectByType<FirstPersonLocomotor>();
        if (locomotor == null) return;
        locomotor.HandleLocomotionEvent(new LocomotionEvent(0, new Pose(station.position, station.rotation),
            LocomotionEvent.TranslationType.Absolute, LocomotionEvent.RotationType.Absolute));
    }

    private void Update()
    {
        if (Selected != null && (!GameSession.Playing || Selected.IsHeld || Selected.IsInstalled || !Selected.isActiveAndEnabled))
            Deselect();
        UpdateSlots();
        UpdateScrews();
        UpdateWipe();
        UpdateStations();
    }

    // With the cloth picked, the paste on the CPU can be tapped.
    private TapTarget wipeTarget;
    private void UpdateWipe()
    {
        var cloth = Selected != null ? Selected.GetComponent<CleaningCloth>() : null;
        bool on = cloth != null && cloth.HasPaste && !Selected.IsFlying;
        if (wipeTarget == null)
        {
            if (!on) return;
            float size = 0.03f * cloth.transform.lossyScale.x;
            wipeTarget = TapTarget.Create("Paste Tap", transform, Vector3.zero, Vector3.one * size);
            wipeTarget.transform.SetParent(null, false);
        }
        if (on)
        {
            wipeTarget.wipe = cloth;
            wipeTarget.transform.position = cloth.PastePosition;
        }
        if (wipeTarget.gameObject.activeSelf != on) wipeTarget.gameObject.SetActive(on);
    }

    // The selected part's free slots can be tapped; the one the ray is on shows green.
    private void UpdateSlots()
    {
        var part = Selected != null && !Selected.isTool && !Selected.IsFlying ? Selected : null;
        Transform hovered = null;
        if (part != null)
            foreach (var socket in part.sockets)
            {
                if (socket == null) continue;
                var target = SlotTarget(part, socket);
                bool on = part.CanUse(socket);
                if (on) target.transform.SetPositionAndRotation(socket.position, socket.rotation);
                if (target.gameObject.activeSelf != on) target.gameObject.SetActive(on);
                if (on && target.IsHovered) hovered = socket;
            }
        foreach (var pair in slotTargets)
            if (pair.Value.part != part && pair.Value.gameObject.activeSelf) pair.Value.gameObject.SetActive(false);
        if (part != null) part.PreviewSocket = hovered;
    }

    // A trigger box the part's size at its socket (the socket's space is the part's own once installed).
    private TapTarget SlotTarget(PCPart part, Transform socket)
    {
        if (slotTargets.TryGetValue((part, socket), out var target)) return target;
        var own = part.GetComponent<BoxCollider>();
        Vector3 scale = part.transform.lossyScale;
        float min = minSlotSize * scale.x;
        Vector3 size = own != null ? own.size : Vector3.one * 0.05f;
        size = new Vector3(Mathf.Max(size.x, min / scale.x), Mathf.Max(size.y, min / scale.y), Mathf.Max(size.z, min / scale.z));
        target = TapTarget.Create($"{part.partName} Slot", transform, own != null ? own.center : Vector3.zero, size);
        target.transform.SetParent(null, false);
        target.transform.localScale = scale;
        target.part = part;
        target.socket = socket;
        slotTargets[(part, socket)] = target;
        return target;
    }

    // Loose screws can be tapped.
    private void UpdateScrews()
    {
        foreach (var screw in PCScrew.All)
        {
            bool on = screw.IsLoose && GameSession.Playing;
            if (!screwTargets.TryGetValue(screw, out var target))
            {
                if (!on) continue;
                float size = screwTargetSize * screw.transform.lossyScale.x;
                target = TapTarget.Create($"{screw.name} Tap", transform, Vector3.zero, Vector3.one * size);
                target.transform.SetParent(null, false);
                target.screw = screw;
                screwTargets[screw] = target;
            }
            if (on) target.transform.position = screw.HeadPosition;
            if (target.gameObject.activeSelf != on) target.gameObject.SetActive(on);
        }
    }

    // A marker hides while the player stands on it; its label turns to face the player.
    private void UpdateStations()
    {
        if (stations == null) return;
        if (rig == null) rig = FindAnyObjectByType<OVRCameraRig>();
        if (rig == null || rig.centerEyeAnchor == null) return;
        Vector3 head = rig.centerEyeAnchor.position;
        foreach (var station in stations)
        {
            if (station == null) continue;
            Vector3 flat = Vector3.ProjectOnPlane(head - station.transform.position, Vector3.up);
            bool show = flat.magnitude > stationHideDistance * station.transform.lossyScale.x;
            if (station.gameObject.activeSelf != show) station.gameObject.SetActive(show);
            if (!show || flat.sqrMagnitude < 0.0001f) continue;
            foreach (Transform child in station.transform)
                if (child.name == "Label") child.rotation = Quaternion.LookRotation(-flat.normalized, Vector3.up);
        }
    }
}
