using UnityEngine;

public class FloorCheck : MonoBehaviour
{
    private const float GroundedTolerance = 0.2f;

    [SerializeField] private LayerMask floorLayer;
    [SerializeField] private float forwardOffset = 0.5f;
    [SerializeField] private float floorClearance = 0.05f;
    [SerializeField] private float checkDistance = 0.1f;

    // Lets other scripts (PenguinAI) read how far ahead the probe sits
    public float ForwardOffset => forwardOffset;

    public bool IsGrounded()
    {
        return TryGetGroundHit(out _);
    }

    public bool HasFloorAhead(Vector3 direction, float distance)
    {
        if (!TryGetGroundHit(out RaycastHit groundHit)) return false;

        Vector3 forward = Vector3.ProjectOnPlane(direction, groundHit.normal).normalized;
        if (forward == Vector3.zero) return true;

        Vector3 expectedGroundPoint = groundHit.point + forward * Mathf.Max(0f, distance);
        Vector3 origin = expectedGroundPoint + groundHit.normal * checkDistance;
        float rayDistance = checkDistance * 2f + floorClearance;
        return Physics.Raycast(origin, -groundHit.normal, rayDistance, floorLayer);
    }

    private void OnDrawGizmos()
    {
        Vector3 origin = GetGroundCheckOrigin();
        Vector3 end = origin + Vector3.down * GetGroundCheckDistance();
        bool isGrounded = TryGetGroundHit(out RaycastHit hit);

        Gizmos.color = isGrounded ? Color.green : Color.red;
        Gizmos.DrawLine(origin, end);
        Gizmos.DrawWireSphere(origin, 0.025f);
        Gizmos.DrawWireSphere(end, 0.025f);

        if (isGrounded)
        {
            Gizmos.color = Color.blue;
            Gizmos.DrawRay(hit.point, hit.normal);
        }
    }

    private bool TryGetGroundHit(out RaycastHit hit)
    {
        return Physics.Raycast(
            GetGroundCheckOrigin(),
            Vector3.down,
            out hit,
            GetGroundCheckDistance(),
            floorLayer);
    }

    private Vector3 GetGroundCheckOrigin()
    {
        return transform.position + Vector3.up * floorClearance;
    }

    private float GetGroundCheckDistance()
    {
        Collider objectCollider = GetComponent<Collider>();
        float colliderHalfHeight = objectCollider != null ? objectCollider.bounds.extents.y : checkDistance;
        return colliderHalfHeight + floorClearance + GroundedTolerance;
    }

    public void OnCollisionEnter(Collision other)
    {
        if (other.gameObject.CompareTag("Floor"))
        {
            CrashCheck crashCheck = GetComponentInParent<CrashCheck>();
            if (crashCheck != null)
            {
                crashCheck.isGrounded = true;
            }
        }
    }
    public void OnCollisionExit(Collision other)
    {
        if (other.gameObject.CompareTag("Floor"))
        {
            CrashCheck crashCheck = GetComponentInParent<CrashCheck>();
            if (crashCheck != null)
            {
                crashCheck.isGrounded = false;
            }
        }
    }
}