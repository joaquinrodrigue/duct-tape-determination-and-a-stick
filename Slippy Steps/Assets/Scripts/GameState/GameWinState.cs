using System.Collections.Generic;
using UnityEngine;

public class GameWinState : GameState
{
    [SerializeField] private List<GameObject> objectsToActivate = new();
    [SerializeField, Min(0f)] private float restartCooldownSeconds = 2f;

    private float restartAllowedAt;
    private bool jumpWasHeld;

    private void Awake()
    {
        SetWinObjectsActive(false);
    }

    public override void Enter()
    {
        SetWinObjectsActive(true);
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
        SetWinObjectsActive(false);
        gameStateController.ResumeGame();
    }

    private void SetWinObjectsActive(bool active)
    {
        foreach (GameObject target in objectsToActivate)
        {
            if (target == null)
            {
                if (active)
                    Debug.LogError("GameWinState contains an unassigned object.", this);
                continue;
            }

            target.SetActive(active);
        }
    }
}
