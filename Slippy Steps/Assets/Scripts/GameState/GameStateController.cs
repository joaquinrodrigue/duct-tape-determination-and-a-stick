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
    [SerializeField] private RubberbandController rubberbandController;
    [SerializeField] private Transform startPoint;
    [SerializeField] private GameObject playerPrefab;
    [SerializeField] private InputActionAsset inputActionAsset;

    private const int DeveloperPlayerCount = 4;
    private bool isPaused;
    private bool developerMode;
    private List<GameObject> players = new();
    private List<InputDevice> inputDevices = new();
    private Coroutine developerSpawnRoutine;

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
        string time = string.Format("{0:D2}:{1:D2}", timer / 60, timer % 60);
        timerText.text = time;
        timer--;
    }

    public void PauseGame()
    {
        isPaused = true;
        Time.timeScale = 0f;
    }

    public void ResumeGame()
    {
        isPaused = false;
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
        return startPoint.position
            + 3 * Mathf.Sin(index * Mathf.PI / 2) * Vector3.right
            + 3 * Mathf.Cos(index * Mathf.PI / 2) * Vector3.forward;
    }
    
    private void ResetTimer()
    {
        CancelInvoke(nameof(UpdateTimer));
        timer = 450;
    }

    private void ResetInputDevices()
    {
        inputDevices.Clear();
        foreach (var device in InputSystem.devices)
        {
            if(device is Gamepad || device is ArduinoControlDevice)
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
