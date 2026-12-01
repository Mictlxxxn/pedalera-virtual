using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PedaleraVirtual.UI;

namespace PedaleraVirtual;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        DataContext = _vm;
        Loaded += (_, _) =>
        {
            if (App.StartWithDemo) _vm.DemoEnabled = true;
            if (App.AutoStart && !_vm.IsRunning) _vm.StartStopCommand.Execute(null);
        };
        if (App.ScreenshotPath != null)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = 0; Top = 0;
            ContentRendered += async (_, _) =>
            {
                // Dejamos pasar unos ciclos de render para que medidores y bindings se asienten.
                for (int i = 0; i < 6; i++) await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(300);
                SaveScreenshot(App.ScreenshotPath);
                Application.Current.Shutdown(0);
            };
        }
    }

    private void SaveScreenshot(string path)
    {
        if (Content is not FrameworkElement root) return;
        // Forzamos el tamaño de diseño aunque la pantalla del agente de CI sea más pequeña.
        const int w = 1480, h = 860;
        root.Measure(new Size(w, h));
        root.Arrange(new Rect(0, 0, w, h));
        root.UpdateLayout();
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    private void PresetList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_vm.SelectedPreset != null) _vm.LoadPresetCommand.Execute(_vm.SelectedPreset);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        _vm.Dispose();
    }
}
