using System.Windows;
using DisplayCenter.App.Interop;
using DisplayCenter.App.Services;
using DisplayCenter.App.Snapshot;
using DisplayCenter.Core.Frames;

namespace DisplayCenter.App;

internal static class Program
{
    /// <summary>Set to 1 to run with simulated monitors and separate settings; no hardware is touched.</summary>
    public const string DemoVariable = "DISPLAYCENTER_DEMO";

    [STAThread]
    private static int Main(string[] args)
    {
        // The elevated run that grants a permission: nothing else of the program is touched.
        if (FrameAccessGrant.IsRequest(args))
        {
            return FrameAccessGrant.Run(args);
        }

        bool demo = Environment.GetEnvironmentVariable(DemoVariable) == "1";
        int snapshot = Array.IndexOf(args, "--snapshot");
        var paths = demo ? AppPaths.Demo() : AppPaths.Real();
        var log = new Log(paths.Log);

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            log.Error("Fatal error", e.ExceptionObject as Exception ?? new InvalidOperationException("Unknown"));
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            log.Error("Unobserved task error", e.Exception);
            e.SetObserved();
        };

        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        try
        {
            if (snapshot >= 0)
            {
                // Snapshots render and even "click"; they must never reach a real monitor.
                if (!demo || snapshot + 1 >= args.Length)
                {
                    log.Warning("--snapshot needs a folder and demo mode.");
                    return 2;
                }

                return Snapshotter.Run(application, args[snapshot + 1], log);
            }

            using var instance = new SingleInstance(SingleInstance.NameFor(demo));
            if (!instance.IsFirst)
            {
                NativeMethods.AllowAnyForeground();
                instance.Signal(args.Contains("--show") ? InstanceRequest.ShowWindow : InstanceRequest.ShowPanel);
                return 0;
            }

            log.Info(demo ? "Started in demo mode." : "Started.");
            IMonitorSource source = demo ? new DemoMonitors() : new HardwareMonitorSource();
            using var host = new AppHost(application, paths, source, demo, log);
            application.Startup += (_, _) =>
            {
                host.Start(args.Contains("--show"));
                instance.Listen(host.OnSecondStart);
                if (demo && args.Contains("--flyout"))
                {
                    host.ShowFlyout();
                }
            };
            return application.Run();
        }
        catch (Exception e)
        {
            log.Error("Fatal error", e);
            if (snapshot < 0)
            {
                MessageBox.Show(
                    Localization.Localizer.Instance["Error.Unexpected"], "Display Center",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }

            return 1;
        }
    }
}
