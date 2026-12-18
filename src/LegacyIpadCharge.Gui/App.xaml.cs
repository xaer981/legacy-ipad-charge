using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

namespace LegacyIpadCharge.Gui;

public partial class App : Application
{
    private Mutex? instance;
    private EventWaitHandle? reopen;
    private RegisteredWaitHandle? listener;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is [FilterWorker.Argument, var session] && Guid.TryParseExact(session, "N", out var nonce))
        {
            Shutdown((int)FilterWorker.Run(nonce));
            return;
        }
        if (e.Args is [AppleUsbTelemetry.WorkerArgument])
        {
            Shutdown(AppleUsbTelemetry.RunWorker());
            return;
        }
        if (e.Args is ["--smoke-test"])
        {
            try
            {
                GuiSmokeTest.Run();
                Shutdown(0);
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                Shutdown(1);
            }
            return;
        }

        // Only a normal launch or the exact Windows sign-in command may start monitoring.
        var startInTray = e.Args is [DesktopSettings.StartupArgument];
        if (e.Args.Length != 0 && !startInTray)
        {
            const string help = "Run legacy-ipad-charge-gui.exe without arguments to open the window.\n" +
                "Use legacy-ipad-charge.exe --help for CLI commands, including charge restore.";
            var valid = e.Args is ["--help" or "-h" or "--version"];
            var message = e.Args is ["--version"] ? typeof(App).Assembly.GetName().Version!.ToString(3)
                : valid ? help : "Unsupported GUI arguments. No action taken.\n" + help;
            if (Console.OpenStandardOutput() == Stream.Null)
                AttachConsole(uint.MaxValue);
            using var output = new StreamWriter(Console.OpenStandardOutput());
            output.WriteLine(message);
            Shutdown(valid ? 0 : 2);
            return;
        }

        reopen = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\LegacyIpadCharge.Show");
        instance = new Mutex(false, @"Local\LegacyIpadCharge.Gui", out var created);
        if (!created)
        {
            if (!startInTray)
                reopen.Set();
            Shutdown();
            return;
        }

        var window = new MainWindow();
        MainWindow = window;
        listener = ThreadPool.RegisterWaitForSingleObject(reopen,
            (_, _) => Dispatcher.InvokeAsync(window.OpenWindow), null, Timeout.Infinite, false);
        SessionEnding += (_, _) => window.EndSession();
        window.StartMonitoring(startInTray);
    }

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(uint processId);

    protected override void OnExit(ExitEventArgs e)
    {
        listener?.Unregister(null);
        reopen?.Dispose();
        instance?.Dispose();
        base.OnExit(e);
    }
}
