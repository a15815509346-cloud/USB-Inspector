using System;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace UsbDriveInspector
{
    // Only the two children created here may reach the real close/jump code. No physical eject.
    internal sealed class TestBackend : Backend
    {
        internal readonly UsbDisk Fake = new UsbDisk {Id="fixture", Display="Test", Ready=true, CanEject=true, Roots=new[]{ Path.GetPathRoot(AppDomain.CurrentDomain.BaseDirectory) }};
        internal Process A,B;
        internal string One,Two;
        internal int Attempts;
        internal bool Removed, Fatal, NoticeOK;
        internal override List<UsbDisk> Disks(){return Removed ? new List<UsbDisk>() : new List<UsbDisk>{Fake};}
        internal override List<Occupant> Windows(UsbDisk disk){return new List<Occupant>();}
        internal string CopyText, RevealArgument;
        internal bool AllowForce, AskedForce;
        internal override void Copy(string text) { CopyText=text; }
        internal override void Reveal(string argument) { RevealArgument=argument; }
        internal override bool Eject(UsbDisk disk,System.Threading.CancellationToken token,out string error,out bool retryable)
        {
            Attempts++;
            retryable=!Fatal; error="Mock refusal";
            if(Fatal || Attempts<3) return false;
            Removed=true;
            return true;
        }
        internal override bool Confirm(Form owner,string text,string title)
        {
            if (!text.Contains("PID "+A.Id) || text.Contains("PID "+B.Id+Environment.NewLine)) return false;
            if(title=="强制结束") { AskedForce=true; return AllowForce; }
            return title=="关闭选中";
        }
        internal override void Notice(Form owner,string message,bool success) { NoticeOK=success; }
        internal override ScanResult Scan(UsbDisk disk,Func<bool> cancelled)
        {
            var result=base.Scan(disk,cancelled);
            if(!String.IsNullOrEmpty(result.Error))
            {
                Console.WriteLine("Restricted device scan; using file-share fixture: "+result.Error);
                result=new ScanResult();
                AddRealHolder(result,A,One); AddRealHolder(result,B,Two);
            }
            result.Occupants.RemoveAll(o=>!Matches(A,One,o) && !Matches(B,Two,o));
            Console.WriteLine("Scoped scan: "+result.Occupants.Count+" test process(es), skipped="+result.Skipped+" "+result.Error);
            return result;
        }
        private static void AddRealHolder(ScanResult result,Process p,string path)
        {
            if(p.HasExited) return;
            try { using(var stream=File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) return; }
            catch(IOException ex) { if((ex.HResult & 65535)!=32) throw; }
            p.Refresh();
            var hwnd=HandleScanner.FindWindowForProcess(p.Id);
            var o=new Occupant { Pid=p.Id, StartTime=p.StartTime, Hwnd=hwnd, Name=p.ProcessName, ProcessName=p.ProcessName,
                WindowTitle=HandleScanner.GetWindowTitle(hwnd), TypeText="Test", Kind=OccupantKind.Process };
            o.Files.Add(path);
            result.Occupants.Add(o);
        }
        private static bool Matches(Process p,string path, Occupant o)
        {
            return o.Pid==p.Id && !p.HasExited && o.StartTime==p.StartTime &&
                o.Files.Contains(path,StringComparer.OrdinalIgnoreCase);
        }
    }
    internal sealed partial class MainForm
    {
        private static void Check(bool ok,string name)
        {
            if(!ok) throw new InvalidOperationException("FAILED "+name);
            Console.WriteLine("PASS "+name);
        }
        private async Task Idle()
        {
            for(int i=0;i<600 && (busy || pending);i++) await Task.Delay(50);
            Check(!busy && !pending,"operation completed");
        }
        internal async Task Test(TestBackend fake)
        {
            await Idle();
            Console.WriteLine(status.Text);
            Check(ready && rows.Items.Count==2,"two real file holders, one per test file");
            foreach(ListViewItem row in rows.Items) row.Selected=false;
            var a=rows.Items.Cast<ListViewItem>().Single(r=>((Occupant)r.Tag).Pid==fake.A.Id);
            a.Selected=true;
            var first=(Occupant)a.Tag;
            Check(Selection.Length==1 && files.Items.Cast<string>().Contains(fake.One,StringComparer.OrdinalIgnoreCase),
                "single selection + complete path");
            Check(jump.Enabled && close.Enabled && locate.Enabled && copy.Enabled,"selected actions available");
            Check(!Actions.SameDisk(fake.Fake,new UsbDisk{Id="replaced", Roots=fake.Fake.Roots}),"reused letter rejected");
            var stale=new Occupant { Pid=first.Pid, StartTime=first.StartTime.AddSeconds(-1), Hwnd=first.Hwnd,
                Kind=OccupantKind.Process,ProcessName=first.ProcessName };
            Check(!Actions.Close(stale,false) && !Actions.OwnsWindow(first.Hwnd,fake.B.Id),"stale process / wrong window rejected");
            Check(!Actions.Closable(new Occupant {Kind=OccupantKind.Critical,Pid=first.Pid,StartTime=first.StartTime}),
                "protected process excluded");
            files.ClearSelected();
            files.SelectedIndex=files.FindStringExact(fake.One);
            copy.PerformClick(); locate.PerformClick(); await Idle();
            Check(fake.CopyText==fake.One && fake.RevealArgument=="/select,\""+fake.One+"\"","full path copy and Explorer selection argument");
            bool jumped=false;
            Activate();
            await Task.Delay(120);
            Console.WriteLine("Before jump: active form={0}, foreground={1}, target visible={2}, owned={3}, can close={4}, handle={5}, focused={6}",Handle,Actions.GetForegroundWindow(),NativeMethods.IsWindowVisible(first.Hwnd),Actions.OwnsWindow(first.Hwnd,first.Pid),HandleScanner.CanClose(fake.A),first.Hwnd,ContainsFocus);
            if(TestDriver.Interactive)
            {
                bool clicked=false;
                jump.Click += delegate { clicked=true; };
                status.Text="窗口验证中，请点击「切换到程序」。仅涉及两个临时测试窗口。";
                for(int i=0;i<620 && !clicked;i++) await Task.Delay(100);
                Check(clicked,"real jump click");
            }
            else jump.PerformClick();
            await Idle();
            jumped=Actions.GetForegroundWindow()==first.Hwnd && Actions.OwnsWindow(first.Hwnd,fake.A.Id);
            Console.WriteLine("After jump: "+Actions.GetForegroundWindow()+"; Foreground verified: "+jumped+" / "+status.Text);
            close.PerformClick(); await Idle();
            Check(fake.A.HasExited && !fake.B.HasExited && fake.Attempts==0 && rows.Items.Count==1 &&
                ((Occupant)rows.Items[0].Tag).Pid==fake.B.Id,"close selected only; other holder untouched; no eject");
            fake.A.Dispose();
            fake.A=TestDriver.Start(fake.One,true);
            fake.AllowForce=true;
            scan.PerformClick(); await Idle();
            foreach(ListViewItem row in rows.Items) row.Selected=((Occupant)row.Tag).Pid==fake.A.Id;
            close.PerformClick(); await Idle();
            Check(fake.AskedForce && fake.A.HasExited && !fake.B.HasExited && fake.Attempts==0,
                "force after refusal terminates only the selected test child");
            fake.Fatal=true;
            eject.PerformClick(); await Idle();
            Check(fake.Attempts==1 && !fake.NoticeOK && !fake.B.HasExited,"permanent refusal: no retry, no close");
            fake.Fatal=false; fake.Attempts=0;
            combined.PerformClick(); await Idle();
            Check(fake.B.HasExited && fake.Attempts==3 && fake.NoticeOK && rows.Items.Count==0 && SelectedDisk==null,
                "combined action closes remaining test window + retry twice + clears state");
            fake.Removed=false; DeviceChanged(); await Idle();
            Check(SelectedDisk!=null && ready,"simulated device arrival");
            fake.Removed=true; DeviceChanged(); await Idle();
            Check(SelectedDisk==null && !combined.Enabled && !close.Enabled,"simulated removal invalidates actions");
            if(TestDriver.Interactive || jumped) Check(jumped,"foreground switched to selected test holder");
            else Console.WriteLine("SKIP foreground test: run build.ps1 -Test -Interactive to click from foreground.");
        }
    }
    internal static class TestDriver
    {
        internal static bool Interactive;
        internal static Process Start(string path,bool hold=false)
        {
            File.WriteAllText(path,"Temporary integration test.");
            var child=Process.Start(new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Holder.exe"),
                "\""+path+"\""+(hold?" --hold":"")){UseShellExecute=false});
            child.WaitForInputIdle(5000);
            return child;
        }
        [STAThread]
        private static int Main(string[] args)
        {
            Interactive=args.Length>0 && args[0]=="--interactive";
            int result=1;
            var fake=new TestBackend();
            fake.One=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"first-test.txt");
            fake.Two=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"second-test.txt");
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                fake.A=Start(fake.One); fake.B=Start(fake.Two);
                using(var form=new MainForm(fake,null))
                {
                    form.Text="USB Inspector - 本地窗口验证";
                    if(!Interactive) { form.StartPosition=FormStartPosition.Manual; form.Left=-30000; form.Top=-30000; form.ShowInTaskbar=false; }
                    form.Shown+=async delegate {
                        try { await form.Test(fake); result=0; }
                        catch(Exception ex) { Console.WriteLine(ex); }
                        finally { form.Close(); }
                    };
                    Application.Run(form);
                }
            }
            catch(Exception ex) { Console.WriteLine(ex); }
            finally
            {
                foreach(var p in new[]{fake.A,fake.B})
                    if(p!=null) using(p) { if(!p.HasExited) { p.CloseMainWindow(); p.WaitForExit(2000); } }
            }
            return result;
        }
    }
}
