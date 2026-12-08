using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace WickRAR;

public partial class MainWindow : Window
{
    string? _archivePath;
    string? _password;
    ArchiveSummary? _summary;
    string _folder = "";              // pasta atual dentro do arquivo ("" = raiz)
    CancellationTokenSource? _cts;
    bool _busy;
    string _sortBy = "Name";
    bool _sortAscending = true;

    public MainWindow()
    {
        InitializeComponent();
        UpdateUi();
    }

    // =============================================================== abrir

    public async Task<bool> OpenArchiveAsync(string path, string? knownPassword = null)
    {
        path = Path.GetFullPath(path);
        if (!File.Exists(path)) { ShowError($"Arquivo não encontrado:\n{path}"); return false; }

        string? password = knownPassword;
        while (true)
        {
            SetBusy(true, $"Lendo {Path.GetFileName(path)}...", cancellable: false);
            try
            {
                var pw = password;
                var summary = await Task.Run(() => ArchiveService.Read(path, pw));
                _archivePath = path;
                _password = password;
                _summary = summary;
                _folder = "";
                Refresh();
                var files = summary.Entries.Count(x => !x.IsDirectory);
                StatusText.Text = $"{summary.Format} • {files:N0} arquivo(s) • {ArchiveItem.FormatSize(summary.Entries.Sum(x => x.Size))}";
                return true;
            }
            catch (Exception ex) when (ArchiveService.IsPasswordProblem(ex))
            {
                SetBusy(false);
                password = PasswordWindow.Ask(this, Path.GetFileName(path), wrongBefore: password != null);
                if (password == null) { StatusText.Text = "Abertura cancelada"; return false; }
            }
            catch (Exception ex)
            {
                SetBusy(false);
                ShowError($"Não foi possível abrir \"{Path.GetFileName(path)}\".\nTalvez não seja um arquivo compactado ou esteja corrompido.", ex);
                return false;
            }
            finally
            {
                SetBusy(false);
            }
        }
    }

    // =============================================================== extrair

    /// <summary>Usado pelo menu do botão direito do Windows.</summary>
    public async Task QuickExtractAsync(string archivePath, bool intoSubfolder)
    {
        if (!await OpenArchiveAsync(archivePath)) return;
        var dir = Path.GetDirectoryName(_archivePath)!;
        var dest = intoSubfolder ? Path.Combine(dir, ArchiveService.BaseName(_archivePath!)) : dir;
        await ExtractAsync(dest, useSelection: false, openFolderAfter: false);
    }

    async Task<List<string>?> ExtractAsync(string dest, bool useSelection, bool openFolderAfter)
    {
        if (_archivePath == null || _summary == null) return null;

        var selection = useSelection ? SelectedKeys() : null;
        var strip = selection == null ? "" : _folder;
        var wanted = _summary.Entries.Where(e => ArchiveService.Matches(e.Key, selection)).ToList();
        if (!EnsurePassword(wanted)) return null;

        // Pergunta antes de substituir arquivos que já existem.
        var overwrite = true;
        var existing = 0;
        try
        {
            existing = wanted.Where(e => !e.IsDirectory)
                             .Count(e => File.Exists(ArchiveService.TargetPath(dest, e.Key, strip)));
        }
        catch { /* nomes inválidos serão reportados na extração */ }
        if (existing > 0)
        {
            var answer = MessageBox.Show(this,
                $"{existing:N0} arquivo(s) já existem em:\n{dest}\n\nSim = substituir   •   Não = pular os existentes   •   Cancelar = parar",
                "Substituir arquivos?", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Cancel) return null;
            overwrite = answer == MessageBoxResult.Yes;
        }

        var total = wanted.Where(e => !e.IsDirectory).Sum(e => e.Size);
        var dirs = wanted.Where(e => e.IsDirectory).Select(e => e.Key).ToList();
        var (path, password, via7z) = (_archivePath, _password, _summary.ViaSevenZip);
        var token = SetBusy(true, "Extraindo...", cancellable: true);
        var progress = MakeProgress("Extraindo");
        try
        {
            var written = await Task.Run(() =>
                ArchiveService.Extract(path, password, dest, selection, strip, dirs, overwrite, total, progress, token, via7z));
            StatusText.Text = $"{written.Count:N0} arquivo(s) extraído(s) para {dest}";
            if (openFolderAfter) OpenInExplorer(dest);
            return written;
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "Extração cancelada";
        }
        catch (Exception ex) when (ArchiveService.IsPasswordProblem(ex))
        {
            _password = null;
            ShowError("Senha incorreta (ou o arquivo está corrompido).", ex);
        }
        catch (Exception ex)
        {
            ShowError("Erro ao extrair.", ex);
        }
        finally
        {
            SetBusy(false);
        }
        return null;
    }

