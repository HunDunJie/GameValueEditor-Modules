using System.Diagnostics;
using System.Runtime.InteropServices;
namespace GameValueEditor.Modules.GuajiFumo;
internal static partial class OriginalGameSession
{
    internal static string CommandLine(Process process)
    {
        _ = NtQueryInformationProcess(process.Handle, 60, IntPtr.Zero, 0, out var size);
        if (size < 16 || size > 65536) throw new InvalidOperationException("无法安全读取游戏启动角色。");
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (NtQueryInformationProcess(process.Handle, 60, buffer, size, out _) != 0) throw new InvalidOperationException("无法验证游戏启动角色。");
            var length = (ushort)Marshal.ReadInt16(buffer);
            var text = Marshal.ReadIntPtr(buffer, 8);
            if (length % 2 != 0 || text.ToInt64() < buffer.ToInt64() || text.ToInt64() + length > buffer.ToInt64() + size)
                throw new InvalidOperationException("游戏启动角色数据无效。");
            return Marshal.PtrToStringUni(text, length / 2) ?? string.Empty;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static Dictionary<int, int> Parents()
    {
        var snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot == new IntPtr(-1)) throw new InvalidOperationException("无法验证游戏进程组。");
        try
        {
            var result = new Dictionary<int, int>();
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>(), ExeFile = string.Empty };
            if (!Process32First(snapshot, ref entry)) throw new InvalidOperationException("无法读取游戏进程组。");
            do { result[(int)entry.ProcessId] = (int)entry.ParentProcessId; } while (Process32Next(snapshot, ref entry));
            return result;
        }
        finally { CloseHandle(snapshot); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage, ProcessId;
        public UIntPtr DefaultHeapId;
        public uint ModuleId, Threads, ParentProcessId;
        public int BasePriority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string ExeFile;
    }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint id);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool Process32First(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool Process32Next(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(IntPtr process, int infoClass, IntPtr data, int size, out int returnLength);
}
