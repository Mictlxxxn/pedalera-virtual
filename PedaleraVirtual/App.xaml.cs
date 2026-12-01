using System.Windows;
using System.Windows.Threading;
using Velopack;

namespace PedaleraVirtual;

public partial class App : Application
{
    /// <summary>Opciones de línea de comandos: --demo (arranca con el riff), --autostart (inicia el audio).</summary>
    public static bool StartWithDemo { get; private set; }
    public static bool AutoStart { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        // Velopack debe ejecutarse lo primero: gestiona instalación, desinstalación y accesos directos.
        VelopackApp.Build().Run();

        var args = e.Args;
        int st = Array.IndexOf(args, "--selftest");
        if (st >= 0)
        {
            var outFile = st + 1 < args.Length ? args[st + 1] : "selftest.txt";
            int code;
            try { code = SelfTest.Run(outFile); }
            catch (Exception ex) { System.IO.File.WriteAllText(outFile, "EXCEPCIÓN: " + ex); code = 2; }
            Shutdown(code);
            return;
        }
        StartWithDemo = args.Contains("--demo");
        AutoStart = args.Contains("--autostart") || StartWithDemo;

        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show("Se produjo un error inesperado:\n\n" + e.Exception.Message, "Pedalera Virtual", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