    bool EnsurePassword(IEnumerable<EntryInfo> entries)
    {
        if (_password != null || !entries.Any(e => e.IsEncrypted)) return true;
        _password = PasswordWindow.Ask(this, Path.GetFileName(_archivePath!), wrongBefore: false);
        return _password != null;
    }

    List<string>? SelectedKeys()
    {
        var keys = FileList.SelectedItems.Cast<ArchiveItem>().Select(i => i.Key).ToList();
        return keys.Count == 0 ? null : keys;
    }

    async void ExtractTo_Click(object sender, RoutedEventArgs e)
    {
        if (_archivePath == null) return;
        var dlg = new OpenFolderDialog
        {
            Title = "Extrair para qual pasta?",
            InitialDirectory = Path.GetDirectoryName(_archivePath),
        };
        if (dlg.ShowDialog(this) == true)
            await ExtractAsync(dlg.FolderName, useSelection: true, openFolderAfter: true);
    }

    async void ExtractHere_Click(object sender, RoutedEventArgs e)
    {
        if (_archivePath == null) return;
        var dest = Path.Combine(Path.GetDirectoryName(_archivePath)!, ArchiveService.BaseName(_archivePath));
        await ExtractAsync(dest, useSelection: true, openFolderAfter: true);
    }

    // =============================================================== ver / abrir item

    async void View_Click(object sender, RoutedEventArgs e)
    {
        if (FileList.SelectedItem is ArchiveItem item) await OpenItemAsync(item);
    }

