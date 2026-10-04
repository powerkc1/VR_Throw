using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(XRGrabInteractable))]
public class BaselineBallLogger : MonoBehaviour
{
    private Rigidbody rb;
    private XRGrabInteractable grabInteractable;

    private bool waitingForFirstImpact;

    private Vector3 releasePosition;
    private Vector3 releaseVelocity;
    private Vector3 releaseAngularVelocity;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        grabInteractable = GetComponent<XRGrabInteractable>();
    }

    private void OnEnable()
    {
        grabInteractable.selectEntered.AddListener(OnGrab);
        grabInteractable.selectExited.AddListener(OnRelease);
    }

    private void OnDisable()
    {
        grabInteractable.selectEntered.RemoveListener(OnGrab);
        grabInteractable.selectExited.RemoveListener(OnRelease);
    }

    private void OnGrab(SelectEnterEventArgs args)
    {
        waitingForFirstImpact = false;

        Debug.Log("[Ball] Grabbed");
    }

    private void OnRelease(SelectExitEventArgs args)
    {
        releasePosition = transform.position;

        // XRI가 release 처리를 마무리한 다음
        // 실제 Rigidbody 값을 읽기 위해 다음 FixedUpdate까지 기다림.
        waitingForFirstImpact = true;

        Debug.Log(
            $"[Ball] Released | Position: {releasePosition}"
        );

        StartCoroutine(ReadReleaseVelocityNextFixedUpdate());
    }

    private System.Collections.IEnumerator
        ReadReleaseVelocityNextFixedUpdate()
    {
        yield return new WaitForFixedUpdate();

        releaseVelocity = rb.linearVelocity;
        releaseAngularVelocity = rb.angularVelocity;

        Debug.Log(
            $"[Ball] Release State\n" +
            $"Velocity: {releaseVelocity} " +
            $"Speed: {releaseVelocity.magnitude:F2} m/s\n" +
            $"Angular Velocity: {releaseAngularVelocity}"
        );
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!waitingForFirstImpact)
            return;

        waitingForFirstImpact = false;

        Vector3 impactPoint =
            collision.contactCount > 0
                ? collision.GetContact(0).point
                : transform.position;

        Debug.Log(
            $"[Ball] First Impact\n" +
            $"Object: {collision.gameObject.name}\n" +
            $"Position: {impactPoint}\n" +
            $"Release Speed: {releaseVelocity.magnitude:F2} m/s"
        );
    }
}