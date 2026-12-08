using System.Globalization;
using System.Windows.Media;

namespace WickRAR;

/// <summary>Uma linha da lista: um arquivo ou uma pasta dentro do arquivo compactado.</summary>
public sealed class ArchiveItem
{
    static readonly Brush FolderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xE8, 0xA3, 0x17)));
    static readonly Brush FileBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x6B, 0x68, 0x80)));
    static readonly Brush LockBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xB9, 0x1C, 0x1C)));

    public required string Key { get; init; }
    public required string Name { get; init; }
    public bool IsFolder { get; init; }
    public long Size { get; set; }
    public long Packed { get; set; }
    public DateTime? Modified { get; set; }
    public bool IsEncrypted { get; set; }

    public string Glyph => IsFolder ? "" : IsEncrypted ? "" : "";
    public Brush GlyphBrush => IsFolder ? FolderBrush : IsEncrypted ? LockBrush : FileBrush;
    public string SizeText => FormatSize(Size);
    public string PackedText => Packed > 0 ? FormatSize(Packed) : "";
    public string ModifiedText => Modified?.ToString("g", CultureInfo.CurrentCulture) ?? "";

    public string TypeText
    {
        get
        {
            if (IsFolder) return "Pasta de arquivos";
            var ext = Path.GetExtension(Name).TrimStart('.');
            return ext.Length == 0 ? "Arquivo" : "Arquivo " + ext.ToUpperInvariant();
        }
    }

    public static string FormatSize(long bytes)
    {
        string[] units = { "bytes", "KB", "MB", "GB", "TB" };
        double v = bytes;
        var u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return u == 0 ? $"{bytes:N0} bytes" : v.ToString(v < 10 ? "0.0" : "0", CultureInfo.CurrentCulture) + " " + units[u];
    }

    static Brush Freeze(Brush b) { b.Freeze(); return b; }
}
