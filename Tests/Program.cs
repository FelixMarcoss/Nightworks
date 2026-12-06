using System.Text;
using ModMenuTool.Core;
if (args.Length > 0 && args[0] == "update") return UpdateRun.Run(args);
if (args.Length > 0 && args[0] == "dump") return DumpTest.Run(args);
if (args.Length > 0 && args[0] == "download") return Download.Run();
if (args.Length > 0 && args[0] == "restore") return Restore.Run(args);
if (args.Length > 0 && args[0] == "e2e") return E2E.Run(args);
if (args.Length > 0 && args[0] == "log") return LogTest.Run();
if (args.Length > 0 && args[0] == "signreal") return SetupReal.Sign(args);
if (args.Length > 0 && args[0] == "setupreal") return SetupReal.Run(args);
if (args.Length > 0 && args[0] == "setup") return SetupTest.Run();
if (args.Length > 0 && args[0] == "gameupdate") return GameUpdateTest.Run(args);
if (args.Length > 0 && args[0] == "lock") return LockTest.Run();
if (args.Length > 0 && args[0] == "tipos") return TiposTest.Run(args);
if (args.Length > 0 && args[0] == "explorer") return ExplorerTest.Run(args);
if (args.Length > 0 && args[0] == "real") return Real.Run(args);

int fails = 0;
void Eq<T>(T got, T want, string what)
{
    bool ok = EqualityComparer<T>.Default.Equals(got, want);
    if (!ok) fails++;
    Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {what}{(ok ? "" : $" -> got {got}, want {want}")}");
}
void Raises(Action a, string what)
{
    try { a(); fails++; Console.WriteLine($"FAIL {what} -> nao levantou"); }
    catch (ToolError) { Console.WriteLine($"OK   {what}"); }
}

// ---- indices / apktool
Eq(ApkText.SmaliIndex("smali"), 1, "smali_index smali"); Eq(ApkText.SmaliIndex("smali_classes7"), 7, "smali_classes7");
Eq(ApkText.SmaliIndex("smalix"), 0, "smali lixo"); Eq(ApkText.DexIndex("classes.dex"), 1, "dex 1"); Eq(ApkText.DexIndex("classes12.dex"), 12, "dex 12");
Eq(ApkText.DexIndex("foo.dex"), 0, "dex foo"); Eq(ApkText.SmaliDirName(1), "smali", "dir 1"); Eq(ApkText.SmaliDirName(3), "smali_classes3", "dir 3");
var c = new Dictionary<string, string> { ["a"] = "2.12.1", ["b"] = "3.0.2", ["c"] = "3.0.1" };
Eq(ApkText.PickApktool(c, "3.0.2").Jar, "b", "apktool exato");
Eq(ApkText.PickApktool(new Dictionary<string, string> { ["a"] = "2.12.1", ["c"] = "3.0.1" }, "3.0.2").Jar, "c", "apktool mesmo major");
Eq(ApkText.PickApktool(new Dictionary<string, string> { ["a"] = "2.12.1" }, "3.0.2").Why.StartsWith("SEM"), true, "apktool sem major avisa");
Eq(ApkText.PickApktool(c, null).Jar, "b", "apktool mais novo");
Eq(ApkText.PickApktool(new Dictionary<string, string>(), "3.0.2").Jar, null, "apktool vazio");
Eq(ApkText.PickApktool(new Dictionary<string, string> { ["a"] = "2.9.3", ["d"] = "2.12.1" }, null).Jar, "d", "2.12 > 2.9");

// ---- manifest
var mx = "<?xml version=\"1.0\" encoding=\"utf-8\" standalone=\"no\"?><manifest xmlns:android=\"x\" package=\"com.a.b\">\r\n" +
    "    <application android:name=\"App\">\r\n        <activity android:name=\".Splash\" android:exported=\"false\"/>\r\n" +
    "        <activity android:name=\".Main\" android:exported=\"true\">\r\n" +
    "            <intent-filter><action android:name=\"android.intent.action.MAIN\"/><category android:name=\"android.intent.category.LAUNCHER\"/></intent-filter>\r\n" +
    "        </activity>\r\n    </application>\r\n</manifest>";
