using UnityEngine;

[RequireComponent(typeof(Collider))]
public class RespawnWithPenalty : MonoBehaviour
{
    [SerializeField, Min(0)] private int timePenaltySeconds = 10;
    [SerializeField] private GameStateController gameStateController;

    private float nextRespawnTime;

    private void OnTriggerEnter(Collider other)
    {
        TryRespawn(other.gameObject);
    }

    private void OnCollisionEnter(Collision collision)
    {
        TryRespawn(collision.collider.gameObject);
    }

    private void TryRespawn(GameObject contactedObject)
    {
        if (contactedObject.GetComponentInParent<PlayerMovement>() == null
            || Time.unscaledTime < nextRespawnTime)
            return;

        if (gameStateController == null)
            gameStateController = FindFirstObjectByType<GameStateController>();

        if (gameStateController == null)
        {
            Debug.LogError("Death floor requires a GameStateController in the scene.", this);
            return;
        }

        nextRespawnTime = Time.unscaledTime + 1f;
        //gameStateController.RespawnPlayersWithPenalty(timePenaltySeconds);
    }
}
