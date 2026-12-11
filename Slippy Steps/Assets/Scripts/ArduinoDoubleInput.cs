using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;

// my magnum opus of Unity spaghetti
/// <summary>
/// Arduino's  memory structure layout
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 8)]
public struct ArduinoInputState : IInputStateTypeInfo
{
    public FourCC format { get => new('A', 'R', 'D', 'O'); }

    [InputControl(name = "xAxis", layout = "Axis", format = "SHRT", offset = 0)]
    [FieldOffset(0)]
    public short xAxis;

    [InputControl(name = "yAxis", layout = "Axis", format = "SHRT", offset = 2)]
    [FieldOffset(2)]
    public short yAxis;

    [InputControl(name = "button", layout = "Button", bit = 0, format = "BIT", offset = 4)]
    [FieldOffset(4)]
    public byte button;
}

// todo: just move update to here?
[InputControlLayout(stateType = typeof(ArduinoInputState))]
public class ArduinoDevice : InputDevice, IInputUpdateCallbackReceiver
{
    private readonly static bool debugEnabled = false;

    public AxisControl xAxis { get; private set; }
    public AxisControl yAxis { get; private set; }
    public ButtonControl button { get; private set; }

    public ArduinoReceiver API { get; set; }
    public bool Flip { get; set; }

    protected override void FinishSetup()
    {
        base.FinishSetup();
        xAxis = GetChildControl<AxisControl>("xAxis");
        yAxis = GetChildControl<AxisControl>("yAxis");
        button = GetChildControl<ButtonControl>("button");
    }

    public void OnUpdate()
    {
        if (API == null)
        {
            if (debugEnabled) Debug.Log("No API given to controller!");
            return;
        }
        if (!API.Active) return;

        try
        {
            ArduinoInputState state = new();
            API.PollInput();
            state.xAxis = Flip ? API.XMovement1 : API.XMovement2;
            state.yAxis = Flip ? API.YMovement1 : API.YMovement2;
            state.button = (byte)((Flip ? API.JumpHeld1 : API.JumpHeld2) ? 1 : 0);

            if (state.button != 0 || state.xAxis != 0 || state.yAxis != 0)
            {
                Debug.Log($"[{name}] Queuing x={state.xAxis}, y={state.yAxis}, btn={state.button} | " +
                        $"added={added}, enabled={enabled}, structBytes={Marshal.SizeOf<ArduinoInputState>()}");
            }
            InputSystem.QueueStateEvent(this, state);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Error {e} happened, check controller!");
        }
    }
}

/// <summary>
/// Arduino input device combo blaster
/// </summary>
public class ArduinoControlDevice : IDisposable
{
    private static readonly bool debugEnabled = false;

    // devices
    private ArduinoDevice leftController;
    private ArduinoDevice rightController;

    // arduino config
    private ArduinoReceiver api;

    // unity config
    private readonly static string InterfaceName = "ArduinoDevice";
    private readonly static string ProductName = "ArduinoInputDevice";

    /// <summary>
    /// Initializes the two input devices
    /// </summary>
    public ArduinoControlDevice(ArduinoReceiver api)
    {
        Initialize(api);
    }

