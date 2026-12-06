using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using ModMenuTool.Core;

/// <summary>Teste isolado do setup automatico (sem baixar GB): dotnet run -- setup</summary>
static class SetupTest
{
    static int fails;
    static void Ok(bool c, string what, string extra = "") { if (!c) fails++; Console.WriteLine($"{(c ? "OK  " : "FAIL")} {what} {extra}"); }

    public static int Run()
    {
        // pasta de pacote vazia e PC "limpo" (ignora o JDK/SDK instalados): TEM que ser definido antes de qualquer uso do AppEnv
        var root = Path.Combine(Path.GetTempPath(), "mmt_setup_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("MMT_ROOT", root);
        Environment.SetEnvironmentVariable("MMT_ISOLATED", "1");
        try { return Body(root).GetAwaiter().GetResult(); }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    static async Task<int> Body(string root)
    {
        // ---- plano num PC limpo
        var plan = EnvSetup.Plan();
        Console.WriteLine("plano: " + string.Join(" | ", plan.Select(s => $"{s.Id}={EnvSetup.FormatBytes(s.Bytes)}")));
        Ok(plan.Count(s => s.Id.StartsWith("tool:")) == 4, "PC limpo: 4 ferramentas do pacote");
        Ok(plan.Any(s => s.Id == "jdk") && plan.Any(s => s.Id == "cmdline") && plan.Any(s => s.Id == "sdk"), "PC limpo: JDK + command-line tools + pacotes do SDK");
        Ok(plan.Where(s => s.NeedsLicense).Select(s => s.Id).OrderBy(x => x).SequenceEqual(["cmdline", "sdk"]), "so os passos do Android SDK exigem aceite de licenca");
        var total = plan.Sum(s => s.Bytes);
        Ok(total is > 1_100_000_000 and < 1_500_000_000, "download total ~1,3 GB", EnvSetup.FormatBytes(total));
        var pk = EnvSetup.SdkPackages();
        Ok(pk.SequenceEqual(new[] { "platform-tools", "build-tools;36.0.0", "platforms;android-36", "ndk;28.2.13676358", "cmake;3.31.6" }), "pacotes do SDK (padrao, sem template): " + string.Join(", ", pk));

        // ---- sem aceite da licenca nada e baixado nem criado
        try { await EnvSetup.RunAsync(plan, licenseAccepted: false, _ => { }, CancellationToken.None); Ok(false, "sem aceite deveria falhar"); }
        catch (ToolError e) { Ok(e.Message.Contains("termos") && !Directory.Exists(AppEnv.EnvDir) && !Directory.Exists(AppEnv.ToolsDir), "sem aceite da licenca: recusa e nao cria nada", e.Message[..40]); }

        // ---- descompactar zip com UMA pasta no topo (como o JDK)
        var zip = Path.Combine(root, "jdk.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            foreach (var name in new[] { "jdk-21.0.13.1+2/bin/java.exe", "jdk-21.0.13.1+2/bin/keytool.exe", "jdk-21.0.13.1+2/lib/modules" })
            { using var w = new StreamWriter(z.CreateEntry(name).Open()); w.Write("x"); }
        }
        var jdk = AppEnv.PortableJdkDir;
        EnvSetup.ExtractTopFolder(zip, jdk, "bin/java.exe");
        Ok(File.Exists(Path.Combine(jdk, "bin", "java.exe")) && File.Exists(Path.Combine(jdk, "lib", "modules")) && !Directory.Exists(jdk + ".tmp"), "zip com pasta no topo: vai para env\\jdk sem a pasta e sem sobras");
        Ok(AppEnv.FindJava() == Path.Combine(jdk, "bin", "java.exe"), "FindJava acha o JDK portatil");

        // ---- pacote sem o arquivo-prova: recusa e preserva a instalacao anterior
        var bad = Path.Combine(root, "bad.zip");
        using (var z = ZipFile.Open(bad, ZipArchiveMode.Create)) { using var w = new StreamWriter(z.CreateEntry("pasta/qualquer.txt").Open()); w.Write("x"); }
        try { EnvSetup.ExtractTopFolder(bad, jdk, "bin/java.exe"); Ok(false, "pacote ruim deveria falhar"); }
        catch (ToolError) { Ok(File.Exists(Path.Combine(jdk, "bin", "java.exe")) && !Directory.Exists(jdk + ".tmp"), "pacote sem java.exe: recusado, JDK anterior intacto"); }

        // ---- SDK completo? (template com as versoes pedidas)
        Directory.CreateDirectory(Path.Combine(root, "template", "app"));
        File.WriteAllText(Path.Combine(root, "template", "app", "build.gradle"),
            "android {\n    ndkVersion '28.2.13676358'\n    compileSdk 36\n    buildToolsVersion '36.0.0'\n    externalNativeBuild { cmake { version '3.31.6' } }\n}\n");
        var sdk = AppEnv.PortableSdkDir;
        Directory.CreateDirectory(Path.Combine(sdk, "build-tools", "36.0.0"));
        Ok(!AppEnv.SdkComplete(sdk), "SDK vazio nao e completo");
        Ok(EnvCheck.GradleRequirements().GetValueOrDefault("buildTools") == "36.0.0", "versao do build-tools lida do template");
        foreach (var f in new[] { @"build-tools\36.0.0\zipalign.exe", @"build-tools\36.0.0\apksigner.bat", @"platform-tools\adb.exe" })
        { Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(sdk, f))!); File.WriteAllText(Path.Combine(sdk, f), "x"); }
        Directory.CreateDirectory(Path.Combine(sdk, "platforms", "android-36"));
        Directory.CreateDirectory(Path.Combine(sdk, "ndk", "28.2.13676358"));
        Ok(!AppEnv.SdkComplete(sdk), "falta o CMake: ainda incompleto");
        Directory.CreateDirectory(Path.Combine(sdk, "cmake", "3.31.6"));
        Ok(AppEnv.SdkComplete(sdk) && AppEnv.FindSdk() == sdk && AppEnv.FindAdb() == Path.Combine(sdk, "platform-tools", "adb.exe"), "SDK completo: FindSdk e FindAdb usam o portatil");
        Directory.Move(Path.Combine(sdk, "build-tools", "36.0.0"), Path.Combine(sdk, "build-tools", "35.0.0"));
        Ok(!AppEnv.SdkComplete(sdk), "SDK com outra versao de build-tools nao conta como completo");
        Directory.Move(Path.Combine(sdk, "build-tools", "35.0.0"), Path.Combine(sdk, "build-tools", "36.0.0"));
        var plan2 = EnvSetup.Plan();
        Ok(!plan2.Any(s => s.Id is "sdk" or "cmdline"), "com SDK completo o plano nao pede mais o SDK");

        // ---- download verificado (servidor local): SHA certo entrega; SHA errado descarta tudo
        var data = RandomNumberGenerator.GetBytes(1_500_000);
        var good = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
        int port = 41000 + Random.Shared.Next(1000);
        using var http = new HttpListener(); http.Prefixes.Add($"http://localhost:{port}/"); http.Start();
        var serve = Task.Run(async () =>
        {
            while (http.IsListening)
            {
                HttpListenerContext c; try { c = await http.GetContextAsync(); } catch { break; }
                if (c.Request.Url!.AbsolutePath == "/404") { c.Response.StatusCode = 404; c.Response.Close(); continue; }
                c.Response.ContentLength64 = data.Length; await c.Response.OutputStream.WriteAsync(data); c.Response.Close();
            }
        });
        var dest = Path.Combine(root, "dl", "arquivo.bin");
        var lines = new List<string>();
        await Downloader.DownloadFileAsync("teste", $"http://localhost:{port}/a", good, data.Length, dest, lines.Add, CancellationToken.None);
        Ok(File.Exists(dest) && File.ReadAllBytes(dest).SequenceEqual(data) && !File.Exists(dest + ".part"), "download com SHA certo: entregue e sem .part");
        var dest2 = Path.Combine(root, "dl", "ruim.bin");
        try { await Downloader.DownloadFileAsync("teste", $"http://localhost:{port}/a", new string('0', 64), data.Length, dest2, _ => { }, CancellationToken.None); Ok(false, "SHA errado deveria falhar"); }
        catch (ToolError e) { Ok(!File.Exists(dest2) && !File.Exists(dest2 + ".part") && e.Message.Contains("NÃO confere"), "SHA errado: descartado, nada no destino"); }
        try { await Downloader.DownloadFileAsync("teste", $"http://localhost:{port}/404", good, 1, Path.Combine(root, "dl", "x.bin"), _ => { }, CancellationToken.None); Ok(false, "404 deveria falhar"); }
        catch (ToolError e) { Ok(e.Message.Contains("404") && !File.Exists(Path.Combine(root, "dl", "x.bin.part")), "HTTP 404: erro claro e sem .part"); }
        http.Stop();

        Console.WriteLine(fails == 0 ? "\nTODOS OK" : $"\n{fails} FALHA(S)");
        return fails == 0 ? 0 : 1;
    }
}
