using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using MyApp.Core.Abstractions;

namespace MyApp.Core.Settings;

public sealed record WindowPlacement(int X, int Y, int Width, int Height, bool IsMaximized);

public sealed record AppSettings
{
    public int SchemaVersion { get; init; } = 1;
    public AppTheme Theme { get; init; } = AppTheme.System;
    public WindowPlacement? MainWindow { get; init; }
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;

/// <summary>JSON settings file; works packaged and unpackaged, written atomically.</summary>
public sealed class SettingsStore(string filePath, ILogger<SettingsStore> logger)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public AppSettings Current { get; private set; } = new();

    public void Load()
    {
        try
        {
            if (File.Exists(filePath))
            {
                using var stream = File.OpenRead(filePath);
                Current = JsonSerializer.Deserialize(stream, SettingsJsonContext.Default.AppSettings) ?? new AppSettings();
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Settings file {Path} unreadable, using defaults", filePath);
            Current = new AppSettings();
        }
    }

    public async Task UpdateAsync(Func<AppSettings, AppSettings> change, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            Current = change(Current);
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            var temp = filePath + ".tmp";
            await using (var stream = File.Create(temp))
            {
                await JsonSerializer.SerializeAsync(stream, Current, SettingsJsonContext.Default.AppSettings, ct);
            }
            File.Move(temp, filePath, overwrite: true);   // a crash mid-write never leaves half a file
        }
        finally
        {
            _gate.Release();
        }
    }
}
