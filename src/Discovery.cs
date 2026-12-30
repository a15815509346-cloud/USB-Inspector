using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace UsbDriveInspector
{
    internal static partial class Devices
    {
        private const uint UnknownNumber = UInt32.MaxValue;
        private const uint UsbBus = 7;
        private sealed class Hardware
        {
            public string Name, Id, Container;
            public uint Number = UnknownNumber;
            public UsbTarget Target;
            public List<string> Hints = new List<string>();
        }
        private sealed class Letter
        {
            public string Root, Label="", Volume="", Key="", Hint="";
            public bool Removable, Ready, Verified;
            public uint Number = UnknownNumber, Bus;
            public Hardware Hardware;
        }

        // The disk interface and volume must independently point to the same physical
        // number. Labels, registry history and portable-device names are display hints only.
        private static string[] DeviceIds(string deviceClass)
        {
            const uint presentClass=0x300;
            uint size;
            if (CM_Get_Device_ID_List_SizeW(out size,deviceClass,presentClass)!=Success ||
                size<2 || size>1048576) return new string[0];
            var data=new char[size];
            if(CM_Get_Device_ID_ListW(deviceClass,data,size,presentClass)!=Success) return new string[0];
            return new string(data).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries);
        }
        private static string ContainerOf(uint node)
        {
            var key=new PropertyKey("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c",2);
            var data=new byte[16]; uint length=16, type;
            if(CM_Get_DevNode_PropertyW(node,ref key,out type,data,ref length,0)!=Success ||
                type!=13 || length!=16) return null;
            string id=new Guid(data).ToString();
            return id=="00000000-0000-0000-ffff-ffffffffffff" || id==Guid.Empty.ToString() ? null : id;
        }
        private static uint DiskNumber(SafeFileHandle h)
        {
            uint length; var data=new byte[12];
            if (h.IsInvalid || !DeviceIoControl(h,StorageGetDeviceNumber,IntPtr.Zero,0,data,12,out length,IntPtr.Zero)
                || length<12 || BitConverter.ToUInt32(data,0)!=DiskDeviceType) return UnknownNumber;
            return BitConverter.ToUInt32(data,4);
        }
        private static uint InterfaceNumber(string id)
        {
            var guid=new Guid("53f56307-b6bf-11d0-94f2-00a0c91efb8b"); uint length;
            if(CM_Get_Device_Interface_List_SizeW(out length,ref guid,id,0)!=0 || length<2 || length>65536)
                return UnknownNumber;
            var data=new char[length];
            if(CM_Get_Device_Interface_ListW(ref guid,id,data,length,0)!=0) return UnknownNumber;
            foreach(string path in new string(data).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries))
            using (SafeFileHandle h=OpenForQuery(path))
            {
                uint number=DiskNumber(h);
                if(number!=UnknownNumber) return number;
            }
            return UnknownNumber;
        }
        private static List<Hardware> Inventory()
        {
            var list=new List<Hardware>();
            foreach(string id in DeviceIds("{4d36e967-e325-11ce-bfc1-08002be10318}"))
            {
                uint node;
                if(CM_Locate_DevNodeW(out node,id,0)!=Success) continue;
                uint parent=node; bool usb=false;
                for(int depth=0;depth<5;depth++)
                {
                    uint next;
                    if(CM_Get_Parent(out next,parent,0)!=Success) break;
                    var buf=new StringBuilder(256);
                    if(CM_Get_Device_IDW(next,buf,256,0)!=Success) break;
                    if(buf.ToString().StartsWith(@"USB\VID_",StringComparison.OrdinalIgnoreCase)) { usb=true; break; }
                    parent=next;
                }
                if(!usb) continue;
                var hardware=new Hardware { Id=id, Name=ReadRegistryString(node,13)??"USB 存储设备",
                    Container=ContainerOf(node), Number=InterfaceNumber(id) };
                list.Add(hardware);
                hardware.Target=ResolveTarget(node);
            }
            foreach(string id in DeviceIds("{eec5ad98-8080-425f-922a-dabf3de3f69a}"))
            {
                uint node;
                if(CM_Locate_DevNodeW(out node,id,0)!=Success) continue;
                string container=ContainerOf(node);
                if(container==null) continue;
                string hint=ReadRegistryString(node,13);
                if(String.IsNullOrWhiteSpace(hint)) continue;
                foreach(var h in list.Where(h=>h.Container==container)) h.Hints.Add(hint);
            }
            return list;
        }
        private static string MountHint(string root)
        {
            try
            {
                using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\MountedDevices",false))
                {
                    var data=key==null?null:key.GetValue(@"\DosDevices\"+root.TrimEnd('\\')) as byte[];
                    if(data!=null && data.Length>24 && data.Length<4096)
                        return Encoding.Unicode.GetString(data);
                }
            }
            catch(UnauthorizedAccessException) {}
            catch(System.Security.SecurityException) {}
            catch(IOException) {}
            return "";
        }
        private static bool IsHint(Hardware hw,Letter vol)
        {
            return hw.Hints.Any(s=>IgnoreCase.Equals(s,vol.Root) ||
                (vol.Label.Length!=0 && IgnoreCase.Equals(s,vol.Label))) ||
                vol.Hint.IndexOf(hw.Id.Replace('\\','#')+"#",StringComparison.OrdinalIgnoreCase)>=0;
        }
        private static void Inspect(Letter v)
        {
            v.Volume=VolumeName(v.Root)??"";
            uint serial,flags,max;
            if(GetVolumeInformationW(v.Root,IntPtr.Zero,0,out serial,out max,out flags,IntPtr.Zero,0))
                v.Key=serial.ToString("X8");
            using(var handle=OpenForQuery(@"\\.\"+v.Root.TrimEnd('\\')))
            {
                if (handle.IsInvalid) return;
                var desc=new byte[1024]; uint size;
                if(QueryProperty(handle,0x002D1400,new byte[12],12,desc,(uint)desc.Length,out size,IntPtr.Zero)
                    && size>=32) v.Bus=BitConverter.ToUInt32(desc,28);
                uint number=DiskNumber(handle);
                var data=new byte[32];
                if(DeviceIoControl(handle,VolumeGetDiskExtents,IntPtr.Zero,0,data,32,out size,IntPtr.Zero) &&
                    size>=32 && BitConverter.ToUInt32(data,0)==1)
                {
                    var physical=BitConverter.ToUInt32(data,8);
                    if(number!=UnknownNumber && number!=physical) return;
                    v.Number=physical;
                    v.Verified=!String.IsNullOrEmpty(v.Volume);
                }
                else v.Number=number;
            }
        }
        private static List<Candidate> Discover()
        {
            string windows=Path.GetPathRoot(Environment.SystemDirectory);
            var volumes=new List<Letter>();
            foreach(var drive in DriveInfo.GetDrives())
            {
                var v=new Letter{Root=drive.Name};
                try
                {
                    var kind=drive.DriveType;
                    if(kind!=DriveType.Fixed && kind!=DriveType.Removable) continue;
                    v.Removable=kind==DriveType.Removable;
                    v.Ready=drive.IsReady;
                    volumes.Add(v);
                    if(v.Ready)
                    {
                        Inspect(v);
                        try { v.Label=drive.VolumeLabel??""; } catch(IOException) {} catch(UnauthorizedAccessException) {}
                    }
                    if(v.Number==UnknownNumber && !IgnoreCase.Equals(v.Root,windows))
                        v.Hint=MountHint(v.Root);
                }
                catch(IOException) {}
                catch(UnauthorizedAccessException) {}
                catch(System.Security.SecurityException) {}
            }
            List<Hardware> devices;
            try { devices=Inventory(); }
            catch(Exception ex)
            {
                if(!IsStorageError(ex) && !(ex is EntryPointNotFoundException) && !(ex is System.Security.SecurityException)) throw;
                devices=new List<Hardware>();
            }
            return Group(volumes,devices,windows);
        }
        private static List<Candidate> Group(List<Letter> volumes,List<Hardware> devices,string windows)
        {
            var os=volumes.FirstOrDefault(v=>IgnoreCase.Equals(v.Root,windows));
            uint system=os==null?UnknownNumber:os.Number;
            var candidates=new List<Candidate>();
            foreach(var v in volumes)
            {
                v.Hardware=null;
                var matches=devices.Where(h=>v.Number!=UnknownNumber && h.Number==v.Number).ToArray();
                if(matches.Length==1) v.Hardware=matches[0];
                else
                {
                    var hints=devices.Where(h=>(v.Number==UnknownNumber || h.Number==UnknownNumber) && IsHint(h,v)).ToArray();
                    if(hints.Length==1) v.Hardware=hints[0];
                }
            }
            var eligible=volumes.Where(v=>!IgnoreCase.Equals(v.Root,windows) &&
                (system==UnknownNumber || v.Number!=system) &&
                (v.Removable || v.Hardware!=null || v.Bus==UsbBus || v.Bus==0 || v.Bus==1));
            foreach(var group in eligible.GroupBy(v=>v.Number!=UnknownNumber?"N"+v.Number:
                v.Hardware!=null?"H"+v.Hardware.Id:"L"+v.Root,IgnoreCase))
            {
                var members=group.OrderBy(v=>v.Root,IgnoreCase).ToArray();
                var first=members[0];
                var hw=first.Hardware;
                var roots=members.Select(v=>v.Root).ToArray();
                var live=members.All(v=>v.Ready);
                bool exact=live && system!=UnknownNumber && first.Number!=UnknownNumber &&
                    hw!=null && hw.Number==first.Number && hw.Target!=null &&
                    members.All(v=>v.Verified && v.Hardware==hw && v.Volume.Length>0) &&
                    !volumes.Any(v=>v.Hardware==hw && v.Number!=first.Number);
                var id=new StringBuilder();
                AddIdentity(id,group.Key,hw==null?"":hw.Id,hw==null || hw.Target==null?"":hw.Target.Identity,exact);
                var map=new SortedDictionary<string,string>(IgnoreCase);
                foreach(var v in members) { map.Add(v.Root,v.Volume); AddIdentity(id,v.Root,v.Volume,v.Key,v.Ready); }
                var kind=first.Removable?"可移动盘":first.Bus==UsbBus?"USB 磁盘":"固定盘，连接类型待确认";
                var title=hw!=null ? hw.Name : (first.Label.Length>0?first.Label+" · ":"")+kind;
                var note=!live?"设备尚未就绪或当前进程无权访问，读取成功后会自动刷新。":
                    !exact?"尚未核实物理设备，只能查看占用。请使用 Windows 安全删除硬件。":"";
                candidates.Add(new Candidate { Number=first.Number, Target=exact?hw.Target:null, RootVolumes=map,
                    Disk=new UsbDisk { Roots=roots, Id=id.ToString(), Ready=live, CanEject=exact, Note=note,
                        Display=String.Join(" / ",roots.Select(r=>r.TrimEnd('\\')))+"   "+title+
                            (!live?"  [暂不可读]":!exact?"  [仅查看]":"") } });
            }
            return candidates.OrderByDescending(c=>c.Disk.CanEject).ThenByDescending(c=>c.Disk.Ready)
                .ThenBy(c=>c.Disk.Roots[0],IgnoreCase).ToList();
        }

        [DllImport("kernel32.dll", EntryPoint="DeviceIoControl", ExactSpelling=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool QueryProperty(SafeFileHandle device,uint code,byte[] input,uint size,
            [Out] byte[] output,uint capacity,out uint returned,IntPtr overlapped);
        [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode,ExactSpelling=true)]
        private static extern uint CM_Locate_DevNodeW(out uint device,string id,uint flags);
        [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode,ExactSpelling=true)]
        private static extern uint CM_Get_Device_Interface_List_SizeW(out uint length,ref Guid type,string id,uint flags);
        [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode,ExactSpelling=true)]
        private static extern uint CM_Get_Device_Interface_ListW(ref Guid type,string id,[Out] char[] data,uint size,uint flags);
    }
}
