using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;

namespace ModMenuTool.Core;

/// <summary>Uma ferramenta externa que pode ser baixada (versao e SHA-256 fixos).</summary>
/// <param name="Pattern">Padrao de arquivo que prova que ela ja esta em tools\ (ex.: apktool*.jar).</param>
/// <param name="Dest">Destino relativo a tools\.</param>
/// <param name="ZipEntry">Se o download for um .zip: o arquivo de dentro que vira <paramref name="Dest"/>.</param>
public record Asset(string Name, string Version, string Url, string Sha256, long Size, string Pattern, string Dest,
                    string? ZipEntry = null)
{
    public string Source => new Uri(Url).Host;
}

/// <summary>
/// Baixa o que falta em tools\. So aceita o arquivo se o SHA-256 bater com o esperado (os hashes vieram dos
/// "digest" publicados pelas releases oficiais no GitHub e foram conferidos baixando cada arquivo).
/// </summary>
public static class Downloader
{
    public static readonly Asset[] All =
    [
        new("apktool", "3.0.2", "https://github.com/iBotPeaches/Apktool/releases/download/v3.0.2/apktool_3.0.2.jar",
            "eee4669a704a14e0623407e6701b0b91887e61e1e4049cb7a82833e14ae8b5fd", 15476804, "apktool*.jar", "apktool.jar"),
        new("baksmali", "3.0.10", "https://github.com/baksmali/smali/releases/download/3.0.10/baksmali-3.0.10-fat-release.jar",
            "37ae4a41a8886e15c20b8362fa4250f96bbdb55e1a608199ad8b5dff068b588f", 4447943, "baksmali*.jar", "baksmali.jar"),
        new("APKEditor", "1.4.5", "https://github.com/REAndroid/APKEditor/releases/download/V1.4.5/APKEditor-1.4.5.jar",
            "71999a1f28cf6b457aff17c139436349cd6ea30d75a0f9cd52f07bd52e21897b", 7607369, "APKEditor*.jar", "APKEditor.jar"),
        new("Il2CppDumper", "3.2.1", "https://github.com/AndnixSH/Il2CppDumper/releases/download/3.2.1/Il2CppDumper-3.2.1-win-x64.zip",
            "ff970e9fa3da75aaa37157c7ac669a6c022500a4c3903c966ba17a7b890160ce", 1930712, "Il2CppDumper.exe",
            Path.Combine("il2cppdumper", "Il2CppDumper.exe"), "Il2CppDumper-3.2.1-win-x64/Il2CppDumper.exe"),
    ];

    public static bool IsPresent(Asset a) =>
        a.Name == "Il2CppDumper" ? Il2CppDump.FindDumperExe() != null
                                 : Injector.FindJars([AppEnv.ToolsDir], a.Pattern).Count > 0;

    public static List<Asset> Missing() => All.Where(a => !IsPresent(a)).ToList();

    public static string FormatSize(long bytes) => bytes >= 1_000_000 ? $"{bytes / 1_000_000.0:0.0} MB" : $"{bytes / 1000.0:0} KB";

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromHours(2) };

    static string FormatSizeShort(long bytes) => bytes >= 1_000_000 ? $"{bytes / 1_000_000.0:0.0} MB" : $"{bytes / 1000.0:0} KB";

    /// <summary>
    /// Baixa UM arquivo para <paramref name="dest"/> e so o entrega se o SHA-256 bater (usa dest + ".part" no meio do caminho).
    /// Se nao bater, descarta e levanta ToolError: nunca fica arquivo parcial nem adulterado no destino.
    /// </summary>
    public static async Task DownloadFileAsync(string name, string url, string sha256, long size, string dest, Action<string> log, CancellationToken ct)
    {
        if (!Http.DefaultRequestHeaders.UserAgent.Any()) Http.DefaultRequestHeaders.UserAgent.ParseAdd("ModMenuTool/1.0");
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        var part = dest + ".part";
        log($"baixando {name} ({FormatSizeShort(size)}) de {new Uri(url).Host} ...");
        string hash;
        try
        {
            using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode)
                throw new ToolError(L.S($"{name}: o servidor respondeu {(int)resp.StatusCode}. Baixe à mão: {url}", $"{name}: the server replied {(int)resp.StatusCode}. Download it manually: {url}"));
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var src = await resp.Content.ReadAsStreamAsync(ct))
            await using (var dst = File.Create(part))
            {
                var buf = new byte[81920]; int n; long total = 0;
                long step = Math.Max(5_000_000, size / 20), nextLog = step;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    sha.AppendData(buf, 0, n); await dst.WriteAsync(buf.AsMemory(0, n), ct); total += n;
                    if (total >= nextLog) { log($"  {name}: {FormatSizeShort(total)} / {FormatSizeShort(size)}"); nextLog += step; }
                }
            }
            hash = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
        }
        catch (HttpRequestException e) { TryDelete(part); throw new ToolError(L.S($"{name}: sem conexão ou link fora do ar ({e.Message}). Baixe à mão: {url}", $"{name}: no connection or broken link ({e.Message}). Download it manually: {url}")); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { TryDelete(part); throw new ToolError(L.S($"{name}: o download demorou demais. Baixe à mão: {url}", $"{name}: the download took too long. Download it manually: {url}")); }
        catch { TryDelete(part); throw; }

        if (hash != sha256)
        {
            TryDelete(part);
            throw new ToolError(L.S($"{name}: o arquivo baixado NÃO confere com o SHA-256 esperado (recebido {hash[..12]}…). Descartado, nada foi instalado. Baixe à mão: {url}",
                $"{name}: the downloaded file does NOT match the expected SHA-256 (got {hash[..12]}…). Discarded, nothing was installed. Download it manually: {url}"));
        }
        File.Move(part, dest, true);
        log($"  {name} ok (SHA-256 conferido)");
    }

    static void TryDelete(string path) { try { File.Delete(path); } catch { } }

    /// <summary>Baixa e confere cada item de tools\. Levanta ToolError (mensagem em portugues) no primeiro que falhar.</summary>
    public static async Task DownloadAsync(IEnumerable<Asset> items, Action<string> log, CancellationToken ct)
    {
        Directory.CreateDirectory(AppEnv.ToolsDir);
        foreach (var a in items)
        {
            ct.ThrowIfCancellationRequested();
            var final = Path.Combine(AppEnv.ToolsDir, a.Dest);
            Directory.CreateDirectory(Path.GetDirectoryName(final)!);
            if (a.ZipEntry == null)
            {
                await DownloadFileAsync($"{a.Name} {a.Version}", a.Url, a.Sha256, a.Size, final, log, ct);
            }
            else
            {
                var zip = Path.Combine(AppEnv.ToolsDir, $".{a.Name}.zip");
                await DownloadFileAsync($"{a.Name} {a.Version}", a.Url, a.Sha256, a.Size, zip, log, ct);
                try
                {
                    using var z = ZipFile.OpenRead(zip);
                    var e = z.GetEntry(a.ZipEntry) ?? throw new ToolError(L.S($"{a.Name}: o zip não tem {a.ZipEntry}.", $"{a.Name}: the zip does not contain {a.ZipEntry}."));
                    e.ExtractToFile(final, true);
                }
                finally { TryDelete(zip); }
            }
            log($"  {a.Name} -> {final}");
        }
    }
}
