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

    [Header("Camera Collision")]
    [SerializeField] private LayerMask obstructionMask = Physics.DefaultRaycastLayers;
    [SerializeField] private float collisionRadius = 0.25f;
    [SerializeField] private float collisionPadding = 0.1f;
    [SerializeField] private float obstructionSmoothTime = 0.05f;
    [SerializeField] private float recoverySmoothTime = 0.25f;

    [Header("Spiral Camera Rotation")]
    [SerializeField] private float spiralHeightPerRevolution = 16f;

    private Camera leftCamera;
    private Camera rightCamera;
    private RaycastHit[] sphereCastHits = new RaycastHit[16];
    private Vector3 leftCameraVelocity;
    private Vector3 rightCameraVelocity;
    private bool leftCameraRecovering;
    private bool rightCameraRecovering;
    private bool hasPositionedCameras;
    private bool spiralRotationActive;
    private float spiralStartHeight;

    private void Awake()
    {
        int playerLayer = LayerMask.NameToLayer("Player");
        if (playerLayer >= 0)
            obstructionMask &= ~(1 << playerLayer);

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

        GameObject spiralStartObject = GameObject.Find("Spiral_Start_Collider");
        if (spiralStartObject == null)
            return;

        Collider spiralStartCollider = spiralStartObject.GetComponent<Collider>();
        if (spiralStartCollider == null || !spiralStartCollider.isTrigger)
        {
            Debug.LogError("Spiral_Start_Collider must have a trigger collider.", spiralStartObject);
            return;
        }

        SpiralCameraRotationTrigger spiralTrigger =
            spiralStartObject.GetComponent<SpiralCameraRotationTrigger>();
        if (spiralTrigger == null)
            spiralTrigger = spiralStartObject.AddComponent<SpiralCameraRotationTrigger>();

        spiralTrigger.Initialize(this);
    }

    public void BeginSpiralRotation(float playerHeight)
    {
        if (spiralRotationActive)
            return;

        spiralStartHeight = playerHeight;
        spiralRotationActive = true;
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

        Vector3 leftOffset = leftCameraOffset;
        Vector3 rightOffset = rightCameraOffset;
        if (spiralRotationActive)
        {
            float elevation = Mathf.Max(0f, averagePosition.y - spiralStartHeight);
            float revolutions = elevation / Mathf.Max(0.01f, spiralHeightPerRevolution);
            float rotationAngle = -Mathf.Repeat(revolutions, 1f) * 360f;
            Quaternion spiralRotation = Quaternion.AngleAxis(rotationAngle, Vector3.up);
            leftOffset = spiralRotation * leftOffset;
            rightOffset = spiralRotation * rightOffset;
        }

        Vector3 desiredLeftPosition = averagePosition + leftOffset * offsetScale;
        Vector3 desiredRightPosition = averagePosition + rightOffset * offsetScale;
        Vector3 safeLeftPosition = GetSafeCameraPosition(leftCamera, averagePosition, desiredLeftPosition, out bool leftObstructed);
        Vector3 safeRightPosition = GetSafeCameraPosition(rightCamera, averagePosition, desiredRightPosition, out bool rightObstructed);

        if (!hasPositionedCameras)
        {
            leftCamera.transform.position = safeLeftPosition;
            rightCamera.transform.position = safeRightPosition;
            leftCameraRecovering = leftObstructed;
            rightCameraRecovering = rightObstructed;
            hasPositionedCameras = true;
        }
        else
        {
            leftCamera.transform.position = MoveCameraSafely(
                leftCamera, averagePosition, desiredLeftPosition, safeLeftPosition, leftObstructed,
                ref leftCameraVelocity, ref leftCameraRecovering);
            rightCamera.transform.position = MoveCameraSafely(
                rightCamera, averagePosition, desiredRightPosition, safeRightPosition, rightObstructed,
                ref rightCameraVelocity, ref rightCameraRecovering);
        }

        leftCamera.transform.LookAt(averagePosition);
        rightCamera.transform.LookAt(averagePosition);
    }

    private Vector3 MoveCameraSafely(
        Camera sceneCamera,
        Vector3 focusPosition,
        Vector3 desiredPosition,
        Vector3 safePosition,
        bool obstructed,
        ref Vector3 velocity,
        ref bool recovering)
    {
        if (obstructed)
            recovering = true;

        if (!recovering)
            return safePosition;

        float smoothTime = obstructed ? obstructionSmoothTime : recoverySmoothTime;
        Vector3 smoothedPosition = Vector3.SmoothDamp(
            sceneCamera.transform.position,
            safePosition,
            ref velocity,
            Mathf.Max(0.001f, smoothTime));

        Vector3 collisionCheckedPosition = GetSafeCameraPosition(
            sceneCamera, focusPosition, smoothedPosition, out bool stillObstructed);

        if (!obstructed && !stillObstructed &&
            (collisionCheckedPosition - desiredPosition).sqrMagnitude < 0.0001f)
        {
            recovering = false;
            velocity = Vector3.zero;
            return desiredPosition;
        }

        return collisionCheckedPosition;
    }

    private Vector3 GetSafeCameraPosition(
        Camera sceneCamera,
        Vector3 focusPosition,
        Vector3 desiredPosition,
        out bool obstructed)
    {
        Vector3 offset = desiredPosition - focusPosition;
        float distance = offset.magnitude;
        if (distance <= Mathf.Epsilon ||
            !TryGetClosestObstruction(sceneCamera, focusPosition, offset / distance, distance, out RaycastHit hit))
        {
            obstructed = false;
            return desiredPosition;
        }

        obstructed = true;
        float safeDistance = Mathf.Max(0f, hit.distance - collisionPadding);
        return focusPosition + offset / distance * safeDistance;
    }

    private bool TryGetClosestObstruction(
        Camera sceneCamera,
        Vector3 origin,
        Vector3 direction,
        float distance,
        out RaycastHit closestHit)
    {
        int hitCount = Physics.SphereCastNonAlloc(
            origin,
            Mathf.Max(0.01f, collisionRadius),
            direction,
            sphereCastHits,
            distance,
            obstructionMask,
            QueryTriggerInteraction.Ignore);

        while (hitCount == sphereCastHits.Length)
        {
            System.Array.Resize(ref sphereCastHits, sphereCastHits.Length * 2);
            hitCount = Physics.SphereCastNonAlloc(
                origin,
                Mathf.Max(0.01f, collisionRadius),
                direction,
                sphereCastHits,
                distance,
                obstructionMask,
                QueryTriggerInteraction.Ignore);
        }

        bool foundHit = false;
        closestHit = default;
        for (int i = 0; i < hitCount; i++)
        {
            Collider hitCollider = sphereCastHits[i].collider;
            if (hitCollider == null ||
                hitCollider.transform == sceneCamera.transform ||
                hitCollider.transform.IsChildOf(sceneCamera.transform))
            {
                continue;
            }

            if (!foundHit || sphereCastHits[i].distance < closestHit.distance)
            {
                closestHit = sphereCastHits[i];
                foundHit = true;
            }
        }

        return foundHit;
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
