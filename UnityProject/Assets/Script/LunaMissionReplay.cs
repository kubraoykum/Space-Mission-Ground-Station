using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

public sealed class LunaMissionReplay : MonoBehaviour
{
    private struct Frame
    {
        public double Time;
        public double Altitude;
        public Quaternion Attitude;
    }

    private readonly List<Frame> frames = new List<Frame>();
    private SatelliteRotation3D satellite;
    private int index;
    private double cursor;
    private double low;
    private double high;
    private bool playing = true;
    private string status = "";
    private string mission = "";
    private string livePath;
    private string lastLiveLine;
    private float nextRead;
    private double liveTime;
    private double liveAltitude;
    private GUIStyle heading;
    private GUIStyle detail;

    public static bool Attach()
    {
        var args = Environment.GetCommandLineArgs();
        int liveFlag = Array.IndexOf(args, "-lunaLive");
        int flag = Array.IndexOf(args, "-lunaReplay");
        bool live = liveFlag >= 0 && liveFlag + 1 < args.Length;
        if (!live && (flag < 0 || flag + 1 >= args.Length)) return false;
        var player = new GameObject("Luna Mission Replay").AddComponent<LunaMissionReplay>();
        if (live) player.OpenLive(args[liveFlag + 1]);
        else player.Open(args[flag + 1]);
        return true;
    }

    private void OpenLive(string path)
    {
        Application.runInBackground = true;
        satellite = FindObjectOfType<SatelliteRotation3D>();
        if (satellite == null)
        {
            status = "Unity sahnesinde uydu modeli bulunamadı.";
            return;
        }
        satellite.enabled = false;
        livePath = path;
        status = "Telemetri bekleniyor";
        try
        {
            File.WriteAllText(path + ".ready", "");
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            status = "Luna telemetri bağlantısı açılamadı.";
            Debug.LogError(error.Message);
        }
    }

    private void ReadLive()
    {
        if (Time.unscaledTime < nextRead) return;
        nextRead = Time.unscaledTime + 0.065f;
        try
        {
            if (!File.Exists(livePath)) return;
            string line = File.ReadAllText(livePath);
            if (line.Length == 0)
            {
                if (lastLiveLine != null) satellite.transform.rotation = Quaternion.identity;
                lastLiveLine = null;
                return;
            }
            if (line == lastLiveLine) return;
            var fields = line.Split(',');
            if (fields.Length != 5) return;
            double time = Parse(fields[0]);
            double altitude = Parse(fields[1]);
            double pitch = Parse(fields[2]);
            double roll = Parse(fields[3]);
            double yaw = Parse(fields[4]);
            bool firstFrame = lastLiveLine == null;
            lastLiveLine = line;
            liveTime = time;
            liveAltitude = altitude;
            satellite.transform.rotation = Quaternion.Euler((float)(pitch % 360), (float)(yaw % 360), (float)(-roll % 360));
            if (firstFrame) Debug.Log("Luna twin synchronized with console");
        }
        catch (Exception error) when (error is IOException || error is InvalidDataException || error is UnauthorizedAccessException)
        {
            // The console may be replacing an in-flight frame. Read again on the next tick.
        }
    }