    public void Initialize(ArduinoReceiver api) 
    {
#if UNITY_EDITOR || UNITY_STANDALONE
        // register the layouts
        // ---------- NEW GAME BREAKING UNITY BUG ----------
        // IF YOU REGISTER THE SAME INPUTLAYOUT MORE THAN ONCE,
        // ALL EXISTING DEVICES USING THAT LAYOUT GET CORRUPTED
        // THIS TOOK A TOTAL OF LIKE 8 HOURS OVER A WEEK TO FIND
        // IF I HAD A NICKEL FOR EVERY TIME A UNITY BUG BROKE A
        // GAME I WAS WORKING ON, I'D HAVE 4 NICKELS NOW
        if (!InputSystem.ListLayouts().Contains("ArduinoDevice"))
        {
            if (debugEnabled) Debug.Log("Registering layouts...");
            InputSystem.RegisterLayout<ArduinoDevice>(
                InterfaceName,
                matches: new InputDeviceMatcher()
                    .WithInterface(InterfaceName)
                    .WithProduct(ProductName)
            );
        }

        // make sure we arent duping the controller + create
        // if api hasnt been made yet, always assume false
        bool exists = api != null ? InputSystem.devices.Any(d =>
            (d.description.interfaceName.Equals(InterfaceName)
            && d.description.serial.Equals(api.ID1))
            || (d.description.interfaceName.Equals(InterfaceName)
            && d.description.serial.Equals(api.ID2))) : false;
        if (!exists)
        {
            if (debugEnabled) Debug.Log("Building controllers...");
            // we still run through the receiver object
            try
            {
                if (api == null || !api.Active)
                {
                    if (debugEnabled) Debug.Log("No existing API connection, making a new one");
                    api = new ArduinoReceiver();
                }
                else if (debugEnabled) Debug.Log($"API connection: {api}");
                this.api = api;
                if (!api.Active)
                {
                    if (debugEnabled) Debug.Log("API failed to start, cancelled controller build");
                    return; // makes sure we don't continue if it failed
                }
            }
            catch
            {
                if (debugEnabled) Debug.Log("Attempted to build an Arduino controller; error happened");
                return;
            }

            leftController = InputSystem.AddDevice(new InputDeviceDescription
            {
                interfaceName = InterfaceName,
                product = ProductName,
                serial = api.ID1
            }) as ArduinoDevice;
            rightController = InputSystem.AddDevice(new InputDeviceDescription
            {
                interfaceName = InterfaceName,
                product = ProductName,
                serial = api.ID2
            }) as ArduinoDevice;
        }
        // experimental obtain the existing devices using those IDs
        else
        {
            leftController = InputSystem.devices.Single(d =>
                d.description.interfaceName.Equals(InterfaceName)
                && d.description.serial.Equals(api.ID1)) as ArduinoDevice;
            rightController = InputSystem.devices.Single(d =>
                d.description.interfaceName.Equals(InterfaceName)
                && d.description.serial.Equals(api.ID2)) as ArduinoDevice;
            if (debugEnabled) Debug.Log($"Existing controllers ID {api.ID1} and {api.ID2} found");
        }

        // small config
        leftController.API = api;
        leftController.Flip = false;
        rightController.API = api;
        rightController.Flip = true;

        if (debugEnabled)
        {
            Debug.Log($"Controller 1: ID: {api.ID1}");
            Debug.Log($"Controller 2: ID: {api.ID2}");
        }

        InputSystem.onDeviceChange += OnDeviceChange;
        Application.quitting += Dispose;
#endif

#if UNITY_EDITOR
        EditorApplication.playModeStateChanged += CheckDispose;
#endif
    }

    /// <summary>
    /// Listener to check if an ArduinoDevice we own has changed
    /// </summary>
    /// <param name="device">The InputDevice that changed</param>
    /// <param name="change">The change affecting the device</param>
    public void OnDeviceChange(InputDevice device, InputDeviceChange change)
    {
        // only doing something if the device is one of our own
        if (!device.Equals(leftController) && !device.Equals(rightController)) return;

        if (change == InputDeviceChange.Removed)
        {
            Debug.LogWarning("ArduinoDevice removed but its controller is still active!");
            return;
        }
        // otherwise just re add thingss
        leftController.API = api;
        leftController.Flip = false;
        rightController.API = api;
        rightController.Flip = true;
    }

#if UNITY_EDITOR
    public void CheckDispose(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode)
        {
            Dispose();
        }
    }
    #endif

    /// <summary>
    /// Disposes of the two controllers
    /// </summary>
    public void Dispose()
    {
        if (leftController != null) InputSystem.RemoveDevice(leftController);
        if (rightController != null) InputSystem.RemoveDevice(rightController);
        InputSystem.onDeviceChange -= OnDeviceChange;
        if (api != null) api.Close();
    }

    public ArduinoReceiver GetAPI()
    {
        return api;
    }
}

/// <summary>
/// Loads new controller instances
/// </summary>
#if UNITY_EDITOR
[InitializeOnLoad]
#endif
public static class ControllerLoader
{
    // I think I need to explain this since it keeps getting deleted:
    // the reason there are two control devices here is because we
    // need 4 players, and each controller handles 2. I make two
    // controller objects here because otherwise you can't have 4
    // players on the Arduino controllers. Please stop deleting two
    private static ArduinoControlDevice one;
    private static ArduinoControlDevice two;
    private static ArduinoReceiver oneAPI;
    private static ArduinoReceiver twoAPI;
    private static bool listeningForDeviceChanges;
    private static bool initialized;

    static ControllerLoader()
    {
        StartItUp();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void StartItUp()
    {
        BuildControllers();
    }

#if UNITY_EDITOR
    [MenuItem("Reset Arduino Controllers", menuItem = "Arduino/Reset Arduino Controllers")]
    #endif
    static void ResetControllers()
    {
        if (one != null) one.Dispose();
        if (two != null) two.Dispose();
        one = null;
        two = null;
        oneAPI = null;
        twoAPI = null;
    }
    #if UNITY_EDITOR
    [MenuItem("Build Arduino Controllers", menuItem = "Arduino/Build Arduino Controllers")]
    #endif
    static void BuildControllers()
    {
        if (one == null) one = new ArduinoControlDevice(oneAPI);
        if (two == null) two = new ArduinoControlDevice(twoAPI);
        oneAPI = one.GetAPI();
        twoAPI = two.GetAPI();
    }
}
