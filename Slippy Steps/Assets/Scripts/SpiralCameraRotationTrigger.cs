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

        Transform tetherPoint = other.transform;
        while (tetherPoint != null && !tetherPoint.CompareTag("TetherPoint"))
            tetherPoint = tetherPoint.parent;

        if (tetherPoint == null)
            return;

        if (cameraPositioning == null)
        {
            Debug.LogError("SpiralCameraRotationTrigger is not connected to CameraPositioning.", this);
            return;
        }

        Debug.Log($"SpiralCameraRotationTrigger: {tetherPoint.name} reached the spiral start.", this);
        cameraPositioning.BeginSpiralRotation(tetherPoint.position.y);
    }
}
