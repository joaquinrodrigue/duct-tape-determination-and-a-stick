using UnityEngine;

public class CameraPositioning : MonoBehaviour
{
    [SerializeField] private Transform tetherPoint;
    [Header("World-space offsets from the player center")]
    [SerializeField] private Vector3 leftCameraOffset = new(14.281f, 3.04f, -5.4931f);
    [SerializeField] private Vector3 rightCameraOffset = new(10.9248f, 3.04f, 10.7131f);
    [SerializeField] private float minimumDistance = 12f;
    [SerializeField] private float framingPadding = 1.1f;
    [SerializeField] private float playerBoundsRadius = 1f;

    private Camera leftCamera;
    private Camera rightCamera;

    private void Awake()
    {
        if (tetherPoint == null)
        {
            GameObject tetherObject = GameObject.Find("tetherpoint");
            if (tetherObject != null)
                tetherPoint = tetherObject.transform;
        }

        if (tetherPoint == null)
        {
            Debug.LogError("CameraPositioning could not find the tetherpoint transform.", this);
            enabled = false;
            return;
        }

        foreach (Camera sceneCamera in Camera.allCameras)
        {
            if (sceneCamera.targetDisplay == 0)
            {
                if (leftCamera != null)
                {
                    Debug.LogError("CameraPositioning found multiple cameras assigned to display 0.", this);
                    enabled = false;
                    return;
                }

                leftCamera = sceneCamera;
            }
            else if (sceneCamera.targetDisplay == 1)
            {
                if (rightCamera != null)
                {
                    Debug.LogError("CameraPositioning found multiple cameras assigned to display 1.", this);
                    enabled = false;
                    return;
                }

                rightCamera = sceneCamera;
            }
        }

        if (leftCamera == null || rightCamera == null)
        {
            Debug.LogError("CameraPositioning requires one enabled camera on display 0 and one on display 1.", this);
            enabled = false;
            return;
        }

        float nearestOffsetDistance = Mathf.Min(leftCameraOffset.magnitude, rightCameraOffset.magnitude);
        if (nearestOffsetDistance < 0.0001f)
        {
            Debug.LogError("CameraPositioning requires non-zero positional offsets for both cameras.", this);
            enabled = false;
            return;
        }
    }

    private void LateUpdate()
    {
        PlayerMovement[] players = FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
        Vector3 averagePosition = Vector3.zero;
        int activePlayerCount = 0;

        foreach (PlayerMovement player in players)
        {
            if (player == null || !player.gameObject.activeInHierarchy)
                continue;

            averagePosition += player.transform.position;
            activePlayerCount++;
        }

        float furthestPlayerDistance = 0f;
        if (activePlayerCount == 0)
        {
            averagePosition = tetherPoint.position;
        }
        else
        {
            averagePosition /= activePlayerCount;
            foreach (PlayerMovement player in players)
            {
                if (player == null || !player.gameObject.activeInHierarchy)
                    continue;

                furthestPlayerDistance = Mathf.Max(
                    furthestPlayerDistance,
                    Vector3.Distance(averagePosition, player.transform.position));
            }
        }

        float requiredDistance = Mathf.Max(
            GetRequiredDistance(leftCamera, furthestPlayerDistance),
            GetRequiredDistance(rightCamera, furthestPlayerDistance));
        float nearestOffsetDistance = Mathf.Min(leftCameraOffset.magnitude, rightCameraOffset.magnitude);
        float cameraDistance = Mathf.Max(minimumDistance, requiredDistance);
        float offsetScale = Mathf.Max(1f, cameraDistance / nearestOffsetDistance);

        leftCamera.transform.position = averagePosition + leftCameraOffset * offsetScale;
        rightCamera.transform.position = averagePosition + rightCameraOffset * offsetScale;
        leftCamera.transform.LookAt(averagePosition);
        rightCamera.transform.LookAt(averagePosition);
    }

    private float GetRequiredDistance(Camera sceneCamera, float furthestPlayerDistance)
    {
        float verticalHalfFov = sceneCamera.fieldOfView * 0.5f * Mathf.Deg2Rad;
        float horizontalHalfFov = Mathf.Atan(
            Mathf.Tan(verticalHalfFov) * sceneCamera.aspect);
        float halfFov = Mathf.Min(verticalHalfFov, horizontalHalfFov);
        float framingRadius = (furthestPlayerDistance + playerBoundsRadius) * framingPadding;
        return framingRadius / Mathf.Sin(halfFov);
    }
}
