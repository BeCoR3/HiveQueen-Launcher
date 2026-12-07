// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HiveQueen;

public partial class App : Application
{
    public App()
    {
        DispatcherUnhandledException += (_, e) =>
        {
            ReportCrash(e.Exception);
            e.Handled = true;
            Shutdown(1);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ReportCrash(e.ExceptionObject as Exception);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        string? screenshotPath = null;
        for (var i = 0; i < e.Args.Length - 1; i++)
        {
            if (string.Equals(e.Args[i], "--screenshot", StringComparison.OrdinalIgnoreCase))
            {
                screenshotPath = e.Args[i + 1];
                break;
            }
        }

        if (!string.IsNullOrWhiteSpace(screenshotPath))
        {
            Dispatcher.BeginInvoke(async () =>
            {
                if (MainWindow is not { } win) return;
                var rendered = new TaskCompletionSource<bool>();
                win.ContentRendered += (_, _) => rendered.TrySetResult(true);
                if (win.IsLoaded) rendered.TrySetResult(true);
                await rendered.Task;
                await Task.Delay(700);
                CaptureWindowPng(win, screenshotPath);
                win.Close();
            });
        }
    }

    private static void CaptureWindowPng(Window win, string outPath)
    {
        var target = (win.Content as FrameworkElement) ?? win;
        var w = Math.Max(1, (int)Math.Round(target.ActualWidth));
        var h = Math.Max(1, (int)Math.Round(target.ActualHeight));
        var dpi = VisualTreeHelper.GetDpi(win);
        var rtb = new RenderTargetBitmap(
            (int)Math.Round(w * dpi.DpiScaleX),
            (int)Math.Round(h * dpi.DpiScaleY),
            dpi.PixelsPerInchX,
            dpi.PixelsPerInchY,
            PixelFormats.Pbgra32);
        rtb.Render(target);

        var dir = Path.GetDirectoryName(outPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(outPath);
        encoder.Save(fs);
    }

    private static void ReportCrash(Exception? ex)
    {
        var text = ex?.ToString() ?? "Unknown error";
        try
        {
            var dir = Services.Paths.Root;
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "crash.log"), DateTime.Now + Environment.NewLine + text);
        }
        catch { /* logging must never crash the app */ }

        Services.LocBox.Show(text, "Hive Queen Launcher crashed", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
