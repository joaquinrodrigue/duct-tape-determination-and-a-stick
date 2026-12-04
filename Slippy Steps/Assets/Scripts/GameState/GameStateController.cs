using UnityEngine;
using System;
using TMPro;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using System.Collections;

[RequireComponent(typeof(StartState))]
[RequireComponent(typeof(PausedState))]
[RequireComponent(typeof(PlayingState))]
[RequireComponent(typeof(GameOverState))]
public class GameStateController : MonoBehaviour
{
    [SerializeField] private int timer;
    [SerializeField] private TextMeshProUGUI timerText;
    [SerializeField] private List<TextMeshProUGUI> additionalTimerTexts = new();
    [SerializeField] private RubberbandController rubberbandController;
    [SerializeField] private Transform startPoint;
    [SerializeField, Min(0f)] private float respawnOffsetRadius = 2f;
    [SerializeField] private GameObject playerPrefab;
    [SerializeField] private InputActionAsset inputActionAsset;

    private const int DeveloperPlayerCount = 4;
    private bool developerMode;
    private List<GameObject> players = new();
    private List<InputDevice> inputDevices = new();
    private Coroutine developerSpawnRoutine;
    private float nextDeathRespawnTime;

    public InputActionReference pauseAction;
    public InputActionReference restartAction;
    public InputAction pauseActionRuntime;
    public InputAction restartActionRuntime;

    public StartState startState;
    public PausedState pausedState;
    public PlayingState playingState;
    public GameOverState gameOverState;
    public GameState currentState;

    public void ChangeState(GameState newState)
    {
        currentState?.Exit();
        currentState = newState;
        currentState.gameStateController = this;
        currentState.Enter();
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        pauseActionRuntime = inputActionAsset.FindAction(pauseAction.action.name);
        restartActionRuntime = inputActionAsset.FindAction(restartAction.action.name);
        pauseActionRuntime.Enable();
        restartActionRuntime.Enable();

        startState = GetComponent<StartState>();
        pausedState = GetComponent<PausedState>();
        playingState = GetComponent<PlayingState>();
        gameOverState = GetComponent<GameOverState>();
        ChangeState(startState);
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (keyboard.f1Key.wasPressedThisFrame)
            ToggleDeveloperMode();

        if (developerMode && keyboard.f2Key.wasPressedThisFrame)
            SpawnDeveloperPlayers();
    }

    private void UpdateTimer()
    {
        timer = Mathf.Max(0, timer - 1);
        UpdateTimerDisplay();
        if (timer == 0)
            ChangeState(gameOverState);
    }

    private void UpdateTimerDisplay()
    {
        string time = string.Format("{0:D2}:{1:D2}", timer / 60, timer % 60);
        if (timerText != null)
            timerText.text = time;

        foreach (TextMeshProUGUI additionalTimerText in additionalTimerTexts)
        {
            if (additionalTimerText != null)
                additionalTimerText.text = time;
        }
    }

    public void PauseGame()
    {
        Time.timeScale = 0f;
    }

    public void ResumeGame()
    {
        Time.timeScale = 1f;
    }

    public void ResetGame()
    {
        ResetTimer();
        if (developerMode)
        {
            SpawnDeveloperPlayers();
            return;
        }

        ResetInputDevices();
        StartCoroutine(ResetPlayers());
    }

    public void RespawnPlayersWithPenalty(int penaltySeconds)
    {
        if (penaltySeconds < 0)
        {
            Debug.LogError("Death-floor time penalty cannot be negative.", this);
            return;
        }

        if (currentState != playingState || Time.unscaledTime < nextDeathRespawnTime)
            return;

        if (startPoint == null || rubberbandController == null || players.Count == 0)
        {
            Debug.LogError("Respawning players requires a start point, rubberband controller, and active players.", this);
            return;
        }

        nextDeathRespawnTime = Time.unscaledTime + 1f;
        timer = Mathf.Max(0, timer - penaltySeconds);
        UpdateTimerDisplay();
        float offsetAngle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
        Vector3 respawnOffset = new Vector3(Mathf.Cos(offsetAngle), 0f, Mathf.Sin(offsetAngle)) * respawnOffsetRadius;
        Vector3 respawnOrigin = startPoint.position + respawnOffset;
        rubberbandController.ResetTether(respawnOrigin);

        for (int i = 0; i < players.Count; i++)
        {
            GameObject player = players[i];
            if (player == null) continue;

            PlayerMovement movement = player.GetComponent<PlayerMovement>();
            if (movement == null)
            {
                Debug.LogError("A tracked player is missing PlayerMovement.", player);
                continue;
            }

            movement.RespawnAt(GetPlayerSpawnPosition(i, respawnOrigin), startPoint.rotation);
        }

        if (timer == 0)
            ChangeState(gameOverState);
    }

