using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace SackSpace.Interop;

/// <summary>
/// Where an isolated plugin runs: this exe in "--plugin-host" mode, started at low integrity
/// (it cannot write to the user's folders or registry) inside a job that caps memory and CPU and
/// kills it when SackSpace goes away. The pipe only lets in this user, with a low label so that
/// process can open it. Permissions declared in plugin.json are not enforced (docs/diseno/widgets-v2.md).
/// </summary>
internal static partial class PluginSandbox
{
    public const long MemoryLimit = 256L * 1024 * 1024;
    /// <summary>In hundredths of a percent of the whole machine: 5 %.</summary>
    public const uint CpuRate = 500;

    public static NamedPipeServerStream CreatePipe(string name)
    {
        var user = WindowsIdentity.GetCurrent().User!.Value;
        // Only this user; the low mandatory label (no write up) lets the low integrity process in.
        // Straight to CreateNamedPipe: PipeSecurity with a SACL asks for SeSecurityPrivilege.
        if (!ConvertStringSecurityDescriptorToSecurityDescriptor($"D:P(A;;GA;;;{user})S:(ML;;NW;;;LW)", 1, out var sd, IntPtr.Zero)) throw new Win32Exception();
        try
        {
            var sa = new SECURITY_ATTRIBUTES { nLength = Marshal.SizeOf<SECURITY_ATTRIBUTES>(), lpSecurityDescriptor = sd };
            var handle = CreateNamedPipe($@"\\.\pipe\{name}", PIPE_ACCESS_DUPLEX | FILE_FLAG_OVERLAPPED | FILE_FLAG_FIRST_PIPE_INSTANCE,
                PIPE_TYPE_BYTE | PIPE_REJECT_REMOTE_CLIENTS, 1, 65536, 65536, 0, ref sa);
            if (handle.IsInvalid) throw new Win32Exception();
            return new NamedPipeServerStream(PipeDirection.InOut, isAsync: true, isConnected: false, handle);
        }
        finally { LocalFree(sd); }
    }

