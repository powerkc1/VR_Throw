using TMPro;
using UnityEngine;

public class TrialParticipantGuidance : MonoBehaviour
{
    [SerializeField] private TMP_Text message;
    [SerializeField] private Transform head;

    public string CurrentMessage => message != null ? message.text : "";

    public void SetMessage(string text, Color color)
    {
        if (message == null) return;
        message.text = text;
        message.color = color;
    }

    private void LateUpdate()
    {
        if (head == null) return;
        Vector3 away = transform.position - head.position;
        away.y = 0;
        if (away.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(away, Vector3.up);
    }
}
