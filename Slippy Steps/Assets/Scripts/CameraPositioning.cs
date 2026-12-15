using UnityEngine;

public class CameraPositioning : MonoBehaviour
{
    [SerializeField] private Transform tetherPoint;
    [Header("World-space offsets from the player center")]
    [SerializeField] private Vector3 leftCameraOffset = new(0f, 3f, -6f);
    [SerializeField] private Vector3 rightCameraOffset = new(0f, 3f, 6f);
    [SerializeField] private float minimumDistance = 12f;
    [SerializeField] private float framingPadding = 1.1f;
    [SerializeField] private float playerBoundsRadius = 1f;

    [Header("Camera Collision")]
    [SerializeField] private LayerMask obstructionMask = Physics.DefaultRaycastLayers;
    [SerializeField] private float collisionRadius = 0.25f;
    [SerializeField] private float collisionPadding = 0.1f;
    [SerializeField] private float obstructionSmoothTime = 0.05f;
    [SerializeField] private float recoverySmoothTime = 0.25f;
    [SerializeField] private float maxAlternativeDistance = 12f;
    [SerializeField] private float maxAlternativeHeight = 8f;
    [SerializeField, Range(1, 8)] private int alternativeSearchSteps = 4;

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
    private bool spiralHasPassedStartPlane;
    private bool spiralCanBegin = true;
    private Transform spiralStartTransform;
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

        spiralStartTransform = spiralStartObject.transform;
        SpiralCameraRotationTrigger spiralTrigger =
            spiralStartObject.GetComponent<SpiralCameraRotationTrigger>();
        if (spiralTrigger == null)
            spiralTrigger = spiralStartObject.AddComponent<SpiralCameraRotationTrigger>();