    private void Open(string path)
    {
        satellite = FindObjectOfType<SatelliteRotation3D>();
        if (satellite == null)
        {
            status = "Unity sahnesinde uydu modeli bulunamadı.";
            return;
        }
        satellite.enabled = false;
        Application.runInBackground = true;
        mission = Path.GetFileNameWithoutExtension(path);
        try
        {
            using (var reader = new StreamReader(path))
            {
                if (reader.ReadLine() != "time_s,altitude_m,pitch_deg,roll_deg,yaw_deg")
                    throw new InvalidDataException("Görev kaydının başlığı geçersiz.");
                low = double.PositiveInfinity;
                high = double.NegativeInfinity;
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var fields = line.Split(',');
                    if (fields.Length != 5) throw new InvalidDataException("Görev kaydında eksik alan var.");
                    var time = Parse(fields[0]);
                    var altitude = Parse(fields[1]);
                    var pitch = Parse(fields[2]);
                    var roll = Parse(fields[3]);
                    var yaw = Parse(fields[4]);
                    if (frames.Count > 0 && time < frames[frames.Count - 1].Time)
                        throw new InvalidDataException("Görev zamanı geriye gidiyor.");
                    frames.Add(new Frame
                    {
                        Time = time, Altitude = altitude,
                        Attitude = Quaternion.Euler((float)(pitch % 360), (float)(yaw % 360), (float)(-roll % 360))
                    });
                    low = Math.Min(low, altitude);
                    high = Math.Max(high, altitude);
                }
            }
            if (frames.Count == 0) throw new InvalidDataException("Görev kaydında ölçüm bulunamadı.");
            Seek(frames[0].Time);
            Debug.Log("Luna replay loaded: " + frames.Count + " frames");
        }
        catch (Exception error) when (error is IOException || error is InvalidDataException || error is UnauthorizedAccessException)
        {
            frames.Clear();
            status = error.Message;
            Debug.LogError("Luna replay: " + status);
        }
    }

    private static double Parse(string value)
    {
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            || double.IsNaN(number) || double.IsInfinity(number) || Math.Abs(number) > 1e12)
            throw new InvalidDataException("Görev kaydında geçersiz bir ölçüm var.");
        return number;
    }

    private void Update()
    {
        if (livePath != null)
        {
            ReadLive();
            return;
        }
        if (!playing || frames.Count == 0) return;
        double end = frames[frames.Count - 1].Time;
        Seek(Math.Min(end, cursor + Time.unscaledDeltaTime));
        if (cursor >= end) playing = false;
    }

    private void Seek(double time)
    {
        cursor = time;
        if (time < frames[index].Time) index = 0;
        while (index + 1 < frames.Count && frames[index + 1].Time <= time) index++;

        var current = frames[index];
        var next = frames[Math.Min(index + 1, frames.Count - 1)];
        double fraction = next.Time > current.Time ? (cursor - current.Time) / (next.Time - current.Time) : 0;
        satellite.transform.rotation = Quaternion.Slerp(current.Attitude, next.Attitude, (float)fraction);
    }

    private void OnGUI()
    {
        if (heading == null)
        {
            heading = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold };
            detail = new GUIStyle(GUI.skin.label) { fontSize = 15 };
        }

        GUILayout.BeginArea(new Rect(18, 17, Mathf.Min(520, Screen.width - 36), 160), GUI.skin.box);
        GUILayout.Label(livePath == null ? "LUNA / GÖREV TEKRARI" : "LUNA / DİJİTAL İKİZ", heading);
        if (livePath != null)
        {
            GUILayout.Label(lastLiveLine == null ? status : string.Format("{0:F1} sn    |    İrtifa {1:F1} m", liveTime, liveAltitude), detail);
            GUILayout.EndArea();
            return;
        }
        if (frames.Count == 0)
        {
            GUILayout.Label(status, detail);
            GUILayout.EndArea();
            return;
        }

        double start = frames[0].Time;
        double end = frames[frames.Count - 1].Time;
        var current = frames[index];
        var next = frames[Math.Min(index + 1, frames.Count - 1)];
        double fraction = next.Time > current.Time ? (cursor - current.Time) / (next.Time - current.Time) : 0;
        double altitude = current.Altitude + (next.Altitude - current.Altitude) * fraction;
        GUILayout.Label(mission, detail);
        GUILayout.Label(string.Format("{0:F1} / {1:F1} sn    |    İrtifa {2:F1} m", cursor - start, end - start, altitude), detail);

        if (end > start)
        {
            float selected = GUILayout.HorizontalSlider((float)((cursor - start) / (end - start)), 0, 1);
            if (Mathf.Abs(selected - (float)((cursor - start) / (end - start))) > 0.000001f)
                Seek(start + selected * (end - start));
        }

        GUILayout.BeginHorizontal();
        if (GUILayout.Button(playing ? "Duraklat" : "Oynat"))
        {
            if (!playing && cursor >= end) Seek(start);
            playing = !playing;
        }
        if (GUILayout.Button("Başa dön")) Seek(start);
        GUILayout.EndHorizontal();
        GUILayout.EndArea();

        var gauge = new Rect(Screen.width - 138, 72, 18, Mathf.Max(40, Screen.height - 180));
        GUI.Box(new Rect(gauge.x - 12, gauge.y - 39, 125, gauge.height + 61), "");
        GUI.Label(new Rect(gauge.x, gauge.y - 31, 100, 25), "İrtifa", detail);
        GUI.Box(gauge, "");
        float height = high > low ? (float)((altitude - low) / (high - low)) : 0.5f;
        var saved = GUI.color;
        GUI.color = new Color(0.36f, 0.90f, 0.77f);
        GUI.DrawTexture(new Rect(gauge.x, gauge.yMax - gauge.height * height - 2, 26, 4), Texture2D.whiteTexture);
        GUI.color = saved;
        GUI.Label(new Rect(gauge.x + 35, gauge.yMax - gauge.height * height - 10, 80, 26), altitude.ToString("F0") + " m", detail);
    }
}

