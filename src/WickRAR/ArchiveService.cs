using System.Diagnostics;
using System.IO.Hashing;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;
using SharpCompress.Writers;
using SharpCompress.Writers.Zip;

namespace WickRAR;

public sealed record EntryInfo(string Key, bool IsDirectory, long Size, long Packed, DateTime? Modified, bool IsEncrypted);

public sealed record ArchiveSummary(string Format, bool IsSolid, List<EntryInfo> Entries, bool ViaSevenZip = false);

public sealed record ProgressInfo(string CurrentItem, long Done, long Total);

public sealed record TestResult(int FilesChecked, List<string> Errors);

public enum CreateFormat { Rar, SevenZip, Zip, TarGz, TarBz2, TarLz, Tar }

public enum ExternalTool { None, WinRar, SevenZip }

public sealed record CreateOptions(
    string OutputPath,
    IReadOnlyList<string> Sources,
    CreateFormat Format,
    int Level,                 // 0 = armazenar, 1 = rápida, 6 = normal, 9 = máxima
    string? Password = null,
    bool EncryptNames = false,
    bool Solid = false,
    long VolumeSize = 0,       // 0 = não dividir
    bool RecoveryRecord = false);

/// <summary>O que cada formato de criação suporta.</summary>
public sealed record FormatInfo(
    CreateFormat Format, string Label, string Extension, ExternalTool Tool,
    bool Level, bool Password, bool EncryptNames, bool Solid, bool Volumes, bool Recovery)
{
    public static readonly FormatInfo[] All =
    {
        new(CreateFormat.Rar,      "RAR",     ".rar",     ExternalTool.WinRar,   true,  true,  true,  true,  true,  true),
        new(CreateFormat.SevenZip, "7Z",      ".7z",      ExternalTool.SevenZip, true,  true,  true,  true,  true,  false),
        new(CreateFormat.Zip,      "ZIP",     ".zip",     ExternalTool.None,     true,  true,  false, false, true,  false),
        new(CreateFormat.TarGz,    "TAR.GZ",  ".tar.gz",  ExternalTool.None,     false, false, false, false, false, false),
        new(CreateFormat.TarBz2,   "TAR.BZ2", ".tar.bz2", ExternalTool.None,     false, false, false, false, false, false),
        new(CreateFormat.TarLz,    "TAR.LZ",  ".tar.lz",  ExternalTool.None,     false, false, false, false, false, false),
        new(CreateFormat.Tar,      "TAR",     ".tar",     ExternalTool.None,     false, false, false, false, false, false),
    };

    public static FormatInfo Of(CreateFormat f) => All.First(x => x.Format == f);

    /// <summary>A ferramenta necessária está instalada?</summary>
    public bool Available => Tool switch
    {
        ExternalTool.WinRar => ExternalTools.Rar != null,
        ExternalTool.SevenZip => ExternalTools.SevenZip != null,
        _ => true,
    };
}

/// <summary>Toda a lógica de leitura, extração, teste e criação de arquivos compactados.</summary>
public static class ArchiveService
{
    public static readonly string[] ArchiveExtensions =
    {
        ".rar", ".zip", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".tbz2", ".tbz", ".xz", ".txz", ".lz", ".tlz", ".zst",
        ".001", ".iso", ".cab", ".wim", ".arj", ".lzh", ".lha", ".z", ".cpio", ".rpm", ".deb", ".zipx",
    };

    // Formatos "tar + compressor" só podem ser lidos sequencialmente.
    static readonly string[] StreamOnlySuffixes =
        { ".tar.gz", ".tgz", ".tar.bz2", ".tbz2", ".tbz", ".tar.xz", ".txz", ".tar.lz", ".tlz", ".tar.zst" };

    // Formatos que o leitor interno não abre (ou abre mal): vão direto para o 7-Zip quando ele existe.
    // RAR também: o leitor interno falha com RAR criptografado em várias partes.
    static readonly string[] SevenZipFirst =
    {
        ".rar", ".7z", ".001", ".iso", ".cab", ".wim", ".arj", ".lzh", ".lha", ".z", ".cpio", ".rpm", ".deb", ".zipx",
        ".msi", ".vhd", ".vhdx", ".dmg", ".zst",
    };

    const int BufferSize = 1 << 20;

