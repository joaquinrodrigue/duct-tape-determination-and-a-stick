using UnityEngine;

public class TriggerGameWin : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created
   public void OnTriggerEnter(Collider other)
    {
        if (other.GetComponentInParent<PlayerMovement>() == null)
            return;

        GameStateController gameStateController = FindFirstObjectByType<GameStateController>();
        if (gameStateController == null)
        {
            Debug.LogError("TriggerGameWin requires a GameStateController in the scene.", this);
            return;
        }

        if (gameStateController.gameWinState == null)
        {
            Debug.LogError("GameStateController requires a GameWinState component.", gameStateController);
            return;
        }

        if (gameStateController.currentState == gameStateController.gameWinState)
            return;

        gameStateController.ChangeState(gameStateController.gameWinState);
    }
}
