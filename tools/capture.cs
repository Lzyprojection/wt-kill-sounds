using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal static class Capture
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    private static void Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.Error.WriteLine("usage: capture.exe <hwnd> <out.png> <mode>");
            Environment.Exit(2);
        }
        SetProcessDPIAware();
        IntPtr hwnd = new IntPtr(long.Parse(args[0]));
        RECT rect;
        if (!GetWindowRect(hwnd, out rect))
        {
            Console.Error.WriteLine("GetWindowRect failed");
            Environment.Exit(3);
        }
        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        using (Bitmap bitmap = new Bitmap(width, height))
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            IntPtr hdc = graphics.GetHdc();
            uint flags = args[2] == "full" ? 2u : 0u;
            bool ok = PrintWindow(hwnd, hdc, flags);
            graphics.ReleaseHdc(hdc);
            if (!ok)
            {
                Console.Error.WriteLine("PrintWindow failed");
                Environment.Exit(4);
            }
            bitmap.Save(args[1], ImageFormat.Png);
        }
        Console.WriteLine("captured " + width + "x" + height);
    }
}
