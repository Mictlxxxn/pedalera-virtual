using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using Microsoft.Win32;
using PedaleraVirtual.Audio;
using PedaleraVirtual.Dsp;
using PedaleraVirtual.Dsp.Amps;
using PedaleraVirtual.Dsp.Cabs;
using PedaleraVirtual.Dsp.Effects;
using PedaleraVirtual.Presets;

namespace PedaleraVirtual.UI;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    public AudioEngine Engine { get; } = new();
    public SignalChain Chain => Engine.Chain;
    public AmpSimulator Amp => Chain.Amp;
    public CabinetSimulator Cab => Chain.Cab;

    public ObservableCollection<EffectBase> Pedals { get; } = new();
    public IReadOnlyList<EffectFactory.EffectInfo> EffectCatalog => EffectFactory.Catalog;
    public IReadOnlyList<AmpModel> Amps => AmpLibrary.All;
    public IReadOnlyList<CabinetModel> Cabinets => CabinetLibrary.All;
    public IReadOnlyList<MicModel> Mics => MicLibrary.All;

    // ---- Audio ----
    public ObservableCollection<DeviceInfo> InputDevices { get; } = new();
    public ObservableCollection<DeviceInfo> OutputDevices { get; } = new();
    public ObservableCollection<string> AsioDrivers { get; } = new();
    public int[] BufferOptions { get; } = { 5, 8, 10, 15, 20, 30, 50, 80 };
    public string[] BackendOptions { get; } = { "WASAPI", "ASIO" };
    public string[] ChannelOptions { get; } = { "Canal 1 (izq.)", "Canal 2 (der.)", "Mezcla L+R" };

    private DeviceInfo? _selectedInput, _selectedOutput;
    private string? _selectedAsio;
    private int _backendIndex, _bufferMs = 10, _channelIndex;
    private bool _exclusive = true;
    private bool _suppressPedalSync;
    private bool _tunerBusy;

    public DeviceInfo? SelectedInput { get => _selectedInput; set => Set(ref _selectedInput, value); }
    public DeviceInfo? SelectedOutput { get => _selectedOutput; set => Set(ref _selectedOutput, value); }
    public string? SelectedAsio { get => _selectedAsio; set => Set(ref _selectedAsio, value); }
    public int BackendIndex { get => _backendIndex; set { if (Set(ref _backendIndex, value)) { Raise(nameof(IsWasapi)); Raise(nameof(IsAsio)); } } }
    public bool IsWasapi => _backendIndex == 0;
    public bool IsAsio => _backendIndex == 1;
    public int BufferMs { get => _bufferMs; set => Set(ref _bufferMs, value); }
    public int ChannelIndex { get => _channelIndex; set => Set(ref _channelIndex, value); }
    public bool Exclusive { get => _exclusive; set => Set(ref _exclusive, value); }

    private bool _isRunning;
    public bool IsRunning { get => _isRunning; private set { if (Set(ref _isRunning, value)) Raise(nameof(StartStopText)); } }
    public string StartStopText => IsRunning ? "■  Detener" : "▶  Iniciar audio";

    private string _status = "Listo. Selecciona tus dispositivos y pulsa Iniciar.";
    public string Status { get => _status; set => Set(ref _status, value); }
    private string _modeText = "";
    public string ModeText { get => _modeText; set => Set(ref _modeText, value); }
    private string _perfText = "";
    public string PerfText { get => _perfText; set => Set(ref _perfText, value); }

    private double _inLevel, _outLevel;
    public double InputLevel { get => _inLevel; set => Set(ref _inLevel, value); }
    public double OutputLevel { get => _outLevel; set => Set(ref _outLevel, value); }

    // ---- Afinador ----
    private string _tunerNote = "--", _tunerDetail = "";
    private double _tunerCents;
    private bool _tunerValid;
    public string TunerNote { get => _tunerNote; set => Set(ref _tunerNote, value); }
    public string TunerDetail { get => _tunerDetail; set => Set(ref _tunerDetail, value); }
    public double TunerCents { get => _tunerCents; set => Set(ref _tunerCents, value); }
    public bool TunerValid { get => _tunerValid; set => Set(ref _tunerValid, value); }
    public bool TunerInTune => _tunerValid && Math.Abs(_tunerCents) < 4;

    // ---- Fuentes de prueba ----
    public bool DemoEnabled
    {
        get => Engine.UseDemoInput;
        set { Engine.UseDemoInput = value; if (value) { Engine.UseDiInput = false; Raise(nameof(DiEnabled)); } Raise(nameof(DemoEnabled)); }
    }
    public bool DiEnabled
    {
        get => Engine.UseDiInput;
        set { Engine.UseDiInput = value && Engine.DiFilePath != null; if (value) { Engine.UseDemoInput = false; Raise(nameof(DemoEnabled)); } Raise(nameof(DiEnabled)); }
    }
    public string DiText => Engine.DiFilePath == null ? "Ningún archivo" : Path.GetFileName(Engine.DiFilePath);
    public bool HasDi => Engine.DiFilePath != null;

    // ---- Presets ----
    public PresetManager PresetStore { get; } = new();
    public ListCollectionView PresetsView { get; }
    private string _search = "";
    public string Search { get => _search; set { if (Set(ref _search, value)) PresetsView.Refresh(); } }
    private Preset? _selectedPreset;
    public Preset? SelectedPreset
    {
        get => _selectedPreset;
        set { if (Set(ref _selectedPreset, value)) { Raise(nameof(SelectedPresetDescription)); Raise(nameof(CanDeletePreset)); if (value != null) NewPresetName = value.Name; } }
    }
    public string SelectedPresetDescription => _selectedPreset == null ? "Selecciona un preset para ver su descripción." : _selectedPreset.Description;
    public bool CanDeletePreset => _selectedPreset is { IsFactory: false };
    private string _newPresetName = "Mi sonido";
    public string NewPresetName { get => _newPresetName; set => Set(ref _newPresetName, value); }
    private string _currentPresetName = "Sin preset";
    public string CurrentPresetName { get => _currentPresetName; set => Set(ref _currentPresetName, value); }

    private EffectFactory.EffectInfo? _effectToAdd;
    public EffectFactory.EffectInfo? EffectToAdd { get => _effectToAdd; set => Set(ref _effectToAdd, value); }

    // ---- Comandos ----
    public RelayCommand StartStopCommand { get; }
    public RelayCommand RefreshDevicesCommand { get; }
    public RelayCommand AddPedalCommand { get; }
    public RelayCommand RemovePedalCommand { get; }
    public RelayCommand MoveLeftCommand { get; }
    public RelayCommand MoveRightCommand { get; }
    public RelayCommand TogglePositionCommand { get; }
    public RelayCommand LoadPresetCommand { get; }
    public RelayCommand SavePresetCommand { get; }
    public RelayCommand DeletePresetCommand { get; }
    public RelayCommand LoadIrCommand { get; }
    public RelayCommand ClearIrCommand { get; }
    public RelayCommand LoadDiCommand { get; }
    public RelayCommand AsioPanelCommand { get; }
    public RelayCommand ClearPedalsCommand { get; }
    public RelayCommand OpenPresetsFolderCommand { get; }
    public RelayCommand UpdateCommand { get; }

    // ---- Actualizaciones ----
    public UpdateService Updates { get; } = new();

    // ---- Grabador y metrónomo ----
    public Recorder Recorder => Engine.Recorder;
    public Metronome Metronome => Engine.Metronome;
    public RelayCommand ToggleRecordCommand { get; }
    public RelayCommand OpenRecordingsCommand { get; }
    public RelayCommand TapTempoCommand { get; }

    private string _recordText = "●  Grabar";
    public string RecordText { get => _recordText; set => Set(ref _recordText, value); }
    private string _recordInfo = "";
    public string RecordInfo { get => _recordInfo; set => Set(ref _recordInfo, value); }
    public bool IsRecording => Recorder.IsRecording;
    public bool SaveClean { get => Recorder.SaveClean; set { Recorder.SaveClean = value; Raise(); } }

    private string _beatsText = "";
    public string BeatsText { get => _beatsText; set => Set(ref _beatsText, value); }
    private bool _beatFlash;
    public bool BeatFlash { get => _beatFlash; set => Set(ref _beatFlash, value); }
    private int _lastPulse = -1;
    private int _flashTicks;

    public bool MetronomeEnabled
    {
        get => Metronome.Enabled;
        set { Metronome.Enabled = value; Raise(); if (!value) { BeatsText = ""; BeatFlash = false; } }
    }

    private readonly DispatcherTimer _meterTimer;
    private readonly DispatcherTimer _tunerTimer;

    public MainViewModel()
    {
        PresetsView = new ListCollectionView(PresetStore.All)
        {
            Filter = o => o is Preset p && (string.IsNullOrWhiteSpace(_search)
                || p.Name.Contains(_search, StringComparison.OrdinalIgnoreCase)
                || p.Artist.Contains(_search, StringComparison.OrdinalIgnoreCase)
                || p.Song.Contains(_search, StringComparison.OrdinalIgnoreCase)
                || p.Category.Contains(_search, StringComparison.OrdinalIgnoreCase))
        };
        PresetsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Preset.Category)));

        StartStopCommand = new RelayCommand(StartStop);
        RefreshDevicesCommand = new RelayCommand(RefreshDevices);
        AddPedalCommand = new RelayCommand(p => AddPedal((p as EffectFactory.EffectInfo ?? EffectToAdd)?.TypeId));
        RemovePedalCommand = new RelayCommand(p => { if (p is EffectBase e) Pedals.Remove(e); });
        MoveLeftCommand = new RelayCommand(p => Move(p as EffectBase, -1));
        MoveRightCommand = new RelayCommand(p => Move(p as EffectBase, +1));
        TogglePositionCommand = new RelayCommand(p => { if (p is EffectBase e) e.PostAmp = !e.PostAmp; });
        LoadPresetCommand = new RelayCommand(p => LoadPreset(p as Preset ?? SelectedPreset));
        SavePresetCommand = new RelayCommand(SavePreset);
        DeletePresetCommand = new RelayCommand(DeletePreset, () => CanDeletePreset);
        LoadIrCommand = new RelayCommand(LoadIr);
        ClearIrCommand = new RelayCommand(() => Cab.ClearImpulse());
        LoadDiCommand = new RelayCommand(LoadDi);
        AsioPanelCommand = new RelayCommand(() => Engine.ShowAsioControlPanel(), () => Engine.CanShowAsioPanel);
        ClearPedalsCommand = new RelayCommand(() => Pedals.Clear());
        OpenPresetsFolderCommand = new RelayCommand(() => { try { System.Diagnostics.Process.Start("explorer.exe", PresetStore.UserFolder); } catch { } });
        UpdateCommand = new RelayCommand(async () =>
        {
            if (Updates.UpdateReady) { Engine.Stop(); Updates.ApplyAndRestart(); return; }
            await Updates.CheckAndDownloadAsync(silent: false);
        }, () => !Updates.Busy);

        ToggleRecordCommand = new RelayCommand(ToggleRecord);
        OpenRecordingsCommand = new RelayCommand(() =>
        {
            try { Directory.CreateDirectory(Recorder.Folder); System.Diagnostics.Process.Start("explorer.exe", Recorder.Folder); } catch { }
        });
        TapTempoCommand = new RelayCommand(() => { Metronome.Tap(); if (!MetronomeEnabled) MetronomeEnabled = true; });
        Recorder.Error += msg => Application.Current?.Dispatcher.BeginInvoke(() => Status = msg);

        // Comprobación silenciosa unos segundos después de abrir (solo si la app está instalada).
        if (Updates.IsInstalled)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            t.Tick += async (_, _) => { t.Stop(); await Updates.CheckAndDownloadAsync(silent: true); };
            t.Start();
        }

        Pedals.CollectionChanged += OnPedalsChanged;
        Engine.Error += msg => Application.Current?.Dispatcher.BeginInvoke(() => Status = msg);

        RefreshDevices();
        Engine.Chain.Prepare(48000);

        _meterTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _meterTimer.Tick += (_, _) => UpdateMeters();
        _meterTimer.Start();
        _tunerTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _tunerTimer.Tick += (_, _) => UpdateTuner();
        _tunerTimer.Start();

        // Preset inicial
        var first = PresetStore.All.FirstOrDefault(p => p.Name == "Comfortably Numb") ?? PresetStore.All.FirstOrDefault();
        if (first != null) LoadPreset(first);
    }

    // ---------- Pedales ----------
    private void OnPedalsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_suppressPedalSync) return;
        Chain.SetPedals(Pedals);
    }

    private void AddPedal(string? typeId)
    {
        if (typeId == null || !EffectFactory.Exists(typeId)) return;
        var e = EffectFactory.Create(typeId);
        // Insertamos respetando el orden típico: los pre-ampli antes que los de loop.
        int idx = e.PostAmp ? Pedals.Count : Pedals.TakeWhile(p => !p.PostAmp).Count();
        Pedals.Insert(idx, e);
        Status = $"Pedal {e.Name} añadido.";
    }

    private void Move(EffectBase? e, int dir)
    {
        if (e == null) return;
        int i = Pedals.IndexOf(e);
        int j = i + dir;
        if (i < 0 || j < 0 || j >= Pedals.Count) return;
        Pedals.Move(i, j);
    }

    private void ReplacePedals(IEnumerable<EffectBase> list)
    {
        _suppressPedalSync = true;
        Pedals.Clear();
        foreach (var p in list) Pedals.Add(p);
        _suppressPedalSync = false;
        Chain.SetPedals(Pedals);
    }

    // ---------- Audio ----------
    private void RefreshDevices()
    {
        var inId = SelectedInput?.Id; var outId = SelectedOutput?.Id;
        InputDevices.Clear(); foreach (var d in AudioEngine.GetInputDevices()) InputDevices.Add(d);
        OutputDevices.Clear(); foreach (var d in AudioEngine.GetOutputDevices()) OutputDevices.Add(d);
        AsioDrivers.Clear(); foreach (var d in AudioEngine.GetAsioDrivers()) AsioDrivers.Add(d);
        SelectedInput = InputDevices.FirstOrDefault(d => d.Id == inId) ?? InputDevices.FirstOrDefault();
        SelectedOutput = OutputDevices.FirstOrDefault(d => d.Id == outId) ?? OutputDevices.FirstOrDefault();
        SelectedAsio ??= AsioDrivers.FirstOrDefault();
        if (AsioDrivers.Count == 0 && IsAsio) BackendIndex = 0;
    }

    private void StartStop()
    {
        if (IsRunning)
        {
            Engine.Stop();
            IsRunning = false;
            ModeText = "";
            Status = "Audio detenido.";
            return;
        }
        try
        {
            var settings = new EngineSettings
            {
                Backend = IsAsio ? AudioBackend.Asio : AudioBackend.Wasapi,
                InputDeviceId = SelectedInput?.Id,
                OutputDeviceId = SelectedOutput?.Id,
                AsioDriver = SelectedAsio,
                BufferMs = BufferMs,
                Exclusive = Exclusive,
                InputChannel = (InputChannelMode)ChannelIndex,
            };
            Engine.Start(settings);
            IsRunning = true;
            ModeText = Engine.ModeDescription;
            Status = $"Audio en marcha. Latencia estimada ≈ {Engine.LatencyMs:0} ms.";
        }
        catch (Exception ex)
        {
            Engine.Stop();
            IsRunning = false;
            Status = "Error al iniciar: " + ex.Message;
        }
    }

    private void UpdateMeters()
    {
        var inPk = Chain.ReadInputPeak();
        var outPk = Chain.ReadOutputPeak();
        // Caída suave
        InputLevel = Math.Max(inPk, InputLevel * 0.82);
        OutputLevel = Math.Max(outPk, OutputLevel * 0.82);
        if (IsRunning && Environment.TickCount64 % 500 < 40)
        {
            PerfText = $"CPU {Engine.CpuLoad * 100:0}% · Cortes {Engine.Underruns}";
        }

        if (Recorder.IsRecording)
        {
            var t = Recorder.Elapsed;
            RecordText = $"■  Detener  {t:mm\\:ss}";
            if (Recorder.DroppedSamples > 0) RecordInfo = $"Atención: se perdieron {Recorder.DroppedSamples} muestras (disco lento).";
        }

        if (Metronome.Enabled)
        {
            int pulse = Metronome.PulseCounter;
            if (pulse != _lastPulse)
            {
                _lastPulse = pulse;
                _flashTicks = 3;
                int beats = Metronome.BeatsInBar;
                int cur = Metronome.CurrentBeat;
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < beats; i++) sb.Append(i == cur ? (i == 0 ? "◉ " : "● ") : "○ ");
                BeatsText = sb.ToString().TrimEnd();
            }
            if (_flashTicks > 0) { _flashTicks--; BeatFlash = true; } else BeatFlash = false;
        }
    }

    private void ToggleRecord()
    {
        if (Recorder.IsRecording)
        {
            Recorder.Stop();
            RecordText = "●  Grabar";
            RecordInfo = $"Guardado: {Path.GetFileName(Recorder.LastFile)}";
            Status = $"Grabación guardada en {Recorder.Folder}";
            Raise(nameof(IsRecording));
            return;
        }
        if (!IsRunning) { Status = "Inicia el audio antes de grabar."; return; }
        try
        {
            var file = Recorder.Start(Engine.SampleRate, CurrentPresetName);
            RecordText = "■  Detener  00:00";
            RecordInfo = "Grabando… " + Path.GetFileName(file);
            Status = "Grabando. Se guardará la señal procesada" + (Recorder.SaveClean ? " y la señal limpia." : ".");
            Raise(nameof(IsRecording));
        }
        catch (Exception ex) { Status = "No se pudo iniciar la grabación: " + ex.Message; }
    }

    private async void UpdateTuner()
    {
        if (_tunerBusy || !IsRunning) { if (!IsRunning && TunerValid) { TunerValid = false; TunerNote = "--"; TunerDetail = ""; } return; }
        _tunerBusy = true;
        try
        {
            var r = await Task.Run(() => Engine.Tuner.Analyze());
            if (r.Valid)
            {
                TunerNote = r.Note + r.Octave;
                TunerDetail = $"{r.Frequency:0.0} Hz  {(r.Cents >= 0 ? "+" : "")}{r.Cents:0} cent";
                TunerCents = r.Cents;
                TunerValid = true;
            }
            else
            {
                TunerValid = false; TunerNote = "--"; TunerDetail = ""; TunerCents = 0;
            }
            Raise(nameof(TunerInTune));
        }
        finally { _tunerBusy = false; }
    }

    // ---------- Presets ----------
    private void LoadPreset(Preset? p)
    {
        if (p == null) return;
        var pedals = PresetManager.Apply(p, Chain, path => { try { return WavLoader.LoadImpulse(path, Engine.SampleRate); } catch { return null; } });
        ReplacePedals(pedals);
        CurrentPresetName = p.Name;
        NewPresetName = p.IsFactory ? p.Name + " (mío)" : p.Name;
        Raise(nameof(Amp)); Raise(nameof(Cab));
        Status = $"Preset cargado: {p.Name}" + (string.IsNullOrEmpty(p.Subtitle) ? "" : $" — {p.Subtitle}");
    }

    private void SavePreset()
    {
        var name = string.IsNullOrWhiteSpace(NewPresetName) ? "Mi sonido" : NewPresetName.Trim();
        var p = PresetManager.Capture(name, Chain);
        var existing = PresetStore.All.FirstOrDefault(x => !x.IsFactory && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing != null) { p.FilePath = existing.FilePath; p.Category = existing.Category; p.Artist = existing.Artist; p.Song = existing.Song; p.Description = existing.Description; }
        if (string.IsNullOrEmpty(p.Description)) p.Description = $"Preset guardado por ti el {DateTime.Now:dd/MM/yyyy HH:mm}.";
        PresetStore.Save(p);
        PresetsView.Refresh();
        SelectedPreset = p;
        CurrentPresetName = p.Name;
        Status = $"Preset guardado: {p.Name}";
    }

    private void DeletePreset()
    {
        var p = SelectedPreset;
        if (p == null || p.IsFactory) return;
        if (MessageBox.Show($"¿Eliminar el preset \"{p.Name}\"?", "Eliminar preset", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        PresetStore.Delete(p);
        PresetsView.Refresh();
        SelectedPreset = null;
        Status = "Preset eliminado.";
    }

    // ---------- Archivos ----------
    private void LoadIr()
    {
        var dlg = new OpenFileDialog { Title = "Cargar respuesta al impulso (IR) de gabinete", Filter = "Audio (*.wav;*.aif;*.aiff;*.flac;*.mp3)|*.wav;*.aif;*.aiff;*.flac;*.mp3|Todos|*.*" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var ir = WavLoader.LoadImpulse(dlg.FileName, Engine.SampleRate);
            Cab.LoadImpulse(dlg.FileName, ir);
            Status = $"IR cargada: {Path.GetFileName(dlg.FileName)} ({ir.Length * 1000 / Engine.SampleRate} ms)";
        }
        catch (Exception ex) { Status = "No se pudo cargar la IR: " + ex.Message; }
    }

    private void LoadDi()
    {
        var dlg = new OpenFileDialog { Title = "Cargar pista de guitarra limpia (DI) para pruebas", Filter = "Audio (*.wav;*.mp3;*.flac;*.aif)|*.wav;*.mp3;*.flac;*.aif;*.aiff|Todos|*.*" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            Engine.LoadDiFile(dlg.FileName);
            Raise(nameof(DiText)); Raise(nameof(HasDi));
            DiEnabled = true;
            Status = $"DI cargada y en reproducción: {Path.GetFileName(dlg.FileName)}";
        }
        catch (Exception ex) { Status = "No se pudo cargar el archivo: " + ex.Message; }
    }

    // ---------- INotifyPropertyChanged ----------
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    private bool Set<T>(ref T field, T value, [CallerMemberName] string? n = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value; Raise(n); return true;
    }

    public void Dispose()
    {
        _meterTimer.Stop(); _tunerTimer.Stop();
        Engine.Dispose();
    }
}
