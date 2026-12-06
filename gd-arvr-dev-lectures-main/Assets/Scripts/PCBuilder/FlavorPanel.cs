using TMPro;
using UnityEngine;

// Small panel that shows a FlavorText next to where the player touched the furniture, turned to
// face them, for a few seconds.
public class FlavorPanel : MonoBehaviour
{
    public static FlavorPanel Instance { get; private set; }

    public GameObject content;
    public TMP_Text label;
    public float seconds = 5f;
    [Tooltip("How far in front of the touched point, towards the player, in the bench's own units.")]
    public float towardsPlayer = 0.08f;

    private Transform head;
    private float hideAt = -1f;

    private void Awake()
    {
        Instance = this;
        if (content != null) content.SetActive(false);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void Show(string title, string text, Vector3 point)
    {
        if (head == null)
        {
            var rig = FindAnyObjectByType<OVRCameraRig>();
            head = rig != null ? rig.centerEyeAnchor : Camera.main != null ? Camera.main.transform : null;
        }
        label.text = $"<b>{title}</b>\n{text}";
        float scale = transform.parent != null ? transform.parent.lossyScale.y : 1f;
        Vector3 position = point;
        if (head != null)
        {
            Vector3 toHead = head.position - point;
            toHead.y = 0;
            if (toHead.sqrMagnitude > 0.0001f) position += toHead.normalized * towardsPlayer * scale;
            position.y = Mathf.Max(position.y, head.position.y - 0.35f * scale);
            Vector3 away = position - head.position;
            away.y = 0;
            transform.rotation = away.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(away, Vector3.up) : transform.rotation;
        }
        transform.position = position;
        content.SetActive(true);
        hideAt = Time.time + seconds;
    }

    private void Update()
    {
        if (hideAt > 0f && Time.time > hideAt)
        {
            hideAt = -1f;
            content.SetActive(false);
        }
    }
}
