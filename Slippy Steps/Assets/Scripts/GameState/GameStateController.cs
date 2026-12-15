using UnityEngine;
using TMPro;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using System.Collections;

[RequireComponent(typeof(StartState))]
[RequireComponent(typeof(PausedState))]
[RequireComponent(typeof(PlayingState))]
[RequireComponent(typeof(GameOverState))]
[RequireComponent(typeof(GameWinState))]
public class GameStateController : MonoBehaviour
{
    [SerializeField] private int timer;
    [SerializeField] private TextMeshProUGUI timerText;
    [SerializeField] private List<TextMeshProUGUI> additionalTimerTexts = new();
    [SerializeField] private RubberbandController rubberbandController;
    [SerializeField] private Transform startPoint;
    [SerializeField, Min(0f)] private float respawnOffsetRadius = 2f;
    [SerializeField] private List<GameObject> playerCharacterPrefabs = new();
    [SerializeField] private InputActionAsset inputActionAsset;
    [SerializeField] private int maxPlayers = 4;
    [SerializeField] private float steamDuplicateWindow = 0.05f;

    private const int CharacterCount = 4;
    private bool developerMode;
    private CameraPositioning cameraPositioning;
    private InputActionAsset runtimeInputActionAsset;
    private List<GameObject> players = new();
    private readonly List<InputDevice> joinedPlayers = new();
    private readonly Dictionary<InputDevice, GameObject> playerByDevice = new();
    private readonly HashSet<InputDevice> suppressedControllers = new();
    private float lastJoinedTime = 0;
    private InputDevice lastJoinedDevice = null;
    private Coroutine developerSpawnRoutine;
    private readonly HashSet<string> allowedSchemes = new() { "ArduinoDevice","ArduinoDevice1", "Gamepad", "Joystick", "Arduino", "Keyboard&Mouse" };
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
    public GameWinState gameWinState;
    public GameState currentState;

    private void Awake()
    {
        cameraPositioning = FindFirstObjectByType<CameraPositioning>();
        if (inputActionAsset == null)
        {
            Debug.LogError("GameStateController requires an input action asset.", this);
            return;
        }

        runtimeInputActionAsset = Instantiate(inputActionAsset);
    }

    private void OnDestroy()
    {
        if (runtimeInputActionAsset != null)
            Destroy(runtimeInputActionAsset);
    }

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
        gameWinState = GetComponent<GameWinState>();
        ChangeState(startState);
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (keyboard.f1Key.wasPressedThisFrame)
            ToggleDeveloperMode();

        if (developerMode)
        {
            if (keyboard.f2Key.wasPressedThisFrame)
                SpawnDeveloperPlayers(CharacterCount);
            else if (keyboard.f3Key.wasPressedThisFrame)
                SpawnDeveloperPlayers(1);
        }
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

    public bool AnyPlayerJumpHeld()
    {
        foreach (GameObject player in players)
        {
            if (player == null) continue;

            PlayerMovement movement = player.GetComponent<PlayerMovement>();
            if (movement != null && movement.JumpHeld)
                return true;
        }

        return false;
    }

    public void ResetGame()
    {
        ResetTimer();
        if (developerMode)
        {
            SpawnDeveloperPlayers(CharacterCount);
            return;
        }

        StartCoroutine(ResetPlayers());
    }

    public void RespawnPlayersWithPenalty(int penaltySeconds)
    {
        timer = Mathf.Max(0, timer - Mathf.Max(0, penaltySeconds));
        UpdateTimerDisplay();
        if (timer == 0)
        {
            ChangeState(gameOverState);
            return;
        }

        if (startPoint == null || rubberbandController == null)
        {
            Debug.LogError("Respawning requires a start point and rubberband controller.", this);
            return;
        }

        rubberbandController.ResetTether(startPoint.position);

        foreach (GameObject player in players)
        {
            if (player == null) continue;

            PlayerMovement movement = player.GetComponent<PlayerMovement>();
            if (movement == null)
            {
                Debug.LogError("A player cannot be respawned without a PlayerMovement component.", player);
                continue;
            }

            Vector2 offset = UnityEngine.Random.insideUnitCircle * respawnOffsetRadius;
            Vector3 position = startPoint.position + new Vector3(offset.x, 0f, offset.y);
            movement.RespawnAt(position, startPoint.rotation);
        }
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

        if (!HasAllCharacterPrefabs())
        {
            Debug.LogError("Spawning players requires four character prefabs.", this);
            yield break;
        }

        if (startPoint == null || rubberbandController == null)
        {
            Debug.LogError("Spawning players requires a start point and rubberband controller.", this);
            yield break;
        }

        rubberbandController.transform.position = startPoint.position;
        for (int i = 0; i < joinedPlayers.Count; i++)
        {
            InputDevice device = joinedPlayers[i];
            if (playerByDevice.TryGetValue(device, out GameObject existingPlayer) && existingPlayer != null)
                continue;

            SpawnJoinedPlayer(device, i);
        }
    }

    private bool HasAllCharacterPrefabs()
    {
        if (playerCharacterPrefabs == null || playerCharacterPrefabs.Count < CharacterCount)
            return false;

        for (int i = 0; i < CharacterCount; i++)
        {
            if (playerCharacterPrefabs[i] == null)
                return false;
        }

        return true;
    }

