using System.Runtime.InteropServices;
using System.Text;
using Flow.Launcher.Plugin.Snippets;
using Flow.Launcher.Plugin.Snippets.Util;

namespace TestCodeProject;

internal static class ClipboardRegressionTests
{
    internal static bool Run()
    {
        try
        {
            Check(Encoding.Unicode.GetString(ClipboardUtils.EncodeText("Привет\n你好\U0001F600")) ==
                "Привет\n你好\U0001F600\0", "UTF-16 text and terminator");

            int opened = 0, transferred = 0;
            ClipboardUtils.WriteWithRetry(() => ++opened == 3, () => transferred++, 4, 0);
            Check(opened == 3 && transferred == 1, "retry acquisition, transfer once");

            opened = transferred = 0;
            try
            {
                ClipboardUtils.WriteWithRetry(() => { opened++; return false; }, () => transferred++, 3, 0);
                throw new Exception("expected clipboard contention");
            }
            catch (COMException ex) when (ex.HResult == unchecked((int)0x800401D0)) { }
            Check(opened == 3 && transferred == 0, "bounded contention, no transfer");

            opened = transferred = 0;
            var failure = new InvalidOperationException("synthetic transfer failure");
            try
            {
                ClipboardUtils.WriteWithRetry(() => { opened++; return true; }, () =>
                {
                    transferred++;
                    throw failure;
                }, 3, 0);
                throw new Exception("expected transfer failure");
            }
            catch (InvalidOperationException ex) when (ReferenceEquals(ex, failure)) { }
            Check(opened == 1 && transferred == 1, "no retry after transfer starts");

            Check(ClipboardUtils.IsTransientOpenError(5) && ClipboardUtils.IsTransientOpenError(170)
                && !ClipboardUtils.IsTransientOpenError(6), "transient errors only");
            ClipboardUtils.RunOnSta(() => Check(Thread.CurrentThread.GetApartmentState() == ApartmentState.STA, "STA"));
            Task.Run(() => ClipboardUtils.RunOnSta(() =>
                Check(Thread.CurrentThread.GetApartmentState() == ApartmentState.STA, "MTA to STA"))).GetAwaiter().GetResult();
            try
            {
                Task.Run(() => ClipboardUtils.RunOnSta(() => throw failure)).GetAwaiter().GetResult();
                throw new Exception("expected worker failure");
            }
            catch (InvalidOperationException ex) when (ReferenceEquals(ex, failure)) { }

            var settings = new Settings { CopyMethod = 0 };
            Check(settings.MigrateClipboardBackend() && settings.CopyMethod == 2, "legacy settings migration");
            settings.CopyMethod = 1;
            Check(!settings.MigrateClipboardBackend() && settings.CopyMethod == 1, "preserve manual choice");

            var backend = new FakeCopy();
            Check(!ClipboardUtils.CopyToClipboard("", backend) && backend.Calls == 0, "empty text does not copy");
            Check(ClipboardUtils.CopyToClipboard("test", backend) && backend.Calls == 1, "one copy");
            backend.Failure = failure;
            try
            {
                ClipboardUtils.CopyToClipboard("test", backend);
                throw new Exception("expected copy failure");
            }
            catch (InvalidOperationException ex) when (ReferenceEquals(ex, failure)) { }
            Console.WriteLine("Clipboard regressions passed.");
            return true;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return false;
        }
    }

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("Clipboard regression: " + name);
    }

    private sealed class FakeCopy : ClipboardUtils.ICopyMethod
    {
        public int Calls;
        public Exception Failure;
        public ClipboardUtils.CopyMethod GetCopyMethod() => ClipboardUtils.CopyMethod.Win32;
        public void CopyToClipboard(string text)
        {
            Calls++;
            if (Failure != null) throw Failure;
        }
    }
}
