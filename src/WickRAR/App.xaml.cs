using System.Windows;

namespace WickRAR;

/// <summary>
/// Linha de comando:
///   WickRAR.exe                         abre a janela vazia
///   WickRAR.exe arquivo.rar             abre o arquivo
///   WickRAR.exe --add itens...          compactar (menu "Enviar para" / botão direito)
///   WickRAR.exe --extract-here arq      extrair na mesma pasta do arquivo
///   WickRAR.exe --extract-folder arq    extrair para a pasta "nome\"
///   WickRAR.exe --integrate             (instalador) adiciona o menu do botão direito
///   WickRAR.exe --unintegrate           (desinstalador) remove o menu do botão direito e atalhos
/// </summary>
public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, a) =>
        {
            MessageBox.Show(a.Exception.Message, "WickRAR - erro inesperado", MessageBoxButton.OK, MessageBoxImage.Error);
            a.Handled = true;
        };

        // Chamados pelo instalador/desinstalador: só mexem no registro, sem abrir janela.
        if (e.Args.Length == 1 && e.Args[0] is "--integrate" or "--unintegrate")
        {
            try
            {
                if (e.Args[0] == "--integrate") ShellIntegration.Install(createShortcuts: false);
                else ShellIntegration.Uninstall();
            }
            catch { /* o instalador não deve falhar por isso */ }
            Shutdown();
            return;
        }

        var window = new MainWindow();
        MainWindow = window;
        window.Show();

        var args = e.Args;
        if (args.Length == 0) return;

        switch (args[0].ToLowerInvariant())
        {
            case "--add":
                await window.CreateFromAsync(args.Skip(1).ToList());
                Shutdown();
                break;
            case "--extract-here" when args.Length > 1:
                await window.QuickExtractAsync(args[1], intoSubfolder: false);
                Shutdown();
                break;
            case "--extract-folder" when args.Length > 1:
                await window.QuickExtractAsync(args[1], intoSubfolder: true);
                Shutdown();
                break;
            default:
                await window.OpenArchiveAsync(args[0]);
                break;
        }
    }
}
