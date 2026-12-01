using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using Velopack;
using Velopack.Sources;

namespace PedaleraVirtual;

/// <summary>
/// Actualizaciones automáticas con Velopack. La app instalada consulta las releases de GitHub,
/// descarga la nueva versión en segundo plano y la aplica al reiniciar.
/// </summary>
public sealed class UpdateService : INotifyPropertyChanged
{
    /// <summary>Repositorio público de GitHub donde se publican las releases.</summary>
    public const string RepoUrl = "https://github.com/Mictlxxxn/pedalera-virtual";

    private readonly UpdateManager _mgr;
    private UpdateInfo? _pending;
    private bool _busy;

    public UpdateService()
    {
        _mgr = new UpdateManager(new GithubSource(RepoUrl, null, false));
        IsInstalled = _mgr.IsInstalled;
        CurrentVersion = _mgr.IsInstalled && _mgr.CurrentVersion != null
            ? _mgr.CurrentVersion.ToString()
            : (typeof(UpdateService).Assembly.GetName().Version?.ToString(3) ?? "dev");
        StatusText = IsInstalled ? $"v{CurrentVersion}" : $"v{CurrentVersion} (portable: sin auto-actualización)";
    }

    public bool IsInstalled { get; }
    public string CurrentVersion { get; }

    private string _statusText = "";
    public string StatusText { get => _statusText; private set => Set(ref _statusText, value); }

    private bool _updateReady;
    /// <summary>Verdadero cuando ya se descargó una versión nueva y solo falta reiniciar.</summary>
    public bool UpdateReady { get => _updateReady; private set { if (Set(ref _updateReady, value)) Raise(nameof(ButtonText)); } }

    public bool Busy { get => _busy; private set { if (Set(ref _busy, value)) Raise(nameof(ButtonText)); } }

    public string ButtonText => UpdateReady ? "⟳ Reiniciar y actualizar" : Busy ? "Buscando…" : "Buscar actualizaciones";

    /// <summary>Busca, descarga y deja lista la actualización. Devuelve verdadero si hay una pendiente.</summary>
    public async Task<bool> CheckAndDownloadAsync(bool silent)
    {
        if (Busy) return UpdateReady;
        if (UpdateReady) return true;
        if (!IsInstalled)
        {
            if (!silent) StatusText = "Versión portable: descarga el instalador para recibir actualizaciones.";
            return false;
        }
        Busy = true;
        try
        {
            StatusText = "Buscando actualizaciones…";
            var info = await _mgr.CheckForUpdatesAsync();
            if (info == null)
            {
                StatusText = $"v{CurrentVersion} · estás al día";
                return false;
            }
            var target = info.TargetFullRelease.Version;
            StatusText = $"Descargando v{target}… 0%";
            await _mgr.DownloadUpdatesAsync(info, p => StatusText = $"Descargando v{target}… {p}%");
            _pending = info;
            UpdateReady = true;
            StatusText = $"v{target} lista. Reinicia para instalarla.";
            return true;
        }
        catch (Exception ex)
        {
            Log("Error al comprobar actualizaciones: " + ex.Message);
            StatusText = silent ? $"v{CurrentVersion}" : "No se pudo comprobar: " + Short(ex.Message);
            return false;
        }
        finally { Busy = false; Log("Estado: " + StatusText); }
    }

    /// <summary>Registro sencillo en %LocalAppData%\PedaleraVirtual\update.log para diagnosticar actualizaciones.</summary>
    private static void Log(string msg)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PedaleraVirtual");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "update.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {msg}{Environment.NewLine}");
        }
        catch { }
    }

    public void ApplyAndRestart()
    {
        if (_pending == null) return;
        _mgr.ApplyUpdatesAndRestart(_pending);
    }

    private static string Short(string s) => s.Length > 90 ? s[..90] + "…" : s;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    private bool Set<T>(ref T f, T v, [CallerMemberName] string? n = null)
    {
        if (EqualityComparer<T>.Default.Equals(f, v)) return false;
        f = v; Raise(n); return true;
    }
}
