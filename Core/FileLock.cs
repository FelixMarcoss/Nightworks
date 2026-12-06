using System.Runtime.InteropServices;

namespace ModMenuTool.Core;

/// <summary>Descobre quais programas estao com um arquivo aberto (Restart Manager do Windows). So le; nao fecha nada.</summary>
public static class FileLock
{
    [StructLayout(LayoutKind.Sequential)] struct FileTime { public uint Low, High; }
    [StructLayout(LayoutKind.Sequential)] struct UniqueProcess { public int Pid; public FileTime Start; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ProcessInfo
    {
        public UniqueProcess Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string App;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Service;
        public int Type, Status, Session;
        [MarshalAs(UnmanagedType.Bool)] public bool Restartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmStartSession(out uint handle, int flags, string key);
    [DllImport("rstrtmgr.dll")] static extern int RmEndSession(uint handle);
    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmRegisterResources(uint handle, uint files, string[] names, uint apps, UniqueProcess[]? a, uint services, string[]? s);
    [DllImport("rstrtmgr.dll")] static extern int RmGetList(uint handle, out uint needed, ref uint have, [In, Out] ProcessInfo[]? info, out uint reasons);

    /// <summary>Nomes dos programas (e PID) que seguram o arquivo; lista vazia se nenhum ou se a consulta nao funcionou.</summary>
    public static List<string> Holders(string file)
    {
        var result = new List<string>();
        try
        {
            if (RmStartSession(out var h, 0, Guid.NewGuid().ToString()) != 0) return result;
            try
            {
                if (RmRegisterResources(h, 1, [file], 0, null, 0, null) != 0) return result;
                uint have = 0;
                RmGetList(h, out var needed, ref have, null, out _);
                if (needed == 0) return result;
                var info = new ProcessInfo[needed]; have = needed;
                if (RmGetList(h, out _, ref have, info, out _) != 0) return result;
                for (int i = 0; i < have; i++) result.Add($"{info[i].App} (PID {info[i].Process.Pid})");
            }
            finally { RmEndSession(h); }
        }
        catch { /* sem Restart Manager: so nao sabemos quem e */ }
        return result;
    }
}
