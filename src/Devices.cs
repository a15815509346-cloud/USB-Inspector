using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace UsbDriveInspector
{
    internal sealed class UsbDisk
    {
        public string Id;
        public string[] Roots;
        public string Display;
        public bool Ready;
        public bool CanEject;
        public string Note = "";

        public override string ToString()
        {
            return Display;
        }
    }

    internal static partial class Devices
    {
        private const string StorageScope = @"root\Microsoft\Windows\Storage";
        private const uint Success = 0;
        private const uint NoSuchDevNode = 0x0D;
        private const uint AccessDenied = 0x33;
        private const uint DeviceRemovable = 0x04;
        private const uint RegistryService = 0x05;
        private const uint RegistryCapabilities = 0x10;
        private const uint EjectionRelations = 0x04;
        private const uint StorageGetDeviceNumber = 0x002D1080;
        private const uint VolumeGetDiskExtents = 0x00560000;
        private const uint DiskDeviceType = 7;
        private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
        private static readonly PropertyKey LastArrivalKey =
            new PropertyKey("83da6326-97a6-4088-9453-a1923f573b29", 102);

        private sealed class Candidate
        {
            public UsbDisk Disk;
            public uint Number;
            public UsbTarget Target;
            public SortedDictionary<string, string> RootVolumes;
        }

        private sealed class UsbTarget
        {
            public uint Node;
            public uint DiskNode;
            public string Identity;
        }

        private enum Veto
        {
            Unknown, LegacyDevice, PendingClose, Application, Service, OpenHandles,
            Device, Driver, IllegalRequest, InsufficientPower, NonDisableable,
            LegacyDriver, InsufficientRights, AlreadyRemoved
        }

        public static List<UsbDisk> List()
        {
            // Listing a volume does not require permission to remove its physical device.
            return Discover().Select(x => x.Disk).ToList();
        }

        public static bool Eject(UsbDisk disk, System.Threading.CancellationToken token, out string error, out bool retryable)
        {
            error = null;
            retryable = false;
            if (disk == null || !disk.CanEject || String.IsNullOrEmpty(disk.Id) || disk.Roots == null)
            {
                error = "请先选择一个可弹出的 USB 磁盘。";
                return false;
            }

            Candidate candidate;
            try
            {
                candidate = Discover().SingleOrDefault(item => item.Disk.CanEject &&
                    String.Equals(item.Disk.Id, disk.Id, StringComparison.Ordinal) &&
                    item.Disk.Roots.SequenceEqual(disk.Roots, IgnoreCase));
                if (candidate == null || candidate.Target == null)
                {
                    error = "设备已变化或无法确认弹出范围，请刷新后重试。";
                    return false;
                }
                GuardSystemVolumes(candidate);
            }
            catch (Exception ex)
            {
                if (!IsStorageError(ex))
                    throw;
                error = "无法核实磁盘或分页文件信息，已停止弹出。";
                return false;
            }

            UsbTarget target = ResolveTarget(candidate.Target.DiskNode);
            if (target == null || target.Identity != candidate.Target.Identity ||
                target.Node != candidate.Target.Node ||
                candidate.RootVolumes.Any(volume => !IgnoreCase.Equals(VolumeName(volume.Key), volume.Value)))
            {
                error = "磁盘已断开、卷已变更，或当前无法安全弹出。请刷新后重新选择。";
                return false;
            }

            Veto veto;
            var name = new StringBuilder(260);
            token.ThrowIfCancellationRequested();
            uint result = CM_Request_Device_EjectW(target.Node, out veto, name, 260, 0);
            if (result == Success)
                return true;

            switch (veto)
            {
                case Veto.PendingClose:
                    retryable = true;
                    error = "Windows 正在关闭磁盘上的文件，请稍候再试。";
                    break;
                case Veto.Application:
                case Veto.Service:
                case Veto.OpenHandles:
                    retryable = true;
                    error = "磁盘仍被程序或服务使用，请关闭相关文件或窗口后重试。";
                    break;
                case Veto.InsufficientRights:
                    error = "当前会话没有安全弹出该设备的权限。";
                    break;
                case Veto.AlreadyRemoved:
                    error = "设备已断开。请刷新设备列表。";
                    break;
                case Veto.IllegalRequest:
                case Veto.NonDisableable:
                case Veto.LegacyDevice:
                case Veto.LegacyDriver:
                    error = "设备或驱动程序不支持此次安全弹出。";
                    break;
                case Veto.InsufficientPower:
                    error = "设备电源状态阻止了安全弹出。";
                    break;
                case Veto.Device:
                case Veto.Driver:
                    error = "设备或驱动程序拒绝了安全弹出请求。";
                    break;
                default:
                    error = result == AccessDenied ? "当前会话没有安全弹出该设备的权限。" :
                        "Windows 拒绝安全弹出，错误代码 0x" + result.ToString("X", CultureInfo.InvariantCulture) + "。";
                    break;
            }
            return false;
        }

        private static bool IsStorageError(Exception error)
        {
            return error is ManagementException || error is COMException || error is UnauthorizedAccessException ||
                error is InvalidOperationException || error is IOException;
        }

        // WMI is a final safety check, never a prerequisite for showing or scanning a letter.
        private static void GuardSystemVolumes(Candidate candidate)
        {
            var blocked = ReadProtectedVolumes();
            if (candidate.RootVolumes.Values.Any(blocked.Contains))
                throw new InvalidOperationException("系统卷或分页卷不能弹出。");
            string number = candidate.Number.ToString(CultureInfo.InvariantCulture);
            using (var q = new ManagementObjectSearcher(StorageScope,
                "SELECT IsBoot, IsSystem, BootFromDisk FROM MSFT_Disk WHERE Number = " + number))
            using (var rows = q.Get())
            {
                int count = 0;
                foreach (ManagementObject row in rows)
                using (row)
                {
                    count++;
                    if (!Object.Equals(row["IsBoot"], false) || !Object.Equals(row["IsSystem"], false) ||
                        Object.Equals(row["BootFromDisk"], true))
                        throw new InvalidOperationException("不能弹出系统盘或启动盘。");
                }
                if (count != 1) throw new InvalidOperationException("无法确定物理磁盘。");
            }
            using (var q = new ManagementObjectSearcher(StorageScope,
                "SELECT AccessPaths FROM MSFT_Partition WHERE DiskNumber = " + number))
            using (var rows = q.Get())
            {
                foreach (ManagementObject row in rows)
                using (row)
                    foreach (string path in row["AccessPaths"] as string[] ?? new string[0])
                        if (!String.IsNullOrEmpty(path) && blocked.Contains(VolumeName(path.TrimEnd('\\') + "\\")))
                            throw new InvalidOperationException("该设备包含系统或分页卷。");
            }
        }

        private static string RowText(ManagementObject row, string property)
        {
            return Convert.ToString(row[property], CultureInfo.InvariantCulture);
        }

        private static void AddIdentity(StringBuilder identity, params object[] parts)
        {
            foreach (object part in parts)
            {
                string value = (Convert.ToString(part, CultureInfo.InvariantCulture) ?? "").ToUpperInvariant();
                identity.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value);
            }
        }

        private static HashSet<string> ReadProtectedVolumes()
        {
            var volumes = new HashSet<string>(IgnoreCase);
            volumes.Add(ResolveContainingVolume(Environment.GetFolderPath(Environment.SpecialFolder.Windows)));
            using (var searcher = new ManagementObjectSearcher("root\\cimv2", "SELECT Name FROM Win32_PageFileUsage"))
            using (ManagementObjectCollection rows = searcher.Get())
            {
                foreach (ManagementObject row in rows)
                using (row)
                    volumes.Add(ResolveContainingVolume(RowText(row, "Name")));
            }
            return volumes;
        }

        private static string ResolveContainingVolume(string path)
        {
            if (path.StartsWith(@"\??\", StringComparison.Ordinal))
                path = path.Substring(4);
            var mount = new StringBuilder(32768);
            string volume;
            if (String.IsNullOrWhiteSpace(path) || !GetVolumePathNameW(path, mount, (uint)mount.Capacity) ||
                (volume = VolumeName(mount.ToString())) == null)
                throw new InvalidOperationException("无法确定 Windows 或分页文件所在的卷。");
            return volume;
        }

        private static string VolumeName(string mount)
        {
            if (mount.StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase))
                return mount;

            var volume = new StringBuilder(64);
            return GetVolumeNameForVolumeMountPointW(mount, volume, (uint)volume.Capacity)
                ? volume.ToString() : null;
        }

        private static UsbTarget ResolveTarget(uint diskNode)
        {
            var diskIdBuffer = new StringBuilder(256);
            if (CM_Get_Device_IDW(diskNode, diskIdBuffer, (uint)diskIdBuffer.Capacity, 0) != Success) return null;
            string diskId = diskIdBuffer.ToString();
            uint parent, firstChild, sibling;
            if (CM_Get_Parent(out parent, diskNode, 0) != Success ||
                CM_Get_Child(out firstChild, parent, 0) != Success || firstChild != diskNode ||
                CM_Get_Sibling(out sibling, diskNode, 0) != NoSuchDevNode)
                return null;

            // A standalone storage function can be removed without touching its USB hub or another LUN.
            var parentIdBuffer = new StringBuilder(256);
            if (CM_Get_Device_IDW(parent, parentIdBuffer, (uint)parentIdBuffer.Capacity, 0) != Success)
                return null;
            string parentId = parentIdBuffer.ToString();
            if (!parentId.StartsWith(@"USB\VID_", StringComparison.OrdinalIgnoreCase) ||
                parentId.IndexOf("&MI_", StringComparison.OrdinalIgnoreCase) >= 0)
                return null;

            string service = ReadRegistryString(parent, RegistryService);
            if (!IgnoreCase.Equals(service, "USBSTOR") && !IgnoreCase.Equals(service, "UASPStor"))
                return null;

            uint type, length = 4;
            var data = new byte[4];
            if (CM_Get_DevNode_Registry_PropertyW(parent, RegistryCapabilities, out type, data, ref length, 0) != Success ||
                type != 4 || length != 4 || (BitConverter.ToUInt32(data, 0) & DeviceRemovable) == 0)
                return null;
            if (!HasLocalEjectionRelations(parentId, parentId, diskId) ||
                !HasLocalEjectionRelations(diskId, parentId, diskId))
                return null;

            ulong diskArrival = LastArrival(diskNode);
            ulong parentArrival = LastArrival(parent);
            var identity = new StringBuilder();
            AddIdentity(identity, diskId, parentId, diskArrival, parentArrival);
            return new UsbTarget { DiskNode = diskNode, Node = parent, Identity = identity.ToString() };
        }

        private static bool HasLocalEjectionRelations(string instance, string parentId, string diskId)
        {
            uint size;
            // No value means that Windows reports no additional ejection dependencies.
            uint status = CM_Get_Device_ID_List_SizeW(out size, instance, EjectionRelations);
            if (status == 0x25) return true; // CR_NO_SUCH_VALUE
            if (status != Success || size > 65536) return false;
            if (size == 0) return true;
            var buffer = new char[size];
            return CM_Get_Device_ID_ListW(instance, buffer, size, EjectionRelations) == Success &&
                new string(buffer).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries)
                    .All(relation => IgnoreCase.Equals(relation, parentId) || IgnoreCase.Equals(relation, diskId));
        }

        private static string ReadRegistryString(uint node, uint property)
        {
            var buffer = new byte[512];
            uint type, size = (uint)buffer.Length;
            if (CM_Get_DevNode_Registry_PropertyW(node, property, out type, buffer, ref size, 0) != Success ||
                type != 1 || size > buffer.Length)
                return null;
            return Encoding.Unicode.GetString(buffer, 0, (int)size).TrimEnd('\0');
        }

        private static ulong LastArrival(uint node)
        {
            PropertyKey key = LastArrivalKey;
            var buffer = new byte[8];
            uint type, length = (uint)buffer.Length;
            return CM_Get_DevNode_PropertyW(node, ref key, out type, buffer, ref length, 0) == Success &&
                type == 0x10 && length == buffer.Length ? BitConverter.ToUInt64(buffer, 0) : 0;
        }

        private static SafeFileHandle OpenForQuery(string path)
        {
            return CreateFileW(path, 0, 7, IntPtr.Zero, 3, 0, IntPtr.Zero);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey
        {
            public Guid Format;
            public uint Id;

            public PropertyKey(string format, uint id)
            {
                Format = new Guid(format);
                Id = id;
            }
        }


        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Get_DevNode_PropertyW(uint node, ref PropertyKey key,
            out uint type, [Out] byte[] buffer, ref uint length, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Get_DevNode_Registry_PropertyW(uint node, uint property,
            out uint type, [Out] byte[] buffer, ref uint length, uint flags);


        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Get_Device_IDW(uint node, StringBuilder id, uint size, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Get_Device_ID_List_SizeW(out uint size, string filter, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Get_Device_ID_ListW(string filter, [Out] char[] buffer, uint size, uint flags);

        [DllImport("cfgmgr32.dll", ExactSpelling = true)]
        private static extern uint CM_Get_Parent(out uint parent, uint node, uint flags);

        [DllImport("cfgmgr32.dll", ExactSpelling = true)]
        private static extern uint CM_Get_Child(out uint child, uint node, uint flags);

        [DllImport("cfgmgr32.dll", ExactSpelling = true)]
        private static extern uint CM_Get_Sibling(out uint sibling, uint node, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Request_Device_EjectW(uint node, out Veto veto, StringBuilder name,
            uint capacity, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern SafeFileHandle CreateFileW(string path, uint access, uint share,
            IntPtr security, uint mode, uint attributes, IntPtr template);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeviceIoControl(SafeFileHandle handle, uint control, IntPtr input,
            uint inputSize, [Out] byte[] output, uint outputSize, out uint returned, IntPtr overlapped);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetVolumePathNameW(string path, StringBuilder mount, uint size);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetVolumeNameForVolumeMountPointW(string mount, StringBuilder volume, uint size);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetVolumeInformationW(string root, IntPtr name, uint nameSize, out uint serial,
            out uint maxComponentLength, out uint flags, IntPtr fileSystem, uint fileSystemSize);
    }
}


