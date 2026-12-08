using WickRAR;
var root = Path.Combine(AppContext.BaseDirectory, "work");
if (Directory.Exists(root)) Directory.Delete(root, true);
var src = Directory.CreateDirectory(Path.Combine(root, "Minha Pasta ção")).FullName;
Directory.CreateDirectory(Path.Combine(src, "sub", "vazia"));
File.WriteAllText(Path.Combine(src, "olá.txt"), string.Concat(Enumerable.Repeat("WickRAR teste ", 5000)));
File.WriteAllText(Path.Combine(src, "sub", "olá.txt"), "outro olá");
var rnd = new Random(1); var big = new byte[3_000_000]; rnd.NextBytes(big);
File.WriteAllBytes(Path.Combine(src, "sub", "aleatorio.bin"), big);
int fails = 0;
void Check(bool ok, string what) { Console.WriteLine((ok ? "OK   " : "FALHA") + " " + what); if (!ok) fails++; }
bool SameTree(string a, string b) => Directory.EnumerateFiles(a, "*", SearchOption.AllDirectories).All(f => { var rel = Path.GetRelativePath(a, f); var o = Path.Combine(b, rel); return File.Exists(o) && File.ReadAllBytes(o).AsSpan().SequenceEqual(File.ReadAllBytes(f)); });
List<string> ExtractAll(string arc, string? pw, string dest) { var s = ArchiveService.Read(arc, pw); return ArchiveService.Extract(arc, pw, dest, null, "", s.Entries.Where(e => e.IsDirectory).Select(e => e.Key), true, 0, null, default, s.ViaSevenZip); }
Console.WriteLine($"Rar.exe: {ExternalTools.Rar ?? "(não instalado - testes de RAR serão pulados)"}");
Console.WriteLine($"7z.exe:  {ExternalTools.SevenZip ?? "(não instalado - testes de 7-Zip serão pulados)"}\n");
bool hasRar = ExternalTools.Rar != null, has7z = ExternalTools.SevenZip != null;
void Skip(string what) => Console.WriteLine("PULADO " + what);

// 1) todos os formatos, sem opções
foreach (var f in FormatInfo.All)
{
    if (!f.Available) { Skip($"{f.Label}: ferramenta não instalada"); continue; }
    var arc = Path.Combine(root, "teste" + f.Extension);
    try {
        var opened = ArchiveService.Create(new CreateOptions(arc, new[] { src }, f.Format, 9), null, default);
        var s = ArchiveService.Read(opened, null);
        var t = ArchiveService.Test(opened, null, 0, null, default, s.ViaSevenZip, s.Entries.Count(e => !e.IsDirectory));
        var dest = Path.Combine(root, "out-" + f.Label);
        ExtractAll(opened, null, dest);
        Check(s.Entries.Count(e => !e.IsDirectory) == 3 && t.Errors.Count == 0 && SameTree(src, Path.Combine(dest, "Minha Pasta ção")),
              $"{f.Label,-8} criar+ler+testar+extrair ({s.Format}{(s.ViaSevenZip ? " via 7-Zip" : "")}, {new FileInfo(opened).Length:N0} bytes) {string.Join(";", t.Errors)}");
    } catch (Exception ex) { Check(false, $"{f.Label}: {ex.GetType().Name}: {ex.Message}"); }
}

