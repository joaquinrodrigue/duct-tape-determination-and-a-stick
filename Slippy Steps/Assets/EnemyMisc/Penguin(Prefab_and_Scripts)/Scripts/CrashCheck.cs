using System.Collections;
using UnityEngine;

public class CrashCheck : MonoBehaviour
{
    [SerializeField] private float knockbackForce = 2f;
    [SerializeField] private float playerKnockbackImpulse = 30f;
    [SerializeField] private float playerUpwardKnockbackRatio = 0.35f;
    [SerializeField] private float playerMassMultiplier = 3f;
    public bool isGrounded = true;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    public void OnCollisionEnter(Collision other)
    {
        PenguinAI penguinAI = GetComponentInParent<PenguinAI>();
        PlayerMovement playerMovement = other.collider.GetComponentInParent<PlayerMovement>();
        bool hitPlayer = playerMovement != null;
        bool hitEnemy = other.gameObject.CompareTag("Enemy");
        if (hitPlayer || hitEnemy)
        {
            if (hitPlayer)
            {
                Vector3 knockbackDirection = Vector3.ProjectOnPlane(
                    playerMovement.transform.position - transform.position,
                    Vector3.up);
                if (knockbackDirection.sqrMagnitude < 0.001f)
                    knockbackDirection = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
                if (knockbackDirection.sqrMagnitude < 0.001f)
                    knockbackDirection = Vector3.forward;

                Vector3 knockbackImpulse = (knockbackDirection.normalized
                    + Vector3.up * playerUpwardKnockbackRatio) * playerKnockbackImpulse;
                playerMovement.ReceiveEnemyHit(knockbackImpulse, playerMassMultiplier);
            }

            if (hitEnemy)
            {
                PenguinAI enemyAI = other.gameObject.GetComponent<PenguinAI>();
                if (enemyAI != null)
                {
                    // Apply Force to the enemy's Rigidbody to simulate a knockback effect
                    Rigidbody enemyRigidbody = other.gameObject.GetComponent<Rigidbody>();
                    if (enemyRigidbody != null)
                    {
                        penguinAI.StopMoving(); // Stop the penguin's movement before applying knockback
                        Vector3 knockbackDirection = (other.transform.position - transform.position).normalized;
                        Vector3 knockbackWithUpwardForce = knockbackDirection + (Vector3.up * 0.5f); // Add upward force
                        enemyRigidbody.AddForce(knockbackWithUpwardForce * knockbackForce, ForceMode.Impulse);
                        Debug.Log("Knockback applied to enemy: " + other.gameObject.name);
                    }
                }
            }
            Debug.Log("Penguin collided with " + other.gameObject.name);

            if (penguinAI != null)
            {
                StartCoroutine(CheckGroundBeforeCrash(penguinAI));
            }
        }
    }

    private IEnumerator CheckGroundBeforeCrash(PenguinAI penguinAI)
    {
        for (float elapsed = 0f; elapsed < 1f; elapsed += Time.deltaTime)
        {
            if (isGrounded)
            {
                penguinAI.SetState(PenguinAI.State.Crash, penguinAI.crashTime);
                yield break;
            }

            yield return null;
        }
    }
}
