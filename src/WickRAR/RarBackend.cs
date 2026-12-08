namespace WickRAR;

/// <summary>
/// Cria arquivos .rar chamando o Rar.exe do WinRAR instalado no computador.
/// O formato RAR é proprietário: só o WinRAR pode criá-lo, e o uso dele segue a licença do WinRAR.
/// </summary>
public static class RarBackend
{
    public static void Create(CreateOptions o, IProgress<ProgressInfo>? progress, CancellationToken ct)
    {
        var exe = ExternalTools.Rar
            ?? throw new InvalidOperationException("O WinRAR não está instalado. Ele é necessário para criar arquivos .rar.");

        var args = new List<string>
        {
            "a",
            "-ep1",                                                   // guarda "Pasta\arquivo", sem o caminho completo
            "-ma5",                                                   // formato RAR5
            "-m" + (o.Level switch { 0 => 0, 1 => 1, 9 => 5, _ => 3 }),
            "-y",
        };
        if (o.Solid) args.Add("-s");
        // Obs.: não usar "-p-" — no WinRAR 7 ele vira a senha "-". A entrada fica fechada, então nunca há pergunta.
        if (!string.IsNullOrEmpty(o.Password)) args.Add((o.EncryptNames ? "-hp" : "-p") + o.Password);
        if (o.VolumeSize > 0) args.Add($"-v{o.VolumeSize}b");
        if (o.RecoveryRecord) args.Add("-rr3%");
        args.Add("--");
        args.Add(o.OutputPath);
        args.AddRange(o.Sources);

        var r = ExternalTools.Run(exe, args, pct => progress?.Report(new ProgressInfo("", pct, 100)), ct);
        if (r.ExitCode > 1) throw new InvalidOperationException(ExternalTools.Summarize(r));
    }
}
