using System.IO;
using System.Text.Json;
using ScreenRecorderLib;
using Forms = System.Windows.Forms;

namespace VhpRecorder;

internal sealed class PreferencesData
{
    public static readonly int[] Frames = [15, 24, 30, 60];
    public static readonly int[] Seconds = [0, 3, 5, 10];
    private static readonly string FileName = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VHP Media", "QuayManHinh", "options.json");
    public string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "VHP");
    public int Rate { get; set; } = 2;
    public int Quality { get; set; } = 1;
    public int Delay { get; set; } = 1;
    public bool Cursor { get; set; } = true;
    public bool Clicks { get; set; }
    public bool Minimize { get; set; } = true;
    public bool Hardware { get; set; } = true;
    public bool SystemOn { get; set; } = true;
    public bool MicOn { get; set; }
    public string? Input { get; set; }
    public string? Output { get; set; }
    public string? Monitor { get; set; }

    public static PreferencesData Load()
    {
        try
        {
            var p = JsonSerializer.Deserialize<PreferencesData>(File.ReadAllText(FileName));
            if (p != null && Path.IsPathFullyQualified(p.Folder) && p.Rate is >=0 and <4 &&
                p.Quality is >=0 and <3 && p.Delay is >=0 and <4) return p;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or ArgumentException) { }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
        File.WriteAllText(FileName + ".tmp", JsonSerializer.Serialize(this));
        File.Move(FileName + ".tmp", FileName, true);
    }
}

internal record Device(string Name, string Id)
{
    public override string ToString() => Name;
}

internal record MonitorChoice(Forms.Screen Screen, int Number)
{
    public override string ToString() => $"Màn hình {Number}    •    {Screen.Bounds.Width} × {Screen.Bounds.Height}" +
        (Screen.Primary ? "    •    Màn hình chính" : "");
}
internal record WindowChoice(string Title, nint Handle)
{
    public override string ToString() => Title;
}

internal static class Recording
{
    public static RecorderOptions Options(PreferencesData p, RecordingSourceBase source)
    {
        List<AudioSourceBase> audio = [];
        if (p.SystemOn)
            audio.Add(string.IsNullOrEmpty(p.Output) ? LoopbackAudioSource.Default : new LoopbackAudioSource(p.Output));
        if (p.MicOn)
            audio.Add(string.IsNullOrEmpty(p.Input) ? CaptureAudioSource.Default : new CaptureAudioSource(p.Input));

        return new RecorderOptions
        {
            SourceOptions = new() { RecordingSources = [source] },
            OutputOptions = new() { RecorderMode = RecorderMode.Video },
            VideoEncoderOptions = new()
            {
                Encoder = new H264VideoEncoder { BitrateMode = H264BitrateControlMode.Quality, EncoderProfile = H264Profile.High },
                Quality = new[] { 50, 70, 88 }[p.Quality],
                Framerate = PreferencesData.Frames[p.Rate],
                IsFixedFramerate = true,
                IsHardwareEncodingEnabled = p.Hardware,
                IsMp4FastStartEnabled = false
            },
            MouseOptions = new()
            {
                IsMousePointerEnabled = p.Cursor, IsMouseClicksDetected = p.Clicks,
                MouseClickDetectionMode = MouseDetectionMode.Polling,
                MouseClickDetectionDuration = 260, MouseClickDetectionRadius = 18,
                MouseLeftClickDetectionColor = "#90FFCF42", MouseRightClickDetectionColor = "#90FF5262"
            },
            AudioOptions = new()
            {
                IsAudioEnabled = audio.Count > 0, AudioSources = audio,
                Channels = AudioChannels.Stereo, Bitrate = AudioBitrate.bitrate_160kbps
            }
        };
    }
}
