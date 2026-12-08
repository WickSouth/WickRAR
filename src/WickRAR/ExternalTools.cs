using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WickRAR;

public sealed record ToolResult(int ExitCode, string Output);

/// <summary>
/// Localiza e executa ferramentas externas instaladas pelo usuário:
///  • Rar.exe (WinRAR) — o único jeito legítimo de criar arquivos .rar, pois o formato é proprietário;
///  • 7z.exe (7-Zip, código aberto) — cria .7z / ZIP com senha e abre dezenas de formatos extras.
/// O WickRAR não inclui nem redistribui nenhuma das duas.
/// </summary>
public static partial class ExternalTools
{
    public static string? Rar => FindTool(
        new[] { (@"SOFTWARE\WinRAR", "exe64"), (@"SOFTWARE\WinRAR", "exe32") }, "Rar.exe", "WinRAR");

    public static string? SevenZip => FindTool(
        new[] { (@"SOFTWARE\7-Zip", "Path64"), (@"SOFTWARE\7-Zip", "Path") }, "7z.exe", "7-Zip");

    static string? FindTool((string Key, string Value)[] registry, string exeName, string folderName)
    {
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            foreach (var (key, value) in registry)
            {
                try
                {
                    using var k = hive.OpenSubKey(key);
                    if (k?.GetValue(value) is not string p || p.Length == 0) continue;
                    var dir = File.Exists(p) ? Path.GetDirectoryName(p)! : p;   // WinRAR guarda o .exe, 7-Zip guarda a pasta
                    var exe = Path.Combine(dir, exeName);
                    if (File.Exists(exe)) return exe;
                }
                catch { /* chave inacessível */ }
            }

        foreach (var root in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            var exe = Path.Combine(Environment.GetFolderPath(root), folderName, exeName);
            if (File.Exists(exe)) return exe;
        }
        return null;
    }

    [GeneratedRegex(@"(\d{1,3})%")]
    private static partial Regex PercentRegex();

    /// <summary>Executa a ferramenta sem janela, lendo o progresso (%) da saída.</summary>
    public static ToolResult Run(string exe, IEnumerable<string> args, Action<int>? onPercent, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var process = Process.Start(psi) ?? throw new InvalidOperationException($"Não foi possível iniciar {Path.GetFileName(exe)}.");
        process.StandardInput.Close();   // nunca deixa a ferramenta esperando digitação
        var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);

        using var kill = ct.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { /* já terminou */ }
        });

        var output = new StringBuilder();
        var buffer = new char[4096];
        var tail = "";
        var last = -1;
        int n;
        while ((n = process.StandardOutput.Read(buffer, 0, buffer.Length)) > 0)
        {
            var chunk = new string(buffer, 0, n);
            output.Append(chunk);
            if (onPercent == null) continue;

            var text = tail + chunk;
            var matches = PercentRegex().Matches(text);
            if (matches.Count > 0 && int.TryParse(matches[^1].Groups[1].Value, out var pct) && pct <= 100 && pct != last)
            {
                last = pct;
                onPercent(pct);
            }
            tail = text.Length > 8 ? text[^8..] : text;
        }

        process.WaitForExit();
        ct.ThrowIfCancellationRequested();
        output.Append(stderr.GetAwaiter().GetResult());
        return new ToolResult(process.ExitCode, output.ToString());
    }

    /// <summary>Extrai as linhas de erro da saída para mostrar ao usuário.</summary>
    public static string Summarize(ToolResult r)
    {
        var lines = r.Output.Split('\n')
            .Select(l => l.Replace("\b", "").Trim())
            .Where(l => l.Contains("ERROR", StringComparison.OrdinalIgnoreCase) ||
                        l.Contains("Cannot", StringComparison.OrdinalIgnoreCase) ||
                        l.Contains("Can not", StringComparison.OrdinalIgnoreCase) ||
                        l.Contains("Wrong", StringComparison.OrdinalIgnoreCase) ||
                        l.Contains("not enough", StringComparison.OrdinalIgnoreCase))
            .Distinct()
            .Take(8)
            .ToList();
        return lines.Count > 0 ? string.Join("\n", lines) : $"A ferramenta terminou com o código {r.ExitCode}.";
    }
}