Eq(ApkText.FindLauncherActivity(mx), ".Main", "launcher"); Eq(ApkText.ManifestPackage(mx), "com.a.b", "package");
Eq(ApkText.QualifyClass(".Main", "com.a.b"), "com.a.b.Main", "qualify"); Eq(ApkText.QualifyClass("x.y.Z", "com.a.b"), "x.y.Z", "qualify fq");
var alias = mx.Replace("<activity android:name=\".Main\" android:exported=\"true\">", "<activity android:name=\".Main\" android:exported=\"true\"></activity><activity-alias android:name=\".Alias\" android:targetActivity=\"com.a.b.Real\">")
              .Replace("</activity>\r\n    </application>", "</activity-alias>\r\n    </application>");
Eq(ApkText.FindLauncherActivity(alias), "com.a.b.Real", "launcher via alias");
var (p1, ch1) = ApkText.PatchManifest(mx);
Eq(ch1.Count, 2, "patch 2 itens"); Eq(p1.Split("SYSTEM_ALERT_WINDOW").Length - 1, 1, "permissao 1x");
Eq(p1.IndexOf("SYSTEM_ALERT_WINDOW") < p1.IndexOf("<application"), true, "perm antes de <application>");
Eq(p1.IndexOf("MuffinService") < p1.IndexOf("</application>"), true, "service dentro");
Eq(p1.Contains("\r\n") && !p1.Replace("\r\n", "").Contains("\n\n"), true, "mantem CRLF");
var (p2, ch2) = ApkText.PatchManifest(p1); Eq(p2 == p1 && ch2.Count == 0, true, "patch idempotente");

// ---- smali
var sm = ".method protected onCreate(Landroid/os/Bundle;)V\n    .locals 1\n\n    invoke-super {p0, p1}, Landroid/app/Activity;->onCreate(Landroid/os/Bundle;)V\n\n    return-void\n.end method\n";
var (s1, st1) = ApkText.InjectStartCall(sm); Eq(st1, "injected", "smali injeta");
var ls = s1.Split('\n'); int i0 = Array.FindIndex(ls, l => l.Contains("invoke-super"));
Eq(ls[i0 + 2], "    " + ApkText.StartSmali, "logo apos o super");
Eq(ApkText.InjectStartCall(s1).Status, "present", "idempotente");
Eq(ApkText.InjectStartCall(sm.Replace("invoke-super {p0, p1}", "invoke-super/range {p0 .. p1}")).Status, "injected", "super/range");
Eq(ApkText.InjectStartCall(".method a()V\n.end method\n").Status, "no-super", "sem super");

// ---- new_project (mesmos casos do Python)
var cases = new (string, int)[] { ("5.6.4f1", 56), ("2017.1.0f3", 171), ("2017.4.40f1", 172), ("2018.1.9f2", 181), ("2018.2.21f1", 182), ("2018.4.36f1", 183),
    ("2019.1.14f1", 191), ("2019.2.21f1", 191), ("2019.3.15f1", 193), ("2019.4.40f1", 194), ("2020.1.17f1", 201), ("2020.2.7f1", 202), ("2020.3.19f1", 202),
    ("2020.3.20f1", 203), ("2020.3.48f1", 203), ("2021.1.28f1", 211), ("2021.2.19f1", 212), ("2021.3.45f1", 213), ("2022.1.24f1", 221), ("2022.2.21f1", 222),
    ("2022.3.62f1", 222), ("2023.1.20f1", 231), ("2023.2.20f1", 232), ("6000.0.59f1", 232), ("6000.2.6f1", 232) };