    public static bool ClientIs(NamedPipeServerStream pipe, int pid) =>
        GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var client) && client == pid;

    /// <summary>A started plugin process: its job (closing it kills the process) and its handle.</summary>
    public sealed class Child(SafeFileHandle job, SafeWaitHandle process, int pid) : IDisposable
    {
        public int Pid { get; } = pid;
        public WaitHandle Exited { get; } = new ManualResetEvent(false) { SafeWaitHandle = process };

        public void Dispose()
        {
            job.Dispose();
            Exited.Dispose();
        }
    }

    public static Child Start(string exe, string arguments)
    {
        SafeFileHandle? token = null, lowToken = null, job = null;
        var sid = IntPtr.Zero;
        try
        {
            if (!OpenProcessToken(GetCurrentProcess(), TOKEN_DUPLICATE | TOKEN_QUERY | TOKEN_ASSIGN_PRIMARY | TOKEN_ADJUST_DEFAULT, out token)) throw new Win32Exception();
            if (!DuplicateTokenEx(token, 0, IntPtr.Zero, 2 /* impersonation */, 1 /* primary */, out lowToken)) throw new Win32Exception();
            if (!ConvertStringSidToSid("S-1-16-4096", out sid)) throw new Win32Exception();
            var label = new TOKEN_MANDATORY_LABEL { Sid = sid, Attributes = SE_GROUP_INTEGRITY };
            if (!SetTokenInformation(lowToken, TokenIntegrityLevel, ref label, (uint)(Marshal.SizeOf<TOKEN_MANDATORY_LABEL>() + GetLengthSid(sid)))) throw new Win32Exception();

            job = CreateJobObject(IntPtr.Zero, null);
            if (job.IsInvalid) throw new Win32Exception();
            var limits = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION
            {
                BasicLimitInformation = new() { LimitFlags = JOB_OBJECT_LIMIT_PROCESS_MEMORY | JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE | JOB_OBJECT_LIMIT_DIE_ON_UNHANDLED_EXCEPTION },
                ProcessMemoryLimit = (UIntPtr)MemoryLimit,
            };
            if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, ref limits, (uint)Marshal.SizeOf(limits))) throw new Win32Exception();
            var cpu = new JOBOBJECT_CPU_RATE_CONTROL_INFORMATION { ControlFlags = JOB_OBJECT_CPU_RATE_CONTROL_ENABLE | JOB_OBJECT_CPU_RATE_CONTROL_HARD_CAP, CpuRate = CpuRate };
            if (!SetInformationJobObject(job, JobObjectCpuRateControlInformation, ref cpu, (uint)Marshal.SizeOf(cpu))) throw new Win32Exception();

            var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>() };
            // CreateProcessW may write into the command line: a buffer, never a .NET string.
            var cmd = new System.Text.StringBuilder($"\"{exe}\" {arguments}");
            // Suspended until it is in the job, so it never runs a moment without the limits.
            if (!CreateProcessAsUser(lowToken, exe, cmd, IntPtr.Zero, IntPtr.Zero, false, CREATE_SUSPENDED | CREATE_NO_WINDOW, IntPtr.Zero, System.IO.Path.GetDirectoryName(exe), ref si, out var pi))
                throw new Win32Exception();
            var process = new SafeWaitHandle(pi.hProcess, ownsHandle: true);
            if (!AssignProcessToJobObject(job, pi.hProcess))
            {
                var error = new Win32Exception();
                TerminateProcess(pi.hProcess, 1);
                CloseHandle(pi.hThread);
                process.Dispose();
                throw error;
            }
            ResumeThread(pi.hThread);
            CloseHandle(pi.hThread);
            var child = new Child(job, process, pi.dwProcessId);
            job = null;
            return child;
        }
        finally
        {
            token?.Dispose();
            lowToken?.Dispose();
            job?.Dispose();
            if (sid != IntPtr.Zero) LocalFree(sid);
        }
    }

    // ── Win32 ────────────────────────────────────────────────

    private const uint TOKEN_DUPLICATE = 0x2, TOKEN_QUERY = 0x8, TOKEN_ASSIGN_PRIMARY = 0x1, TOKEN_ADJUST_DEFAULT = 0x80;
    private const int TokenIntegrityLevel = 25;
    private const uint SE_GROUP_INTEGRITY = 0x20;
    private const uint CREATE_SUSPENDED = 0x4, CREATE_NO_WINDOW = 0x08000000;
    private const int JobObjectExtendedLimitInformation = 9, JobObjectCpuRateControlInformation = 15;
    private const uint JOB_OBJECT_LIMIT_PROCESS_MEMORY = 0x100, JOB_OBJECT_LIMIT_DIE_ON_UNHANDLED_EXCEPTION = 0x400, JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;
    private const uint JOB_OBJECT_CPU_RATE_CONTROL_ENABLE = 0x1, JOB_OBJECT_CPU_RATE_CONTROL_HARD_CAP = 0x4;

    private const uint PIPE_ACCESS_DUPLEX = 0x3, FILE_FLAG_OVERLAPPED = 0x40000000, FILE_FLAG_FIRST_PIPE_INSTANCE = 0x80000;
    private const uint PIPE_TYPE_BYTE = 0x0, PIPE_REJECT_REMOTE_CLIENTS = 0x8;

    [StructLayout(LayoutKind.Sequential)]
    private struct SECURITY_ATTRIBUTES { public int nLength; public IntPtr lpSecurityDescriptor; public int bInheritHandle; }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string sddl, uint revision, out IntPtr sd, IntPtr size);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafePipeHandle CreateNamedPipe(string name, uint openMode, uint pipeMode, uint maxInstances, uint outSize, uint inSize, uint timeout, ref SECURITY_ATTRIBUTES sa);

    [StructLayout(LayoutKind.Sequential)]
    private struct TOKEN_MANDATORY_LABEL { public IntPtr Sid; public uint Attributes; }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS { public ulong a, b, c, d, e, f; }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_CPU_RATE_CONTROL_INFORMATION { public uint ControlFlags; public uint CpuRate; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out SafeFileHandle token);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool DuplicateTokenEx(SafeFileHandle token, uint access, IntPtr attributes, int level, int type, out SafeFileHandle newToken);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool ConvertStringSidToSid(string sid, out IntPtr psid);
    [DllImport("advapi32.dll")] private static extern int GetLengthSid(IntPtr sid);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool SetTokenInformation(SafeFileHandle token, int cls, ref TOKEN_MANDATORY_LABEL info, uint length);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr mem);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern SafeFileHandle CreateJobObject(IntPtr attributes, string? name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(SafeFileHandle job, int cls, ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION info, uint length);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(SafeFileHandle job, int cls, ref JOBOBJECT_CPU_RATE_CONTROL_INFORMATION info, uint length);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessAsUser(SafeFileHandle token, string app, System.Text.StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string? dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("kernel32.dll")] private static extern uint ResumeThread(IntPtr thread);
    [DllImport("kernel32.dll")] private static extern bool TerminateProcess(IntPtr process, uint code);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out int pid);
}
