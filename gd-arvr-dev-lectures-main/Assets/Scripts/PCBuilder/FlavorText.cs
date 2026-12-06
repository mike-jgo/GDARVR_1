using System.Collections.Generic;
using UnityEngine;

// A line about a piece of furniture, shown on the FlavorPanel when the player touches it with a
// fingertip (FingerPoke). The touch area is a box in the object's own space, set when it is built.
public class FlavorText : MonoBehaviour
{
    public static readonly List<FlavorText> All = new List<FlavorText>();

    public string title;
    [TextArea] public string text;
    public Bounds localBounds;

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    public bool Contains(Vector3 point, float radius)
    {
        Vector3 local = transform.InverseTransformPoint(point);
        Vector3 scale = transform.lossyScale;
        Vector3 pad = new Vector3(radius / Mathf.Abs(scale.x), radius / Mathf.Abs(scale.y), radius / Mathf.Abs(scale.z));
        var b = localBounds;
        b.Expand(pad * 2f);
        return b.Contains(local);
    }

    public void Show(Vector3 point)
    {
        if (FlavorPanel.Instance != null) FlavorPanel.Instance.Show(title, text, point);
    }
}
