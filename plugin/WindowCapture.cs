using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Crossplay
{
    internal sealed class WindowSource
    {
        internal readonly IntPtr Handle;
        internal readonly uint Pid;
        internal readonly string Title;
        internal readonly string Program;
        internal readonly bool YouTube;
        internal bool Minimized => IsIconic(Handle);
        internal bool Exists => IsWindowVisible(Handle) && GetWindowThreadProcessId(Handle, out var owner) != 0 && owner == Pid;
        internal static uint Self => GetCurrentProcessId();

        private WindowSource(IntPtr handle, uint pid, string title, string program)
        {
            Handle = handle;
            Pid = pid;
            Title = title;
            Program = program;
            YouTube = title.IndexOf("YouTube", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal string CurrentTitle()
        {
            var text = new StringBuilder(512);
            return GetWindowText(Handle, text, text.Capacity) > 0 ? text.ToString().Trim() : "";
        }
        internal static List<WindowSource> List(bool includeOthers)
        {
            var results = new List<WindowSource>();
            var buffer = new StringBuilder(512);
            EnumWindows((hwnd, _) =>
            {
                try
                {
                    if (!IsWindowVisible(hwnd) || GetWindowThreadProcessId(hwnd, out var pid) == 0 || pid == Self)
                        return true;
                    if (DwmGetWindowAttribute(hwnd, 14, out int cloaked, 4) == 0 && cloaked != 0)
                        return true;
                    if (GetClassName(hwnd, buffer, buffer.Capacity) == 0) return true;
                    var cls = buffer.ToString();
                    if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd")
                        return true;
                    bool browser = cls.StartsWith("Chrome_WidgetWin_", StringComparison.Ordinal)
                        || cls == "MozillaWindowClass" || cls == "MozillaDialogClass";
                    if (!browser && !includeOthers) return true;
                    if (GetWindowText(hwnd, buffer, buffer.Capacity) <= 0) return true;
                    string title = buffer.ToString().Trim();
                    if (title.Length == 0) return true;
                    string app = ProgramName(pid);
                    // Chromium is also used in many non-browser applications.
                    if (!includeOthers && !IsBrowser(app) && title.IndexOf("YouTube", StringComparison.OrdinalIgnoreCase) < 0)
                        return true;
                    results.Add(new WindowSource(hwnd, pid, title, app));
                }
                catch (Exception) { /* A window can disappear mid-enumeration. */ }
                return true;
            }, IntPtr.Zero);
            results.Sort((a,b) => a.YouTube != b.YouTube ? b.YouTube.CompareTo(a.YouTube)
                : StringComparer.CurrentCultureIgnoreCase.Compare(a.Title, b.Title));
            return results;
        }

        private static bool IsBrowser(string value)
        {
            switch (value.ToLowerInvariant())
            {
                case "chrome": case "msedge": case "firefox": case "brave": case "opera":
                case "vivaldi": case "chromium": case "waterfox": case "librewolf": case "zen":
                case "arc": case "floorp": case "browser": case "tor": return true;
                default: return false;
            }
        }

        private static string ProgramName(uint pid)
        {
            var handle = OpenProcess(0x1000, false, pid);
            if (handle == IntPtr.Zero) return "Windows";
            try
            {
                var size = 1024;
                var name = new StringBuilder(size);
                return QueryFullProcessImageName(handle, 0, name, ref size)
                    ? Path.GetFileNameWithoutExtension(name.ToString()) : "Windows";
            }
            finally { CloseHandle(handle); }
        }

        private delegate bool EnumCallback(IntPtr hwnd, IntPtr param);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumCallback callback, IntPtr p);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int length);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int length);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr handle, int flags, StringBuilder name, ref int length);
        [DllImport("kernel32.dll")] internal static extern bool CloseHandle(IntPtr handle);
    }

    // The Win32 mapping is compatible with Unity Mono even when named MemoryMappedFile is unavailable.
    internal sealed class WindowCapture : IDisposable
    {
        internal const int WidthLimit = 1280, HeightLimit = 720;
        private const int HeaderSize = 64, Sound = HeaderSize + WidthLimit * HeightLimit * 4,
            Capacity = Sound + 12 + 96000;
        private int token, read;
        private readonly short[] pcm = new short[480];
        internal void StartSound()
        {
            read = 0;
            Marshal.WriteInt32(view, Sound, ++token);
        }
        internal void StopSound() => Marshal.WriteInt32(view, Sound, 0);
        internal bool SoundFailed => Marshal.ReadInt32(view, Sound + 4) < 0;
        internal bool ReadSound(float[] output)
        {
            if (token == 0 || Marshal.ReadInt32(view, Sound) != token ||
                Marshal.ReadInt32(view, Sound + 4) != token) return false;
            int available = Marshal.ReadInt32(view, Sound + 8) - read;
            if (available < 480) return false;
            if (available > 7200) read += (available / 480 - 6) * 480;
            Marshal.Copy(IntPtr.Add(view, Sound + 12 + (int)((uint)read % 48000) * 2), pcm, 0, 480);
            read += 480;
            for (int i = 0; i < 480; i++) output[i] = pcm[i] / 32768f;
            return true;
        }
        private IntPtr mapping, view;
        private Process child;
        private int last;
        private byte[] pixels;

        internal WindowCapture(string executable, WindowSource source)
        {
            if (!source.Exists) throw new InvalidOperationException("Ventana cerrada.");
            if (!File.Exists(executable)) throw new FileNotFoundException("Falta Crossplay.Capture.exe");
            try
            {
                var name = @"Local\Crossplay_" + Guid.NewGuid().ToString("N");
                mapping = CreateFileMapping(new IntPtr(-1), IntPtr.Zero, 4, 0, Capacity, name);
                if (mapping == IntPtr.Zero) throw new Win32Exception();
                view = MapViewOfFile(mapping, 6, 0, 0, (UIntPtr)Capacity);
                if (view == IntPtr.Zero) throw new Win32Exception();
                Marshal.WriteByte(view, 16, 42);
                var args = string.Format(CultureInfo.InvariantCulture, "{0} {1} {2}", source.Handle.ToInt64(), WindowSource.Self, name);
                child = Process.Start(new ProcessStartInfo(executable, args)
                {
                    WorkingDirectory = Path.GetDirectoryName(executable),
                    UseShellExecute = false, CreateNoWindow = true
                });
                if (child == null) throw new InvalidOperationException("El capturador no ha arrancado.");
            }
            catch { Dispose(); throw; }
        }

        internal int Status => Marshal.ReadInt32(view, 12);
        internal bool Exited => child == null || child.HasExited;

        // The helper publishes odd sequences while writing. Never upload a partial frame.
        internal byte[] ReadFrame(out int width, out int height)
        {
            width = height = 0;
            int seq = Marshal.ReadInt32(view);
            if ((seq & 1) != 0 || seq == last) return null;
            Thread.MemoryBarrier();
            width = Marshal.ReadInt32(view, 4);
            height = Marshal.ReadInt32(view, 8);
            if (width <= 0 || width > WidthLimit || height <= 0 || height > HeightLimit) return null;
            int size = width * height * 4;
            if (pixels == null || pixels.Length != size) pixels = new byte[size];
            Marshal.Copy(IntPtr.Add(view, HeaderSize), pixels, 0, size);
            Thread.MemoryBarrier();
            if (Marshal.ReadInt32(view) != seq) return null;
            last = seq;
            return pixels;
        }

        public void Dispose()
        {
            if (view != IntPtr.Zero)
            {
                Marshal.WriteInt32(view, 12, 3);
                UnmapViewOfFile(view);
                view = IntPtr.Zero;
            }
            if (mapping != IntPtr.Zero)
            {
                WindowSource.CloseHandle(mapping);
                mapping = IntPtr.Zero;
            }
            pixels = null;
            child?.Dispose();
            child = null;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileMapping(IntPtr file, IntPtr attributes, uint protection, uint high, uint low, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr MapViewOfFile(IntPtr file, uint access, uint high, uint low, UIntPtr size);
        [DllImport("kernel32.dll")] private static extern bool UnmapViewOfFile(IntPtr address);
    }
}
