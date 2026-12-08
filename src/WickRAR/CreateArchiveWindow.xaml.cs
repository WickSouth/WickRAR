using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace WickRAR;

public partial class CreateArchiveWindow : Window
{
    static readonly string[] Levels = { "Armazenar (sem compressão)", "Mais rápida", "Normal", "Máxima" };
    static readonly int[] LevelValues = { 0, 1, 6, 9 };
    static readonly string[] Volumes =
        { "Não dividir", "10 MB", "100 MB", "700 MB (CD)", "1 GB", "4092 MB (FAT32)", "4480 MB (DVD)" };

    readonly Settings _settings = Settings.Load();
    readonly Dictionary<CreateFormat, RadioButton> _radios = new();
    string _lastSuggestion = "";
    CreateFormat _format;

    public ObservableCollection<string> Sources { get; } = new();

    /// <summary>Preenchido quando o usuário clica em Compactar.</summary>
    public CreateOptions? Result { get; private set; }

    public CreateArchiveWindow(IEnumerable<string> sources)
    {
        InitializeComponent();

        LevelBox.ItemsSource = Levels;
        LevelBox.SelectedIndex = Math.Clamp(_settings.LastLevelIndex, 0, Levels.Length - 1);
        VolumeBox.ItemsSource = Volumes;
        VolumeBox.SelectedIndex = 0;
        SolidCheck.IsChecked = _settings.LastSolid;
        RecoveryCheck.IsChecked = _settings.LastRecovery;

        foreach (var f in FormatInfo.All)
        {
            var label = f.Label + f.Tool switch
            {
                ExternalTool.WinRar => f.Available ? "   (via WinRAR)" : "   (requer WinRAR)",
                ExternalTool.SevenZip => f.Available ? "   (via 7-Zip)" : "   (requer 7-Zip)",
                _ => "",
            };
            var radio = new RadioButton { Content = label, IsEnabled = f.Available, Margin = new Thickness(0, 3, 0, 3), GroupName = "fmt" };
            var format = f.Format;
            radio.Checked += (_, _) => SetFormat(format);
            _radios[f.Format] = radio;
            FormatPanel.Children.Add(radio);
        }

        SourcesList.ItemsSource = Sources;
        AddSources(sources);
        Sources.CollectionChanged += (_, _) => Suggest();

        var initial = FormatInfo.Of(_settings.LastFormat).Available ? _settings.LastFormat
                    : FormatInfo.All.First(f => f.Available).Format;
        _format = initial;
        Suggest();
        _radios[initial].IsChecked = true;
        SetFormat(initial);
    }

    // ------------------------------------------------------------------ formato e opções

    void SetFormat(CreateFormat format)
    {
        var text = OutputBox.Text;
        var wasSuggestion = text == _lastSuggestion;
        var oldExt = FormatInfo.Of(_format).Extension;
        _format = format;
        var info = FormatInfo.Of(format);

        if (text.Length > 0)
        {
            foreach (var ext in FormatInfo.All.Select(f => f.Extension).OrderByDescending(e => e.Length).Prepend(oldExt))
                if (text.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) { text = text[..^ext.Length]; break; }
            OutputBox.Text = text + info.Extension;
            if (wasSuggestion) _lastSuggestion = OutputBox.Text;
        }

        var sevenZip = ExternalTools.SevenZip != null;
        var zipExtras = format != CreateFormat.Zip || sevenZip;   // ZIP com senha/volumes usa o 7-Zip
        LevelBox.IsEnabled = info.Level;
        VolumeBox.IsEnabled = info.Volumes && zipExtras;
        SolidCheck.IsEnabled = info.Solid;
        RecoveryCheck.IsEnabled = info.Recovery;
        PasswordBox1.IsEnabled = PasswordBox2.IsEnabled = info.Password && zipExtras;
        EncryptNamesCheck.IsEnabled = info.EncryptNames;

        FormatNote.Text = format switch
        {
            CreateFormat.Rar => "RAR é criado pelo WinRAR instalado no seu computador (o formato é exclusivo dele). " +
                                "Para continuar usando depois do período de avaliação, o WinRAR precisa de licença.",
            CreateFormat.SevenZip => "7Z normalmente comprime tanto quanto ou mais que o RAR. Criado pelo 7-Zip (gratuito, código aberto).",
            CreateFormat.Zip => sevenZip
                ? "ZIP abre em qualquer computador sem instalar nada. Com senha, usa criptografia AES-256 (via 7-Zip)."
                : "ZIP abre em qualquer computador sem instalar nada. Instale o 7-Zip para poder usar senha e volumes.",
            _ => "Formato comum no Linux/macOS. Não suporta senha nem divisão em volumes.",
        };
    }

    // ------------------------------------------------------------------ itens e nome

    void AddSources(IEnumerable<string> paths)
    {
        foreach (var p in paths)
        {
            var full = Path.GetFullPath(p);
            if ((File.Exists(full) || Directory.Exists(full)) && !Sources.Contains(full, StringComparer.OrdinalIgnoreCase))
                Sources.Add(full);
        }
    }