// 2) RAR: pasta + arquivo solto (não pode pegar o sub/olá.txt como máscara duas vezes)
if (!hasRar) Skip("testes de criação de RAR (WinRAR não instalado)");
if (hasRar)
{
    var arc = Path.Combine(root, "mix.rar");
    ArchiveService.Create(new CreateOptions(arc, new[] { Path.Combine(src, "sub"), Path.Combine(src, "olá.txt") }, CreateFormat.Rar, 6), null, default);
    var keys = ArchiveService.Read(arc, null).Entries.Where(e => !e.IsDirectory).Select(e => e.Key).OrderBy(k => k).ToList();
    Check(keys.SequenceEqual(new[] { "olá.txt", "sub/aleatorio.bin", "sub/olá.txt" }), "RAR pasta + arquivo: " + string.Join(", ", keys));
}
// 3) RAR completo: senha com nomes cifrados, sólido, volumes de 1 MB, registro de recuperação
if (hasRar)
{
    var arc = Path.Combine(root, "cheio.rar");
    var first = ArchiveService.Create(new CreateOptions(arc, new[] { src }, CreateFormat.Rar, 9, "s3nh@ ç", true, true, 1_000_000, true), null, default);
    var parts = Directory.GetFiles(root, "cheio.part*.rar").Length;
    try { ArchiveService.Read(first, null); Check(false, "RAR -hp deveria pedir senha"); } catch (Exception ex) { Check(ArchiveService.IsPasswordProblem(ex), "RAR -hp pede senha ao abrir"); }
    var s = ArchiveService.Read(first, "s3nh@ ç");
    ExtractAll(first, "s3nh@ ç", Path.Combine(root, "out-cheio"));
    Check(SameTree(src, Path.Combine(root, "out-cheio", "Minha Pasta ção")) && s.IsSolid, $"RAR senha+sólido+{parts} volumes+recuperação ({Path.GetFileName(first)})");
}
// 4) 7z com senha e nomes cifrados + seleção parcial + senha errada
if (!has7z) Skip("testes de 7z / ZIP com senha (7-Zip não instalado)");
if (has7z)
{
    var arc = Path.Combine(root, "senha.7z");
    ArchiveService.Create(new CreateOptions(arc, new[] { src }, CreateFormat.SevenZip, 6, "abc123", true, true), null, default);
    try { ArchiveService.Read(arc, null); Check(false, "7z -mhe deveria pedir senha"); } catch (Exception ex) { Check(ArchiveService.IsPasswordProblem(ex), "7z nomes cifrados pede senha ao abrir"); }
    try { ArchiveService.Read(arc, "errada"); Check(false, "7z senha errada"); } catch (Exception ex) { Check(ArchiveService.IsPasswordProblem(ex), "7z senha errada recusada"); }
    var s = ArchiveService.Read(arc, "abc123");
    var dest = Path.Combine(root, "out-sel7z");
    var w = ArchiveService.Extract(arc, "abc123", dest, new[] { "Minha Pasta ção/sub" }, "Minha Pasta ção", Array.Empty<string>(), true, 0, null, default, s.ViaSevenZip);
    Check(w.Count == 2 && File.Exists(Path.Combine(dest, "sub", "aleatorio.bin")) && !File.Exists(Path.Combine(dest, "olá.txt")), $"7z seleção parcial da subpasta ({w.Count} arquivos)");
    File.WriteAllText(Path.Combine(dest, "sub", "olá.txt"), "MEU");
    ArchiveService.Extract(arc, "abc123", dest, new[] { "Minha Pasta ção/sub" }, "Minha Pasta ção", Array.Empty<string>(), false, 0, null, default, true);
    Check(File.ReadAllText(Path.Combine(dest, "sub", "olá.txt")) == "MEU", "7z 'pular existentes' preserva arquivo do usuário");
    Check(!Directory.EnumerateDirectories(dest, ".wickrar-*").Any(), "pasta temporária removida");
}
// 5) ZIP com senha AES-256 (via 7-Zip) lido pelo leitor interno
if (has7z)
{
    var arc = Path.Combine(root, "senha.zip");
    ArchiveService.Create(new CreateOptions(arc, new[] { src }, CreateFormat.Zip, 6, "zipzip"), null, default);
    var s = ArchiveService.Read(arc, null);
    Check(s.Entries.Any(e => e.IsEncrypted), $"ZIP AES detecta criptografia ({(s.ViaSevenZip ? "7-Zip" : "interno")})");
    ExtractAll(arc, "zipzip", Path.Combine(root, "out-zipaes"));
    Check(SameTree(src, Path.Combine(root, "out-zipaes", "Minha Pasta ção")), "ZIP AES extrai com a senha");
}
// 6) 7z dividido em volumes (.001)
if (has7z)
{
    var arc = Path.Combine(root, "vol.7z");
    var first = ArchiveService.Create(new CreateOptions(arc, new[] { src }, CreateFormat.SevenZip, 0, VolumeSize: 1_000_000), null, default);
    ExtractAll(first, null, Path.Combine(root, "out-vol7z"));
    Check(first.EndsWith(".7z.001") && SameTree(src, Path.Combine(root, "out-vol7z", "Minha Pasta ção")), $"7z em volumes ({Path.GetFileName(first)}, base \"{ArchiveService.BaseName(first)}\")");
}
// 7) 7z corrompido detectado pelo teste
if (has7z)
{
    var arc = Path.Combine(root, "ruim.7z"); File.Copy(Path.Combine(root, "teste.7z"), arc, true);
    var b = File.ReadAllBytes(arc); for (int i = 5000; i < 5200; i++) b[i] ^= 0x5A; File.WriteAllBytes(arc, b);
    try { var t = ArchiveService.Test(arc, null, 0, null, default, true, 3); Check(t.Errors.Count > 0, "7z corrompido: " + string.Join(" | ", t.Errors)); }
    catch (Exception ex) { Check(true, "7z corrompido recusado: " + ex.Message); }
}
// 8) proteção contra "../" (zip slip)
{
    var dest = Path.Combine(root, "x");
    try { ArchiveService.TargetPath(dest, "../../Windows/evil.txt", ""); Check(ArchiveService.TargetPath(dest, "../../Windows/evil.txt", "").StartsWith(Path.GetFullPath(dest)), "../ neutralizado"); }
    catch (InvalidDataException) { Check(true, "../ bloqueado"); }
}
Console.WriteLine(fails == 0 ? "\nTUDO OK" : $"\n{fails} FALHA(S)");
