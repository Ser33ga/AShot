using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using AShot.Models;
using Microsoft.Win32;

namespace AShot.Services;

public sealed class SettingsService
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegistryName = "AShot";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string SettingsDirectory { get; }
    public string SettingsFilePath { get; }
    public AppSettings Current { get; private set; }

    public event Action? SettingsChanged;

    public SettingsService()
    {
        SettingsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AShot");
        SettingsFilePath = Path.Combine(SettingsDirectory, "settings.json");
        Current = Load();
    }

    private AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                var json = File.ReadAllText(SettingsFilePath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOpts);
                if (loaded != null)
                {
                    loaded.EnsureAllHotkeysExist();
                    EnsureOutputFolder(loaded.OutputFolder);
                    return loaded;
                }
            }
        }
        catch
        {
            // Fallback to defaults if config corrupted
        }

        var defaults = new AppSettings();
        EnsureOutputFolder(defaults.OutputFolder);
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            File.WriteAllText(SettingsFilePath, JsonSerializer.Serialize(defaults, JsonOpts));
        }
        catch { }
        return defaults;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            EnsureOutputFolder(Current.OutputFolder);
            var json = JsonSerializer.Serialize(Current, JsonOpts);
            File.WriteAllText(SettingsFilePath, json);
            ApplyStartWithWindows(Current.StartWithWindows);
            SettingsChanged?.Invoke();
        }
        catch
        {
            // Ignore write errors gracefully
        }
    }

    private static void EnsureOutputFolder(string path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path))
                Directory.CreateDirectory(path);
        }
        catch { }
    }

    public static void ApplyStartWithWindows(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            if (key == null) return;

            if (enable)
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath))
                    key.SetValue(AppRegistryName, $"\"{exePath}\" --minimized");
            }
            else
            {
                key.DeleteValue(AppRegistryName, throwOnMissingValue: false);
            }
        }
        catch { }
    }
}
