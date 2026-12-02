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
    [SerializeField] private float impactDragImpulse = 8f;

    private List<Rigidbody> playerRbs = new();
    public List<PlayerMovement> playerMovementScripts = new();

    private void FixedUpdate()
    {
        if(playerRbs == null || playerRbs.Count == 0)  return;

        Vector3 weightedPositionSum = Vector3.zero;
        float totalMass = 0f;
        foreach (Rigidbody rb in playerRbs)
        {
            if(rb != null)
            {
                if(!playerMovementScripts.Contains(rb.GetComponent<PlayerMovement>()))
                    playerMovementScripts.Add(rb.GetComponent<PlayerMovement>());

                float mass = Mathf.Max(rb.mass, 0.001f);
                weightedPositionSum += rb.position * mass;
                totalMass += mass;
            }
        }
        if(totalMass <= 0f) return;
        Vector3 center = weightedPositionSum / totalMass;

        transform.position = center;

        foreach(Rigidbody rb in playerRbs)
        {
            if(playerMovementScripts[playerRbs.IndexOf(rb)] == null) continue;
            PlayerMovement playerMovement = playerMovementScripts[playerRbs.IndexOf(rb)];
            
            Vector3 toCenter = center - rb.position;
            float distance = toCenter.magnitude;
            float displacement = distance - springRestLength;
            
            if(displacement > 0)
            {
                float stretchRatio = Mathf.Clamp01(displacement / maxStretch);
                float powerCurve = stretchRatio * stretchRatio;

                Vector3 springForce = toCenter.normalized * maxStiffness * powerCurve / rb.mass;

                Debug.Log("AccelerationEvent: " + springForce);

                Vector3 dampingForce = springDamping * rb.linearVelocity;
                rb.AddForce(springForce - dampingForce, ForceMode.Acceleration);
            }
        }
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

    public void ApplyImpactDrag(Rigidbody hitPlayer, Vector3 impactDirection)
    {
        Vector3 horizontalDirection = Vector3.ProjectOnPlane(impactDirection, Vector3.up);
        if (horizontalDirection.sqrMagnitude < 0.001f) return;

        horizontalDirection.Normalize();
        foreach (Rigidbody player in playerRbs)
        {
            if (player == null || player == hitPlayer) continue;
            player.AddForce(horizontalDirection * impactDragImpulse, ForceMode.Impulse);
        }
    }
}