    private void ToggleDeveloperMode()
    {
        developerMode = !developerMode;
        CancelDeveloperSpawn();
        ClearPlayers();

        if (!developerMode)
        {
            ResetInputDevices();
            StartCoroutine(ResetPlayers());
        }

        Debug.Log(developerMode
            ? "Developer mode enabled. Press F2 to spawn four keyboard-controlled players."
            : "Developer mode disabled.");
    }

    private void SpawnDeveloperPlayers()
    {
        if (developerSpawnRoutine != null) return;
        if (playerPrefab == null || startPoint == null || rubberbandController == null)
        {
            Debug.LogError("Developer player spawning requires a player prefab, start point, and rubberband controller.", this);
            return;
        }

        developerSpawnRoutine = StartCoroutine(SpawnDeveloperPlayersRoutine());
    }

    private IEnumerator SpawnDeveloperPlayersRoutine()
    {
        ClearPlayers();
        yield return null;

        if (!developerMode)
        {
            developerSpawnRoutine = null;
            yield break;
        }

        rubberbandController.transform.position = startPoint.position;
        for (int i = 0; i < DeveloperPlayerCount; i++)
        {
            GameObject player = Instantiate(playerPrefab);
            PlayerMovement movement = player.GetComponent<PlayerMovement>();
            Rigidbody playerRigidbody = player.GetComponent<Rigidbody>();
            if (movement == null || playerRigidbody == null)
            {
                Debug.LogError("The player prefab must have PlayerMovement and Rigidbody components.", playerPrefab);
                Destroy(player);
                continue;
            }

            movement.EnableDeveloperKeyboardControl();
            player.transform.position = GetPlayerSpawnPosition(i);
            players.Add(player);
            rubberbandController.AddPlayer(playerRigidbody);
        }

        developerSpawnRoutine = null;
    }

    private void CancelDeveloperSpawn()
    {
        if (developerSpawnRoutine == null) return;

        StopCoroutine(developerSpawnRoutine);
        developerSpawnRoutine = null;
    }

    private void ClearPlayers()
    {
        foreach (GameObject player in players)
        {
            if (player == null) continue;

            Rigidbody playerRigidbody = player.GetComponent<Rigidbody>();
            if (rubberbandController != null && playerRigidbody != null)
                rubberbandController.RemovePlayer(playerRigidbody);

            Destroy(player);
        }

        players.Clear();
    }

    private Vector3 GetPlayerSpawnPosition(int index)
    {
        return GetPlayerSpawnPosition(index, startPoint.position);
    }

    private Vector3 GetPlayerSpawnPosition(int index, Vector3 origin)
    {
        return origin
            + 3 * Mathf.Sin(index * Mathf.PI / 2) * Vector3.right
            + 3 * Mathf.Cos(index * Mathf.PI / 2) * Vector3.forward;
    }
    
    private void ResetTimer()
    {
        CancelInvoke(nameof(UpdateTimer));
        timer = 450;
        UpdateTimerDisplay();
    }

    private void ResetInputDevices()
    {
        inputDevices.Clear();
        foreach (var device in InputSystem.devices)
        {
            if (device is Gamepad || device is ArduinoDevice)
            {
                inputDevices.Add(device);
            }
        }
    }

    private IEnumerator ResetPlayers()
    {
        ClearPlayers();
        yield return null;
        if (developerMode) yield break;

        rubberbandController.transform.position = startPoint.position;
        for (int i = 0; i < inputDevices.Count; i++)
        {
            PlayerInput playerInput = PlayerInput.Instantiate(playerPrefab, pairWithDevice: inputDevices[i]);
            players.Add(playerInput.gameObject);
            players[^1].transform.position = GetPlayerSpawnPosition(i);
            rubberbandController.AddPlayer(players[^1].GetComponent<Rigidbody>());
        }
    }
}
