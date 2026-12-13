using System.Runtime.InteropServices;
using System.Text;

namespace Ttmux.Native;

/// <summary>
/// ほかのプロセス(同じユーザーの Tera Term)が書き込み用に開いているファイルを調べる。
/// Tera Term がいま書いているログを見つけるのに使う。管理者の権限は要らない(自分のプロセスだけ)。
/// </summary>
internal static class OpenFiles
{
    private const int SystemExtendedHandleInformation = 0x40;
    private const uint StatusInfoLengthMismatch = 0xC0000004;
    private const uint ProcessDupHandle = 0x0040;
    private const uint DuplicateSameAccess = 0x2;
    private const uint FileTypeDisk = 0x0001;
    private const uint FileWriteData = 0x0002;
    private const uint FileAppendData = 0x0004;

    [StructLayout(LayoutKind.Sequential)]
    private struct HandleEntry
    {
        public IntPtr Object;
        public UIntPtr UniqueProcessId;
        public UIntPtr HandleValue;
        public uint GrantedAccess;
        public ushort CreatorBackTraceIndex;
        public ushort ObjectTypeIndex;
        public uint HandleAttributes;
        public uint Reserved;
    }

    [DllImport("ntdll.dll")]
    private static extern uint NtQuerySystemInformation(int infoClass, IntPtr info, int length, out int returnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DuplicateHandle(IntPtr sourceProcess, IntPtr sourceHandle, IntPtr targetProcess,
        out IntPtr targetHandle, uint access, bool inherit, uint options);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern uint GetFileType(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(IntPtr handle, StringBuilder path, uint length, uint flags);

    /// <summary>
    /// 指定したプロセスが書き込み用に開いているディスク上のファイルを、プロセスごとに返す。
    /// 調べられなかったプロセスは結果に入らない。重いので UI のスレッドでは呼ばないこと。
    /// </summary>
    public static Dictionary<uint, List<string>> WrittenBy(IReadOnlyCollection<uint> pids)
    {
        var result = new Dictionary<uint, List<string>>();
        if (pids.Count == 0) return result;
        var buffer = QueryHandles(out var count);
        if (buffer == IntPtr.Zero) return result;
        var processes = new Dictionary<uint, IntPtr>();
        try
        {
            var entrySize = Marshal.SizeOf<HandleEntry>();
            var first = buffer + IntPtr.Size * 2;
            var self = GetCurrentProcess();
            for (long i = 0; i < count; i++)
            {
                var e = Marshal.PtrToStructure<HandleEntry>(first + (int)(i * entrySize));
                var pid = (uint)e.UniqueProcessId;
                if (!pids.Contains(pid)) continue;
                if ((e.GrantedAccess & (FileWriteData | FileAppendData)) == 0) continue;
                if (!processes.TryGetValue(pid, out var process))
                {
                    process = OpenProcess(ProcessDupHandle, false, pid);
                    processes[pid] = process;
                }
                if (process == IntPtr.Zero) continue;
                if (!DuplicateHandle(process, (IntPtr)(long)(ulong)e.HandleValue, self, out var dup, 0, false, DuplicateSameAccess)) continue;
                try
                {
                    // パイプなどは名前を聞くと止まることがあるので、ディスク上のファイルだけ聞く
                    if (GetFileType(dup) != FileTypeDisk) continue;
                    var sb = new StringBuilder(1024);
                    var n = GetFinalPathNameByHandleW(dup, sb, (uint)sb.Capacity, 0);
                    if (n == 0 || n >= sb.Capacity) continue;
                    var path = sb.ToString();
                    if (path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal)) path = @"\\" + path[8..];
                    else if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) path = path[4..];
                    if (!result.TryGetValue(pid, out var list)) result[pid] = list = new List<string>();
                    if (!list.Contains(path, StringComparer.OrdinalIgnoreCase)) list.Add(path);
                }
                finally
                {
                    CloseHandle(dup);
                }
            }
        }
        finally
        {
            foreach (var p in processes.Values)
                if (p != IntPtr.Zero) CloseHandle(p);
            Marshal.FreeHGlobal(buffer);
        }
        return result;
    }

    /// <summary>システム全体のハンドルの一覧。呼んだ側で FreeHGlobal する。</summary>
    private static IntPtr QueryHandles(out long count)
    {
        count = 0;
        var length = 1 << 20;
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var buffer = Marshal.AllocHGlobal(length);
            var status = NtQuerySystemInformation(SystemExtendedHandleInformation, buffer, length, out var needed);
            if (status == 0)
            {
                count = (long)(ulong)Marshal.ReadIntPtr(buffer);
                return buffer;
            }
            Marshal.FreeHGlobal(buffer);
            if (status != StatusInfoLengthMismatch) return IntPtr.Zero;
            length = Math.Max(length * 2, needed + (1 << 16));
            if (length > 256 << 20) return IntPtr.Zero;
        }
        return IntPtr.Zero;
    }
}
