using System.Text.Json;

namespace WickRAR;

/// <summary>Preferências lembradas entre usos (último formato, compressão...).</summary>
public sealed class Settings
{
    public CreateFormat LastFormat { get; set; } = CreateFormat.Rar;
    public int LastLevelIndex { get; set; } = 2;
    public bool LastSolid { get; set; }
    public bool LastRecovery { get; set; }

    static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WickRAR", "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch { /* arquivo corrompido: usa o padrão */ }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* sem permissão: ignora */ }
    }
}
