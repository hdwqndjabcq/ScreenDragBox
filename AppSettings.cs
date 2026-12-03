using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows.Forms;

[DataContract]
internal sealed class AppSettings
{
    public const int MinBorderWidth = 1;
    public const int MaxBorderWidth = 12;
    public const int MinFade = 100;
    public const int MaxFade = 3000;

    [DataMember] public int Modifiers { get; set; }
    [DataMember] public int KeyCode { get; set; }
    [DataMember] public int DragModifiers { get; set; }
    [DataMember] public int BorderWidth { get; set; }
    [DataMember] public bool CycleColors { get; set; }
    [DataMember] public int FixedGradient { get; set; }
    [DataMember] public int FadeMilliseconds { get; set; }

    public AppSettings()
    {
        SetDefaults();
    }

    [OnDeserializing]
    private void OnDeserializing(StreamingContext context)
    {
        SetDefaults();
    }

    private void SetDefaults()
    {
        Modifiers = HotKeyWindow.Control | HotKeyWindow.Alt;
        KeyCode = (int)Keys.F9;
        DragModifiers = 0;
        BorderWidth = 4;
        CycleColors = true;
        FixedGradient = 0;
        FadeMilliseconds = 500;
    }

    public bool IsValid()
    {
        return HotKeyWindow.IsValid(Modifiers, KeyCode) &&
            (DragModifiers & ~HotKeyWindow.SupportedModifiers) == 0 &&
            BorderWidth >= MinBorderWidth && BorderWidth <= MaxBorderWidth &&
            FixedGradient >= 0 && FixedGradient < FramePalette.Count &&
            FadeMilliseconds >= MinFade && FadeMilliseconds <= MaxFade;
    }
}

internal sealed class SettingsStore
{
    private static readonly DataContractJsonSerializer Serializer = new DataContractJsonSerializer(typeof(AppSettings));
    private readonly string path;

    public SettingsStore(string path = null)
    {
        this.path = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ScreenDragBox", "settings.json");
    }

    public AppSettings Load()
    {
        try
        {
            using (var stream = File.OpenRead(path))
            {
                var settings = Serializer.ReadObject(stream) as AppSettings;
                if (settings != null && settings.IsValid())
                    return settings;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (SerializationException) { }
        return new AppSettings();
    }

    public bool TrySave(AppSettings settings)
    {
        try
        {
            Save(settings);
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (SerializationException) { return false; }
    }

    private void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                Serializer.WriteObject(stream, settings);
                stream.Flush(true);
            }

            if (File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
