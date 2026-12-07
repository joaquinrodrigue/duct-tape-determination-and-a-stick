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
    [SerializeField] private int maxPlayers = 4;
    [SerializeField] private float steamDuplicateWindow = 0.05f;

    private const int DeveloperPlayerCount = 4;
    private bool developerMode;
    private List<GameObject> players = new();
    private readonly HashSet<InputDevice> joinedPlayers = new();
    private readonly HashSet<InputDevice> suppressedControllers = new();
    private float lastJoinedTime = 0;
    private InputDevice lastJoinedDevice = null;
    private Coroutine developerSpawnRoutine;
    private readonly HashSet<string> allowedSchemes = new() { "Arduino", "Gamepad", "Joystick" };
    private readonly HashSet<string> steamInterfaceNames = new() { "XInput", "HID" };

    public InputActionReference pauseAction;
    public InputActionReference restartAction;
    public InputActionReference joinAction;
    public InputAction pauseActionRuntime;
    public InputAction restartActionRuntime;
    public InputAction joinActionRuntime;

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

        StartCoroutine(ResetPlayers());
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

    private IEnumerator ResetPlayers()
    {
        ClearPlayers();
        yield return null;
        if (developerMode) yield break;

        rubberbandController.transform.position = startPoint.position;
        foreach(InputDevice device in joinedPlayers)
        {
            PlayerInput playerInput = PlayerInput.Instantiate(playerPrefab, pairWithDevice: device);
            players.Add(playerInput.gameObject);
            players[^1].transform.position = GetPlayerSpawnPosition(players.Count - 1);
            rubberbandController.AddPlayer(players[^1].GetComponent<Rigidbody>());
        }
    }


    //dev mode i guess
    private void ToggleDeveloperMode()
    {
        developerMode = !developerMode;
        CancelDeveloperSpawn();
        ClearPlayers();

        if (!developerMode)
        {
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


    //input controll
    private void OnEnable()
    {
        pauseActionRuntime = inputActionAsset.FindAction(pauseAction.action.name);
        restartActionRuntime = inputActionAsset.FindAction(restartAction.action.name);
        joinActionRuntime = inputActionAsset.FindAction(joinAction.action.name);

        pauseActionRuntime.performed += OnPausePerformed;
        pauseActionRuntime.Enable();
        restartActionRuntime.performed += OnRestartPerformed;
        restartActionRuntime.Enable();
        joinActionRuntime.performed += OnJoinPerformed;
        joinActionRuntime.Enable();
    }

    private void OnDisable()
    {
        pauseActionRuntime = inputActionAsset.FindAction(pauseAction.action.name);
        restartActionRuntime = inputActionAsset.FindAction(restartAction.action.name);
        joinActionRuntime = inputActionAsset.FindAction(joinAction.action.name);

        pauseActionRuntime.Disable();
        restartActionRuntime.Disable();
        joinActionRuntime.Disable();

        joinActionRuntime.performed -= OnJoinPerformed;
        pauseActionRuntime.performed -= OnPausePerformed;
        restartActionRuntime.performed -= OnRestartPerformed;
    }

    private void OnJoinPerformed(InputAction.CallbackContext context)
    {
        
        if(!ValidJoin(context)) return;

        InputDevice device = context.control.device;

        joinedPlayers.Add(device);

        StartCoroutine(ResetPlayers());
    }

    private void OnPausePerformed(InputAction.CallbackContext context)
    {
        Debug.Log("Pause pressed!");
    }

    private void OnRestartPerformed(InputAction.CallbackContext context)
    {
        Debug.Log("Restart pressed!");
    }


    //join system
    private bool ValidJoin(InputAction.CallbackContext context)
    {
        //state blocking
        if(developerMode || players.Count >= maxPlayers || context.control == null) return false;
        
        //find device and scheme
        InputDevice device = context.control.device;
        if(!TryGetControlScheme(context, out string scheme)) return false;
        
        //stop invalid or duplicate controllers
        if(string.IsNullOrEmpty(scheme) || !allowedSchemes.Contains(scheme)) return false;
        if(joinedPlayers.Contains(device) || suppressedControllers.Contains(device)) return false;
        if(lastJoinedDevice != null 
            && (Time.unscaledTime - lastJoinedTime) <= steamDuplicateWindow 
            && steamInterfaceNames.Contains(device.description.interfaceName)
            && steamInterfaceNames.Contains(lastJoinedDevice.description.interfaceName)
            && !device.description.interfaceName.Equals(lastJoinedDevice.description.interfaceName)) {
                Debug.Log("Duplicate Steam controller detected.");
                suppressedControllers.Add(device);
                return false;
            }

        lastJoinedDevice = device;
        lastJoinedTime = Time.unscaledTime;
 
        return true;
    }

    private bool TryGetControlScheme(InputAction.CallbackContext context, out string scheme)
    {
        scheme = null;
        if(context.control == null || inputActionAsset == null) return false;

        InputDevice device = context.control.device;
        if(device == null) return false;

        foreach(InputControlScheme controlScheme in inputActionAsset.controlSchemes)
        {
            if(controlScheme.SupportsDevice(device))
            {
                scheme = controlScheme.name?.Trim();
                if (!string.IsNullOrEmpty(scheme)) return true;
            }
        }

        InputAction action = context.action;
        if(action != null)
        {
            foreach(InputBinding binding in action.bindings)
            {
                if(string.IsNullOrEmpty(binding.groups) || string.IsNullOrEmpty(binding.path)) continue;
                if(InputControlPath.Matches(binding.path, context.control))
                {
                    string[] groups = binding.groups.Split(';');
                    foreach(string group in groups)
                    {
                        string candidate = group?.Trim();
                        if (!string.IsNullOrEmpty(candidate)) 
                        {
                            scheme = candidate;
                            return true;
                        }
                    }
                }
            }
        }

        if (device is Gamepad)
        {
            scheme = "Gamepad";
            return true;
        }

        if (device is Joystick)
        {
            scheme = "Joystick";
            return true;
        }

        if (device.layout == "ArduinoDevice")
        {
            scheme = "Arduino";
            return true;
        }

    return false;
    }
}
