using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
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