    /// <summary>Sugere um nome, mas não apaga o que o usuário digitou.</summary>
    void Suggest()
    {
        if (OutputBox.Text.Length > 0 && OutputBox.Text != _lastSuggestion) return;

        string dir, name;
        if (Sources.Count == 0)
        {
            dir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            name = "Novo arquivo";
        }
        else
        {
            var first = Path.TrimEndingDirectorySeparator(Sources[0]);
            dir = Path.GetDirectoryName(first) ?? first;
            name = Sources.Count == 1
                ? (Directory.Exists(first) ? Path.GetFileName(first) : Path.GetFileNameWithoutExtension(first))
                : Path.GetFileName(Path.TrimEndingDirectorySeparator(dir));
            if (string.IsNullOrEmpty(name)) name = "Arquivo";
        }
        _lastSuggestion = Path.Combine(dir, name + FormatInfo.Of(_format).Extension);
        OutputBox.Text = _lastSuggestion;
    }

    void Browse_Click(object sender, RoutedEventArgs e)
    {
        var info = FormatInfo.Of(_format);
        string? dir = null;
        try { dir = Path.GetDirectoryName(Path.GetFullPath(OutputBox.Text)); } catch { /* nome inválido */ }
        var dlg = new SaveFileDialog
        {
            Title = "Salvar arquivo compactado como",
            Filter = $"Arquivo {info.Label}|*{info.Extension}",
            FileName = Path.GetFileName(OutputBox.Text),
            InitialDirectory = dir,
            OverwritePrompt = false,
        };
        if (dlg.ShowDialog(this) == true) OutputBox.Text = dlg.FileName;
    }

    void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Escolha os arquivos", Multiselect = true };
        if (dlg.ShowDialog(this) == true) AddSources(dlg.FileNames);
    }

    void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Escolha as pastas", Multiselect = true };
        if (dlg.ShowDialog(this) == true) AddSources(dlg.FolderNames);
    }

    void Remove_Click(object sender, RoutedEventArgs e)
    {
        foreach (var s in SourcesList.SelectedItems.Cast<string>().ToList()) Sources.Remove(s);
    }

    void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths) AddSources(paths);
        e.Handled = true;
    }

    // ------------------------------------------------------------------ confirmar

    /// <summary>"Não dividir" → 0; "100 MB" → 100*1024*1024; "4092 MB (FAT32)" → ...; null se inválido.</summary>
    static long? ParseVolume(string text)
    {
        text = text.Trim();
        if (text.Length == 0 || text.StartsWith("Não", StringComparison.OrdinalIgnoreCase)) return 0;
        var m = Regex.Match(text, @"^(\d+(?:[.,]\d+)?)\s*(KB|MB|GB|K|M|G)?", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        var value = double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
        var unit = m.Groups[2].Value.ToUpperInvariant();
        double mult = unit.StartsWith('K') ? 1024 : unit.StartsWith('G') ? 1024d * 1024 * 1024 : 1024d * 1024;
        var bytes = (long)(value * mult);
        return bytes >= 64 * 1024 ? bytes : null;   // volumes muito pequenos não fazem sentido
    }

    void Warn(string text) => MessageBox.Show(this, text, "WickRAR", MessageBoxButton.OK, MessageBoxImage.Warning);

    void Ok_Click(object sender, RoutedEventArgs e)
    {
        var info = FormatInfo.Of(_format);
        if (Sources.Count == 0) { Warn("Adicione pelo menos um arquivo ou pasta."); return; }

        string full;
        try { full = Path.GetFullPath(OutputBox.Text.Trim()); }
        catch { Warn("O nome do arquivo não é válido."); return; }
        if (!Directory.Exists(Path.GetDirectoryName(full))) { Warn("A pasta de destino não existe."); return; }
        if (Sources.Any(s => string.Equals(s, full, StringComparison.OrdinalIgnoreCase)))
        { Warn("O arquivo de destino não pode ser um dos itens a compactar."); return; }

        string? password = null;
        if (PasswordBox1.IsEnabled && (PasswordBox1.Password.Length > 0 || PasswordBox2.Password.Length > 0))
        {
            if (PasswordBox1.Password != PasswordBox2.Password) { Warn("As senhas não são iguais."); PasswordBox2.Focus(); return; }
            password = PasswordBox1.Password;
        }

        long volume = 0;
        if (VolumeBox.IsEnabled)
        {
            var parsed = ParseVolume(VolumeBox.Text);
            if (parsed == null) { Warn("Tamanho de volume inválido. Exemplo: 250 MB (mínimo 64 KB)."); VolumeBox.Focus(); return; }
            volume = parsed.Value;
        }

        var options = new CreateOptions(
            full, Sources.ToList(), _format,
            LevelValues[Math.Max(0, LevelBox.SelectedIndex)],
            password,
            EncryptNames: password != null && EncryptNamesCheck.IsEnabled && EncryptNamesCheck.IsChecked == true,
            Solid: SolidCheck.IsEnabled && SolidCheck.IsChecked == true,
            VolumeSize: volume,
            RecoveryRecord: RecoveryCheck.IsEnabled && RecoveryCheck.IsChecked == true);

        var existing = ArchiveService.ExistingOutputs(options);
        if (existing.Count > 0)
        {
            var names = string.Join("\n", existing.Take(5).Select(Path.GetFileName));
            if (existing.Count > 5) names += $"\n... e mais {existing.Count - 5}";
            if (MessageBox.Show(this, $"Já existe(m):\n{names}\n\nSubstituir?", "WickRAR",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;
        }

        _settings.LastFormat = _format;
        _settings.LastLevelIndex = LevelBox.SelectedIndex;
        if (info.Solid) _settings.LastSolid = SolidCheck.IsChecked == true;
        if (info.Recovery) _settings.LastRecovery = RecoveryCheck.IsChecked == true;
        _settings.Save();

        Result = options;
        DialogResult = true;
    }
}
