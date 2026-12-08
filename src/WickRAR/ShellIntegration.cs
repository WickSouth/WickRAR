using Microsoft.Win32;

namespace WickRAR;

/// <summary>
/// Adiciona/remove o WickRAR no menu do botão direito, no "Enviar para" e no Menu Iniciar.
/// Tudo fica no registro do usuário atual (HKCU) — não precisa de administrador.
/// </summary>
public static class ShellIntegration
{
    const string Classes = @"Software\Classes";
    static readonly string[] ArchiveExts =
    {
        ".rar", ".zip", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".tbz2", ".xz", ".txz", ".lz", ".001",
        ".iso", ".cab", ".wim", ".arj", ".lzh", ".zipx",
    };

    static string Exe => Environment.ProcessPath ?? throw new InvalidOperationException("Caminho do programa desconhecido.");

    static string SendToLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "WickRAR.lnk");
    static string StartMenuLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "WickRAR.lnk");

    static IEnumerable<string> VerbKeys()
    {
        yield return @"*\shell\WickRAR.Add";
        yield return @"Directory\shell\WickRAR.Add";
        foreach (var ext in ArchiveExts)
        {
            yield return $@"SystemFileAssociations\{ext}\shell\WickRAR.1Open";
            yield return $@"SystemFileAssociations\{ext}\shell\WickRAR.2ExtractHere";
            yield return $@"SystemFileAssociations\{ext}\shell\WickRAR.3ExtractFolder";
        }
    }

    /// <param name="createShortcuts">false quando chamado pelo instalador, que cria os próprios atalhos.</param>
    public static void Install(bool createShortcuts = true)
    {
        AddVerb(@"*\shell\WickRAR.Add", "Adicionar ao WickRAR...", "--add \"%1\"");
        AddVerb(@"Directory\shell\WickRAR.Add", "Adicionar ao WickRAR...", "--add \"%1\"");
        foreach (var ext in ArchiveExts)
        {
            AddVerb($@"SystemFileAssociations\{ext}\shell\WickRAR.1Open", "Abrir com WickRAR", "\"%1\"");
            AddVerb($@"SystemFileAssociations\{ext}\shell\WickRAR.2ExtractHere", "Extrair aqui (WickRAR)", "--extract-here \"%1\"");
            AddVerb($@"SystemFileAssociations\{ext}\shell\WickRAR.3ExtractFolder", "Extrair para pasta (WickRAR)", "--extract-folder \"%1\"");
        }
        if (!createShortcuts) return;
        CreateShortcut(SendToLink, "--add", "Compactar com o WickRAR");
        CreateShortcut(StartMenuLink, "", "WickRAR - compactador");
    }

    public static void Uninstall()
    {
        foreach (var key in VerbKeys())
            Registry.CurrentUser.DeleteSubKeyTree($@"{Classes}\{key}", throwOnMissingSubKey: false);
        foreach (var link in new[] { SendToLink, StartMenuLink })
            if (File.Exists(link)) File.Delete(link);
    }

    static void AddVerb(string keyPath, string text, string args)
    {
        using var key = Registry.CurrentUser.CreateSubKey($@"{Classes}\{keyPath}");
        key.SetValue("", text);
        key.SetValue("Icon", $"\"{Exe}\",0");
        using var command = key.CreateSubKey("command");
        command.SetValue("", $"\"{Exe}\" {args}");
    }

    static void CreateShortcut(string linkPath, string arguments, string description)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell indisponível.");
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic link = shell.CreateShortcut(linkPath);
            link.TargetPath = Exe;
            link.Arguments = arguments;
            link.Description = description;
            link.IconLocation = Exe + ",0";
            link.WorkingDirectory = Path.GetDirectoryName(Exe);
            link.Save();
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }
}
