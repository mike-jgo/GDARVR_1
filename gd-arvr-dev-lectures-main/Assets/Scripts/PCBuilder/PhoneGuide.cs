using System;
using TMPro;
using UnityEngine;

// The guide panel's guide page: the current step of the build.
public class PhoneGuide : MonoBehaviour
{
    public TMP_Text message;

    public event Action MessageChanged;

    private string objective;

    // The current goal.
    public void SetObjective(string text)
    {
        if (text == objective) return;
        objective = text;
        if (message != null) message.text = text;
        MessageChanged?.Invoke();
    }
}
