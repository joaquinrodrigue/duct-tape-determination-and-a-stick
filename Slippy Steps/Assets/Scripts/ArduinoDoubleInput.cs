using System;
using System.IO.Ports;
using System.Linq;
using System.Runtime.CompilerServices;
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
/// Arduino's left side memory structure layout
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 5)]
public struct ArduinoSideAState : IInputStateTypeInfo
{
    public FourCC format { get => new('A', 'R', 'D', '1'); }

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

/// <summary>
/// Arduino's right side memory structure layout
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 5)]
public struct ArduinoSideBState : IInputStateTypeInfo
{
    public FourCC format { get => new('A', 'R', 'D', '2'); }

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

[InputControlLayout(stateType = typeof(ArduinoSideAState))]
public class ArduinoSideADevice : InputDevice 
{
    public AxisControl xAxis { get; private set; }
    public AxisControl yAxis { get; private set; }
    public ButtonControl button { get; private set; }

    

    private void Initialize()
    {

    }
}
[InputControlLayout(stateType = typeof(ArduinoSideBState))]
public class ArduinoSideBDevice : InputDevice 
{
    public AxisControl xAxis { get; private set; }
    public AxisControl yAxis { get; private set; }
    public ButtonControl button { get; private set; }
}

/// <summary>
/// Arduino input device combo blaster
/// </summary>
public class ArduinoControlDevice : IInputUpdateCallbackReceiver, IDisposable
{
    private static readonly bool debugEnabled = true;

    // devices
    private ArduinoSideADevice leftController;
    private ArduinoSideBDevice rightController;

    // arduino config
    private ArduinoReceiver api;

    // unity config
    private readonly static string InterfaceLeftName = "ArduinoSideADevice";
    private readonly static string InterfaceRightName = "ArduinoSideBDevice";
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
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        // we still run through the receiver object 
        try
        {
            if (api == null) api = new ArduinoReceiver();
        }
        catch
        {
            if (debugEnabled) Debug.Log("Attempted to build an Arduino controller; no controller found");
            return;
        }

        if (debugEnabled) Debug.Log("Registering layouts...");
        // register the two layouts
        InputSystem.RegisterLayout<ArduinoSideADevice>(
            matches: new InputDeviceMatcher()
                .WithInterface(InterfaceLeftName)
                .WithProduct(ProductName)
        );
        InputSystem.RegisterLayout<ArduinoSideBDevice>(
            matches: new InputDeviceMatcher()
                .WithInterface(InterfaceRightName)
                .WithProduct(ProductName)
        );

        // make sure we arent duping the controller + create
        bool exists = InputSystem.devices.Any(d =>
            (d.description.interfaceName.Equals(InterfaceLeftName)
            && d.description.serial.Equals(api.ID1))
            || (d.description.interfaceName.Equals(InterfaceRightName)
            && d.description.serial.Equals(api.ID2)));
        if (!exists)
        {
            if (debugEnabled) Debug.Log("Building controllers...");
            leftController = InputSystem.AddDevice(new InputDeviceDescription {
                interfaceName = InterfaceLeftName,
                product = ProductName,
                serial = api.ID1
            }) as ArduinoSideADevice;
            rightController = InputSystem.AddDevice(new InputDeviceDescription
            {
                interfaceName = InterfaceRightName,
                product = ProductName,
                serial = api.ID2
            }) as ArduinoSideBDevice;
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
        if (debugEnabled) Debug.Log("poll event");
        try
        {
            ArduinoSideAState stateA = new();
            ArduinoSideBState stateB = new();

            api.PollInput();
            stateA.xAxis = api.XMovement1;
            stateB.xAxis = api.XMovement2;
            stateA.yAxis = api.YMovement1;
            stateB.yAxis = api.YMovement2;
            stateA.button = (byte)(api.JumpHeld1 ? 1 : 0);
            stateB.button = (byte)(api.JumpHeld2 ? 1 : 0);

            InputSystem.QueueStateEvent(leftController, stateA);
            InputSystem.QueueStateEvent(rightController, stateB);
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
    private static bool listeningForDeviceChanges;
    private static bool initialized;

    static ControllerLoader()
    {
        StartItUp();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
    private static void StartItUp()
    {
        if (listeningForDeviceChanges || initialized) return;
        InputSystem.onDeviceChange += RecheckForControllers;
        listeningForDeviceChanges = true;
    }

    private static void RecheckForControllers(InputDevice _, InputDeviceChange change)
    {
        if (initialized) return;

        initialized = true;
        listeningForDeviceChanges = false;
        InputSystem.onDeviceChange -= RecheckForControllers;
        one = new ArduinoControlDevice();
    }
}
