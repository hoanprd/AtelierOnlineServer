using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AOOfflineServer.Launcher.Services;

/// <summary>
/// Manages a process-lifetime Win32 Job Object configured with JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
/// so attached child processes (AOOfflineServer.exe, FridaHook, bundled adb.exe daemon) are
/// automatically terminated by the Windows kernel if the Launcher exits, crashes, or is End-Tasked.
/// The Launcher itself is never assigned to this job so self-restart and self-update scripts survive.
/// </summary>
public static class ChildProcessGuard
{
    private const int JobObjectExtendedLimitInformation = 9;
    private const uint JobObjectLimitKillOnJobClose = 0x00002000;
    private const uint ProcessQueryLimitedInformation = 0x1000;

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObjectW(IntPtr lpJobAttributes, string? lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(
        IntPtr hJob,
        int infoType,
        IntPtr lpJobObjectInfo,
        uint cbJobObjectInfoLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageNameW(
        IntPtr hProcess,
        uint dwFlags,
        char[] lpExeName,
        ref int lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    private static readonly Lazy<IntPtr> JobHandle = new(CreateKillOnCloseJob, isThreadSafe: true);

    public static bool IsAvailable => OperatingSystem.IsWindows() && JobHandle.Value != IntPtr.Zero;

    private static IntPtr CreateKillOnCloseJob()
    {
        if (!OperatingSystem.IsWindows())
            return IntPtr.Zero;

        IntPtr hJob = IntPtr.Zero;
        IntPtr infoPtr = IntPtr.Zero;
        try
        {
            hJob = CreateJobObjectW(IntPtr.Zero, null);
            if (hJob == IntPtr.Zero)
            {
                Debug.WriteLine($"[ChildProcessGuard] CreateJobObjectW failed: win32={Marshal.GetLastWin32Error()}");
                return IntPtr.Zero;
            }

            var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION
            {
                BasicLimitInformation = new JOBOBJECT_BASIC_LIMIT_INFORMATION
                {
                    LimitFlags = JobObjectLimitKillOnJobClose
                }
            };

            int size = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
            infoPtr = Marshal.AllocHGlobal(size);
            Marshal.StructureToPtr(info, infoPtr, fDeleteOld: false);

            if (!SetInformationJobObject(hJob, JobObjectExtendedLimitInformation, infoPtr, (uint)size))
            {
                Debug.WriteLine($"[ChildProcessGuard] SetInformationJobObject failed (size={size}): win32={Marshal.GetLastWin32Error()}");
                CloseHandle(hJob);
                return IntPtr.Zero;
            }

            // Intentionally keep hJob open for the lifetime of the Launcher process so the OS
            // closes it on exit/crash/End Task and terminates all assigned child trees.
            return hJob;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ChildProcessGuard] CreateKillOnCloseJob error: {ex.Message}");
            if (hJob != IntPtr.Zero)
            {
                try { CloseHandle(hJob); } catch { /* ignore */ }
            }
            return IntPtr.Zero;
        }
        finally
        {
            if (infoPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(infoPtr);
        }
    }

    public static bool Attach(Process process)
    {
        if (!OperatingSystem.IsWindows() || process is null)
            return false;

        try
        {
            var hJob = JobHandle.Value;
            if (hJob == IntPtr.Zero || process.HasExited)
                return false;

            if (!AssignProcessToJobObject(hJob, process.Handle))
            {
                Debug.WriteLine($"[ChildProcessGuard] AssignProcessToJobObject(pid={process.Id}) failed: win32={Marshal.GetLastWin32Error()}");
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ChildProcessGuard] Attach failed: {ex.Message}");
            return false;
        }
    }

    public static string? TryGetProcessImagePath(Process process)
    {
        if (process is null) return null;

        if (OperatingSystem.IsWindows())
        {
            IntPtr hProc = IntPtr.Zero;
            try
            {
                hProc = OpenProcess(ProcessQueryLimitedInformation, bInheritHandle: false, process.Id);
                if (hProc != IntPtr.Zero)
                {
                    var buffer = new char[1024];
                    int size = buffer.Length;
                    if (QueryFullProcessImageNameW(hProc, 0, buffer, ref size) && size > 0)
                    {
                        return new string(buffer, 0, size);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ChildProcessGuard] QueryFullProcessImageNameW failed: {ex.Message}");
            }
            finally
            {
                if (hProc != IntPtr.Zero)
                {
                    try { CloseHandle(hProc); } catch { /* ignore */ }
                }
            }
        }

        try
        {
            return process.MainModule?.FileName;
        }
        catch
        {
            return null;
        }
    }

    public static bool IsPathInsideDirectory(string? candidatePath, string? rootDir)
    {
        if (string.IsNullOrWhiteSpace(candidatePath) || string.IsNullOrWhiteSpace(rootDir))
            return false;

        try
        {
            var fullCandidate = Path.GetFullPath(candidatePath);
            var fullRoot = Path.GetFullPath(rootDir)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            return fullCandidate.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
