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
public class ArduinoDevice : InputDevice 
{
    public AxisControl xAxis { get; private set; }
    public AxisControl yAxis { get; private set; }
    public ButtonControl button { get; private set; }

    protected override void FinishSetup()
    {
        base.FinishSetup();
        xAxis = GetChildControl<AxisControl>("xAxis");
        yAxis = GetChildControl<AxisControl>("yAxis");
        button = GetChildControl<ButtonControl>("button");
    }
}

/// <summary>
/// Arduino input device combo blaster
/// </summary>
public class ArduinoControlDevice : IInputUpdateCallbackReceiver, IDisposable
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
    public ArduinoControlDevice()
    {
        Initialize();
    }

    public void Initialize() 
    { 
#if UNITY_EDITOR || UNITY_STANDALONE

        if (debugEnabled) Debug.Log("Registering layouts...");
        // register the layouts
        InputSystem.RegisterLayout<ArduinoDevice>(
            matches: new InputDeviceMatcher()
                .WithInterface(InterfaceName)
                .WithProduct(ProductName)
        );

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

        // make sure input system calls the callback
        InputSystem.onBeforeUpdate += OnUpdate;
        Application.quitting += Dispose;
#endif
    }

    /// <summary>
    /// Updates to poll device input
    /// </summary>
    public void OnUpdate()
    {
        if (!api.Active) return;
        if (debugEnabled) Debug.Log("poll event");
        try
        {
            ArduinoInputState stateA = new();
            ArduinoInputState stateB = new();

            api.PollInput();
            stateA.xAxis = api.XMovement1;
            stateB.xAxis = api.XMovement2;
            stateA.yAxis = api.YMovement1;
            stateB.yAxis = api.YMovement2;
            stateA.button = (byte)(api.JumpHeld1 ? 1 : 0);
            stateB.button = (byte)(api.JumpHeld2 ? 1 : 0);
            if (debugEnabled)
            {
                Debug.Log(stateA);
                Debug.Log(stateB);
                Debug.Log(leftController);
                Debug.Log(rightController);
            }

            InputSystem.QueueStateEvent(leftController, stateA);
            InputSystem.QueueStateEvent(rightController, stateB);
        }
        catch (IOException)
        {
            Debug.Log($"IOException caught, cancelling controller");
            Dispose();
        }
        catch (Exception e)
        {
            Debug.LogError($"Error happened: {e}");
        }
    }

    /// <summary>
    /// Disposes of the two controllers
    /// </summary>
    public void Dispose()
    {
        InputSystem.onBeforeUpdate -= OnUpdate;
        if (!api.Active) return;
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
