using UnityEngine;
using System;
using System.IO.Ports;

/// <summary>
/// Helper class to poll the arduino controller
/// </summary>
public class ArduinoReceiver 
{
    private static readonly bool debugEnabled = true;

    // config data
    private readonly int center = 512;
    private readonly short mult = 64;
    private readonly SerialPort port;
    public readonly string ID1;
    public readonly string ID2;

    // controller output
    public bool Active { get; private set; } = false;
    public short XMovement1 { get; private set; }
    public short YMovement1 { get; private set; }
    public bool JumpHeld1 { get; private set; }
    public short XMovement2 { get; private set; }
    public short YMovement2 { get; private set; }
    public bool JumpHeld2 { get; private set; }
    
    // Initializes the port
    public ArduinoReceiver()
    {
        if (debugEnabled) Debug.Log("Searching serial ports...");
        string[] openPorts = SerialPort.GetPortNames();

        // specifically check ports COM1 - COM5
        foreach (string open in openPorts)
        {
            if (!open.Contains("COM")) continue;
            if (debugEnabled) Debug.Log("Checking port " + open);

            try
            {
                // start port
                port = new(open, 19200);
                port.Open();
                port.ReadTimeout = 10;
                if (debugEnabled) Debug.Log("Opened port " + open);

                if (port.BytesToRead > 0)
                {
                    // pair it up
                    string all = port.ReadExisting();
                    string[] ids = all.Split('\n');
                    ID1 = ids[0];
                    ID2 = ids[1];
                    if (debugEnabled) Debug.Log($"Controller IDS: {ID1} and {ID2}");

                    // tell the arduino to start schmovin
                    port.WriteLine(ID1.ToString());
                    port.WriteLine(ID2.ToString());
                }
                else
                {
                    if (debugEnabled) Debug.Log("No IDs on this port");
                    Close();
                    continue;
                }
                if (debugEnabled) Debug.Log("Successfully opened controller on port " + open);
                Active = true;
                break;
            }
            // it failed
            catch (Exception e)
            {
                if (debugEnabled)
                {
                    Debug.LogWarning($"Serial port {open} failed due to {e}");
                    Debug.LogWarning(e.StackTrace);
                }

                // cleanup cleanup everybody do your share
                if (port != null && port.IsOpen)
                {
                    if (debugEnabled) Debug.Log("Closing port " + open);
                    port.Close();
                    port.Dispose();
                }
            }
        }
    }

    // polls the serial port
    public void PollInput()
    {
        if (port.IsOpen)
        {
            try
            {
                string Arudine = port.ReadLine();
                //Debug.Log(Arudine);
                string[] ArduinoInputs = Arudine.Split(';');
                string X_Input = ArduinoInputs[0];
                string Y_Input = ArduinoInputs[1];
                string B_Input = ArduinoInputs[2];
                string ID = ArduinoInputs[3];
                if (debugEnabled) Debug.Log("X Input: " + X_Input + " ... Y Input: " + Y_Input + "... B Input: " + B_Input + " ... ID: " + ID);

                if (ID.Equals(ID1))
                {
                    XMovement1 = (short)((short.Parse(X_Input) - center) * mult);
                    YMovement1 = (short)((short.Parse(Y_Input) - center) * mult);
                    JumpHeld1 = short.Parse(B_Input) > 1;
                }
                else if (ID.Equals(ID2))
                {
                    XMovement2 = (short)((short.Parse(X_Input) - center) * mult);
                    YMovement2 = (short)((short.Parse(Y_Input) - center) * mult);
                    JumpHeld2 = short.Parse(B_Input) > 1;
                }
                else if (debugEnabled) Debug.Log("uhm. that's... not an arduino. not ***MY*** arduino.");
            }
            // the immense catch block count
            catch (TimeoutException)
            {
                if (debugEnabled) Debug.Log("No new data");
                // this case can do nothing cause the input values shouldnt change regardless
            }
        }
    }

    public void Close()
    {
        port.Close();
        port.Dispose();
    }
}