        spiralTrigger.Initialize(this);
    }

    public void BeginSpiralRotation(float playerHeight)
    {
        if (spiralRotationActive || !spiralCanBegin)
            return;

        spiralStartHeight = playerHeight;
        spiralRotationActive = true;
        spiralCanBegin = false;
        spiralHasPassedStartPlane = IsBeyondSpiralStartPlane(tetherPoint.position);
    }

    private void ResetSpiralRotation()
    {
        spiralRotationActive = false;
        spiralHasPassedStartPlane = false;
        spiralCanBegin = false;
        leftCameraVelocity = Vector3.zero;
        rightCameraVelocity = Vector3.zero;
        leftCameraRecovering = false;
        rightCameraRecovering = false;
    }

    public bool IsBeyondSpiralStartPlane(Vector3 position)
    {
        return spiralStartTransform != null
            && Vector3.Dot(position - spiralStartTransform.position, spiralStartTransform.forward) >= 0f;
    }

    public Camera GetMovementCamera(int playerIndex)
    {
        if (playerIndex < 0 || playerIndex >= 4)
            return null;

        // Display 0 is the back camera; display 1 is the front camera.
        return playerIndex < 2 ? rightCamera : leftCamera;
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

        if (spiralRotationActive)
        {
            if (IsBeyondSpiralStartPlane(tetherPoint.position))
            {
                spiralHasPassedStartPlane = true;
            }
            else if (spiralHasPassedStartPlane)
            {
                ResetSpiralRotation();
            }
        }
        else if (!IsBeyondSpiralStartPlane(tetherPoint.position))
        {
            spiralCanBegin = true;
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
        Vector3 safeLeftPosition = FindBestCameraPosition(
            leftCamera, averagePosition, desiredLeftPosition, players, activePlayerCount,
            out bool leftObstructed, out bool leftUsingAlternative);
        Vector3 safeRightPosition = FindBestCameraPosition(
            rightCamera, averagePosition, desiredRightPosition, players, activePlayerCount,
            out bool rightObstructed, out bool rightUsingAlternative);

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
                leftCamera, averagePosition, safeLeftPosition, leftObstructed, leftUsingAlternative,
                ref leftCameraVelocity, ref leftCameraRecovering);
            rightCamera.transform.position = MoveCameraSafely(
                rightCamera, averagePosition, safeRightPosition, rightObstructed, rightUsingAlternative,
                ref rightCameraVelocity, ref rightCameraRecovering);
        }

        leftCamera.transform.LookAt(averagePosition);
        rightCamera.transform.LookAt(averagePosition);
    }

    private Vector3 MoveCameraSafely(
        Camera sceneCamera,
        Vector3 focusPosition,
        Vector3 safePosition,
        bool obstructed,
        bool usingAlternative,
        ref Vector3 velocity,
        ref bool recovering)
    {
        if (obstructed)
            recovering = true;
        else if (usingAlternative &&
            (sceneCamera.transform.position - safePosition).sqrMagnitude > 0.0001f)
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
            (collisionCheckedPosition - safePosition).sqrMagnitude < 0.0001f)
        {
            recovering = false;
            velocity = Vector3.zero;
            return safePosition;
        }

        return collisionCheckedPosition;
    }

    private Vector3 FindBestCameraPosition(
        Camera sceneCamera,
        Vector3 focusPosition,
        Vector3 desiredPosition,
        PlayerMovement[] players,
        int activePlayerCount,
        out bool obstructed,
        out bool usingAlternative)
    {
        if (activePlayerCount == 0)
        {
            usingAlternative = false;
            return GetSafeCameraPosition(
                sceneCamera, focusPosition, desiredPosition, out obstructed);
        }

        Vector3 safeDesiredPosition = GetSafeCameraPosition(
            sceneCamera, focusPosition, desiredPosition, out bool desiredObstructed);
        int bestVisiblePlayerCount = CountVisiblePlayers(safeDesiredPosition, players);

        if (!desiredObstructed && bestVisiblePlayerCount == activePlayerCount)
        {
            obstructed = false;
            usingAlternative = false;
            return safeDesiredPosition;
        }

        Vector3 bestAlternativePosition = safeDesiredPosition;
        int searchSteps = Mathf.Max(1, alternativeSearchSteps);
        Vector3 outwardDirection = (desiredPosition - focusPosition).normalized;

        for (int step = 1; step <= searchSteps; step++)
        {
            float progress = step / (float)searchSteps;
            Vector3 candidatePosition = desiredPosition
                + outwardDirection * (maxAlternativeDistance * progress)
                + Vector3.up * (maxAlternativeHeight * progress);
            Vector3 safeCandidatePosition = GetSafeCameraPosition(
                sceneCamera, focusPosition, candidatePosition, out bool candidateObstructed);

            if (candidateObstructed)
                continue;

            int visiblePlayerCount = CountVisiblePlayers(safeCandidatePosition, players);
            if (visiblePlayerCount == activePlayerCount)
            {
                obstructed = false;
                usingAlternative = true;
                return safeCandidatePosition;
            }

            if (visiblePlayerCount > bestVisiblePlayerCount)
            {
                bestVisiblePlayerCount = visiblePlayerCount;
                bestAlternativePosition = safeCandidatePosition;
            }
        }

        if (bestAlternativePosition != safeDesiredPosition)
        {
            obstructed = false;
            usingAlternative = true;
            return bestAlternativePosition;
        }

        obstructed = desiredObstructed;
        usingAlternative = false;
        return safeDesiredPosition;
    }

    private int CountVisiblePlayers(Vector3 cameraPosition, PlayerMovement[] players)
    {
        int visiblePlayerCount = 0;
        foreach (PlayerMovement player in players)
        {
            if (player == null || !player.gameObject.activeInHierarchy)
                continue;

            Vector3 targetPosition = player.transform.position + Vector3.up * playerBoundsRadius;
            bool hitObstacle = Physics.Linecast(
                cameraPosition,
                targetPosition,
                out RaycastHit hit,
                obstructionMask,
                QueryTriggerInteraction.Ignore);
            if (!hitObstacle || hit.collider.GetComponentInParent<PlayerMovement>() != null)
            {
                visiblePlayerCount++;
            }
        }

        return visiblePlayerCount;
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
