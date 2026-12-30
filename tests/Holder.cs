using System;
using System.IO;
using System.Windows.Forms;

internal sealed class Holder : Form
{
    private readonly FileStream heldFile;
    private readonly Timer timeout;

    private Holder(string path)
    {
        heldFile = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Text = Path.GetFileName(path);
        StartPosition = FormStartPosition.Manual;
        Location = new System.Drawing.Point(-32000, -32000);
        Size = new System.Drawing.Size(160, 80);
        ShowInTaskbar = false;
        timeout = new Timer();
        timeout.Interval = 100000;
        timeout.Tick += delegate { timeout.Stop(); Close(); };
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        timeout.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (timeout != null) timeout.Dispose();
            if (heldFile != null) heldFile.Dispose();
        }
        base.Dispose(disposing);
    }

    [STAThread]
    private static int Main(string[] args)
    {
        if ((args.Length != 1 && args.Length != 2) || !Path.IsPathRooted(args[0])) return 2;
        try
        {
            Application.EnableVisualStyles();
            using (Holder window = new Holder(args[0]))
            {
                bool refuseOnce=args.Length==2 && args[1]=="--hold";
                window.FormClosing+=delegate(object sender,FormClosingEventArgs evt)
                {
                    if(refuseOnce && window.timeout.Enabled) { evt.Cancel=true; refuseOnce=false; }
                };
                Application.Run(window);
            }
            return 0;
        }
        catch (IOException) { return 1; }
        catch (UnauthorizedAccessException) { return 1; }
        catch (ArgumentException) { return 1; }
    }
}