    public static bool LooksLikeArchive(string path) =>
        File.Exists(path) && ArchiveExtensions.Any(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    static bool PreferSevenZip(string path) =>
        ExternalTools.SevenZip != null &&
        !IsStreamOnly(path) &&
        SevenZipFirst.Any(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    static bool IsStreamOnly(string path) =>
        StreamOnlySuffixes.Any(s => path.EndsWith(s, StringComparison.OrdinalIgnoreCase));

    static ReaderOptions Options(string? password) =>
        string.IsNullOrEmpty(password) ? new ReaderOptions() : new ReaderOptions { Password = password };

    public static string NormalizeKey(string? key) => (key ?? "").Replace('\\', '/').Trim('/');

    /// <summary>Nome do arquivo sem a extensão de compactação (ex.: "fotos.tar.gz" → "fotos").</summary>
    public static string BaseName(string archivePath)
    {
        var name = Path.GetFileName(archivePath);
        // nome.7z.001 → nome.7z   |   nome.part1.rar → nome.rar
        if (System.Text.RegularExpressions.Regex.IsMatch(name, @"\.\d{3}$")) name = name[..^4];
        name = System.Text.RegularExpressions.Regex.Replace(name, @"\.part\d+\.rar$", ".rar",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        foreach (var s in StreamOnlySuffixes.Concat(ArchiveExtensions).OrderByDescending(s => s.Length))
            if (name.EndsWith(s, StringComparison.OrdinalIgnoreCase) && name.Length > s.Length)
                return name[..^s.Length];
        return Path.GetFileNameWithoutExtension(name);
    }

    public static bool IsPasswordProblem(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
        {
            if (e is System.Security.Cryptography.CryptographicException or SharpCompress.Common.CryptographicException)
                return true;
            var m = e.Message;
            if (m.Contains("password", StringComparison.OrdinalIgnoreCase) ||
                m.Contains("encrypt", StringComparison.OrdinalIgnoreCase) ||
                m.Contains("decrypt", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    static IArchive OpenArchive(string path, string? password)
    {
        // RAR/7z/ZIP divididos em partes (nome.part1.rar, nome.7z.001...)
        try
        {
            var parts = ArchiveFactory.GetFileParts(path).Select(p => new FileInfo(p.ToString()!)).ToList();
            if (parts.Count > 1) return ArchiveFactory.OpenArchive(parts, Options(password));
        }
        catch (Exception ex) when (!IsPasswordProblem(ex)) { /* não é multivolume */ }
        return ArchiveFactory.OpenArchive(path, Options(password));
    }

    static string Describe(ArchiveType type) => type switch
    {
        ArchiveType.SevenZip => "7-Zip",
        ArchiveType.Rar => "RAR",
        ArchiveType.Zip => "ZIP",
        ArchiveType.Tar => "TAR",
        ArchiveType.GZip => "GZip",
        _ => type.ToString().ToUpperInvariant(),
    };

    static EntryInfo ToInfo(IEntry e) =>
        new(NormalizeKey(e.Key), e.IsDirectory, e.Size, e.CompressedSize, e.LastModifiedTime, e.IsEncrypted);

    // ------------------------------------------------------------------ leitura

    public static ArchiveSummary Read(string path, string? password)
    {
        if (PreferSevenZip(path)) return SevenZipBackend.List(path, password);
        try
        {
            return ReadNative(path, password);
        }
        catch (Exception ex) when (ExternalTools.SevenZip != null && !IsPasswordProblem(ex))
        {
            // O leitor interno não reconheceu: tenta com o 7-Zip, que abre muito mais formatos.
            return SevenZipBackend.List(path, password);
        }
    }

    static ArchiveSummary ReadNative(string path, string? password)
    {
        if (IsStreamOnly(path))
        {
            var list = new List<EntryInfo>();
            using var reader = ReaderFactory.OpenReader(path, Options(password));
            while (reader.MoveToNextEntry()) list.Add(ToInfo(reader.Entry));
            return new ArchiveSummary("TAR (" + Path.GetExtension(path).TrimStart('.').ToUpperInvariant() + ")", true, list);
        }

        using var archive = OpenArchive(path, password);
        var entries = archive.Entries.Select(ToInfo).Where(e => e.Key.Length > 0).ToList();
        return new ArchiveSummary(Describe(archive.Type), archive.IsSolid, entries);
    }

    /// <summary>Percorre os arquivos (não pastas) escolhidos e entrega o conteúdo de cada um.</summary>
    static void ForEachFile(string path, string? password, Func<string, bool> wanted,
                            Action<IEntry, Stream> handle, CancellationToken ct)
    {
        if (IsStreamOnly(path))
        {
            using var reader = ReaderFactory.OpenReader(path, Options(password));
            RunReader(reader, wanted, handle, ct);
            return;
        }

        using var archive = OpenArchive(path, password);
        if (archive.IsSolid || archive.Type == ArchiveType.SevenZip)
        {
            // Em arquivos sólidos ler na ordem é muito mais rápido.
            using var reader = archive.ExtractAllEntries();
            RunReader(reader, wanted, handle, ct);
            return;
        }

        foreach (var entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();
            if (entry.IsDirectory || !wanted(NormalizeKey(entry.Key))) continue;
            using var s = entry.OpenEntryStream();
            handle(entry, s);
        }
    }

    static void RunReader(IReader reader, Func<string, bool> wanted, Action<IEntry, Stream> handle, CancellationToken ct)
    {
        while (reader.MoveToNextEntry())
        {
            ct.ThrowIfCancellationRequested();
            var entry = reader.Entry;
            if (entry.IsDirectory || !wanted(NormalizeKey(entry.Key))) continue;
            using var s = reader.OpenEntryStream();
            handle(entry, s);
        }
    }

    public static bool Matches(string key, IReadOnlyCollection<string>? selection) =>
        selection == null || selection.Any(s => key.Equals(s, StringComparison.OrdinalIgnoreCase) ||
                                                key.StartsWith(s + "/", StringComparison.OrdinalIgnoreCase));

    static string Relative(string key, string stripPrefix) =>
        stripPrefix.Length > 0 && key.StartsWith(stripPrefix + "/", StringComparison.OrdinalIgnoreCase)
            ? key[(stripPrefix.Length + 1)..]
            : key;

    /// <summary>Caminho de destino seguro: nunca sai da pasta escolhida (proteção contra "../").</summary>
    public static string TargetPath(string root, string key, string stripPrefix)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var parts = Relative(key, stripPrefix)
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p != "." && p != "..")
            .Select(p =>
            {
                var clean = new string(p.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).TrimEnd('.', ' ');
                return clean.Length == 0 ? "_" : clean;
            })
            .ToList();
        if (parts.Count == 0) throw new InvalidDataException($"Nome inválido dentro do arquivo: \"{key}\"");

        var rootFull = Path.GetFullPath(root);
        var full = Path.GetFullPath(Path.Combine(new[] { rootFull }.Concat(parts).ToArray()));
        var rootWithSep = Path.EndsInDirectorySeparator(rootFull) ? rootFull : rootFull + Path.DirectorySeparatorChar;
        if (!full.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Caminho inseguro dentro do arquivo: \"{key}\"");
        return full;
    }

    // ------------------------------------------------------------------ extração

    /// <returns>Lista dos arquivos gravados no disco.</returns>
    public static List<string> Extract(string path, string? password, string destRoot,
                                       IReadOnlyCollection<string>? selection, string stripPrefix,
                                       IEnumerable<string> directoryKeys, bool overwrite, long totalBytes,
                                       IProgress<ProgressInfo>? progress, CancellationToken ct,
                                       bool viaSevenZip = false)
    {
        if (viaSevenZip)
            return SevenZipBackend.Extract(path, password, destRoot, selection, stripPrefix, overwrite, progress, ct);

        Directory.CreateDirectory(destRoot);
        foreach (var dir in directoryKeys)
            Directory.CreateDirectory(TargetPath(destRoot, dir, stripPrefix));

        var written = new List<string>();
        var reporter = new Reporter(progress, totalBytes);

        ForEachFile(path, password, k => Matches(k, selection), (entry, data) =>
        {
            var key = NormalizeKey(entry.Key);
            var target = TargetPath(destRoot, key, stripPrefix);
            reporter.Item(key);
            if (!overwrite && File.Exists(target)) { reporter.Add(entry.Size); return; }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            try
            {
                if (File.Exists(target)) File.SetAttributes(target, FileAttributes.Normal);
                using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                    Copy(data, (buf, n) => output.Write(buf, 0, n), reporter, ct);
            }
            catch
            {
                TryDelete(target);
                throw;
            }

            if (entry.LastModifiedTime is DateTime t)
                try { File.SetLastWriteTime(target, t); } catch { /* data inválida no arquivo */ }
            written.Add(target);
        }, ct);

        return written;
    }

    // ------------------------------------------------------------------ teste

    public static TestResult Test(string path, string? password, long totalBytes,
                                  IProgress<ProgressInfo>? progress, CancellationToken ct,
                                  bool viaSevenZip = false, int fileCount = 0)
    {
        if (viaSevenZip) return SevenZipBackend.Test(path, password, fileCount, progress, ct);

        var errors = new List<string>();
        var count = 0;
        var reporter = new Reporter(progress, totalBytes);
        try
        {
            ForEachFile(path, password, _ => true, (entry, data) =>
            {
                var key = NormalizeKey(entry.Key);
                reporter.Item(key);
                var crc = new Crc32();
                long size = 0;
                try
                {
                    Copy(data, (buf, n) => { crc.Append(buf.AsSpan(0, n)); size += n; }, reporter, ct);
                    if (!entry.IsEncrypted && entry.Crc != 0 && (uint)entry.Crc != crc.GetCurrentHashAsUInt32())
                        errors.Add($"{key}: CRC incorreto (arquivo corrompido)");
                    else if (entry.Size > 0 && size != entry.Size)
                        errors.Add($"{key}: tamanho incorreto ({size} de {entry.Size} bytes)");
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) when (!IsPasswordProblem(ex)) { errors.Add($"{key}: {ex.Message}"); }
                count++;
            }, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (!IsPasswordProblem(ex)) { errors.Add("Erro na estrutura do arquivo: " + ex.Message); }
        return new TestResult(count, errors);
    }

    // ------------------------------------------------------------------ criação

    /// <returns>O arquivo a abrir depois (o primeiro volume, se foi dividido).</returns>
    public static string Create(CreateOptions o, IProgress<ProgressInfo>? progress, CancellationToken ct)
    {
        o = o with { OutputPath = Path.GetFullPath(o.OutputPath), Sources = o.Sources.Select(Path.GetFullPath).ToList() };
        var info = FormatInfo.Of(o.Format);
        var needsSevenZip = o.Format == CreateFormat.Zip && (!string.IsNullOrEmpty(o.Password) || o.VolumeSize > 0);

        if (o.Format is CreateFormat.Rar or CreateFormat.SevenZip || needsSevenZip)
        {
            // As ferramentas externas acrescentam a um arquivo existente; o usuário já confirmou a substituição.
            foreach (var old in ExistingOutputs(o)) File.Delete(old);
            if (o.Format == CreateFormat.Rar) RarBackend.Create(o, progress, ct);
            else SevenZipBackend.Create(o, progress, ct);
            return FirstOutput(o) ?? throw new InvalidOperationException("O arquivo não foi criado.");
        }

        var level = info.Level ? o.Level : 6;
        CreateNative(o.OutputPath, o.Sources, o.Format, level, progress, ct);
        return o.OutputPath;
    }

    /// <summary>Arquivos que seriam substituídos pela criação (incluindo volumes antigos).</summary>
    public static List<string> ExistingOutputs(CreateOptions o)
    {
        var full = Path.GetFullPath(o.OutputPath);
        var dir = Path.GetDirectoryName(full)!;
        if (!Directory.Exists(dir)) return new List<string>();
        if (o.VolumeSize <= 0 || !FormatInfo.Of(o.Format).Volumes)
            return File.Exists(full) ? new List<string> { full } : new List<string>();

        IEnumerable<string> found = o.Format == CreateFormat.Rar
            ? Directory.EnumerateFiles(dir, Path.GetFileNameWithoutExtension(full) + ".part*.rar")
            : Directory.EnumerateFiles(dir, Path.GetFileName(full) + ".*")
                       .Where(f => System.Text.RegularExpressions.Regex.IsMatch(f, @"\.\d{3}$"));
        return found.ToList();
    }

    static string? FirstOutput(CreateOptions o)
    {
        if (o.VolumeSize <= 0) return File.Exists(o.OutputPath) ? o.OutputPath : null;
        return ExistingOutputs(o).OrderBy(f => f.Length).ThenBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
    }

    static void CreateNative(string outputPath, IReadOnlyList<string> sources, CreateFormat format, int level,
                             IProgress<ProgressInfo>? progress, CancellationToken ct)
    {
        var temp = outputPath + ".wickrar-tmp";
        var files = CollectFiles(sources, outputPath, temp);
        if (files.Count == 0) throw new InvalidOperationException("Nenhum arquivo encontrado para compactar.");

        long total = files.Sum(f => f.Length);
        var reporter = new Reporter(progress, total);

        try
        {
            using (var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
            using (var writer = OpenWriter(fs, format, level, total, files.Count))
            {
                foreach (var f in files)
                {
                    ct.ThrowIfCancellationRequested();
                    reporter.Item(f.Name);
                    using var input = new FileStream(f.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
                    using var counted = new CountingStream(input, n => reporter.Add(n), ct);
                    writer.Write(f.Name, counted, File.GetLastWriteTime(f.FullPath));
                }
            }
            File.Move(temp, outputPath, overwrite: true);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    static IWriter OpenWriter(Stream fs, CreateFormat format, int level, long total, int count) => format switch
    {
        CreateFormat.Zip => WriterFactory.OpenWriter(fs, ArchiveType.Zip,
            new ZipWriterOptions(level == 0 ? CompressionType.None : CompressionType.Deflate, level)
            {
                UseZip64 = total > 4_000_000_000L || count > 65000,
                // Marca os nomes como UTF-8 para acentos (ç, ã, é...) aparecerem certos em qualquer programa.
                ArchiveEncoding = new ArchiveEncoding { Default = System.Text.Encoding.UTF8, Forced = System.Text.Encoding.UTF8 },
            }),
        CreateFormat.TarGz => WriterFactory.OpenWriter(fs, ArchiveType.Tar, new WriterOptions(CompressionType.GZip)),
        CreateFormat.TarBz2 => WriterFactory.OpenWriter(fs, ArchiveType.Tar, new WriterOptions(CompressionType.BZip2)),
        CreateFormat.TarLz => WriterFactory.OpenWriter(fs, ArchiveType.Tar, new WriterOptions(CompressionType.LZip)),
        CreateFormat.Tar => WriterFactory.OpenWriter(fs, ArchiveType.Tar, new WriterOptions(CompressionType.None)),
        _ => throw new NotSupportedException($"Formato {format} precisa de ferramenta externa."),
    };

    sealed record SourceFile(string FullPath, string Name, long Length);

    static List<SourceFile> CollectFiles(IEnumerable<string> sources, params string[] exclude)
    {
        var result = new List<SourceFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };

        void Add(string full, string name)
        {
            if (exclude.Contains(full, StringComparer.OrdinalIgnoreCase) || !seen.Add(name)) return;
            result.Add(new SourceFile(full, name, new FileInfo(full).Length));
        }

        foreach (var src in sources)
        {
            var full = Path.GetFullPath(src);
            if (File.Exists(full))
            {
                Add(full, Path.GetFileName(full));
            }
            else if (Directory.Exists(full))
            {
                var trimmed = Path.TrimEndingDirectorySeparator(full);
                var baseDir = Path.GetDirectoryName(trimmed) ?? trimmed;
                foreach (var f in Directory.EnumerateFiles(trimmed, "*", options))
                    Add(f, Path.GetRelativePath(baseDir, f).Replace('\\', '/'));
            }
        }
        return result;
    }

    // ------------------------------------------------------------------ utilidades

    static void Copy(Stream src, Action<byte[], int> sink, Reporter reporter, CancellationToken ct)
    {
        var buffer = new byte[BufferSize];
        int n;
        while ((n = src.Read(buffer, 0, buffer.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            sink(buffer, n);
            reporter.Add(n);
        }
    }

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* ignorado */ }
    }

    /// <summary>Limita os avisos de progresso para não travar a interface.</summary>
    sealed class Reporter(IProgress<ProgressInfo>? progress, long total)
    {
        readonly Stopwatch _clock = Stopwatch.StartNew();
        long _done;
        string _item = "";

        public void Item(string name) { _item = name; Report(force: false); }

        public void Add(long bytes) { _done += bytes; Report(force: false); }

        void Report(bool force)
        {
            if (progress == null || (!force && _clock.ElapsedMilliseconds < 60)) return;
            _clock.Restart();
            progress.Report(new ProgressInfo(_item, _done, total));
        }
    }

    sealed class CountingStream(Stream inner, Action<int> onRead, CancellationToken ct) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            ct.ThrowIfCancellationRequested();
            var n = inner.Read(buffer, offset, count);
            if (n > 0) onRead(n);
            return n;
        }
    }
}