    async void FileList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is ArchiveItem item) await OpenItemAsync(item);
    }

    async Task OpenItemAsync(ArchiveItem item)
    {
        if (item.IsFolder)
        {
            _folder = item.Key;
            Refresh();
            return;
        }

        // Extrai para uma pasta temporária e abre com o programa padrão do Windows.
        var temp = Path.Combine(Path.GetTempPath(), "WickRAR", Guid.NewGuid().ToString("N")[..8]);
        var keep = FileList.SelectedItems.Cast<ArchiveItem>().ToList();
        FileList.SelectedItems.Clear();
        FileList.SelectedItems.Add(item);
        var written = await ExtractAsync(temp, useSelection: true, openFolderAfter: false);
        FileList.SelectedItems.Clear();
        foreach (var k in keep) FileList.SelectedItems.Add(k);

        if (written is { Count: > 0 })
        {
            try { Process.Start(new ProcessStartInfo(written[0]) { UseShellExecute = true }); }
            catch (Exception ex) { ShowError("O Windows não conseguiu abrir este arquivo.", ex); }
        }
    }

    // =============================================================== testar / info

    async void Test_Click(object sender, RoutedEventArgs e)
    {
        if (_archivePath == null || _summary == null) return;
        if (!EnsurePassword(_summary.Entries)) return;

        var (path, password, via7z) = (_archivePath, _password, _summary.ViaSevenZip);
        var total = _summary.Entries.Where(x => !x.IsDirectory).Sum(x => x.Size);
        var count = _summary.Entries.Count(x => !x.IsDirectory);
        var token = SetBusy(true, "Testando...", cancellable: true);
        var progress = MakeProgress("Testando");
        try
        {
            var result = await Task.Run(() => ArchiveService.Test(path, password, total, progress, token, via7z, count));
            if (result.Errors.Count == 0)
            {
                StatusText.Text = "Nenhum erro encontrado";
                MessageBox.Show(this, $"Nenhum erro encontrado.\n\n{result.FilesChecked:N0} arquivo(s) verificados.",
                    "WickRAR - Teste", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                StatusText.Text = $"{result.Errors.Count} erro(s) encontrado(s)";
                var list = string.Join("\n", result.Errors.Take(15));
                if (result.Errors.Count > 15) list += $"\n... e mais {result.Errors.Count - 15}";
                MessageBox.Show(this, $"Foram encontrados problemas:\n\n{list}", "WickRAR - Teste",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (OperationCanceledException) { StatusText.Text = "Teste cancelado"; }
        catch (Exception ex) when (ArchiveService.IsPasswordProblem(ex))
        {
            _password = null;
            ShowError("Senha incorreta.", ex);
        }
        catch (Exception ex) { ShowError("Erro ao testar o arquivo.", ex); }
        finally { SetBusy(false); }
    }

    void Info_Click(object sender, RoutedEventArgs e)
    {
        if (_archivePath == null || _summary == null) return;
        var s = _summary;
        long original = s.Entries.Sum(x => x.Size);
        long packed = s.Entries.Sum(x => x.Packed);
        if (packed <= 0) packed = new FileInfo(_archivePath).Length;
        var ratio = original > 0 ? packed * 100.0 / original : 100;

        var text =
            $"Arquivo:  {Path.GetFileName(_archivePath)}\n" +
            $"Local:  {Path.GetDirectoryName(_archivePath)}\n\n" +
            $"Formato:  {s.Format}\n" +
            $"Lido por:  {(s.ViaSevenZip ? "7-Zip" : "leitor interno do WickRAR")}\n" +
            $"Sólido:  {(s.IsSolid ? "sim" : "não")}\n" +
            $"Criptografado:  {(s.Entries.Any(x => x.IsEncrypted) ? "sim" : "não")}\n\n" +
            $"Arquivos:  {s.Entries.Count(x => !x.IsDirectory):N0}\n" +
            $"Pastas:  {s.Entries.Count(x => x.IsDirectory):N0}\n" +
            $"Tamanho original:  {ArchiveItem.FormatSize(original)}\n" +
            $"Tamanho compactado:  {ArchiveItem.FormatSize(packed)}  ({ratio:0}% do original)";
        MessageBox.Show(this, text, "WickRAR - Informações", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // =============================================================== compactar

    void Add_Click(object sender, RoutedEventArgs e) => _ = CreateFromAsync(Array.Empty<string>());

    public async Task<bool> CreateFromAsync(IReadOnlyList<string> sources)
    {
        var dlg = new CreateArchiveWindow(sources) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.Result is not { } options) return false;

        var token = SetBusy(true, "Compactando...", cancellable: true);
        var progress = MakeProgress("Compactando");
        string? created = null;
        try
        {
            created = await Task.Run(() => ArchiveService.Create(options, progress, token));
        }
        catch (OperationCanceledException) { StatusText.Text = "Compactação cancelada"; }
        catch (Exception ex) { ShowError("Erro ao compactar.", ex); }
        finally { SetBusy(false); }

        if (created == null) return false;
        var opened = await OpenArchiveAsync(created, options.Password);
        if (opened) StatusText.Text = $"Criado: {created}";
        return true;
    }

    // =============================================================== navegação e lista

    void Refresh()
    {
        if (_summary == null) { UpdateUi(); return; }

        var prefix = _folder.Length == 0 ? "" : _folder + "/";
        var items = new Dictionary<string, ArchiveItem>(StringComparer.OrdinalIgnoreCase);

        foreach (var e in _summary.Entries)
        {
            if (!e.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var rest = e.Key[prefix.Length..];
            if (rest.Length == 0) continue;

            var slash = rest.IndexOf('/');
            if (slash >= 0 || e.IsDirectory)
            {
                var name = slash >= 0 ? rest[..slash] : rest;
                var key = prefix + name;
                if (!items.TryGetValue("D:" + key, out var folder))
                    items["D:" + key] = folder = new ArchiveItem { Key = key, Name = name, IsFolder = true };
                if (!e.IsDirectory) { folder.Size += e.Size; folder.Packed += e.Packed; }
                if (e.Modified > folder.Modified || folder.Modified == null) folder.Modified = e.Modified;
            }
            else
            {
                items["F:" + e.Key] = new ArchiveItem
                {
                    Key = e.Key, Name = rest, Size = e.Size, Packed = e.Packed,
                    Modified = e.Modified, IsEncrypted = e.IsEncrypted,
                };
            }
        }

        FileList.ItemsSource = Sort(items.Values).ToList();
        UpdateUi();
    }

    IEnumerable<ArchiveItem> Sort(IEnumerable<ArchiveItem> list)
    {
        var folders = list.OrderByDescending(i => i.IsFolder);
        Func<ArchiveItem, object?> key = _sortBy switch
        {
            "Size" => i => i.Size,
            "Packed" => i => i.Packed,
            "TypeText" => i => i.TypeText,
            "Modified" => i => i.Modified,
            _ => i => i.Name,
        };
        var cmp = Comparer<object?>.Create((a, b) => a is string sa && b is string sb
            ? StringComparer.CurrentCultureIgnoreCase.Compare(sa, sb)
            : Comparer<object?>.Default.Compare(a, b));
        return _sortAscending ? folders.ThenBy(key, cmp) : folders.ThenByDescending(key, cmp);
    }

    void Header_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not GridViewColumnHeader { Tag: string tag }) return;
        _sortAscending = _sortBy != tag || !_sortAscending;
        _sortBy = tag;
        Refresh();
    }

    void Up_Click(object sender, RoutedEventArgs e) => GoUp();

    void GoUp()
    {
        if (_folder.Length == 0) return;
        var old = _folder;
        var cut = _folder.LastIndexOf('/');
        _folder = cut < 0 ? "" : _folder[..cut];
        Refresh();
        // Mantém selecionada a pasta de onde viemos.
        var back = FileList.Items.Cast<ArchiveItem>().FirstOrDefault(i => i.Key == old);
        if (back != null) { FileList.SelectedItem = back; FileList.ScrollIntoView(back); }
    }

    void UpdateUi()
    {
        var open = _summary != null;
        EmptyState.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
        foreach (var b in new[] { ExtractToButton, ExtractHereButton, TestButton, ViewButton, InfoButton })
            b.IsEnabled = open;
        UpButton.IsEnabled = open && _folder.Length > 0;
        Toolbar.IsEnabled = !_busy;
        FileList.IsEnabled = !_busy;

        if (_archivePath != null)
        {
            PathText.Text = _folder.Length == 0 ? _archivePath : _archivePath + "\\" + _folder.Replace('/', '\\');
            Title = $"{Path.GetFileName(_archivePath)} - WickRAR";
        }
    }

    // =============================================================== teclado e arrastar

    async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_busy) return;
        if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Open_Click(this, e); return; }
        if (e.OriginalSource is TextBox) return;
        if (e.Key == Key.Back && _summary != null) { e.Handled = true; GoUp(); }
        else if (e.Key == Key.Enter && FileList.SelectedItem is ArchiveItem item) { e.Handled = true; await OpenItemAsync(item); }
    }

    void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = !_busy && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    async void Window_Drop(object sender, DragEventArgs e)
    {
        if (_busy || e.Data.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0) return;
        if (paths.Length == 1 && ArchiveService.LooksLikeArchive(paths[0]))
            await OpenArchiveAsync(paths[0]);
        else
            await CreateFromAsync(paths);
    }

    async void Open_Click(object sender, RoutedEventArgs e)
    {
        var exts = string.Join(";", ArchiveService.ArchiveExtensions.Select(x => "*" + x));
        var dlg = new OpenFileDialog
        {
            Title = "Abrir arquivo compactado",
            Filter = $"Arquivos compactados|{exts};*.001|Todos os arquivos|*.*",
        };
        if (dlg.ShowDialog(this) == true) await OpenArchiveAsync(dlg.FileName);
    }

    // =============================================================== opções

    void Options_Click(object sender, RoutedEventArgs e)
    {
        OptionsButton.ContextMenu.PlacementTarget = OptionsButton;
        OptionsButton.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        OptionsButton.ContextMenu.IsOpen = true;
    }

    void Integrate_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ShellIntegration.Install();
            MessageBox.Show(this,
                "Pronto! Agora você tem:\n\n" +
                "• Botão direito em arquivos .rar/.zip/.7z/...: Abrir com WickRAR, Extrair aqui, Extrair para pasta\n" +
                "• Botão direito em qualquer arquivo ou pasta: Adicionar ao WickRAR\n" +
                "• Enviar para → WickRAR (para compactar vários itens de uma vez)\n" +
                "• Atalho no Menu Iniciar\n\n" +
                "No Windows 11 os itens ficam em \"Mostrar mais opções\" (ou Shift + botão direito).\n" +
                "Obs.: se você mover o WickRAR.exe de lugar, faça a integração de novo.",
                "WickRAR", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { ShowError("Não foi possível integrar ao Windows.", ex); }
    }

    void Unintegrate_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ShellIntegration.Uninstall();
            MessageBox.Show(this, "Integração removida.", "WickRAR", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { ShowError("Não foi possível remover a integração.", ex); }
    }

    void About_Click(object sender, RoutedEventArgs e)
    {
        var version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "?";
        string Tool(string? exe) => exe != null ? "instalado" : "não encontrado";
        MessageBox.Show(this,
            $"WickRAR {version}\n" +
            "Criado por WickSouth\n" +
            "Copyright © 2026 WickSouth — Licença MIT\n\n" +
            "Abre: RAR, ZIP, 7Z, TAR, GZ, BZ2, XZ, LZ, ISO, CAB, WIM, ARJ, LZH e outros\n" +
            "Cria: RAR, 7Z, ZIP, TAR.GZ, TAR.BZ2, TAR.LZ e TAR\n\n" +
            $"WinRAR (para criar RAR): {Tool(ExternalTools.Rar)}\n" +
            $"7-Zip (para 7Z, ZIP com senha e formatos extras): {Tool(ExternalTools.SevenZip)}\n\n" +
            "Usa SharpCompress (MIT, © Adam Hathcock) e .NET (MIT, © .NET Foundation).\n" +
            "RAR é um formato de Alexander Roshal; o WinRAR tem licença própria.\n" +
            "Veja LICENSE.txt e THIRD-PARTY-NOTICES.txt na pasta do programa.",
            "Sobre o WickRAR", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // =============================================================== estado ocupado / progresso

    CancellationToken SetBusy(bool busy, string? text = null, bool cancellable = false)
    {
        _busy = busy;
        if (busy)
        {
            _cts = new CancellationTokenSource();
            StatusText.Text = text ?? "";
            ProgressBar.Visibility = Visibility.Visible;
            ProgressBar.IsIndeterminate = !cancellable;
            ProgressBar.Value = 0;
            CancelButton.Visibility = cancellable ? Visibility.Visible : Visibility.Collapsed;
            Mouse.OverrideCursor = cancellable ? null : Cursors.Wait;
        }
        else
        {
            ProgressBar.Visibility = Visibility.Collapsed;
            CancelButton.Visibility = Visibility.Collapsed;
            Mouse.OverrideCursor = null;
        }
        UpdateUi();
        return _cts?.Token ?? CancellationToken.None;
    }

    Progress<ProgressInfo> MakeProgress(string verb) => new(p =>
    {
        if (!_busy) return;
        var pct = p.Total > 0 ? Math.Min(100, p.Done * 100.0 / p.Total) : 0;
        ProgressBar.Value = pct;
        StatusText.Text = p.CurrentItem.Length > 0 ? $"{verb}: {p.CurrentItem}" : $"{verb}... {pct:0}%";
    });

    void Cancel_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _cts?.Cancel();
        base.OnClosing(e);
    }

    // =============================================================== utilidades

    static void OpenInExplorer(string folder)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true }); }
        catch { /* ignorado */ }
    }

    void ShowError(string message, Exception? ex = null)
    {
        StatusText.Text = message.Split('\n')[0];
        var detail = ex == null ? "" : "\n\nDetalhes: " + ex.Message;
        MessageBox.Show(this, message + detail, "WickRAR", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
