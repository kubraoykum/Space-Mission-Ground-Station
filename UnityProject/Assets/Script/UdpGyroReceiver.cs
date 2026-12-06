using UnityEngine;
using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

public class UdpGyroReceiver : MonoBehaviour
{
    public int port = 5005;
    public SatelliteRotation3D satelliteRotation;

    private UdpClient udpClient;
    private Thread receiveThread;

    private bool isRunning;
    private bool hasNewData;

    private float latestPitch;
    private float latestRoll;
    private float latestYaw;

    private readonly object dataLock = new object();

    private void Start()
    {
        if (LunaMissionReplay.Attach())
        {
            enabled = false;
            return;
        }

        Application.runInBackground = true;

        try
        {
            udpClient = new UdpClient(port);

            isRunning = true;

            receiveThread = new Thread(ReceiveData);
            receiveThread.IsBackground = true;
            receiveThread.Start();

            Debug.Log("UDP ba�lant�s� dinleniyor. Port: " + port);
        }
        catch (Exception error)
        {
            Debug.LogError("UDP ba�lat�lamad�: " + error.Message);
        }
    }

    private void ReceiveData()
    {
        IPEndPoint remoteEndPoint = new IPEndPoint(IPAddress.Any, 0);

        while (isRunning)
        {
            try
            {
                byte[] receivedBytes = udpClient.Receive(ref remoteEndPoint);
                string data = Encoding.UTF8.GetString(receivedBytes).Trim();

                // Windows Forms verisi: pitch,roll,yaw
                string[] values = data.Split(',');

                if (values.Length < 3)
                    continue;

                bool pitchOk = float.TryParse(
                    values[0],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out float pitch);

                bool rollOk = float.TryParse(
                    values[1],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out float roll);

                bool yawOk = float.TryParse(
                    values[2],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out float yaw);

                if (pitchOk && rollOk && yawOk)
                {
                    lock (dataLock)
                    {
                        latestPitch = pitch;
                        latestRoll = roll;
                        latestYaw = yaw;
                        hasNewData = true;
                    }
                }
            }
            catch (SocketException)
            {
                // Uygulama kapan�rken UDP soketi kapat�ld��� i�in olu�abilir.
                if (isRunning)
                    Debug.LogError("UDP soket ba�lant�s� kesildi.");
            }
            catch (Exception error)
            {
                if (isRunning)
                    Debug.LogError("UDP veri okuma hatas�: " + error.Message);
            }
        }
    }

    private void Update()
    {
        if (!hasNewData || satelliteRotation == null)
            return;

        float pitch;
        float roll;
        float yaw;

        lock (dataLock)
        {
            pitch = latestPitch;
            roll = latestRoll;
            yaw = latestYaw;
            hasNewData = false;
        }

        satelliteRotation.pitch = pitch;
        satelliteRotation.roll = roll;
        satelliteRotation.yaw = yaw;
    }

    private void OnApplicationQuit()
    {
        isRunning = false;

        udpClient?.Close();

        if (receiveThread != null && receiveThread.IsAlive)
            receiveThread.Join(500);
    }
}
