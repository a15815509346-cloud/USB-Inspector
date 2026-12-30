using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace UsbDriveInspector
{
    internal class Backend
    {
        internal virtual List<UsbDisk> Disks() { return Devices.List(); }
        internal virtual ScanResult Scan(UsbDisk disk, Func<bool> cancelled)
        {
            return HandleScanner.Scan(disk.Roots, cancelled);
        }
        internal virtual List<Occupant> Windows(UsbDisk disk)
        {
            return disk.Roots.SelectMany(root => ExplorerWindows.Find(root))
                .GroupBy(w => w.Hwnd).Select(g => g.First()).ToList();
        }
        internal virtual void Copy(string text) { Clipboard.SetText(text); }
        internal virtual void Reveal(string argument)
        {
            using(Process p=Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
                argument) {UseShellExecute=false})) {}
        }
        internal virtual bool Eject(UsbDisk disk, CancellationToken token, out string error, out bool retryable)
        {
            return Devices.Eject(disk, token, out error, out retryable);
        }
        internal virtual bool Confirm(Form owner, string message, string title)
        {
            return MessageBox.Show(owner, message, title, MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }
        internal virtual void Notice(Form owner, string message, bool success)
        {
            MessageBox.Show(owner, message, success ? "安全弹出" : "操作未完成", MessageBoxButtons.OK,
                success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
    }
    internal static class Actions
    {
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);

        internal static bool SameDisk(UsbDisk a, UsbDisk b)
        {
            return a != null && b != null && !String.IsNullOrEmpty(a.Id) &&
                String.Equals(a.Id, b.Id, StringComparison.OrdinalIgnoreCase) &&
                a.Roots.Length > 0 && a.Roots.Length == b.Roots.Length &&
                new HashSet<string>(a.Roots, StringComparer.OrdinalIgnoreCase).SetEquals(b.Roots);
        }
        internal static bool OnDisk(string path, UsbDisk disk)
        {
            return disk != null && !String.IsNullOrEmpty(path) &&
                disk.Roots.Any(root => path.StartsWith(root, StringComparison.OrdinalIgnoreCase));
        }
        internal static bool IsExplorer(Occupant o)
        {
            return String.Equals(o.ProcessName, "explorer", StringComparison.OrdinalIgnoreCase);
        }
        internal static bool Closable(Occupant o)
        {
            if (o.StartTime == DateTime.MinValue || o.Pid <= 0 || o.Kind == OccupantKind.Critical) return false;
            return o.Kind == OccupantKind.ExplorerWindow ? o.Hwnd != IntPtr.Zero :
                o.Kind == OccupantKind.Process && !IsExplorer(o);
        }
        internal static bool SameTarget(Occupant a, Occupant b)
        {
            return Closable(a) && Closable(b) && a.Kind == b.Kind && a.Pid == b.Pid &&
                a.StartTime == b.StartTime && String.Equals(a.ProcessName, b.ProcessName, StringComparison.OrdinalIgnoreCase) &&
                (a.Kind != OccupantKind.ExplorerWindow || (a.Hwnd == b.Hwnd &&
                 String.Equals(a.PathText, b.PathText, StringComparison.OrdinalIgnoreCase)));
        }
        internal static bool OwnsWindow(IntPtr hwnd, int pid)
        {
            uint owner;
            return hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd) &&
                NativeMethods.GetWindowThreadProcessId(hwnd, out owner) != 0 && owner == (uint)pid;
        }
        private static Process OpenSame(Occupant item)
        {
            Process p = null;
            try
            {
                if (item.Pid <= 0 || item.StartTime == DateTime.MinValue || item.Kind == OccupantKind.Critical)
                    return null;
                p = Process.GetProcessById(item.Pid);
                // Cache the process handle before inspecting its identity. Never reopen a PID for Kill.
                if (p.Handle != IntPtr.Zero && !p.HasExited && p.StartTime == item.StartTime &&
                    String.Equals(p.ProcessName, item.ProcessName, StringComparison.OrdinalIgnoreCase) &&
                    HandleScanner.CanClose(p)) return p;
            }
            catch (Exception) { }
            if (p != null) p.Dispose();
            return null;
        }
        internal static async Task<bool> Activate(Occupant item)
        {
            using (Process p = OpenSame(item))
            {
                if (p == null) return false;
                IntPtr hwnd = item.Hwnd;
                if (!OwnsWindow(hwnd, item.Pid) || !NativeMethods.IsWindowVisible(hwnd)) return false;
                if (IsIconic(hwnd)) NativeMethods.ShowWindowAsync(hwnd, NativeMethods.SW_RESTORE);
                NativeMethods.SetForegroundWindow(hwnd);
                for (int i = 0; i < 12; i++)
                {
                    if (GetForegroundWindow() == hwnd && OwnsWindow(hwnd, item.Pid) && !IsIconic(hwnd)) return true;
                    await Task.Delay(40);
                }
                return false;
            }
        }
        // A posted WM_CLOSE is a request only. The subsequent scan determines what is still open.
        internal static bool Close(Occupant item, bool force)
        {
            if (!Closable(item)) return false;
            try
            {
                using (Process p = OpenSame(item))
                {
                    if (p == null) return false;
                    if (force)
                    {
                        if (item.Kind != OccupantKind.Process || IsExplorer(item)) return false;
                        p.Kill();
                        return true;
                    }
                    return OwnsWindow(item.Hwnd, p.Id) && NativeMethods.IsWindowVisible(item.Hwnd) && IsWindowEnabled(item.Hwnd) &&
                        NativeMethods.PostMessage(item.Hwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                }
            }
            catch (Exception) { return false; }
        }
        internal static Task<T> Sta<T>(Func<T> work)
        {
            var completion = new TaskCompletionSource<T>();
            var thread = new Thread(delegate()
            {
                try { completion.SetResult(work()); }
                catch (Exception ex) { completion.SetException(ex); }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return completion.Task;
        }
    }
}