    private bool SpawnJoinedPlayer(InputDevice device, int index)
    {
        GameObject prefab = playerCharacterPrefabs[index];
        if (prefab.GetComponent<PlayerInput>() == null
            || prefab.GetComponent<PlayerMovement>() == null
            || prefab.GetComponent<Rigidbody>() == null)
        {
            Debug.LogError("Each character prefab must have PlayerInput, PlayerMovement, and Rigidbody components.", prefab);
            return false;
        }

        if (!TryGetMovementCamera(index, out Camera movementCamera))
            return false;

        PlayerInput playerInput = PlayerInput.Instantiate(prefab, pairWithDevice: device);
        if (playerInput == null)
        {
            Debug.LogError("Failed to spawn a player for the joined controller.", prefab);
            return false;
        }

        GameObject player = playerInput.gameObject;
        PlayerMovement movement = player.GetComponent<PlayerMovement>();
        Rigidbody playerRigidbody = player.GetComponent<Rigidbody>();
        if (movement == null || playerRigidbody == null)
        {
            Debug.LogError("A spawned character is missing PlayerMovement or Rigidbody.", player);
            Destroy(player);
            return false;
        }

        movement.SetMovementCamera(movementCamera);
        movement.InputDevice = device;
        player.transform.position = GetPlayerSpawnPosition(index);
        players.Add(player);
        playerByDevice[device] = player;
        rubberbandController.AddPlayer(playerRigidbody);
        return true;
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
            ? "Developer mode enabled. Press F2 to spawn four players or F3 to spawn one keyboard-controlled player."
            : "Developer mode disabled.");
    }

    private void SpawnDeveloperPlayers(int playerCount)
    {
        if (developerSpawnRoutine != null) return;
        if (!HasAllCharacterPrefabs() || startPoint == null || rubberbandController == null)
        {
            Debug.LogError("Developer player spawning requires four character prefabs, a start point, and a rubberband controller.", this);
            return;
        }

        developerSpawnRoutine = StartCoroutine(SpawnDeveloperPlayersRoutine(playerCount));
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
        playerByDevice.Clear();
    }

    private IEnumerator SpawnDeveloperPlayersRoutine(int playerCount)
    {
        ClearPlayers();
        yield return null;

        if (!developerMode)
        {
            developerSpawnRoutine = null;
            yield break;
        }

        rubberbandController.transform.position = startPoint.position;
        for (int i = 0; i < playerCount; i++)
        {
            if (!TryGetMovementCamera(i, out Camera movementCamera))
            {
                developerSpawnRoutine = null;
                yield break;
            }

            GameObject playerPrefab = playerCharacterPrefabs[i];
            GameObject player = Instantiate(playerPrefab);
            PlayerMovement movement = player.GetComponent<PlayerMovement>();
            Rigidbody playerRigidbody = player.GetComponent<Rigidbody>();
            if (movement == null || playerRigidbody == null)
            {
                Debug.LogError("Each character prefab must have PlayerMovement and Rigidbody components.", playerPrefab);
                Destroy(player);
                continue;
            }

            movement.SetMovementCamera(movementCamera);
            movement.EnableDeveloperKeyboardControl();
            player.transform.position = GetPlayerSpawnPosition(i);
            players.Add(player);
            rubberbandController.AddPlayer(playerRigidbody);
        }

        developerSpawnRoutine = null;
    }

    private bool TryGetMovementCamera(int playerIndex, out Camera movementCamera)
    {
        movementCamera = null;
        if (cameraPositioning == null)
        {
            Debug.LogError("Spawning players requires a CameraPositioning component.", this);
            return false;
        }

        movementCamera = cameraPositioning.GetMovementCamera(playerIndex);
        if (movementCamera == null)
        {
            Debug.LogError($"No movement camera is available for player {playerIndex + 1}.", this);
            return false;
        }

        return true;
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
        if (runtimeInputActionAsset == null) return;

        pauseActionRuntime = runtimeInputActionAsset.FindAction(pauseAction.action.name);
        restartActionRuntime = runtimeInputActionAsset.FindAction(restartAction.action.name);
        joinActionRuntime = runtimeInputActionAsset.FindAction(joinAction.action.name);

        pauseActionRuntime.performed += OnPausePerformed;
        pauseActionRuntime.Enable();
        restartActionRuntime.performed += OnRestartPerformed;
        restartActionRuntime.Enable();
        joinActionRuntime.performed += OnJoinPerformed;
        joinActionRuntime.Enable();
    }

    private void OnDisable()
    {
        if (runtimeInputActionAsset == null) return;

        pauseActionRuntime.Disable();
        restartActionRuntime.Disable();
        joinActionRuntime.Disable();

        joinActionRuntime.performed -= OnJoinPerformed;
        pauseActionRuntime.performed -= OnPausePerformed;
        restartActionRuntime.performed -= OnRestartPerformed;
    }

    private void OnJoinPerformed(InputAction.CallbackContext context)
    {
        Debug.Log($"Join performed by device: {context.control.device.name} (layout: {context.control.device.layout})");

        if (!HasAllCharacterPrefabs())
        {
            Debug.LogError("Joining players requires four character prefabs.", this);
            return;
        }

        if(!ValidJoin(context)) return;

        if (startPoint == null || rubberbandController == null)
        {
            Debug.LogError("Spawning players requires a start point and rubberband controller.", this);
            return;
        }

        InputDevice device = context.control.device;
        int playerIndex = joinedPlayers.Count;

        if (players.Count == 0)
            rubberbandController.transform.position = startPoint.position;

        if (SpawnJoinedPlayer(device, playerIndex))
            joinedPlayers.Add(device);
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
        if (developerMode
            || joinedPlayers.Count >= Mathf.Min(maxPlayers, CharacterCount)
            || context.control == null)
            return false;
        
        //find device and scheme
        InputDevice device = context.control.device;
        if(!TryGetControlScheme(context, out string scheme)) return false;
        
        //stop invalid or duplicate controllers
        if (string.IsNullOrEmpty(scheme) || !allowedSchemes.Contains(scheme))
        {
            Debug.LogWarning($"Join rejected for {device.name}: resolved scheme '{scheme}' is not in allowedSchemes.");
            return false;
        }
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
