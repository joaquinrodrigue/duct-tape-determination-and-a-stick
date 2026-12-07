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
[StructLayout(LayoutKind.Explicit, Size = 5)]
public struct ArduinoInputState : IInputStateTypeInfo
{
    public FourCC format { get => new('A', 'R', 'D', 'O'); }

    [InputControl(name = "xAxis", layout = "Axis")]
    [FieldOffset(0)]
    public short xAxis;

    [InputControl(name = "yAxis", layout = "Axis")]
    [FieldOffset(2)]
    public short yAxis;

    [InputControl(name = "button", layout = "Button", bit = 0)]
    [FieldOffset(4)]
    public byte button;
}

// todo: just move update to here?
[InputControlLayout(stateType = typeof(ArduinoInputState))]
public class ArduinoDevice : InputDevice, IInputUpdateCallbackReceiver
{
    private readonly static bool debugEnabled = true;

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
    private static readonly bool debugEnabled = true;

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
    public ArduinoControlDevice()
    {
        Initialize();
    }

    public void Initialize() 
    {
#if UNITY_EDITOR || UNITY_STANDALONE
        if (debugEnabled) Debug.Log("Registering layouts...");
        // register the layouts
        // ---------- NEW GAME BREAKING UNITY BUG ----------
        // IF YOU REGISTER THE SAME INPUTLAYOUT MORE THAN ONCE,
        // ALL EXISTING DEVICES USING THAT LAYOUT GET CORRUPTED
        // THIS TOOK A TOTAL OF LIKE 8 HOURS OVER A WEEK TO FIND
        // IF I HAD A NICKEL FOR EVERY TIME A UNITY BUG BROKE A
        // GAME I WAS WORKING ON, I'D HAVE 4 NICKELS NOW
        if (!InputSystem.ListLayouts().Contains("ArduinoDevice"))
        {
            InputSystem.RegisterLayout<ArduinoDevice>(
                InterfaceName,
                matches: new InputDeviceMatcher()
                    .WithInterface(InterfaceName)
                    .WithProduct(ProductName)
            );
        }

        // we still run through the receiver object
        try
        {
            if (api == null) api = new ArduinoReceiver();
            if (!api.Active) return; // makes sure we don't continue if it failed
        }
        catch
        {
            if (debugEnabled) Debug.Log("Attempted to build an Arduino controller; no controller found");
            return;
        }

        // make sure we arent duping the controller + create
        bool exists = InputSystem.devices.Any(d =>
            (d.description.interfaceName.Equals(InterfaceName)
            && d.description.serial.Equals(api.ID1))
            || (d.description.interfaceName.Equals(InterfaceName)
            && d.description.serial.Equals(api.ID2)));
        if (!exists)
        {
            if (debugEnabled) Debug.Log("Building controllers...");
            leftController = InputSystem.AddDevice(new InputDeviceDescription {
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
            if (debugEnabled) Debug.Log($"Existing controllers ID {api.ID1} and {api.ID2} found");
            leftController = InputSystem.devices.Single(d =>
                d.description.interfaceName.Equals(InterfaceName)
                && d.description.serial.Equals(api.ID1)) as ArduinoDevice;
            rightController = InputSystem.devices.Single(d =>
                d.description.interfaceName.Equals(InterfaceName)
                && d.description.serial.Equals(api.ID2)) as ArduinoDevice;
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

    /// <summary>
    /// Disposes of the two controllers
    /// </summary>
    public void Dispose()
    {
        if (!api.Active) return;
        InputSystem.onDeviceChange -= OnDeviceChange;
        InputSystem.RemoveDevice(leftController);
        InputSystem.RemoveDevice(rightController);
        api.Close();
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
    private static bool listeningForDeviceChanges;
    private static bool initialized;

    static ControllerLoader()
    {
        StartItUp();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
    private static void StartItUp()
    {
        BuildControllers();
    }

    [MenuItem("Reset Arduino Controllers", menuItem = "Arduino/Reset Arduino Controllers")]
    static void ResetControllers()
    {
        if (one != null) one.Dispose();
        if (two != null) two.Dispose();
        one = null;
        two = null;
    }

    [MenuItem("Build Arduino Controllers", menuItem = "Arduino/Build Arduino Controllers")]
    static void BuildControllers()
    {
        if (one == null) one = new ArduinoControlDevice();
        if (two == null) two = new ArduinoControlDevice();
    }
}
