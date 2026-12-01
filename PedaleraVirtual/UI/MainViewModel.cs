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

    // ---- Looper ----
    public Looper Looper => Engine.Looper;
    public RelayCommand LooperRecordCommand { get; }
    public RelayCommand LooperPlayCommand { get; }
    public RelayCommand LooperUndoCommand { get; }
    public RelayCommand LooperClearCommand { get; }
    private string _looperStatus = "Vacío";
    public string LooperStatus { get => _looperStatus; set => Set(ref _looperStatus, value); }
    private string _looperRecordText = "●  Grabar loop";
    public string LooperRecordText { get => _looperRecordText; set => Set(ref _looperRecordText, value); }
    private string _looperPlayText = "▶  Tocar";
    public string LooperPlayText { get => _looperPlayText; set => Set(ref _looperPlayText, value); }
    private double _looperPosition;
    public double LooperPosition { get => _looperPosition; set => Set(ref _looperPosition, value); }
    private bool _looperActive;
    public bool LooperActive { get => _looperActive; set => Set(ref _looperActive, value); }
    private bool _looperRecording;
    public bool LooperRecording { get => _looperRecording; set => Set(ref _looperRecording, value); }
    public bool LooperSync { get => Looper.SyncToDrums; set { Looper.SyncToDrums = value; Raise(); } }

    private void UpdateLooper()
    {
        var st = Looper.State;
        LooperPosition = Looper.Position;
        LooperActive = st is LooperState.Playing or LooperState.Overdubbing;
        LooperRecording = st is LooperState.Recording or LooperState.Overdubbing;
        string wait = Looper.IsWaitingForBar && Drums.Playing && Looper.SyncToDrums ? " · esperando compás" : "";
        LooperRecordText = st switch
        {
            LooperState.Empty => "●  Grabar loop",
            LooperState.Recording => "■  Cerrar loop",
            LooperState.Overdubbing => "■  Fin de capa",
            _ => "●  Sobregrabar",
        };
        LooperPlayText = LooperActive ? "■  Parar" : "▶  Tocar";
        string bars = Looper.Bars > 0 ? $" · {Looper.Bars} {(Looper.Bars == 1 ? "compás" : "compases")}" : "";
        LooperStatus = st switch
        {
            LooperState.Empty => "Vacío" + wait,
            LooperState.Recording => $"Grabando… {Looper.RecordedSeconds:0.0} s" + wait,
            LooperState.Overdubbing => $"Sobregrabando capa {Looper.Layers} · {Looper.LengthSeconds:0.0} s{bars}" + wait,
            LooperState.Playing => $"Loop {Looper.LengthSeconds:0.0} s{bars} · {Looper.Layers} {(Looper.Layers == 1 ? "capa" : "capas")}" + wait,
            _ => $"Parado · {Looper.LengthSeconds:0.0} s{bars} · {Looper.Layers} {(Looper.Layers == 1 ? "capa" : "capas")}" + wait,
        };
    }

    // ---- Batería ----
    public DrumMachine Drums => Engine.Drums;
    public ObservableCollection<DrumPattern> DrumPatterns { get; } = new();
    public ListCollectionView DrumPatternsView { get; }
    public ObservableCollection<DrumRow> DrumRows { get; } = new();
    public int[] BarOptions { get; } = { 1, 2, 4 };
    public RelayCommand ToggleDrumsCommand { get; }
    public RelayCommand SaveDrumPatternCommand { get; }
    public RelayCommand DeleteDrumPatternCommand { get; }
    public RelayCommand ClearDrumGridCommand { get; }
    public RelayCommand LoadDrumLoopCommand { get; }
    public RelayCommand ClearDrumLoopCommand { get; }
    private int _lastDrumStep = -1;
    private bool _loadingDrumPattern;

    private DrumPattern? _selectedDrumPattern;
    public DrumPattern? SelectedDrumPattern
    {
        get => _selectedDrumPattern;
        set
        {
            if (!Set(ref _selectedDrumPattern, value)) return;
            Raise(nameof(CanDeleteDrumPattern));
            if (value != null && !_loadingDrumPattern) LoadDrumPattern(value);
        }
    }
    public bool CanDeleteDrumPattern => _selectedDrumPattern is { IsFactory: false };

    public bool DrumsPlaying
    {
        get => Drums.Playing;
        set { Drums.Playing = value; Raise(); Raise(nameof(DrumsButtonText)); }
    }
    public string DrumsButtonText => DrumsPlaying ? "■  Parar" : "▶  Tocar";

    // ---- Modo canción ----
    public string[] DrumModeOptions { get; } = { "Ritmo en bucle", "Canción por secciones" };
    public int DrumModeIndex
    {
        get => Drums.SongMode ? 1 : 0;
        set
        {
            bool song = value == 1;
            if (Drums.SongMode == song) return;
            Drums.SongMode = song;
            Raise(); Raise(nameof(IsSongMode)); Raise(nameof(DrumsPlaying)); Raise(nameof(DrumsButtonText));
            RebuildDrumGrid();
            Raise(nameof(DrumBars));
        }
    }
    public bool IsSongMode => Drums.SongMode;

    public ObservableCollection<DrumSong> Songs { get; } = new();
    public ObservableCollection<SongSectionVM> SongSections { get; } = new();
    public RelayCommand AddSectionCommand { get; }
    public RelayCommand RemoveSectionCommand { get; }
    public RelayCommand MoveSectionLeftCommand { get; }
    public RelayCommand MoveSectionRightCommand { get; }
    public RelayCommand PlayFromSectionCommand { get; }
    public RelayCommand SaveSongCommand { get; }
    public RelayCommand DeleteSongCommand { get; }
    public RelayCommand NewSongCommand { get; }

    private DrumSong? _selectedSong;
    public DrumSong? SelectedSong
    {
        get => _selectedSong;
        set { if (!Set(ref _selectedSong, value)) return; Raise(nameof(CanDeleteSong)); if (value != null) LoadSong(value); }
    }
    public bool CanDeleteSong => _selectedSong is { IsFactory: false };

    private SongSectionVM? _selectedSection;
    public SongSectionVM? SelectedSection
    {
        get => _selectedSection;
        set { if (!Set(ref _selectedSection, value)) return; RebuildDrumGrid(); Raise(nameof(DrumBars)); }
    }

    private string _newSongName = "Mi canción";
    public string NewSongName { get => _newSongName; set => Set(ref _newSongName, value); }

    public bool LoopSong { get => Drums.LoopSong; set { Drums.LoopSong = value; Raise(); } }

    private string _songStatus = "";
    public string SongStatus { get => _songStatus; set => Set(ref _songStatus, value); }

    /// <summary>Sección que muestra y edita la rejilla.</summary>
    private DrumSection EditSection => Drums.SongMode && _selectedSection != null ? _selectedSection.Section : Drums.PatternSection;

    public int DrumBars
    {
        get => EditSection.Bars;
        set
        {
            var sec = EditSection;
            if (value == sec.Bars) return;
            sec.Steps = Math.Clamp(value, 1, 4) * 16;
            _selectedSection?.RefreshPattern();
            RebuildDrumGrid(); Raise();
        }
    }

    private string _newDrumName = "Mi ritmo";
    public string NewDrumName { get => _newDrumName; set => Set(ref _newDrumName, value); }

    private bool _drumsExpanded = true;
    public bool DrumsExpanded { get => _drumsExpanded; set { if (Set(ref _drumsExpanded, value)) Raise(nameof(DrumsExpandText)); } }
    public string DrumsExpandText => _drumsExpanded ? "▾ Ocultar rejilla" : "▸ Mostrar rejilla";

    public bool SaveMix { get => Recorder.SaveMix; set { Recorder.SaveMix = value; Raise(); } }

    private void RebuildDrumGrid()
    {
        DrumRows.Clear();
        var sec = EditSection;
        int steps = sec.Steps;
        for (int t = 0; t < DrumMachine.TrackCount; t++)
        {
            var row = new DrumRow(DrumLibrary.TrackNames[t], t);
            for (int s = 0; s < steps; s++)
                row.Cells.Add(new DrumCell(t, s, DrumMachine.GetStep(sec, t, s), c => DrumMachine.SetStep(sec, c.Track, c.Step, c.Velocity)));
            DrumRows.Add(row);
        }
        _lastDrumStep = -1;
    }

    private void LoadDrumPattern(DrumPattern p)
    {
        if (Drums.SongMode && _selectedSection != null)
        {
            _selectedSection.Section.LoadPattern(p);
            _selectedSection.RefreshPattern();
            RebuildDrumGrid();
            Raise(nameof(DrumBars));
            Status = $"Sección \"{_selectedSection.Name}\" ahora usa el ritmo {p.Name}.";
            return;
        }
        Drums.LoadPattern(p);
        RebuildDrumGrid();
        Raise(nameof(DrumBars));
        NewDrumName = p.IsFactory ? p.Name + " (mío)" : p.Name;
        Status = $"Ritmo cargado: {p.Name} · {p.Bpm:0} BPM";
    }

    // ---- Canciones ----
    private void SyncSongSections() => Drums.SetSongSections(SongSections.Select(v => v.Section));

    private void ReloadSongs(DrumSong? select = null)
    {
        Songs.Clear();
        foreach (var s in DrumLibrary.FactorySongs) Songs.Add(s);
        foreach (var s in DrumLibrary.LoadUserSongs()) Songs.Add(s);
        if (select != null)
        {
            _selectedSong = Songs.FirstOrDefault(x => x.FilePath == select.FilePath && x.Name == select.Name) ?? select;
            Raise(nameof(SelectedSong)); Raise(nameof(CanDeleteSong));
        }
    }

    private void LoadSong(DrumSong song)
    {
        bool wasPlaying = Drums.Playing;
        SongSections.Clear();
        foreach (var ss in song.Sections)
        {
            var sec = new DrumSection { Name = ss.Name, Repeats = Math.Max(1, ss.Repeats) };
            sec.LoadPattern(ss.Pattern);
            SongSections.Add(new SongSectionVM(sec));
        }
        SyncSongSections();
        if (song.Bpm > 0) Metronome.Bpm.Value = song.Bpm;
        Drums.Swing.Value = song.Swing;
        LoopSong = song.Loop;
        NewSongName = song.IsFactory ? song.Name.Replace(" (demo)", "") + " (mía)" : song.Name;
        if (!Drums.SongMode) DrumModeIndex = 1;
        SelectedSection = SongSections.FirstOrDefault();
        if (wasPlaying) Drums.PlayFrom(0);
        Status = $"Canción cargada: {song.Name} · {song.Subtitle}";
    }

    private void AddSection()
    {
        var pattern = SelectedDrumPattern ?? DrumLibrary.Factory[0];
        var sec = new DrumSection { Name = $"Sección {SongSections.Count + 1}", Repeats = 4 };
        sec.LoadPattern(pattern);
        var vm = new SongSectionVM(sec);
        int at = _selectedSection != null ? SongSections.IndexOf(_selectedSection) + 1 : SongSections.Count;
        SongSections.Insert(Math.Clamp(at, 0, SongSections.Count), vm);
        SyncSongSections();
        if (!Drums.SongMode) DrumModeIndex = 1;
        SelectedSection = vm;
        Status = $"Sección añadida con el ritmo {pattern.Name}. Cambia su nombre, repeticiones o ritmo.";
    }

    private void RemoveSection(SongSectionVM? s)
    {
        if (s == null) return;
        int i = SongSections.IndexOf(s);
        SongSections.Remove(s);
        SyncSongSections();
        SelectedSection = SongSections.Count == 0 ? null : SongSections[Math.Clamp(i, 0, SongSections.Count - 1)];
    }

    private void MoveSection(SongSectionVM? s, int dir)
    {
        if (s == null) return;
        int i = SongSections.IndexOf(s), j = i + dir;
        if (i < 0 || j < 0 || j >= SongSections.Count) return;
        SongSections.Move(i, j);
        SyncSongSections();
    }

    private void SaveSong()
    {
        var name = string.IsNullOrWhiteSpace(NewSongName) ? "Mi canción" : NewSongName.Trim();
        var song = new DrumSong { Name = name, Bpm = Metronome.Bpm.Value, Swing = Drums.Swing.Value, Loop = LoopSong };
        foreach (var v in SongSections)
            song.Sections.Add(new DrumSongSection { Name = v.Name, Repeats = v.Repeats, Pattern = v.Section.ToPattern(v.PatternName, Metronome.Bpm.Value, Drums.Swing.Value) });
        var existing = Songs.FirstOrDefault(x => !x.IsFactory && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing != null) song.FilePath = existing.FilePath;
        DrumLibrary.SaveUserSong(song);
        ReloadSongs(song);
        Status = $"Canción guardada: {song.Name} ({song.Subtitle})";
    }

    private void DeleteSong()
    {
        var s = SelectedSong;
        if (s == null || s.IsFactory) return;
        if (MessageBox.Show($"¿Eliminar la canción \"{s.Name}\"?", "Eliminar canción", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        DrumLibrary.DeleteUserSong(s);
        _selectedSong = null; Raise(nameof(SelectedSong)); Raise(nameof(CanDeleteSong));
        ReloadSongs();
        Status = "Canción eliminada.";
    }

    private void ReloadDrumPatterns(DrumPattern? select = null)
    {
        _loadingDrumPattern = true;
        DrumPatterns.Clear();
        foreach (var p in DrumLibrary.Factory) DrumPatterns.Add(p);
        foreach (var p in DrumLibrary.LoadUser()) DrumPatterns.Add(p);
        DrumPatternsView.Refresh();
        _loadingDrumPattern = false;
        if (select != null) SelectedDrumPattern = DrumPatterns.FirstOrDefault(x => x.FilePath == select.FilePath && x.Name == select.Name) ?? select;
    }

    private void SaveDrumPattern()
    {
        var name = string.IsNullOrWhiteSpace(NewDrumName) ? "Mi ritmo" : NewDrumName.Trim();
        var p = EditSection.ToPattern(name, Metronome.Bpm.Value, Drums.Swing.Value);
        var existing = DrumPatterns.FirstOrDefault(x => !x.IsFactory && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing != null) p.FilePath = existing.FilePath;
        DrumLibrary.SaveUser(p);
        _loadingDrumPattern = true;
        ReloadDrumPatterns();
        SelectedDrumPattern = DrumPatterns.FirstOrDefault(x => x.FilePath == p.FilePath);
        _loadingDrumPattern = false;
        Status = $"Ritmo guardado: {p.Name}";
    }

    private void DeleteDrumPattern()
    {
        var p = SelectedDrumPattern;
        if (p == null || p.IsFactory) return;
        if (MessageBox.Show($"¿Eliminar el ritmo \"{p.Name}\"?", "Eliminar ritmo", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        DrumLibrary.DeleteUser(p);
        _loadingDrumPattern = true;
        ReloadDrumPatterns();
        _selectedDrumPattern = null; Raise(nameof(SelectedDrumPattern)); Raise(nameof(CanDeleteDrumPattern));
        _loadingDrumPattern = false;
        Status = "Ritmo eliminado.";
    }

    private void LoadDrumLoop()
    {
        var dlg = new OpenFileDialog { Title = "Cargar loop de batería (se repite en bucle)", Filter = "Audio (*.wav;*.mp3;*.flac;*.aif)|*.wav;*.mp3;*.flac;*.aif;*.aiff|Todos|*.*" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var data = WavLoader.LoadMono(dlg.FileName, Engine.SampleRate, 120f);
            Drums.SetLoop(dlg.FileName, data);
            Status = $"Loop cargado: {Path.GetFileName(dlg.FileName)} ({data.Length / Engine.SampleRate:0.0} s). Pulsa Tocar.";
        }
        catch (Exception ex) { Status = "No se pudo cargar el loop: " + ex.Message; }
    }

    private bool _lastDrumsPlaying;
    private int _lastSongSection = -2, _lastSongRepeat = -1;

    private void UpdateDrumStep()
    {
        // La canción puede terminar sola: reflejamos el estado del botón.
        if (Drums.Playing != _lastDrumsPlaying)
        {
            _lastDrumsPlaying = Drums.Playing;
            Raise(nameof(DrumsPlaying)); Raise(nameof(DrumsButtonText));
            if (!_lastDrumsPlaying) SongStatus = Drums.SongMode && SongSections.Count > 0 ? "Fin de la canción." : "";
        }

        int cs = Drums.CurrentStep;
        int sectionIdx = Drums.CurrentSection;
        if (Drums.SongMode)
        {
            // Solo resaltamos pasos si la rejilla muestra la sección que está sonando.
            int editIdx = _selectedSection != null ? SongSections.IndexOf(_selectedSection) : -1;
            if (sectionIdx != editIdx) cs = -1;
            if (sectionIdx != _lastSongSection || Drums.CurrentRepeat != _lastSongRepeat)
            {
                _lastSongSection = sectionIdx; _lastSongRepeat = Drums.CurrentRepeat;
                for (int i = 0; i < SongSections.Count; i++) SongSections[i].IsPlaying = i == sectionIdx;
                if (sectionIdx >= 0 && sectionIdx < SongSections.Count)
                {
                    var s = SongSections[sectionIdx];
                    SongStatus = $"Sección {sectionIdx + 1}/{SongSections.Count} · {s.Name} · repetición {Drums.CurrentRepeat + 1}/{s.Repeats}";
                }
            }
        }
        if (cs == _lastDrumStep) return;
        foreach (var row in DrumRows)
        {
            if (_lastDrumStep >= 0 && _lastDrumStep < row.Cells.Count) row.Cells[_lastDrumStep].IsCurrent = false;
            if (cs >= 0 && cs < row.Cells.Count) row.Cells[cs].IsCurrent = true;
        }
        _lastDrumStep = cs;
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

        DrumPatternsView = new ListCollectionView(DrumPatterns);
        DrumPatternsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(DrumPattern.Category)));
        ToggleDrumsCommand = new RelayCommand(() => DrumsPlaying = !DrumsPlaying);
        SaveDrumPatternCommand = new RelayCommand(SaveDrumPattern);
        DeleteDrumPatternCommand = new RelayCommand(DeleteDrumPattern, () => CanDeleteDrumPattern);
        ClearDrumGridCommand = new RelayCommand(() => { Array.Clear(EditSection.Grid); RebuildDrumGrid(); });
        LoadDrumLoopCommand = new RelayCommand(LoadDrumLoop);
        ClearDrumLoopCommand = new RelayCommand(() => Drums.ClearLoop());
        AddSectionCommand = new RelayCommand(AddSection);
        RemoveSectionCommand = new RelayCommand(p => RemoveSection(p as SongSectionVM));
        MoveSectionLeftCommand = new RelayCommand(p => MoveSection(p as SongSectionVM, -1));
        MoveSectionRightCommand = new RelayCommand(p => MoveSection(p as SongSectionVM, +1));
        PlayFromSectionCommand = new RelayCommand(p => { if (p is SongSectionVM s) { int i = SongSections.IndexOf(s); if (i >= 0) { Drums.PlayFrom(i); Raise(nameof(DrumsPlaying)); Raise(nameof(DrumsButtonText)); } } });
        SaveSongCommand = new RelayCommand(SaveSong);
        DeleteSongCommand = new RelayCommand(DeleteSong, () => CanDeleteSong);
        NewSongCommand = new RelayCommand(() => { _selectedSong = null; Raise(nameof(SelectedSong)); Raise(nameof(CanDeleteSong)); SongSections.Clear(); SyncSongSections(); NewSongName = "Mi canción"; Status = "Canción vacía: añade secciones con el botón + Sección."; });
        ReloadDrumPatterns();
        ReloadSongs();
        _loadingDrumPattern = true;
        SelectedDrumPattern = DrumPatterns.FirstOrDefault();
        _loadingDrumPattern = false;
        if (SelectedDrumPattern != null) { Drums.LoadPattern(SelectedDrumPattern); NewDrumName = SelectedDrumPattern.Name + " (mío)"; }
        RebuildDrumGrid();

        LooperRecordCommand = new RelayCommand(() => { if (!IsRunning) { Status = "Inicia el audio para usar el looper."; return; } Looper.TapRecord(); UpdateLooper(); });
        LooperPlayCommand = new RelayCommand(() => { Looper.TapPlay(); UpdateLooper(); });
        LooperUndoCommand = new RelayCommand(() => { Looper.Undo(); UpdateLooper(); Status = "Última capa del loop deshecha."; }, () => Looper.HasUndo);
        LooperClearCommand = new RelayCommand(() => { Looper.Clear(); UpdateLooper(); }, () => Looper.HasLoop || Looper.State == LooperState.Recording);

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

        UpdateDrumStep();
        UpdateLooper();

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
            var file = Recorder.Start(Engine.SampleRate, CurrentPresetName, withMix: Drums.Playing);
            RecordText = "■  Detener  00:00";
            RecordInfo = "Grabando… " + Path.GetFileName(file);
            Status = "Grabando: guitarra procesada" + (Recorder.SaveClean ? ", señal limpia" : "") + (Recorder.RecordingMix ? " y mezcla con batería." : ".");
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
