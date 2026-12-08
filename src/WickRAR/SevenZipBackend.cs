using System.Globalization;
using System.Security.Cryptography;

namespace WickRAR;

/// <summary>Usa o 7-Zip instalado para ler formatos extras (ISO, CAB, WIM, ARJ, LZH, volumes .001...) e criar .7z / ZIP com senha.</summary>
public static class SevenZipBackend
{
    // Senha "falsa" usada quando o usuário não informou nenhuma: impede o 7-Zip de travar pedindo senha
    // e é ignorada em arquivos sem criptografia.
    const string NoPassword = "-pWICKRAR-SEM-SENHA";

    static string Exe => ExternalTools.SevenZip
        ?? throw new InvalidOperationException("O 7-Zip não está instalado. Instale em https://7-zip.org para usar este formato.");

    static string Pw(string? password) => string.IsNullOrEmpty(password) ? NoPassword : "-p" + password;

    static void ThrowIfWrongPassword(ToolResult r)
    {
        if (r.Output.Contains("Wrong password", StringComparison.OrdinalIgnoreCase))
            throw new CryptographicException("Senha incorreta ou ausente (encrypted archive / wrong password).");
    }

    // ------------------------------------------------------------------ listar

    public static ArchiveSummary List(string path, string? password)
    {
        var r = ExternalTools.Run(Exe, new[] { "l", "-slt", "-sccUTF-8", Pw(password), "--", path }, null, default);
        ThrowIfWrongPassword(r);
        if (r.ExitCode > 1) throw new InvalidDataException(ExternalTools.Summarize(r));

        var type = "?";
        var solid = false;
        var inEntries = false;
        var entries = new List<EntryInfo>();
        var current = new Dictionary<string, string>();

        void Flush()
        {
            if (current.TryGetValue("Path", out var p) && p.Length > 0)
            {
                current.TryGetValue("Attributes", out var attr);
                var isDir = current.GetValueOrDefault("Folder") == "+" || (attr?.StartsWith('D') ?? false);
                long.TryParse(current.GetValueOrDefault("Size"), out var size);
                long.TryParse(current.GetValueOrDefault("Packed Size"), out var packed);
                DateTime? modified = null;
                var m = current.GetValueOrDefault("Modified") ?? "";
                if (m.Length >= 19 && DateTime.TryParseExact(m[..19], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeLocal, out var dt))
                    modified = dt;
                var key = ArchiveService.NormalizeKey(p);
                if (key.Length > 0)
                    entries.Add(new EntryInfo(key, isDir, size, packed, modified, current.GetValueOrDefault("Encrypted") == "+"));
            }
            current.Clear();
        }

        foreach (var raw in r.Output.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (!inEntries)
            {
                if (line.StartsWith("Type = ")) type = line[7..];
                else if (line == "Solid = +") solid = true;
                else if (line.StartsWith("----------")) inEntries = true;
                continue;
            }
            if (line.Length == 0) { Flush(); continue; }
            var eq = line.IndexOf(" = ", StringComparison.Ordinal);
            if (eq > 0) current[line[..eq]] = line[(eq + 3)..];
            else if (line.EndsWith(" =")) current[line[..^2]] = "";
        }
        Flush();

        if (!inEntries) throw new InvalidDataException(ExternalTools.Summarize(r));
        return new ArchiveSummary(Describe(type), solid, entries, ViaSevenZip: true);
    }

    static string Describe(string type) => type.ToLowerInvariant() switch
    {
        "7z" => "7-Zip",
        "rar" or "rar5" => "RAR",
        "zip" => "ZIP",
        _ => type.ToUpperInvariant(),
    };

    // ------------------------------------------------------------------ extrair

    public static List<string> Extract(string path, string? password, string destRoot,
                                       IReadOnlyCollection<string>? selection, string stripPrefix, bool overwrite,
                                       IProgress<ProgressInfo>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(destRoot);
        // Extrai primeiro para uma pasta temporária no mesmo disco e depois move (permite "pular existentes"
        // e extrair a partir de uma subpasta do arquivo).
        var temp = Path.Combine(destRoot, ".wickrar-" + Guid.NewGuid().ToString("N")[..8]);
        string? listFile = null;
        try
        {
            var args = new List<string> { "x", "-o" + temp, "-y", "-bsp1", "-bb0", "-sccUTF-8", Pw(password) };
            if (selection != null)
            {
                listFile = Path.GetTempFileName();
                File.WriteAllLines(listFile, selection.Select(s => s.Replace('/', '\\')), new System.Text.UTF8Encoding(false));
                args.Add("-scsUTF-8");
                args.Add("-i@" + listFile);
            }
            args.Add("--");
            args.Add(path);

            var r = ExternalTools.Run(Exe, args, pct => progress?.Report(new ProgressInfo("", pct, 100)), ct);
            ThrowIfWrongPassword(r);
            if (r.ExitCode > 1) throw new InvalidDataException(ExternalTools.Summarize(r));

            var from = stripPrefix.Length > 0 ? Path.Combine(temp, stripPrefix.Replace('/', '\\')) : temp;
            var written = new List<string>();
            if (Directory.Exists(from)) MoveTree(from, destRoot, overwrite, written);
            return written;
        }
        finally
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); } catch { /* ignorado */ }
            try { if (listFile != null) File.Delete(listFile); } catch { /* ignorado */ }
        }
    }

    static void MoveTree(string from, string to, bool overwrite, List<string> written)
    {
        foreach (var dir in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, dir)));

        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            if (File.Exists(target))
            {
                if (!overwrite) continue;
                File.SetAttributes(target, FileAttributes.Normal);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(file, target, overwrite: true);
            written.Add(target);
        }
    }

    // ------------------------------------------------------------------ testar

    public static TestResult Test(string path, string? password, int fileCount, IProgress<ProgressInfo>? progress, CancellationToken ct)
    {
        var r = ExternalTools.Run(Exe, new[] { "t", "-bsp1", "-bb0", "-sccUTF-8", Pw(password), "--", path },
            pct => progress?.Report(new ProgressInfo("", pct, 100)), ct);
        ThrowIfWrongPassword(r);
        if (r.ExitCode == 0) return new TestResult(fileCount, new List<string>());
        return new TestResult(fileCount, ExternalTools.Summarize(r).Split('\n').ToList());
    }

    // ------------------------------------------------------------------ criar (.7z ou .zip)

    public static void Create(CreateOptions o, IProgress<ProgressInfo>? progress, CancellationToken ct)
    {
        var is7z = o.Format == CreateFormat.SevenZip;
        var args = new List<string>
        {
            "a", is7z ? "-t7z" : "-tzip",
            "-mx" + (o.Level switch { 0 => 0, 1 => 1, 9 => 9, _ => 5 }),
            "-bsp1", "-bb0", "-sccUTF-8", "-y",
        };
        if (is7z) args.Add(o.Solid ? "-ms=on" : "-ms=off");
        if (!string.IsNullOrEmpty(o.Password))
        {
            args.Add("-p" + o.Password);
            if (is7z && o.EncryptNames) args.Add("-mhe=on");
            if (!is7z) args.Add("-mem=AES256");
        }
        if (o.VolumeSize > 0) args.Add($"-v{o.VolumeSize}b");
        args.Add("--");
        args.Add(o.OutputPath);
        args.AddRange(o.Sources);

        var r = ExternalTools.Run(Exe, args, pct => progress?.Report(new ProgressInfo("", pct, 100)), ct);
        if (r.ExitCode > 1) throw new InvalidOperationException(ExternalTools.Summarize(r));
    }
}
