using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace UsbDriveInspector
{
    internal static class NativeMethods
    {
        public const uint GENERIC_READ = 0x80000000;
        public const uint FILE_SHARE_READ = 0x00000001;
        public const uint FILE_SHARE_WRITE = 0x00000002;
        public const uint FILE_SHARE_DELETE = 0x00000004;
        public const uint OPEN_EXISTING = 3;

        public const uint PROCESS_DUP_HANDLE = 0x0040;
        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        public const uint DUPLICATE_SAME_ACCESS = 0x0002;
        public const uint FILE_TYPE_DISK = 1;

        public const int SystemExtendedHandleInformation = 64;
        public const int ObjectTypeInformation = 2;
        public const int ObjectNameInformation = 1;
        public const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);
        public const int StatusBufferOverflow = unchecked((int)0x80000005);
        public const int StatusAccessDenied = unchecked((int)0xC0000022);
        public const int StatusBufferTooSmall = unchecked((int)0xC0000023);

        public const int SW_RESTORE = 9;
        public const uint WM_CLOSE = 0x0010;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeFileHandle CreateFile(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, int processId);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetProcessTimes(
            IntPtr process, out long creationTime, out long exitTime, out long kernelTime, out long userTime);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsProcessCritical(
            IntPtr process, [MarshalAs(UnmanagedType.Bool)] out bool isCritical);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool OpenProcessToken(
            IntPtr process, uint desiredAccess, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetTokenInformation(
            IntPtr token, int informationClass, IntPtr information, int length, out int returnLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DuplicateHandle(
            IntPtr sourceProcessHandle,
            IntPtr sourceHandle,
            IntPtr targetProcessHandle,
            out IntPtr targetHandle,
            uint desiredAccess,
            bool inheritHandle,
            uint options);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern uint QueryDosDevice(string deviceName, StringBuilder targetPath, int max);

        [DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", CharSet = CharSet.Unicode,
            ExactSpelling = true, SetLastError = true)]
        public static extern uint GetFinalPathNameByHandle(
            IntPtr file, StringBuilder path, uint length, uint flags);

        [DllImport("kernel32.dll")]
        public static extern uint GetFileType(IntPtr handle);

        [DllImport("ntdll.dll")]
        public static extern int NtQuerySystemInformation(int infoClass, IntPtr buffer, int length, out int returnLength);

        [DllImport("ntdll.dll")]
        public static extern int NtQueryObject(IntPtr handle, int infoClass, IntPtr buffer, int length, out int returnLength);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX
        {
            public IntPtr Object;
            public IntPtr UniqueProcessId;
            public IntPtr HandleValue;
            public uint GrantedAccess;
            public ushort CreatorBackTraceIndex;
            public ushort ObjectTypeIndex;
            public uint HandleAttributes;
            public uint Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct UNICODE_STRING
        {
            public ushort Length;
            public ushort MaximumLength;
            public IntPtr Buffer;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct GENERIC_MAPPING
        {
            public uint GenericRead;
            public uint GenericWrite;
            public uint GenericExecute;
            public uint GenericAll;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct OBJECT_TYPE_INFORMATION
        {
            public UNICODE_STRING TypeName;
            public uint TotalNumberOfObjects;
            public uint TotalNumberOfHandles;
            public uint TotalPagedPoolUsage;
            public uint TotalNonPagedPoolUsage;
            public uint TotalNamePoolUsage;
            public uint TotalHandleTableUsage;
            public uint HighWaterNumberOfObjects;
            public uint HighWaterNumberOfHandles;
            public uint HighWaterPagedPoolUsage;
            public uint HighWaterNonPagedPoolUsage;
            public uint HighWaterNamePoolUsage;
            public uint HighWaterHandleTableUsage;
            public uint InvalidAttributes;
            public GENERIC_MAPPING GenericMapping;
            public uint ValidAccessMask;
            public byte SecurityRequired;
            public byte MaintainHandleCount;
            public byte TypeIndex;
            public byte ReservedByte;
            public uint PoolType;
            public uint DefaultPagedPoolCharge;
            public uint DefaultNonPagedPoolCharge;
        }
    }

    internal enum OccupantKind
    {
        Process,
        ExplorerWindow,
        Critical
    }

    internal sealed class Occupant
    {
        public int Pid;
        public string ProcessName = "";
        public string Name = "";
        public string TypeText = "";
        public string WindowTitle = "";
        public string PathText = "";
        public List<string> Files = new List<string>();
        public OccupantKind Kind;
        public IntPtr Hwnd;
        public DateTime StartTime;
    }

    internal sealed class ScanResult
    {
        public string Root = "";
        public List<Occupant> Occupants = new List<Occupant>();
        public string Error;
        public bool Cancelled;
        public int Skipped;
    }

    internal static class HandleScanner
    {
        private const uint FileNameOpened = 0x0008;
        private const uint TokenQuery = 0x0008;
        private const int TokenUser = 1;
        private const int TokenSessionId = 12;

        private static readonly HashSet<string> criticalNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "System", "Registry", "Idle", "smss", "csrss", "wininit", "services",
            "lsass", "winlogon", "svchost", "dwm", "fontdrvhost", "sihost",
            "taskhostw", "ctfmon", "conhost", "SearchIndexer", "SearchProtocolHost",
            "SearchFilterHost", "MsMpEng", "SecurityHealthService", "spoolsv",
            "WmiPrvSE", "audiodg", "dasHost", "wlanext", "unsecapp",
            "RuntimeBroker", "StartMenuExperienceHost", "ShellExperienceHost",
            "ApplicationFrameHost", "LockApp", "TextInputHost"
        };

        private sealed class ProcessEntry
        {
            public IntPtr Handle;
            public long CreationTime;
            public HashSet<string> Files;
        }

        internal static ScanResult Scan(string[] roots, Func<bool> cancelled)
        {
            ScanResult result = new ScanResult();
            if (CheckCancellation(result, cancelled))
            {
                return result;
            }

            Dictionary<string, string> devices = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> unresolvedRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (roots != null)
            {
                foreach (string root in roots)
                {
                    if (CheckCancellation(result, cancelled))
                    {
                        return result;
                    }

                    string drive = string.IsNullOrEmpty(root) ? "" : root.TrimEnd('\\');
                    if (drive.Length != 2 || drive[1] != ':' ||
                        char.ToUpperInvariant(drive[0]) < 'A' || char.ToUpperInvariant(drive[0]) > 'Z')
                    {
                        result.Skipped++;
                        continue;
                    }

                    string driveRoot = drive + "\\";
                    if (string.IsNullOrEmpty(result.Root))
                    {
                        result.Root = driveRoot;
                    }

                    string devicePath = GetDevicePath(drive);
                    if (string.IsNullOrEmpty(devicePath))
                    {
                        unresolvedRoots.Add(driveRoot);
                    }
                    else if (!devices.ContainsKey(devicePath))
                    {
                        devices.Add(devicePath, driveRoot);
                    }
                }
            }

            if (devices.Count == 0 && unresolvedRoots.Count == 0)
            {
                result.Error = "没有可扫描的有效盘符。";
                return result;
            }

            ushort fileTypeIndex;
            try
            {
                fileTypeIndex = GetFileTypeIndex();
            }
            catch (Exception ex)
            {
                result.Error = "无法获取文件句柄类型：" + ex.Message;
                return result;
            }

            int currentPid;
            using (Process current = Process.GetCurrentProcess())
            {
                currentPid = current.Id;
            }

            Dictionary<int, ProcessEntry> processes = new Dictionary<int, ProcessEntry>();
            int bufferSize = 4 * 1024 * 1024;
            IntPtr buffer = Marshal.AllocHGlobal(bufferSize);
            try
            {
                int returnLength;
                int status;
                long snapshotTime;
                while (true)
                {
                    if (CheckCancellation(result, cancelled))
                    {
                        return result;
                    }

                    snapshotTime = DateTime.UtcNow.ToFileTimeUtc();
                    status = NativeMethods.NtQuerySystemInformation(
                        NativeMethods.SystemExtendedHandleInformation, buffer, bufferSize, out returnLength);

                    if (status != NativeMethods.StatusInfoLengthMismatch &&
                        status != NativeMethods.StatusBufferTooSmall &&
                        status != NativeMethods.StatusBufferOverflow)
                    {
                        break;
                    }

                    bufferSize = checked(Math.Max(bufferSize * 2, returnLength + 65536));
                    buffer = Marshal.ReAllocHGlobal(buffer, new IntPtr(bufferSize));
                }

                if (CheckCancellation(result, cancelled))
                {
                    return result;
                }

                if (status != 0)
                {
                    result.Error = status == NativeMethods.StatusAccessDenied
                        ? "Windows 拒绝读取系统句柄列表，无法扫描文件占用（0xC0000022）。"
                        : "无法读取系统句柄列表，错误码：0x" + status.ToString("X8") + "。";
                    return result;
                }

                int headerSize = IntPtr.Size * 2;
                int entrySize = Marshal.SizeOf(typeof(NativeMethods.SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX));
                int usedSize = returnLength > 0 ? Math.Min(returnLength, bufferSize) : bufferSize;
                long handleCount = usedSize >= headerSize ? Marshal.ReadIntPtr(buffer).ToInt64() : -1;
                if (handleCount < 0 || handleCount > (usedSize - headerSize) / entrySize)
                {
                    result.Error = "系统句柄列表不完整。";
                    return result;
                }

                for (int i = 0; i < handleCount; i++)
                {
                    if (CheckCancellation(result, cancelled))
                    {
                        return result;
                    }

                    IntPtr entryPointer = IntPtr.Add(buffer, headerSize + i * entrySize);
                    NativeMethods.SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX entry =
                        (NativeMethods.SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX)Marshal.PtrToStructure(
                            entryPointer, typeof(NativeMethods.SYSTEM_HANDLE_TABLE_ENTRY_INFO_EX));
                    long ownerPid = entry.UniqueProcessId.ToInt64();
                    if (entry.ObjectTypeIndex != fileTypeIndex ||
                        ownerPid <= 0 || ownerPid > int.MaxValue || ownerPid == currentPid)
                    {
                        continue;
                    }

                    int pid = (int)ownerPid;
                    ProcessEntry process;
                    if (!processes.TryGetValue(pid, out process))
                    {
                        process = OpenSnapshotProcess(pid, snapshotTime);
                        processes.Add(pid, process);
                        if (process.Handle == IntPtr.Zero)
                        {
                            result.Skipped++;
                        }
                    }

                    if (process.Handle == IntPtr.Zero)
                    {
                        continue;
                    }

                    IntPtr duplicate;
                    if (!NativeMethods.DuplicateHandle(process.Handle, entry.HandleValue,
                        NativeMethods.GetCurrentProcess(), out duplicate, 0, false, NativeMethods.DUPLICATE_SAME_ACCESS))
                    {
                        result.Skipped++;
                        continue;
                    }

                    try
                    {
                        if (NativeMethods.GetFileType(duplicate) != NativeMethods.FILE_TYPE_DISK)
                        {
                            continue;
                        }

                        string objectName = devices.Count == 0 ? "" : QueryObjectName(duplicate);
                        bool matched = false;
                        if (!string.IsNullOrEmpty(objectName))
                        {
                            foreach (KeyValuePair<string, string> device in devices)
                            {
                                if (IsOnDevice(objectName, device.Key))
                                {
                                    AddFile(process, ToDrivePath(objectName, device.Key, device.Value));
                                    matched = true;
                                }
                            }
                        }

                        if (!matched && unresolvedRoots.Count != 0)
                        {
                            string path = GetFileDosPath(duplicate);
                            if (path != null && path.Length >= 3 && unresolvedRoots.Contains(path.Substring(0, 3)))
                            {
                                AddFile(process, path);
                                matched = true;
                            }
                            else if (path == null)
                            {
                                result.Skipped++;
                                continue;
                            }
                        }

                        if (!matched && objectName == null)
                        {
                            result.Skipped++;
                        }
                    }
                    finally
                    {
                        NativeMethods.CloseHandle(duplicate);
                    }
                }

                foreach (KeyValuePair<int, ProcessEntry> pair in processes)
                {
                    if (CheckCancellation(result, cancelled))
                    {
                        return result;
                    }
                    if (pair.Value.Files == null)
                    {
                        continue;
                    }

                    Occupant occupant = CreateOccupant(pair.Key, pair.Value, result);
                    if (occupant != null)
                    {
                        result.Occupants.Add(occupant);
                    }
                }

                result.Occupants.Sort(delegate(Occupant a, Occupant b)
                {
                    return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                });
                CheckCancellation(result, cancelled);
                return result;
            }
            finally
            {
                foreach (ProcessEntry process in processes.Values)
                {
                    if (process.Handle != IntPtr.Zero)
                    {
                        NativeMethods.CloseHandle(process.Handle);
                    }
                }
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static void AddFile(ProcessEntry process, string path)
        {
            if (process.Files == null)
            {
                process.Files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
            process.Files.Add(path);
        }

        private static bool CheckCancellation(ScanResult result, Func<bool> cancelled)
        {
            if (cancelled == null || !cancelled())
            {
                return false;
            }

            result.Cancelled = true;
            result.Occupants.Clear();
            return true;
        }

        private static ProcessEntry OpenSnapshotProcess(int pid, long snapshotTime)
        {
            ProcessEntry entry = new ProcessEntry();
            IntPtr handle = NativeMethods.OpenProcess(
                NativeMethods.PROCESS_DUP_HANDLE | NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (handle == IntPtr.Zero)
            {
                return entry;
            }

            long creationTime;
            // A PID reused after enumeration cannot identify the owner of a snapshot entry.
            if (!TryGetLiveCreationTime(handle, out creationTime) || creationTime > snapshotTime)
            {
                NativeMethods.CloseHandle(handle);
                return entry;
            }

            entry.Handle = handle;
            entry.CreationTime = creationTime;
            return entry;
        }

        private static bool TryGetLiveCreationTime(IntPtr handle, out long creationTime)
        {
            long exitTime;
            long kernelTime;
            long userTime;
            return NativeMethods.GetProcessTimes(handle, out creationTime, out exitTime, out kernelTime, out userTime) &&
                creationTime > 0 && exitTime == 0;
        }

        private static Occupant CreateOccupant(int pid, ProcessEntry entry, ScanResult result)
        {
            try
            {
                using (Process process = Process.GetProcessById(pid))
                {
                    DateTime startTime = SafeStartTime(process);
                    long liveCreationTime;
                    if (!TryGetLiveCreationTime(entry.Handle, out liveCreationTime) ||
                        liveCreationTime != entry.CreationTime)
                    {
                        result.Skipped++;
                        return null;
                    }
                    if (startTime != DateTime.MinValue && startTime.ToFileTimeUtc() != entry.CreationTime)
                    {
                        result.Skipped++;
                        return null;
                    }

                    string name = process.ProcessName;
                    Occupant occupant = new Occupant();
                    occupant.Pid = pid;
                    occupant.StartTime = startTime;
                    occupant.Name = name;
                    occupant.ProcessName = name;
                    occupant.Files = new List<string>(entry.Files);
                    occupant.Files.Sort(StringComparer.OrdinalIgnoreCase);
                    occupant.Hwnd = SafeMainWindowHandle(process);
                    occupant.WindowTitle = SafeWindowTitle(process, occupant.Hwnd);
                    occupant.PathText = SafeExePath(process);
                    occupant.TypeText = "程序";
                    occupant.Kind = OccupantKind.Process;

                    bool identityUnavailable = false;
                    if (startTime == DateTime.MinValue || !CanClose(entry.Handle, name, out identityUnavailable))
                    {
                        occupant.Kind = OccupantKind.Critical;
                        occupant.TypeText = "受保护或无法确认身份";
                        if (startTime == DateTime.MinValue || identityUnavailable)
                        {
                            result.Skipped++;
                        }
                    }
                    else if (string.Equals(name, "explorer", StringComparison.OrdinalIgnoreCase))
                    {
                        occupant.TypeText = "资源管理器";
                    }
                    else if (occupant.Hwnd == IntPtr.Zero)
                    {
                        occupant.TypeText = "后台程序";
                    }

                    if (string.IsNullOrEmpty(occupant.WindowTitle))
                    {
                        occupant.WindowTitle = "(无窗口)";
                    }

                    if (!TryGetLiveCreationTime(entry.Handle, out liveCreationTime))
                    {
                        result.Skipped++;
                        return null;
                    }
                    return occupant;
                }
            }
            catch (ArgumentException)
            {
            }
            catch (InvalidOperationException)
            {
            }
            catch (Win32Exception)
            {
            }

            result.Skipped++;
            return null;
        }

        internal static bool CanClose(Process process)
        {
            if (process == null)
            {
                return false;
            }

            try
            {
                using (Process current = Process.GetCurrentProcess())
                {
                    if (process.Id == current.Id)
                    {
                        return false;
                    }
                }

                DateTime startTime = SafeStartTime(process);
                if (startTime == DateTime.MinValue)
                {
                    return false;
                }

                IntPtr handle = NativeMethods.OpenProcess(
                    NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, process.Id);
                if (handle == IntPtr.Zero)
                {
                    return false;
                }

                try
                {
                    long creationTime;
                    bool identityUnavailable;
                    return TryGetLiveCreationTime(handle, out creationTime) &&
                        startTime.ToFileTimeUtc() == creationTime &&
                        CanClose(handle, process.ProcessName, out identityUnavailable) &&
                        TryGetLiveCreationTime(handle, out creationTime);
                }
                finally
                {
                    NativeMethods.CloseHandle(handle);
                }
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
            catch (Win32Exception)
            {
                return false;
            }
        }

        private static bool CanClose(IntPtr process, string name, out bool identityUnavailable)
        {
            identityUnavailable = false;
            if (string.IsNullOrEmpty(name))
            {
                identityUnavailable = true;
                return false;
            }
            if (criticalNames.Contains(name))
            {
                return false;
            }

            try
            {
                bool isCritical;
                if (!NativeMethods.IsProcessCritical(process, out isCritical))
                {
                    identityUnavailable = true;
                    return false;
                }
                if (isCritical)
                {
                    return false;
                }

                SecurityIdentifier owner;
                int ownerSession;
                SecurityIdentifier currentUser;
                int currentSession;
                if (!TryReadIdentity(process, out owner, out ownerSession) ||
                    !TryReadIdentity(NativeMethods.GetCurrentProcess(), out currentUser, out currentSession))
                {
                    identityUnavailable = true;
                    return false;
                }

                return ownerSession != 0 && ownerSession == currentSession &&
                    !owner.IsWellKnown(WellKnownSidType.LocalSystemSid) &&
                    !owner.IsWellKnown(WellKnownSidType.LocalServiceSid) &&
                    !owner.IsWellKnown(WellKnownSidType.NetworkServiceSid) &&
                    owner.Equals(currentUser);
            }
            catch (EntryPointNotFoundException)
            {
                identityUnavailable = true;
                return false;
            }
            catch (ArgumentException)
            {
                identityUnavailable = true;
                return false;
            }
            catch (System.Security.SecurityException)
            {
                identityUnavailable = true;
                return false;
            }
        }

        private static bool TryReadIdentity(IntPtr process, out SecurityIdentifier user, out int session)
        {
            user = null;
            session = 0;
            IntPtr token;
            if (!NativeMethods.OpenProcessToken(process, TokenQuery, out token))
            {
                return false;
            }

            IntPtr buffer = IntPtr.Zero;
            try
            {
                int size;
                NativeMethods.GetTokenInformation(token, TokenUser, IntPtr.Zero, 0, out size);
                if (size < IntPtr.Size)
                {
                    return false;
                }

                buffer = Marshal.AllocHGlobal(size);
                int length;
                if (!NativeMethods.GetTokenInformation(token, TokenUser, buffer, size, out length))
                {
                    return false;
                }

                user = new SecurityIdentifier(Marshal.ReadIntPtr(buffer));
                if (!NativeMethods.GetTokenInformation(token, TokenSessionId, buffer, size, out length) ||
                    length != sizeof(int))
                {
                    return false;
                }

                session = Marshal.ReadInt32(buffer);
                return true;
            }
            finally
            {
                if (buffer != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(buffer);
                }
                NativeMethods.CloseHandle(token);
            }
        }

        private static ushort GetFileTypeIndex()
        {
            string path = Path.GetTempFileName();
            try
            {
                using (SafeFileHandle handle = NativeMethods.CreateFile(
                    path,
                    NativeMethods.GENERIC_READ,
                    NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE | NativeMethods.FILE_SHARE_DELETE,
                    IntPtr.Zero,
                    NativeMethods.OPEN_EXISTING,
                    0,
                    IntPtr.Zero))
                {
                    if (handle.IsInvalid)
                    {
                        throw new Exception("无法创建临时文件");
                    }

                    int size = 4096;
                    IntPtr buffer = Marshal.AllocHGlobal(size);
                    try
                    {
                        int needed;
                        int status = NativeMethods.NtQueryObject(
                            handle.DangerousGetHandle(),
                            NativeMethods.ObjectTypeInformation,
                            buffer,
                            size,
                            out needed);

                        if (status != 0)
                        {
                            throw new Exception("NtQueryObject 返回 0x" + status.ToString("X8"));
                        }

                        NativeMethods.OBJECT_TYPE_INFORMATION info =
                            (NativeMethods.OBJECT_TYPE_INFORMATION)Marshal.PtrToStructure(
                                buffer,
                                typeof(NativeMethods.OBJECT_TYPE_INFORMATION));
                        return info.TypeIndex;
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buffer);
                    }
                }
            }
            finally
            {
                try
                {
                    File.Delete(path);
                }
                catch
                {
                }
            }
        }

        private static string GetDevicePath(string root)
        {
            StringBuilder buffer = new StringBuilder(1024);
            uint result = NativeMethods.QueryDosDevice(root.TrimEnd('\\'), buffer, buffer.Capacity);
            if (result == 0)
            {
                return "";
            }
            return buffer.ToString();
        }

        private static string GetFileDosPath(IntPtr handle)
        {
            StringBuilder buffer = new StringBuilder(512);
            while (true)
            {
                // The default volume-name format is DOS, and the opened name avoids normalization.
                uint length = NativeMethods.GetFinalPathNameByHandle(
                    handle, buffer, (uint)buffer.Capacity, FileNameOpened);
                if (length == 0 || length > 32768)
                {
                    return null;
                }
                if (length < buffer.Capacity)
                {
                    string path = buffer.ToString();
                    const string dosPrefix = @"\\?\";
                    if (path.StartsWith(dosPrefix, StringComparison.Ordinal))
                    {
                        path = path.Substring(dosPrefix.Length);
                    }
                    return path;
                }

                buffer.EnsureCapacity((int)length + 1);
            }
        }

        private static bool IsOnDevice(string objectName, string devicePath)
        {
            return string.Equals(objectName, devicePath, StringComparison.OrdinalIgnoreCase) ||
                objectName.StartsWith(devicePath + "\\", StringComparison.OrdinalIgnoreCase);
        }

        private static string ToDrivePath(string objectName, string devicePath, string root)
        {
            if (objectName.Length <= devicePath.Length)
            {
                return root;
            }
            return root.TrimEnd('\\') + objectName.Substring(devicePath.Length);
        }

        private static string QueryObjectName(IntPtr handle)
        {
            int size = 1024;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                IntPtr buffer = Marshal.AllocHGlobal(size);
                try
                {
                    int needed;
                    int status = NativeMethods.NtQueryObject(
                        handle,
                        NativeMethods.ObjectNameInformation,
                        buffer,
                        size,
                        out needed);

                    if (status == 0)
                    {
                        NativeMethods.UNICODE_STRING name =
                            (NativeMethods.UNICODE_STRING)Marshal.PtrToStructure(
                                buffer,
                                typeof(NativeMethods.UNICODE_STRING));
                        if (name.Buffer == IntPtr.Zero || name.Length == 0)
                        {
                            return "";
                        }
                        return Marshal.PtrToStringUni(name.Buffer, name.Length / 2);
                    }

                    if (status == NativeMethods.StatusInfoLengthMismatch ||
                        status == NativeMethods.StatusBufferOverflow ||
                        status == NativeMethods.StatusBufferTooSmall)
                    {
                        size = Math.Max(size * 2, needed + 16);
                        continue;
                    }

                    return null;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            return null;
        }

        public static IntPtr FindWindowForProcess(int pid)
        {
            IntPtr found = IntPtr.Zero;
            NativeMethods.EnumWindows(
                delegate(IntPtr hwnd, IntPtr lParam)
                {
                    uint windowPid;
                    NativeMethods.GetWindowThreadProcessId(hwnd, out windowPid);
                    if ((int)windowPid == pid && NativeMethods.IsWindowVisible(hwnd))
                    {
                        found = hwnd;
                        return false;
                    }
                    return true;
                },
                IntPtr.Zero);
            return found;
        }

        private static IntPtr SafeMainWindowHandle(Process process)
        {
            try
            {
                IntPtr handle = process.MainWindowHandle;
                if (handle != IntPtr.Zero)
                {
                    return handle;
                }
            }
            catch
            {
            }
            return FindWindowForProcess(process.Id);
        }

        private static string SafeWindowTitle(Process process, IntPtr handle)
        {
            try
            {
                if (!string.IsNullOrEmpty(process.MainWindowTitle))
                {
                    return process.MainWindowTitle;
                }
            }
            catch
            {
            }
            return GetWindowTitle(handle);
        }

        private static string SafeExePath(Process process)
        {
            try
            {
                if (process.MainModule != null && process.MainModule.FileName != null)
                {
                    return process.MainModule.FileName;
                }
            }
            catch
            {
            }
            return "";
        }

        internal static DateTime SafeStartTime(Process process)
        {
            try
            {
                return process.StartTime;
            }
            catch
            {
                return DateTime.MinValue;
            }
        }

        public static string GetWindowTitle(IntPtr handle)
        {
            if (handle == IntPtr.Zero)
            {
                return "";
            }

            StringBuilder buffer = new StringBuilder(512);
            NativeMethods.GetWindowText(handle, buffer, buffer.Capacity);
            return buffer.ToString();
        }
    }

    internal static class ExplorerWindows
    {
        public static List<Occupant> Find(string root)
        {
            List<Occupant> result = new List<Occupant>();
            if (string.IsNullOrEmpty(root))
            {
                return result;
            }

            root = root.TrimEnd('\\') + "\\";
            object shell = null;
            object windows = null;

            try
            {
                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null)
                {
                    return result;
                }

                shell = Activator.CreateInstance(shellType);
                windows = GetComProperty(shell, "Windows");
                if (windows == null)
                {
                    return result;
                }

                int count = Convert.ToInt32(GetComProperty(windows, "Count"));
                for (int i = 0; i < count; i++)
                {
                    object window = null;
                    try
                    {
                        window = windows.GetType().InvokeMember(
                            "Item",
                            BindingFlags.InvokeMethod,
                            null,
                            windows,
                            new object[] { i });

                        if (window == null)
                        {
                            continue;
                        }

                        long hwndValue = Convert.ToInt64(GetComProperty(window, "HWND"));
                        string url = GetComProperty(window, "LocationURL") as string;
                        if (hwndValue == 0 || string.IsNullOrEmpty(url))
                        {
                            continue;
                        }

                        string path = null;
                        if (url.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                        {
                            try
                            {
                                path = new Uri(url).LocalPath;
                            }
                            catch
                            {
                            }
                        }

                        if (path == null ||
                            !path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        Occupant occupant = new Occupant();
                        occupant.Kind = OccupantKind.ExplorerWindow;
                        occupant.Hwnd = new IntPtr(hwndValue);
                        occupant.Name = "资源管理器窗口";
                        occupant.TypeText = "资源管理器窗口";
                        occupant.WindowTitle = HandleScanner.GetWindowTitle(occupant.Hwnd);
                        occupant.PathText = path;
                        occupant.ProcessName = "explorer";

                        uint pid;
                        NativeMethods.GetWindowThreadProcessId(occupant.Hwnd, out pid);
                        occupant.Pid = (int)pid;

                        try
                        {
                            using (Process process = Process.GetProcessById(occupant.Pid))
                            {
                                occupant.StartTime = HandleScanner.SafeStartTime(process);
                                if (!HandleScanner.CanClose(process) ||
                                    !string.Equals(process.ProcessName, "explorer", StringComparison.OrdinalIgnoreCase))
                                {
                                    occupant.Kind = OccupantKind.Critical;
                                }
                            }
                        }
                        catch
                        {
                            occupant.Kind = OccupantKind.Critical;
                        }

                        if (occupant.Kind == OccupantKind.Critical)
                        {
                            occupant.TypeText = "受保护或无法确认身份";
                        }
                        result.Add(occupant);
                    }
                    catch
                    {
                    }
                    finally
                    {
                        if (window != null)
                        {
                            try
                            {
                                Marshal.ReleaseComObject(window);
                            }
                            catch
                            {
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            finally
            {
                try
                {
                    if (windows != null)
                    {
                        Marshal.ReleaseComObject(windows);
                    }
                }
                catch
                {
                }
                try
                {
                    if (shell != null)
                    {
                        Marshal.ReleaseComObject(shell);
                    }
                }
                catch
                {
                }
            }

            return result;
        }

        private static object GetComProperty(object comObject, string name)
        {
            try
            {
                return comObject.GetType().InvokeMember(
                    name,
                    BindingFlags.GetProperty,
                    null,
                    comObject,
                    null);
            }
            catch
            {
                return comObject.GetType().InvokeMember(
                    name,
                    BindingFlags.InvokeMethod,
                    null,
                    comObject,
                    null);
            }
        }
    }
}
