using System;
using System.Collections.Generic;
using System.Linq;

namespace UsbDriveInspector
{
    // Synthetic letters and PnP metadata only. This test never calls Eject.
    internal static partial class Devices
    {
        private static void Verify(bool ok,string test)
        {
            if(!ok) throw new InvalidOperationException(test);
            Console.WriteLine("PASS "+test);
        }
        public static int Main()
        {
            var c=new Letter { Root=@"C:\", Ready=true, Number=0, Bus=17 };
            var d=new Letter { Root=@"D:\", Ready=true, Number=1, Bus=1, Volume="volume-1", Verified=true };
            var e=new Letter { Root=@"E:\", Ready=true, Number=1, Bus=1, Volume="volume-2", Verified=true };
            var f=new Letter { Root=@"F:\", Ready=true, Number=1, Bus=1, Volume="volume-3", Verified=true };
            var g=new Letter { Root=@"G:\", Removable=true, Ready=true, Number=2, Bus=7, Volume="volume-4", Verified=true };
            var hdd=new Hardware { Name="UASP", Id="disk-1", Number=1, Target=new UsbTarget { Identity="parent-1" }};
            var stick=new Hardware { Name="USBSTOR", Id="disk-2", Number=2, Target=new UsbTarget { Identity="parent-2" }};
            var drives=new List<Letter>{c,d,e,f,g};
            var hardware=new List<Hardware>{hdd,stick};
            var live=Group(drives,hardware,c.Root);
            Verify(live.Count==2 && live.All(x=>x.Disk.CanEject),"two verified USB disks; OS excluded");
            Verify(live[0].Disk.Roots.SequenceEqual(new[]{d.Root,e.Root,f.Root}),"fixed USB partitions form one disk");
            var saved=live[1].Disk.Id;
            stick.Target.Identity="replacement";
            Verify(Group(drives,hardware,c.Root)[1].Disk.Id!=saved,"different device with same letter");
            hdd.Target=null;
            var limited=Group(drives,hardware,c.Root);
            Verify(limited.Count==2 && limited.Any(x=>x.Disk.Roots.Contains(d.Root) && !x.Disk.CanEject),
                "failed parent safety check does not hide the disk");
            g.Ready=false;
            d.Number=e.Number=f.Number=g.Number=UnknownNumber;
            hdd.Hints.AddRange(new[]{d.Root,e.Root,f.Root});
            g.Hint=@"_??_disk-2#fixture";
            var fallback=Group(drives,hardware,c.Root);
            Verify(fallback.Count==2 && fallback.All(x=>!x.Disk.CanEject),"name hints are never eject authority");
            Verify(fallback.Any(x=>x.Disk.Roots.Contains(g.Root) && !x.Disk.Ready),"unready letter remains visible");
            hardware.Clear();
            var basic=Group(drives,hardware,c.Root);
            Verify(basic.Count==4 && basic.All(x=>!x.Disk.CanEject),"drive-list fallback without PnP or WMI");
            drives.Remove(g);
            Verify(!Group(drives,hardware,c.Root).Any(x=>x.Disk.Roots.Contains(g.Root)),"removed letter cleared");
            return 0;
        }
    }
}
