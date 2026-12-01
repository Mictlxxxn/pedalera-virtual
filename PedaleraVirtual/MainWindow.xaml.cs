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
            if (App.ShowSongDemo) _vm.SelectedSong = _vm.Songs.FirstOrDefault();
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

    // En modo captura permitimos que la ventana sea mayor que la pantalla del agente de CI.
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (App.ScreenshotPath == null) return;
        if (PresentationSource.FromVisual(this) is System.Windows.Interop.HwndSource src)
        {
            src.AddHook(MinMaxHook);
            // Windows recorta la ventana al tamaño de pantalla al crearla; con el hook activo la reajustamos.
            const uint SWP_NOMOVE = 0x0002, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;
            SetWindowPos(src.Handle, IntPtr.Zero, 0, 0, 1480, 860, SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct MinMaxInfo { public NativePoint Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize; }

    private static IntPtr MinMaxHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_GETMINMAXINFO = 0x0024;
        if (msg != WM_GETMINMAXINFO) return IntPtr.Zero;
        var mmi = System.Runtime.InteropServices.Marshal.PtrToStructure<MinMaxInfo>(lParam);
        mmi.MaxSize = new NativePoint { X = 4000, Y = 4000 };
        mmi.MaxTrackSize = new NativePoint { X = 4000, Y = 4000 };
        System.Runtime.InteropServices.Marshal.StructureToPtr(mmi, lParam, true);
        handled = true;
        return IntPtr.Zero;
    }

    private void SaveScreenshot(string path)
    {
        if (Content is not FrameworkElement root) return;
        // Maquetamos a tamaño de diseño y renderizamos de inmediato, antes de que la ventana
        // (recortada a la pantalla del agente de CI) vuelva a imponer su tamaño.
        const int w = 1480, h = 860;
        root.Measure(new Size(w, h));
        root.Arrange(new Rect(0, 0, w, h));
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
