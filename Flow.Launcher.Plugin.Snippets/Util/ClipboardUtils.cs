using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;

[assembly: InternalsVisibleTo("TestCodeProject")]

namespace Flow.Launcher.Plugin.Snippets.Util;

public class ClipboardUtils
{
    public enum CopyMethod { Flow = 0, Dotnet = 1, Win32 = 2 }

    public interface ICopyMethod
    {
        CopyMethod GetCopyMethod();
        void CopyToClipboard(string text);
    }

    public class DotnetCopyMethod : ICopyMethod
    {
        public CopyMethod GetCopyMethod() => CopyMethod.Dotnet;
        public void CopyToClipboard(string text) => RunOnSta(() => Clipboard.SetText(text));
    }

    public class FlowCopyMethod : ICopyMethod
    {
        private readonly PluginInitContext _context;
        private readonly bool _showDefaultNotification;
        public FlowCopyMethod(PluginInitContext context, bool showDefaultNotification = false)
        {
            _context = context;
            _showDefaultNotification = showDefaultNotification;
        }

        public CopyMethod GetCopyMethod() => CopyMethod.Flow;
        public void CopyToClipboard(string text) =>
            _context.API.CopyToClipboard(text, showDefaultNotification: _showDefaultNotification);
    }

    public class Win32CopyMethod : ICopyMethod
    {
        public CopyMethod GetCopyMethod() => CopyMethod.Win32;
        public void CopyToClipboard(string text) => NativeSetText(text);
    }

    public static bool CopyToClipboard(string text, ICopyMethod copyMethod)
    {
        if (string.IsNullOrEmpty(text)) return false;
        copyMethod.CopyToClipboard(text);
        return true;
    }

    internal static void RunOnSta(Action action)
    {
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
        {
            action();
            return;
        }

        ExceptionDispatchInfo failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    internal static byte[] EncodeText(string text) => Encoding.Unicode.GetBytes(text + "\0");

    internal static bool IsTransientOpenError(int error) => error is 0 or 5 or 33 or 170;

    internal static void WriteWithRetry(Func<bool> tryOpen, Action transfer, int attempts = 8, int delayMs = 100)
    {
        if (attempts <= 0) throw new ArgumentOutOfRangeException(nameof(attempts));
        if (delayMs < 0) throw new ArgumentOutOfRangeException(nameof(delayMs));
        for (var i = 0; i < attempts; i++)
        {
            if (tryOpen())
            {
                transfer();
                return;
            }
            if (i + 1 < attempts) Thread.Sleep(delayMs);
        }
        throw new COMException("Clipboard is busy.", unchecked((int)0x800401D0));
    }

    public static void NativeSetText(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        var bytes = EncodeText(text);
        RunOnSta(() => WriteNativeText(bytes));
    }

    private static void WriteNativeText(byte[] bytes)
    {
        var memory = IntPtr.Zero;
        var owner = IntPtr.Zero;
        try
        {
            memory = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)bytes.Length);
            if (memory == IntPtr.Zero) throw new Win32Exception();
            var target = GlobalLock(memory);
            if (target == IntPtr.Zero) throw new Win32Exception();
            try { Marshal.Copy(bytes, 0, target, bytes.Length); }
            finally { GlobalUnlock(memory); }

            // EmptyClipboard requires a real owner for subsequent SetClipboardData.
            owner = CreateWindowEx(0, "STATIC", "", 0, 0, 0, 0, 0,
                IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (owner == IntPtr.Zero) throw new Win32Exception();

            // Adapted from lgg/Flow.Launcher.Plugin.ClipboardPlus: only acquisition is retried.
            WriteWithRetry(() =>
            {
                if (OpenClipboard(owner)) return true;
                var error = Marshal.GetLastWin32Error();
                if (IsTransientOpenError(error)) return false;
                throw new Win32Exception(error);
            }, () =>
            {
                var transferred = false;
                try
                {
                    if (!EmptyClipboard()) throw new Win32Exception();
                    if (SetClipboardData(CF_UNICODETEXT, memory) == IntPtr.Zero)
                        throw new Win32Exception();
                    memory = IntPtr.Zero; // Windows owns the memory after a successful transfer.
                    transferred = true;
                }
                finally
                {
                    if (!CloseClipboard() && transferred) throw new Win32Exception();
                }
            });
        }
        finally
        {
            if (owner != IntPtr.Zero) DestroyWindow(owner);
            if (memory != IntPtr.Zero) GlobalFree(memory);
        }
    }

    public const uint CF_UNICODETEXT = 13;
    public const uint GMEM_MOVEABLE = 0x0002;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool OpenClipboard(IntPtr hWndNewOwner);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool CloseClipboard();
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool EmptyClipboard();
    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(uint exStyle, string className, string title,
        uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu,
        IntPtr instance, IntPtr parameter);
    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr window);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr GlobalLock(IntPtr hMem);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool GlobalUnlock(IntPtr hMem);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr GlobalFree(IntPtr hMem);
}
