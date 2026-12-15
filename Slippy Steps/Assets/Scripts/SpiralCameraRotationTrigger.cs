using UnityEngine;

[RequireComponent(typeof(Collider), typeof(Rigidbody))]
public class SpiralCameraRotationTrigger : MonoBehaviour
{
    private CameraPositioning cameraPositioning;

    private void Awake()
    {
        Rigidbody triggerBody = GetComponent<Rigidbody>();
        triggerBody.isKinematic = true;
        triggerBody.useGravity = false;
    }

    public void Initialize(CameraPositioning positioning)
    {
        cameraPositioning = positioning;
    }

    private void OnTriggerEnter(Collider other)
    {
        Debug.Log($"SpiralCameraRotationTrigger: {other.name} entered the trigger.", this);

        Transform tetherPoint = FindTetherPoint(other.transform);
        if (tetherPoint == null || !TryGetCameraPositioning())
            return;

        Debug.Log($"SpiralCameraRotationTrigger: {tetherPoint.name} reached the spiral start.", this);
        cameraPositioning.BeginSpiralRotation(tetherPoint.position.y);
    }

    private void OnTriggerStay(Collider other)
    {
        Transform tetherPoint = FindTetherPoint(other.transform);
        if (tetherPoint == null || cameraPositioning == null ||
            !cameraPositioning.IsBeyondSpiralStartPlane(tetherPoint.position))
            return;

        cameraPositioning.BeginSpiralRotation(tetherPoint.position.y);
    }

    private Transform FindTetherPoint(Transform candidate)
    {
        while (candidate != null && !candidate.CompareTag("TetherPoint"))
            candidate = candidate.parent;

        return candidate;
    }

    private bool TryGetCameraPositioning()
    {
        if (cameraPositioning != null)
            return true;

        Debug.LogError("SpiralCameraRotationTrigger is not connected to CameraPositioning.", this);
        return false;
    }
}
