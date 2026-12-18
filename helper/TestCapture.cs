// Integration test. Only the synthetic red/blue form created here is captured.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO.MemoryMappedFiles;
using System.Threading;
using System.Windows.Forms;

class TestCapture : Form {
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override void OnPaint(PaintEventArgs e) {
        e.Graphics.Clear(BackColor);
        if (BackColor == Color.Red) {
            e.Graphics.FillRectangle(Brushes.Blue, 0, 90, Width, Height - 90);
            e.Graphics.FillRectangle(Brushes.Green, (Environment.TickCount >> 4) & 63, 0, 10, 10);
        }
    }

    TestCapture(Color fill) {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        BackColor = fill;
        Rectangle work = Screen.PrimaryScreen.WorkingArea;
        Bounds = new Rectangle(work.Right - 320, work.Bottom - 180, 320, 180);
        Show();
        Refresh();
    }

    static void WaitFor(Process helper, MemoryMappedViewAccessor map, int expected, int width) {
        Stopwatch timer = Stopwatch.StartNew();
        while (timer.ElapsedMilliseconds < 5000) {
            Application.DoEvents();
            if (helper.HasExited)
                throw new Exception("Helper exit: 0x" + helper.ExitCode.ToString("X8"));
            int seq = map.ReadInt32(0);
            int w = map.ReadInt32(4), h = map.ReadInt32(8), status = map.ReadInt32(12);
            if (status == expected && (width == 0 || w == width) && seq > 0 && seq % 2 == 0) {
                if (w != 320 && w != 1280 || h != w * 9 / 16) throw new Exception("Unexpected size");
                uint top = map.ReadUInt32(64 + (w * (h - 40) + 100) * 4);
                uint bottom = map.ReadUInt32(64 + (w * (h - 125) + 100) * 4);
                if (map.ReadInt32(0) != seq) continue;
                if ((top != 0xffff0000 || bottom != 0xff0000ff) && timer.ElapsedMilliseconds < 2000) {
                    Thread.Sleep(20);
                    continue;
                }
                Console.WriteLine("{0}x{1} seq={2} status={3} BGRA={4:X8}/{5:X8}", w, h, seq, status, top, bottom);
                if (top != 0xffff0000 || bottom != 0xff0000ff) throw new Exception("Unexpected BGRA");
                return;
            }
            Thread.Sleep(10);
        }
        throw new TimeoutException("Last map: " + map.ReadInt32(4) + "x" + map.ReadInt32(8)
            + ", status " + map.ReadInt32(12) + ", sequence " + map.ReadInt32(0));
    }

    [STAThread]
    static int Main(string[] args) {
        try {
            string name = @"Local\Crossplay_test_" + Guid.NewGuid().ToString("N");
            using (var buffer = MemoryMappedFile.CreateNew(name, 64 + 1280 * 720 * 4))
            using (var map = buffer.CreateViewAccessor())
            using (var source = new TestCapture(Color.Red))
            using (var cover = new TestCapture(Color.DimGray))
            using (var ticks = new System.Windows.Forms.Timer { Interval = 20 }) {
                ticks.Tick += delegate { source.Refresh(); };
                ticks.Start();
                Application.DoEvents();
                string parameters = source.Handle.ToInt64() + " " + Process.GetCurrentProcess().Id + " " + name;
                using (var helper = Process.Start(new ProcessStartInfo(args[0], parameters) { UseShellExecute = false })) {
                    try {
                        WaitFor(helper, map, 1, 320);
                        source.Size = new Size(1600, 900);
                        WaitFor(helper, map, 1, 1280);
                        int startSeq = map.ReadInt32(0);
                        Stopwatch sample = Stopwatch.StartNew();
                        while (sample.ElapsedMilliseconds < 1000) {
                            Application.DoEvents();
                            Thread.Sleep(1);
                        }
                        int frames = (map.ReadInt32(0) - startSeq) / 2;
                        if (frames < 2) throw new Exception("Stalled capture");
                        Console.WriteLine("Captured {0} frames in {1} ms", frames, sample.ElapsedMilliseconds);
                        source.WindowState = FormWindowState.Minimized;
                        WaitFor(helper, map, 2, 0);
                        source.WindowState = FormWindowState.Normal;
                        WaitFor(helper, map, 1, 1280);
                        if (args.Length > 1) source.Close();
                        else map.Write(12, 3);
                        if (!helper.WaitForExit(2000) || helper.ExitCode != 0)
                            throw new Exception("Shutdown failed");
                        if (map.ReadInt32(12) != (args.Length > 1 ? -1 : 3))
                            throw new Exception("Unexpected terminal status");
                        Console.WriteLine("OK. Terminal status = " + map.ReadInt32(12));
                    } finally {
                        if (!helper.HasExited) helper.Kill();
                    }
                }
            }
            return 0;
        } catch (Exception ex) {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
