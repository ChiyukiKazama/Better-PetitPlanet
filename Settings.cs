using System.Text.Json;

namespace BetterPetitPlanet;

internal sealed record Settings
{
    public const string DefaultGame = @"C:\PetitPlanet Game\PetitPlanet.exe";
    public string Game { get; init; } = DefaultGame;
    public bool Unlock { get; init; }
    public int Fps { get; init; } = 120;
    public bool ChangeFov { get; init; }
    public int Fov { get; init; } = 45;
    public bool ChangeDistance { get; init; }
    public int Distance { get; init; } = 150;
    public bool HideUid { get; init; }
    public bool HideHints { get; init; }
    public bool HideTopLabels { get; init; }
    public bool AutoStart { get; init; }
    public bool StartMinimized { get; init; }
    public bool Any => Unlock || ChangeFov || ChangeDistance || HideUid || HideHints || HideTopLabels;
    public const int MinFov = 1, MaxFov = 179, MinDistance = 1, MaxDistance = 1000;
    public static string Version => typeof(Settings).Assembly.GetName().Version!.ToString(3);

    public static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BetterPetitPlanet");
    static string FileName => Path.Combine(Folder, "settings.json");

    public Settings Normalize() => this with
    {
        Game = !string.IsNullOrEmpty(Game) && Path.IsPathFullyQualified(Game) &&
            string.Equals(Path.GetFileName(Game), "PetitPlanet.exe", StringComparison.OrdinalIgnoreCase)
                ? Game : DefaultGame,
        Fps = Math.Clamp(Fps, 61, 360), Fov = Math.Clamp(Fov, MinFov, MaxFov),
        Distance = Math.Clamp(Distance, MinDistance, MaxDistance)
    };

    public static Settings Load() => !File.Exists(FileName) ? new() :
        (JsonSerializer.Deserialize<Settings>(File.ReadAllText(FileName)) ?? new()).Normalize();

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        var temp = FileName + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this,
            new JsonSerializerOptions { WriteIndented = true, IgnoreReadOnlyProperties = true }));
        File.Move(temp, FileName, true);
    }
}
