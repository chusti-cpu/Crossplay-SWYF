// Real Win32 enumeration + game-side shared-memory reader, without Unity or a browser.
using Crossplay;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

class ManagedCapture : Form
{
    internal static uint TargetPid;
    protected override bool ShowWithoutActivation => true;
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Color.Red);
        e.Graphics.FillRectangle(Brushes.Blue, 0, 90, 320, 90);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WndClass
    {
        public uint style;
        public IntPtr proc;
        public int clsExtra, wndExtra;
        public IntPtr instance, icon, cursor, background, menu, name;
    }
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool GetClassInfo(IntPtr module, string name, out WndClass cls);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern ushort RegisterClass(ref WndClass cls);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string text, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr data);
    [DllImport("user32")] static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("user32")] static extern bool SetProcessDPIAware();

    static void Check(bool value, string error)
    {
        if (!value) throw new Exception(error);
    }

    // The test window is completely covered by a gray Win32 control with a browser-like class.
    static void Fixture()
    {
        SetProcessDPIAware();
        var area = Screen.PrimaryScreen.WorkingArea;
        int x = area.Right - 320, y = area.Bottom - 180;
        using (var app = new ManagedCapture { Text = "Crossplay Test", ShowInTaskbar = false,
            FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(x, y, 320, 180) })
        using (var timer = new System.Windows.Forms.Timer { Interval = 30 })
        {
            app.Show();
            var wav = new System.IO.MemoryStream();
            var writer = new System.IO.BinaryWriter(wav);
            writer.Write(0x46464952); writer.Write(96036); writer.Write(0x45564157);
            writer.Write(0x20746d66); writer.Write(16); writer.Write(65537);
            writer.Write(48000); writer.Write(96000); writer.Write(0x100002);
            writer.Write(0x61746164); writer.Write(96000);
            for (int i=0;i<48000;i++) writer.Write((short)(320*Math.Sin(i*Math.PI/60)));
            wav.Position=0;
            var player=new System.Media.SoundPlayer(wav);
            player.PlayLooping();
            Check(GetClassInfo(IntPtr.Zero, "STATIC", out var cls), "STATIC");
            const string browserClass = "Chrome_WidgetWin_CrossplayTest";
            cls.name = Marshal.StringToHGlobalUni(browserClass);
            cls.instance = Marshal.GetHINSTANCE(typeof(ManagedCapture).Module);
            try { Check(RegisterClass(ref cls) != 0, "RegisterClass"); }
            finally { Marshal.FreeHGlobal(cls.name); }
            var cover = CreateWindowEx(0x08000088, browserClass, "Crossplay - YouTube", 0x90000105,
                x, y, 320, 180, IntPtr.Zero, IntPtr.Zero, cls.instance, IntPtr.Zero);
            Check(cover != IntPtr.Zero, "Window creation");
            Check(WindowFromPoint(new Point(x + 160, y + 90)) == cover, "Occlusion");
            var time = Stopwatch.StartNew();
            timer.Tick += delegate { if (time.ElapsedMilliseconds > 12000) app.Close(); else app.Refresh(); };
            timer.Start();
            Console.WriteLine("READY");
            Application.Run(app);
        }
    }

    static void Test(string helper)
    {
        var browsers = WindowSource.List(false);
        var all = WindowSource.List(true);
        Check(browsers.Count == 1 && browsers[0].YouTube && browsers[0].Pid == TargetPid, "Browser filter");
        var source = all.Single(s => s.Pid == TargetPid && s.Title == "Crossplay Test");
        Check(source.Exists && !source.Minimized && all[0].Handle == browsers[0].Handle, "EnumWindows");
        using (var capture = new WindowCapture(helper, source))
        {
            var field = typeof(WindowCapture).GetField("child", BindingFlags.NonPublic | BindingFlags.Instance);
            using (var process = Process.GetProcessById(((Process)field.GetValue(capture)).Id))
            {
                var clock = Stopwatch.StartNew();
                int frames = 0;
                while (frames < 2 && clock.ElapsedMilliseconds < 7000 && !capture.Exited)
                {
                    Thread.Sleep(20);
                    var pixels = capture.ReadFrame(out int w, out int h);
                    if (pixels == null || capture.Status != 1) continue;
                    Check(w == 320 && h == 180 && pixels.Length == w * h * 4, "Texture dimensions");
                    if (BitConverter.ToUInt32(pixels, 4 * (w * 30 + 100)) == 0xff0000ff &&
                        BitConverter.ToUInt32(pixels, 4 * (w * 150 + 100)) == 0xffff0000) frames++;
                }
                Check(frames == 2, "Occluded BGRA frames, status " + capture.Status);
                Check(process.Handle != IntPtr.Zero, "Open helper process");
                var samples = new float[480];
                Check(!capture.ReadSound(samples), "Private");
                for (int round=0; round<2; round++) {
                    capture.StartSound();
                    clock.Restart();
                    bool received=false;
                    while(clock.ElapsedMilliseconds<3000 && !received) {
                        Thread.Sleep(10);
                        if(capture.ReadSound(samples)) received=samples.Any(v=>Math.Abs(v)>0.00001);
                    }
                    Check(received,"No tone, audio error="+capture.SoundFailed);
                    capture.StopSound();
                    Check(!capture.ReadSound(samples),"Stop");
                }
                Console.WriteLine("OK: process audio, stop and restart");
                capture.Dispose();
                Check(capture.Exited && process.WaitForExit(3000) && process.ExitCode == 0, "Dispose");
            }
        }
        Console.WriteLine("OK: EnumWindows, browser filter, occlusion, 320x180 BGRA x2, Dispose.");
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if (args[0] == "--fixture") { Fixture(); return 0; }
            using (var child = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--fixture") {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true }))
            {
                try
                {
                    TargetPid = (uint)child.Id;
                    if (child.StandardOutput.ReadLine() != "READY")
                        throw new Exception("Fixture startup: " + child.StandardError.ReadToEnd());
                    Test(args[0]);
                }
                finally { if (!child.HasExited) { child.Kill(); child.WaitForExit(); } }
            }
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
}
