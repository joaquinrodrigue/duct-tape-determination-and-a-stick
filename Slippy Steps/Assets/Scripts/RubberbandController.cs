using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class RubberbandController : MonoBehaviour
{
    [Header("Spring Settings")]
    [SerializeField] private float baseStiffness = 15f;
    [SerializeField] private float maxStiffness = 600f;
    [SerializeField] private float maxStretch = 12f;
    [SerializeField] private float springDamping = 4f;
    [SerializeField] private float springRestLength = 1.5f;

    [Header("Impact Settings")]
    [SerializeField, Range(0f, 1f)] private float supportingKnockbackScale = 0.75f;
    [SerializeField, Range(0f, 1f)] private float minimumSupportingKnockbackScale = 0.3f;
    [SerializeField] private float knockbackFalloffDistance = 10f;
    [SerializeField] private float supportingRagdollGroundWait = 0.25f;

    [Header("Tether Snap Settings")]
    [SerializeField, Range(0f, 1f)] private float snapWeightPercentage = 0.5f;
    [SerializeField] private float snapStretchThreshold = 5f;
    [SerializeField] private float tetherFollowSpeed = 6f;
    [SerializeField] private float snapImpulse = 18f;
    [SerializeField] private float snapUpwardImpulse = 4f;

    private List<Rigidbody> playerRbs = new();
    public List<PlayerMovement> playerMovementScripts = new();
    private bool snapReady = true;

    private void FixedUpdate()
    {
        if(playerRbs == null || playerRbs.Count == 0)  return;

        Vector3 weightedPositionSum = Vector3.zero;
        float totalMass = 0f;
        float stretchedMass = 0f;
        foreach (Rigidbody rb in playerRbs)
        {
            if(rb != null)
            {
                if(!playerMovementScripts.Contains(rb.GetComponent<PlayerMovement>()))
                    playerMovementScripts.Add(rb.GetComponent<PlayerMovement>());

                float mass = Mathf.Max(rb.mass, 0.001f);
                weightedPositionSum += rb.position * mass;
                totalMass += mass;
                if (Vector3.Distance(rb.position, transform.position) >= snapStretchThreshold)
                    stretchedMass += mass;
            }
        }
        if(totalMass <= 0f) return;
        Vector3 center = weightedPositionSum / totalMass;

        float stretchedWeightPercentage = stretchedMass / totalMass;
        if (!snapReady && stretchedWeightPercentage < snapWeightPercentage * 0.5f)
            snapReady = true;

        if (snapReady && stretchedWeightPercentage >= snapWeightPercentage && stretchedMass > 0f)
            SnapPlayersToCenter(center);
        else
            transform.position = Vector3.MoveTowards(
                transform.position,
                center,
                tetherFollowSpeed * Time.fixedDeltaTime);

        foreach(Rigidbody rb in playerRbs)
        {
            if(playerMovementScripts[playerRbs.IndexOf(rb)] == null) continue;
            PlayerMovement playerMovement = playerMovementScripts[playerRbs.IndexOf(rb)];
            
            Vector3 toCenter = transform.position - rb.position;
            float distance = toCenter.magnitude;
            float displacement = distance - springRestLength;
            
            if(displacement > 0)
            {
                float stretchRatio = Mathf.Clamp01(displacement / maxStretch);
                float powerCurve = stretchRatio * stretchRatio;
                float stiffness = Mathf.Lerp(baseStiffness, maxStiffness, powerCurve);

                Vector3 springForce = toCenter.normalized * stiffness * powerCurve / rb.mass;

                Debug.Log("AccelerationEvent: " + springForce);

                Vector3 dampingForce = springDamping * rb.linearVelocity;
                rb.AddForce(springForce - dampingForce, ForceMode.Acceleration);
            }
        }
    }

    private void SnapPlayersToCenter(Vector3 center)
    {
        snapReady = false;
        transform.position = center;

        foreach (Rigidbody player in playerRbs)
        {
            if (player == null || player.isKinematic) continue;

            Vector3 toCenter = center - player.position;
            float distance = toCenter.magnitude;
            if (distance < 0.001f) continue;

            float distanceRatio = Mathf.Clamp01(distance / Mathf.Max(snapStretchThreshold, 0.001f));
            float impulseMagnitude = snapImpulse * Mathf.Max(0.25f, distanceRatio);
            Vector3 snapForce = toCenter.normalized * impulseMagnitude + Vector3.up * snapUpwardImpulse;
            player.AddForce(snapForce, ForceMode.Impulse);
        }
    }

    public void ResetTether(Vector3 position)
    {
        transform.position = position;
        snapReady = true;
    }

    public void AddPlayer(Rigidbody playerRb)
    {
        if(!playerRbs.Contains(playerRb))
            playerRbs.Add(playerRb);

        PlayerMovement playerMovement = playerRb.GetComponent<PlayerMovement>();
        if (playerMovement != null)
        {
            if(!playerMovementScripts.Contains(playerMovement))
                playerMovementScripts.Add(playerMovement);
            playerMovement.SetRubberbandController(this);
        }
    }

    public void RemovePlayer(Rigidbody playerRb)
    {
        if(playerRbs.Contains(playerRb))
            playerRbs.Remove(playerRb);

        PlayerMovement playerMovement = playerRb.GetComponent<PlayerMovement>();
        if (playerMovement != null)
        {
            if(playerMovementScripts.Contains(playerMovement))
                playerMovementScripts.Remove(playerMovement);
            playerMovement.SetRubberbandController(null);
        }
    }

    public void ApplyImpactKnockback(Rigidbody hitPlayer, Vector3 impactImpulse)
    {
        if (hitPlayer == null || impactImpulse.sqrMagnitude < 0.001f) return;

        float hitMass = Mathf.Max(hitPlayer.mass, 0.001f);
        Vector3 knockbackDirection = impactImpulse.normalized;
        foreach (Rigidbody player in playerRbs)
        {
            if (player == null || player == hitPlayer || player.isKinematic) continue;

            float distance = Vector3.ProjectOnPlane(player.position - hitPlayer.position, Vector3.up).magnitude;
            float distanceRatio = Mathf.Clamp01(distance / Mathf.Max(knockbackFalloffDistance, 0.001f));
            float distanceFalloff = Mathf.Lerp(
                supportingKnockbackScale,
                minimumSupportingKnockbackScale,
                distanceRatio * distanceRatio);
            float impulseMagnitude = impactImpulse.magnitude * (player.mass / hitMass) * distanceFalloff;
            Vector3 supportingImpulse = knockbackDirection * impulseMagnitude;

            PlayerMovement playerMovement = player.GetComponent<PlayerMovement>();
            if (playerMovement != null)
                playerMovement.ReceiveLinkedKnockback(supportingImpulse, supportingRagdollGroundWait);
            else
                player.AddForce(supportingImpulse, ForceMode.Impulse);
        }
    }
}
