using System;
using UnityEngine;

// Stage 5's cleaning cloth: rubbing it on the CPU wipes the old thermal paste off (the paste syringe
// goes back to its spot, ready for new paste). Only once the cooler is off; with the cooler on it
// shows a red warning. Tap the cloth, then the CPU, or hold it against the CPU.
[DefaultExecutionOrder(999)]
public class CleaningCloth : MonoBehaviour
{
    public PCPart part;
    public PCPart paste;
    public PCPart cooler;
    [Tooltip("How close the cloth must be to the paste, in the bench's own units (metres).")]
    public float reach = 0.03f;
    public string coolerMessage = "Take the CPU cooler off first.";

    public event Action Wiped;

    private float goodUntil;

    // The middle of the paste on the CPU.
    public Vector3 PastePosition => paste.installedVisual != null ? paste.installedVisual.transform.position : paste.transform.position;
    public bool HasPaste => paste.IsInstalled;
    public bool CanWipe => paste.IsInstalled && !cooler.IsInstalled;

    private void LateUpdate()
    {
        part.toolProblem = null;
        part.toolGood = Time.time < goodUntil;
        if (!part.IsHeld || !HasPaste) return;
        if (Vector3.Distance(transform.position, PastePosition) > reach * transform.lossyScale.x) return;
        if (CanWipe) Wipe();
        else part.toolProblem = coolerMessage;
    }

    public void Wipe()
    {
        if (!CanWipe) return;
        paste.ResetToStart();
        goodUntil = Time.time + 0.6f;
        part.toolGood = true;
        Wiped?.Invoke();
    }
}