foreach (var (v, code) in cases) Eq(NewProject.UnityVerCode(v).Code, code, $"UNITY_VER {v}");
Eq(NewProject.UnityVerCode("2021.1.28f1").Patch, 28, "PATCH 28");
Raises(() => NewProject.UnityVerCode("5.5.0f3"), "5.5 rejeitado"); Raises(() => NewProject.UnityVerCode("4.7.2f1"), "4.x rejeitado");
var blob = Encoding.Latin1.GetBytes("\0junk 6000.0.59f2\0 6000.0.59f1\0x6000.0.59f1\0 2.0.1 \0 1.2.3f4");
Eq(string.Join(",", NewProject.UnityVersionsIn(blob)), "6000.0.59f1,6000.0.59f2", "versao mais frequente primeiro");
Eq(string.Join(",", NewProject.UnityVersionsIn(Encoding.Latin1.GetBytes("Unity 2019.4.40f1c1"))), "2019.4.40f1", "sufixo c1");
var gsPath = Path.Combine(AppEnv.TemplateDir, "app/src/main/cpp/third_party/ByNameModding/include/BNM/UserSettings/GlobalSettings.hpp");
var gs = ApkText.ReadText(gsPath); var g2 = NewProject.ApplyUnityVer(gs, 213, 45);
var active = g2.Split('\n').Where(l => l.TrimStart().StartsWith("#define UNITY_VER ")).ToList();
Eq(active.Count, 1, "um UNITY_VER ativo"); Eq(active[0].Trim().Split(' ')[2].Trim(), "213", "UNITY_VER 213");
Eq(g2.Contains("#define UNITY_PATCH_VER 45"), true, "PATCH 45"); Eq(g2.Split('\n').Length, gs.Split('\n').Length, "linhas preservadas");
Raises(() => NewProject.ApplyUnityVer(gs, 999, 0), "UNITY_VER inexistente");
var bg = ApkText.ReadText(Path.Combine(AppEnv.TemplateDir, "app/build.gradle"));
Eq(NewProject.ApplyAbiFilters(bg, ["arm64-v8a"]).Contains("abiFilters 'arm64-v8a'"), true, "abiFilters");
Eq(NewProject.ApplyRootName("rootProject.name = \"X\"\n", "Stick War Menu"), "rootProject.name = \"Stick War Menu\"\n", "rootProject.name");
Eq(NewProject.ApplyAppName("<string name=\"app_name\">Old</string>", "A&B <x>"), "<string name=\"app_name\">A&amp;B &lt;x&gt;</string>", "app_name");
Eq(NewProject.CString("Say \"hi\"\\"), "\"Say \\\"hi\\\"\\\\\"", "c_string");
Eq(NewProject.SdkDirProperty(@"C:\Users\m\Sdk"), "sdk.dir=C\\:\\\\Users\\\\m\\\\Sdk\n", "sdk.dir");
Eq(NewProject.Slugify("Stick War: Legacy!"), "Stick_War_Legacy", "slugify");
Eq(NewProject.MetadataVersion(BitConverter.GetBytes(0xFAB11BAFu).Concat(BitConverter.GetBytes(31)).ToArray()), ((int?)31, "ok"), "metadata v31");
Eq(NewProject.MetadataVersion(new byte[8]).Version, null, "metadata criptografado");

// ---- GUI helpers
Eq(Helpers.GuessGameName("DRAGON+BALL+LEGENDS_6.32.0_APKPure.xapk"), "DRAGON BALL LEGENDS", "guess name");
Eq(Helpers.ParseAdbDevices("List of devices attached\nemulator-5554 device product:x model:sdk_gphone transport_id:1\n127.0.0.1:16384 offline\n").Count, 2, "adb devices");
Eq(Helpers.DeviceKind("R5CT", "arm64-v8a,armeabi").Item1, Level.Ok, "device arm64");
var diag = Diagnose.Run(["[inject] atualizacao rapida pronta em 12 s", "MOD A.b | A.b | METODO? ", "[inject] processo do jogo VIVO (pid 1)"]);
Eq(diag.Any(d => d.Message.Contains("12 s")), true, "diagnose update"); Eq(diag.Any(d => d.Level == Level.Warn && d.Message.Contains("A.b")), true, "diagnose METODO?");
Eq(Il2CppDump.ParseMethodLine("\tpublic static int Foo(int a, List<int, int> b) { }", "0x10")!.Params.Length, 2, "parse method params");
Eq(Il2CppDump.CppType("ref float"), "float", "cpp type");

Console.WriteLine($"\nFALHAS: {fails}");
return fails == 0 ? 0 : 1;
