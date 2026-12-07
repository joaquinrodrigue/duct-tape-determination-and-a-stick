using System.Collections.Generic;
using UnityEngine;

public class GameOverState : GameState
{
    [SerializeField] private List<GameObject> objectsToActivate = new();
    [SerializeField, Min(0f)] private float restartCooldownSeconds = 2f;

    private float restartAllowedAt;
    private bool jumpWasHeld;

    private void Awake()
    {
        SetGameOverObjectsActive(false);
    }

    public override void Enter()
    {
        Debug.Log("Entering Game Over State");
        SetGameOverObjectsActive(true);
        gameStateController.PauseGame();
        restartAllowedAt = Time.unscaledTime + restartCooldownSeconds;
        jumpWasHeld = gameStateController.AnyPlayerJumpHeld();
    }

    private void Update()
    {
        if (gameStateController == null || gameStateController.currentState != this)
            return;

        bool jumpHeld = gameStateController.AnyPlayerJumpHeld();
        if (Time.unscaledTime >= restartAllowedAt && jumpHeld && !jumpWasHeld)
        {
            gameStateController.ChangeState(gameStateController.startState);
            return;
        }

        jumpWasHeld = jumpHeld;
    }

    public override void Act()
    {
        
    }

    public override void CheckTransitions()
    {
    }

    public override void Exit()
    {
        SetGameOverObjectsActive(false);
        gameStateController.ResumeGame();
        Debug.Log("Exiting Game Over State");
    }

    private void SetGameOverObjectsActive(bool active)
    {
        foreach (GameObject target in objectsToActivate)
        {
            if (target == null)
            {
                if (active)
                    Debug.LogError("GameOverState contains an unassigned object.", this);
                continue;
            }

            target.SetActive(active);
        }
    }
}