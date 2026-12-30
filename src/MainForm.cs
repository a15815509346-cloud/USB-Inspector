using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

[assembly: System.Reflection.AssemblyTitle("USB Inspector")]
[assembly: System.Reflection.AssemblyProduct("U盘占用排查工具")]
[assembly: System.Reflection.AssemblyVersion("2.1.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("2.1.1.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("2.1.1-preview.2")]

namespace UsbDriveInspector
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string initial = args.Length == 2 && String.Equals(args[0], "--drive", StringComparison.OrdinalIgnoreCase)
                ? args[1].Trim().TrimEnd('\\') + "\\" : null;
            Application.Run(new MainForm(new Backend(), initial));
        }
    }
    internal sealed partial class MainForm : Form
    {
        private readonly Backend api;
        private readonly ComboBox drives = new ComboBox();
        private readonly ListView rows = new ListView();
        private readonly ListBox files = new ListBox();
        private readonly Label status = new Label();
        private readonly Button refresh = Btn("刷新盘符"), scan = Btn("重新扫描"), jump = Btn("切换到程序"),
            close = Btn("关闭选中"), locate = Btn("定位文件"), copy = Btn("复制路径"),
            eject = Btn("安全弹出"), combined = Btn("一键关闭全部占用并弹出");
        private readonly Timer debounce = new Timer { Interval = 850 };
        private readonly Timer poll = new Timer { Interval = 1600 };
        private string initialRoot, letters;
        private bool busy, loading, ready, pending, started, probing;
        private int changeVersion;
        private CancellationTokenSource current;
        private UsbDisk scanned;
        private UsbDisk SelectedDisk { get { return drives.SelectedItem as UsbDisk; } }
        private Occupant[] Selection { get { return rows.SelectedItems.Cast<ListViewItem>().Select(r => (Occupant)r.Tag).ToArray(); } }
        private static Button Btn(string text)
        {
            return new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(7,4,7,4), Margin = new Padding(0,2,8,2), UseVisualStyleBackColor = true };
        }
        private static FlowLayoutPanel Bar(params Control[] children)
        {
            var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
            bar.Controls.AddRange(children);
            return bar;
        }
        internal MainForm(Backend backend, string initial)
        {
            api = backend; initialRoot = initial;
            Text = "U盘占用排查工具  2.1.1  ·  识别修复版";
            Font = new Font("Microsoft YaHei UI", 9F);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(960, 592); MinimumSize = new Size(800, 510);
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14),
                ColumnCount = 1, RowCount = 7 };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            for (int i=0;i<7;i++) panel.RowStyles.Add(i == 2 || i == 4 ?
                new RowStyle(SizeType.Percent, i == 2 ? 66 : 34) : new RowStyle(SizeType.AutoSize));
            drives.DropDownStyle = ComboBoxStyle.DropDownList;
            drives.Width = 412; drives.DropDownWidth = 570; drives.Margin = new Padding(0,6,10,2);
            panel.Controls.Add(Bar(drives, refresh, scan),0,0);
            status.AutoSize = true; status.Dock = DockStyle.Fill; status.Padding = new Padding(0,6,0,8);
            status.ForeColor = Color.FromArgb(32,79,115); status.Text = "正在查找 USB 存储设备…";
            panel.Controls.Add(status,0,1);
            rows.Dock = DockStyle.Fill; rows.View = View.Details; rows.FullRowSelect = true;
            rows.MultiSelect = true; rows.HideSelection = false;
            rows.Columns.Add("占用程序 / 窗口",205); rows.Columns.Add("PID",80);
            rows.Columns.Add("类型",142); rows.Columns.Add("窗口标题",338); rows.Columns.Add("路径数",76);
            panel.Controls.Add(rows,0,2);
            panel.Controls.Add(new Label { Text = "占用路径    选中程序查看全部路径，双击定位，Ctrl+C 复制",
                AutoSize=true, Padding=new Padding(0,8,0,4) },0,3);
            files.Dock = DockStyle.Fill; files.HorizontalScrollbar = true; files.IntegralHeight = false;
            files.SelectionMode = SelectionMode.MultiExtended;
            panel.Controls.Add(files,0,4);
            panel.Controls.Add(Bar(jump,close,copy,locate,eject,combined),0,5);
            panel.Controls.Add(new Label { AutoSize=true, Padding=new Padding(0,5,0,0),
                Text="一键操作会请求关闭该设备上的普通占用程序和相关窗口，请先保存工作。强制结束需另行确认。" },0,6);
            Controls.Add(panel);
            Shown += delegate {
                started = true; letters = GetLetters(); poll.Start(); Run(Reload);
            };
            FormClosing += delegate { started=false; poll.Stop(); debounce.Stop(); if (current!=null) current.Cancel(); };
            FormClosed += delegate { poll.Dispose(); debounce.Dispose(); };
            drives.SelectedIndexChanged += delegate { if (!loading && !busy) { ClearRows(); Run(Rescan); } };
            debounce.Tick += delegate { debounce.Stop(); if (!busy) { pending=false; Run(Reload); } };
            poll.Tick += delegate { PollDevices(); };
            refresh.Click += delegate { Run(Reload); };
            scan.Click += delegate { if (busy) { if (current != null) current.Cancel(); status.Text="正在停止，等待当前系统调用返回…"; } else Run(Rescan); };
            rows.SelectedIndexChanged += delegate { ShowPaths(); };
            rows.DoubleClick += delegate { if (jump.Enabled) jump.PerformClick(); };
            rows.KeyDown += delegate(object s, KeyEventArgs e) {
                if(e.Control && e.KeyCode == Keys.A) { foreach(ListViewItem row in rows.Items) row.Selected=true; e.SuppressKeyPress=true; }
            };
            files.SelectedIndexChanged += delegate { Buttons(); };
            files.DoubleClick += delegate { if (locate.Enabled) locate.PerformClick(); };
            files.KeyDown += delegate(object s,KeyEventArgs e) {
                if(e.Control && e.KeyCode==Keys.C) { copy.PerformClick(); e.SuppressKeyPress=true; }
                if(e.Control && e.KeyCode==Keys.A) { for(int i=0;i<files.Items.Count;i++) files.SetSelected(i,true); e.SuppressKeyPress=true; }
            };
            copy.Click += delegate {
                try { api.Copy(String.Join(Environment.NewLine, files.SelectedItems.Cast<string>())); status.Text="已复制选中的完整路径。"; }
                catch(Exception ex) { status.Text="复制失败，请重试。"+ex.Message; }
            };
            locate.Click += delegate { Run(Locate); };
            jump.Click += delegate { Run(Jump); };
            close.Click += delegate { Run(token => CloseAndEject(false,token)); };
            combined.Click += delegate { Run(token => CloseAndEject(true,token)); };
            eject.Click += delegate { Run(token => TryEject(SelectedDisk,token)); };
            Buttons();
        }
        private static string GetLetters()
        {
            try { return String.Join("|", Environment.GetLogicalDrives()); } catch { return ""; }
        }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (started && m.Msg == 0x219 && (m.WParam.ToInt64() == 0x8000 || m.WParam.ToInt64() == 0x8004))
            {
                letters=GetLetters(); DeviceChanged();
            }
        }
        private async void PollDevices()
        {
            if (!started || probing) return;
            string next=GetLetters();
            if(letters!=next) { letters=next; DeviceChanged(); return; }
            if(busy || pending) return;
            var waiting=drives.Items.Cast<UsbDisk>().Where(d=>!d.Ready).Select(d=>d.Roots).ToArray();
            if(waiting.Length==0) return;
            int previous=changeVersion;
            probing=true;
            try
            {
                bool nowReady=await Task.Run(()=>waiting.Any(roots=>roots.All(root=>new DriveInfo(root).IsReady)));
                if(nowReady && started && !busy && !pending && previous==changeVersion) DeviceChanged();
            }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
            catch(ArgumentException) { }
            finally { probing=false; }
        }
        private void DeviceChanged()
        {
            changeVersion++;
            pending=true;
            if(current != null) current.Cancel();
            ClearRows(); status.Text="设备已变化，正在更新…";
            debounce.Stop(); debounce.Start(); Buttons();
        }
        private void ClearRows()
        {
            ready=false; scanned=null; rows.Items.Clear(); files.Items.Clear(); Buttons();
        }
        private void Buttons()
        {
            bool idle = !busy && !pending;
            bool valid = idle && ready && Actions.SameDisk(SelectedDisk,scanned);
            drives.Enabled=refresh.Enabled=idle;
            scan.Text=busy ? "停止操作" : "重新扫描";
            scan.Enabled=busy || (idle && SelectedDisk!=null);
            rows.Enabled=files.Enabled=idle;
            var sel=Selection;
            jump.Enabled=valid && sel.Length==1 && sel[0].Kind!=OccupantKind.Critical && sel[0].Hwnd!=IntPtr.Zero;
            close.Enabled=valid && scanned.CanEject && sel.Any(Actions.Closable);
            copy.Enabled=valid && files.SelectedIndices.Count>0;
            locate.Enabled=valid && files.SelectedIndices.Count==1;
            combined.Enabled=valid && scanned.CanEject;
            eject.Enabled=idle && SelectedDisk!=null && SelectedDisk.CanEject;
        }
        private void ShowPaths()
        {
            files.BeginUpdate(); files.Items.Clear();
            var paths=Selection.SelectMany(o=>o.Kind==OccupantKind.ExplorerWindow ?
                (IEnumerable<string>)new[]{o.PathText}:o.Files);
            foreach(string path in paths.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p=>p))
                if (Actions.OnDisk(path,scanned)) files.Items.Add(path);
            if(files.Items.Count>0) files.SelectedIndex=0;
            files.EndUpdate(); Buttons();
        }
        private async void Run(Func<CancellationToken,Task> operation)
        {
            if(busy || pending || !started) return;
            busy=true; current=new CancellationTokenSource(); Buttons();
            try { await operation(current.Token); }
            catch(OperationCanceledException) { if(started && !pending) status.Text="已停止后续操作。已发出的系统请求无法撤回。"; }
            catch(Exception ex) { if(started) { ClearRows(); status.Text="操作未完成。"+ex.Message; } }
            finally
            {
                current.Dispose(); current=null; busy=false;
                if(started) { Buttons(); if(pending) { debounce.Stop(); debounce.Start(); } }
            }
        }
        private async Task Reload(CancellationToken token)
        {
            UsbDisk before=SelectedDisk; ClearRows();
            loading=true;
            try
            {
                drives.Items.Clear(); status.Text="正在检查 USB 设备…";
                var disks=await Task.Run(()=>api.Disks(),token);
                token.ThrowIfCancellationRequested();
                foreach(var d in disks) drives.Items.Add(d);
                drives.DropDownWidth=Math.Max(drives.Width,570);
                Text="U盘占用排查工具  2.1.1  ·  "+disks.Count+" 项设备";
                UsbDisk pick;
                if(initialRoot!=null)
                {
                    pick=disks.FirstOrDefault(d=>d.Roots.Contains(initialRoot,StringComparer.OrdinalIgnoreCase));
                    initialRoot=null;
                }
                else pick=disks.FirstOrDefault(d=>Actions.SameDisk(d,before)) ??
                    disks.FirstOrDefault(d=>before!=null && d.Roots.Intersect(before.Roots,StringComparer.OrdinalIgnoreCase).Any()) ??
                    disks.FirstOrDefault();
                if(pick!=null) drives.SelectedItem=pick;
            }
            finally { loading=false; }
            if(SelectedDisk==null)
            {
                status.Text=drives.Items.Count==0?"未找到可安全识别的 USB 存储设备，插入后将自动刷新。":"指定盘符不可用，请手动选择 USB 设备。";
                return;
            }
            await Rescan(token);
        }
        private async Task CheckDisk(UsbDisk disk, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var disks = await Task.Run(()=>api.Disks(),token);
            token.ThrowIfCancellationRequested();
            if (!Actions.SameDisk(disk, SelectedDisk) || !disks.Any(d=>Actions.SameDisk(d,disk)))
            {
                DeviceChanged();
                throw new OperationCanceledException();
            }
        }
        private async Task<ScanResult> Read(UsbDisk disk, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var result = await Task.Run(()=>api.Scan(disk,()=>token.IsCancellationRequested),token);
            token.ThrowIfCancellationRequested();
            if (result.Cancelled) throw new OperationCanceledException();
            if (!String.IsNullOrEmpty(result.Error)) throw new InvalidOperationException(result.Error);
            await CheckDisk(disk,token);
            var windows = await Actions.Sta(()=>api.Windows(disk));
            token.ThrowIfCancellationRequested();
            result.Occupants.AddRange(windows);
            return result;
        }
        private void ShowResults(UsbDisk disk, ScanResult result)
        {
            ClearRows();
            rows.BeginUpdate();
            try
            {
                foreach(var o in result.Occupants)
                {
                    string type = Actions.IsExplorer(o) && o.Kind==OccupantKind.Process ? "资源管理器进程" : o.TypeText;
                    rows.Items.Add(new ListViewItem(new[]{o.Name, o.Pid.ToString(),type,o.WindowTitle,
                        (o.Kind==OccupantKind.ExplorerWindow?1:o.Files.Count).ToString()}) {Tag=o});
                }
            }
            finally { rows.EndUpdate(); }
            scanned=disk; ready=true;
            if(rows.Items.Count>0) rows.Items[0].Selected=true;
            ShowPaths();
            status.Text = (rows.Items.Count==0 ? "未检测到占用。" : "检测到 "+rows.Items.Count+" 项。")+
                (result.Skipped>0 ? "部分系统句柄无法读取，结果可能不完整。" : "")+"请以 Windows 安全弹出结果为准。";
        }
        private async Task Rescan(CancellationToken token)
        {
            var disk=SelectedDisk; ClearRows();
            if(disk==null) return;
            if(!disk.Ready) { status.Text=disk.Note; return; }
            status.Text="正在扫描占用…";
            ShowResults(disk, await Read(disk,token));
            if(!String.IsNullOrEmpty(disk.Note)) status.Text=disk.Note+"  "+status.Text;
        }
        private async Task Locate(CancellationToken token)
        {
            string path=files.SelectedItem as string;
            var disk=scanned;
            if(!Actions.OnDisk(path,disk) || path.Contains("\"")) return;
            await CheckDisk(disk,token);
            if(!File.Exists(path) && !Directory.Exists(path)) { status.Text="路径已不存在或无法访问，请重新扫描。"; return; }
            bool root=disk.Roots.Contains(path,StringComparer.OrdinalIgnoreCase);
            api.Reveal(root ? path : "/select,\""+path.TrimEnd('\\')+"\"");
        }
        private async Task Jump(CancellationToken token)
        {
            var item=Selection.Single(); var disk=scanned;
            if(item.Kind==OccupantKind.ExplorerWindow)
            {
                var windows=await Actions.Sta(()=>api.Windows(disk));
                token.ThrowIfCancellationRequested();
                if(!windows.Any(w=>Actions.SameTarget(item,w))) { status.Text="窗口已变化，请重新扫描。"; return; }
            }
            bool ok=await Actions.Activate(item);
            token.ThrowIfCancellationRequested();
            status.Text=ok ? "已切换到 "+item.Name+"（PID "+item.Pid+"）。" : "目标窗口已变化、不可见或 Windows 未允许切换，请重新扫描。";
        }
        private static string Targets(IEnumerable<Occupant> targets)
        {
            return String.Join(Environment.NewLine, targets.Select(o=>o.Name+"  ·  PID "+o.Pid));
        }
        private async Task CloseAndEject(bool all, CancellationToken token)
        {
            var disk=scanned;
            if(!Actions.SameDisk(disk,SelectedDisk) || !disk.CanEject) return;
            Occupant[] wanted=(all ? rows.Items.Cast<ListViewItem>().Select(r=>(Occupant)r.Tag) : Selection)
                .Where(Actions.Closable).ToArray();
            if(!all && (wanted.Length==0 || !api.Confirm(this,"请先保存工作。确认请求关闭以下程序或窗口？\n\n"+Targets(wanted),"关闭选中"))) return;
            status.Text="正在核实设备和占用程序…";
            var check=await Read(disk,token);
            var targets=check.Occupants.Where(o=>wanted.Any(w=>Actions.SameTarget(w,o))).ToArray();
            if(targets.Length>0)
            {
                ClearRows();
                status.Text="正在请求正常关闭，请处理程序自己的保存提示…";
                bool sent=false;
                foreach(var o in targets)
                {
                    token.ThrowIfCancellationRequested();
                    sent |= Actions.Close(o,false);
                }
                if(sent) await Task.Delay(2300,token);
                check=await Read(disk,token);
                var remaining=check.Occupants.Where(o=>o.Kind==OccupantKind.Process &&
                    targets.Any(w=>Actions.SameTarget(w,o))).ToArray();
                if(remaining.Length>0)
                {
                    ShowResults(disk,check);
                    if(!api.Confirm(this,"以下程序仍在占用设备。强制结束会丢失未保存的内容，包括其他磁盘上的文档。\n如正在保存或复制文件，请选“否”。\n\n"+
                        Targets(remaining)+"\n\n确定强制结束这些程序吗？","强制结束"))
                    {
                        status.Text="已保留仍在运行的程序，未执行弹出。"; return;
                    }
                    token.ThrowIfCancellationRequested();
                    ClearRows(); status.Text="正在重新核实仍被占用的文件…";
                    var latest=await Read(disk,token);
                    foreach(var o in latest.Occupants.Where(o=>remaining.Any(w=>Actions.SameTarget(w,o))))
                    {
                        token.ThrowIfCancellationRequested();
                        Actions.Close(o,true);
                    }
                    await Task.Delay(600,token);
                    check=await Read(disk,token);
                }
            }
            ShowResults(disk,check);
            if(!all)
            {
                if(check.Occupants.Any(o=>wanted.Any(w=>Actions.SameTarget(w,o))))
                    status.Text="选中的程序仍有占用。请保存并手动关闭，或重新扫描。";
                else status.Text="已复查，未再检测到选中项的占用。"+status.Text;
                return;
            }
            if(check.Occupants.Any(Actions.Closable))
            {
                status.Text="仍有占用或发现新程序，未执行弹出。请核对列表后重试。"; return;
            }
            await TryEject(disk,token);
        }
        private async Task TryEject(UsbDisk disk, CancellationToken token)
        {
            if(disk==null || !disk.CanEject) return;
            string error="";
            for(int attempt=1;attempt<=3;attempt++)
            {
                token.ThrowIfCancellationRequested();
                if(!Actions.SameDisk(disk,SelectedDisk)) return;
                status.Text="正在请求 Windows 安全弹出  "+attempt+" / 3";
                bool retryable=false;
                bool done=await Task.Run(()=>api.Eject(disk,token,out error,out retryable),token);
                if(!started) return;
                if(done)
                {
                    ClearRows();
                    loading=true; drives.Items.Clear(); loading=false;
                    pending=true;
                    status.Text="Windows 已确认安全移除 "+disk.Display+"。";
                    api.Notice(this,status.Text,true);
                    return;
                }
                token.ThrowIfCancellationRequested();
                if(!retryable || attempt==3) break;
                status.Text=error+"  两秒后重试，可点“停止操作”。";
                await Task.Delay(2000,token);
            }
            status.Text="未弹出。"+error;
            api.Notice(this,status.Text+"\n请勿拔出设备。",false);
            token.ThrowIfCancellationRequested();
            await Rescan(token);
            status.Text="未弹出。"+error+"  "+status.Text;
        }
    }
}
