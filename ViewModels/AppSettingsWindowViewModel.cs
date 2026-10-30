using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using MkvToolnixAutomatisierung.Services;
using MkvToolnixAutomatisierung.Services.Emby;
using MkvToolnixAutomatisierung.Services.Metadata;

namespace MkvToolnixAutomatisierung.ViewModels;

/// <summary>
/// Zentrales ViewModel für selten geänderte App-Konfiguration wie Archivpfad, Toolpfade, TVDB und Emby.
/// </summary>
internal sealed class AppSettingsWindowViewModel : INotifyPropertyChanged, INotifyDataErrorInfo, IDisposable
{
    private const int MinimumEmbyScanWaitTimeoutSeconds = 5;
    private const int MaximumEmbyScanWaitTimeoutSeconds = 600;

    private readonly AppSettingsModuleServices _services;
    private readonly IUserDialogService _dialogService;
    private ManagedToolSettings _managedMkvToolNixSettings;
    private ManagedToolSettings _managedFfprobeSettings;
    private ManagedToolSettings _managedMediathekViewSettings;
    private string _archiveRootDirectory;
    private string _ffprobePath;
    private string _mkvToolNixDirectoryPath;
    private string _mediathekViewPath;
    private bool _ffprobePathExplicitlySelected;
    private bool _mkvToolNixPathExplicitlySelected;
    private bool _autoManageMkvToolNix;
    private bool _autoManageFfprobe;
    private bool _autoManageMediathekView;
    private bool _autoManageImdbDataset;
    private ImdbDatasetSettings _imdbDatasetSettings;
    private string _tvdbApiKey;
    private string _tvdbPin;
    private string _embyServerUrl;
    private string _embyApiKey;
    private string _embyServerArchiveRootPath;
    private string _embySeriesLibraryId;
    private int _embyScanWaitTimeoutSeconds;
    private string _embyScanWaitTimeoutSecondsText;
    private string _statusText = "Bereit";
    private bool _isBusy;
    private CancellationTokenSource? _toolCheckCancellationSource;
    private ResolvedToolPath? _resolvedFfprobePath;
    private ResolvedMkvToolNixPaths? _resolvedMkvToolNixPaths;
    private ResolvedToolPath? _resolvedMediathekViewPath;
    private readonly LatestStatusProbe<PathStatus> _pathStatus = new();
    private bool _archiveAvailable;
    private bool _imdbAvailable;
    public Task PendingStatusCheck => _pathStatus.Completion;

    public AppSettingsWindowViewModel(
        AppSettingsModuleServices services,
        IUserDialogService dialogService,
        AppSettingsPage initialPage)
    {
        _services = services;
        _dialogService = dialogService;

        var archiveSettings = _services.Archive.ArchiveRootDirectory;
        var toolSettings = _services.ToolPaths.Load();
        var metadataSettings = _services.EpisodeMetadata.LoadSettings();
        var embySettings = _services.EmbySettings.Load();

        _managedMkvToolNixSettings = toolSettings.ManagedMkvToolNix.Clone();
        _managedFfprobeSettings = toolSettings.ManagedFfprobe.Clone();
        _managedMediathekViewSettings = toolSettings.ManagedMediathekView.Clone();
        _archiveRootDirectory = archiveSettings;
        _ffprobePath = toolSettings.FfprobePath;
        _ffprobePathExplicitlySelected = toolSettings.FfprobePathExplicitlySelected;
        _mkvToolNixDirectoryPath = toolSettings.MkvToolNixDirectoryPath;
        _mkvToolNixPathExplicitlySelected = toolSettings.MkvToolNixPathExplicitlySelected;
        _mediathekViewPath = toolSettings.MediathekViewPath;
        _autoManageMkvToolNix = _managedMkvToolNixSettings.AutoManageEnabled;
        _autoManageFfprobe = _managedFfprobeSettings.AutoManageEnabled;
        _autoManageMediathekView = _managedMediathekViewSettings.AutoManageEnabled;
        _imdbDatasetSettings = metadataSettings.ImdbDataset.Clone();
        _autoManageImdbDataset = _imdbDatasetSettings.AutoManageEnabled;
        _tvdbApiKey = metadataSettings.TvdbApiKey;
        _tvdbPin = metadataSettings.TvdbPin;
        _embyServerUrl = embySettings.ServerUrl;
        _embyApiKey = embySettings.ApiKey;
        _embyServerArchiveRootPath = embySettings.ServerArchiveRootPath;
        _embySeriesLibraryId = embySettings.SeriesLibraryId;
        _embyScanWaitTimeoutSeconds = embySettings.ScanWaitTimeoutSeconds;
        _embyScanWaitTimeoutSecondsText = _embyScanWaitTimeoutSeconds.ToString(CultureInfo.InvariantCulture);
        SelectedPage = initialPage;
        RefreshDerivedState();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    /// <summary>
    /// Meldet dem Hostfenster, dass der Dialog mit Übernehmen geschlossen werden soll.
    /// </summary>
    public event EventHandler<bool>? CloseRequested;

    public AppSettingsPage SelectedPage { get; set; }

    public string ArchiveRootDirectory
    {
        get => _archiveRootDirectory;
        set
        {
            var normalized = (value ?? string.Empty).Trim();
            if (_archiveRootDirectory == normalized)
            {
                return;
            }

            _archiveRootDirectory = normalized;
            RefreshToolResolutionState();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsArchiveAvailable));
            OnPropertyChanged(nameof(ArchiveStatusText));
            OnPropertyChanged(nameof(ArchiveStatusTooltip));
        }
    }

    public string FfprobePath
    {
        get => _ffprobePath;
        set
        {
            var normalized = (value ?? string.Empty).Trim();
            if (_ffprobePath == normalized)
            {
                return;
            }

            _ffprobePath = normalized;
            _ffprobePathExplicitlySelected = normalized.Length > 0;
            RefreshToolResolutionState();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsFfprobeAvailable));
            OnPropertyChanged(nameof(FfprobeStatusText));
            OnPropertyChanged(nameof(FfprobeStatusTooltip));
        }
    }

    public bool AutoManageFfprobe
    {
        get => _autoManageFfprobe;
        set
        {
            if (_autoManageFfprobe == value)
            {
                return;
            }

            _autoManageFfprobe = value;
            _managedFfprobeSettings.AutoManageEnabled = value;
            RefreshToolResolutionState();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsFfprobeAvailable));
            OnPropertyChanged(nameof(FfprobeStatusText));
            OnPropertyChanged(nameof(FfprobeStatusTooltip));
        }
    }

    public string MkvToolNixDirectoryPath
    {
        get => _mkvToolNixDirectoryPath;
        set
        {
            var normalized = (value ?? string.Empty).Trim();
            if (_mkvToolNixDirectoryPath == normalized)
            {
                return;
            }

            _mkvToolNixDirectoryPath = normalized;
            _mkvToolNixPathExplicitlySelected = normalized.Length > 0;
            RefreshToolResolutionState();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsMkvToolNixAvailable));
            OnPropertyChanged(nameof(MkvToolNixStatusText));
            OnPropertyChanged(nameof(MkvToolNixStatusTooltip));
        }
    }

    public string MediathekViewPath
    {
        get => _mediathekViewPath;
        set
        {
            var normalized = (value ?? string.Empty).Trim();
            if (_mediathekViewPath == normalized)
            {
                return;
            }

            _mediathekViewPath = normalized;
            RefreshToolResolutionState();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsMediathekViewAvailable));
            OnPropertyChanged(nameof(MediathekViewStatusText));
            OnPropertyChanged(nameof(MediathekViewStatusTooltip));
        }
    }

    public bool AutoManageMediathekView
    {
        get => _autoManageMediathekView;
        set
        {
            if (_autoManageMediathekView == value)
            {
                return;
            }

            _autoManageMediathekView = value;
            _managedMediathekViewSettings.AutoManageEnabled = value;
            RefreshToolResolutionState();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsMediathekViewAvailable));
            OnPropertyChanged(nameof(MediathekViewStatusText));
            OnPropertyChanged(nameof(MediathekViewStatusTooltip));
        }
    }

    public bool AutoManageMkvToolNix
    {
        get => _autoManageMkvToolNix;
        set
        {
            if (_autoManageMkvToolNix == value)
            {
                return;
            }

            _autoManageMkvToolNix = value;
            _managedMkvToolNixSettings.AutoManageEnabled = value;
            RefreshToolResolutionState();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsMkvToolNixAvailable));
            OnPropertyChanged(nameof(MkvToolNixStatusText));
            OnPropertyChanged(nameof(MkvToolNixStatusTooltip));
        }
    }

    /// <summary>
    /// Aktiviert die automatische IMDb-Updateprüfung beim Start. Ein vorhandener Index
    /// und die manuelle Aktualisierung bleiben auch ohne Automatik nutzbar.
    /// </summary>
    public bool AutoManageImdbDataset
    {
        get => _autoManageImdbDataset;
        set
        {
            if (_autoManageImdbDataset == value)
            {
                return;
            }

            _autoManageImdbDataset = value;
            _imdbDatasetSettings.AutoManageEnabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ImdbDatasetStatusText));
            OnPropertyChanged(nameof(ImdbDatasetStatusTooltip));
        }
    }

    public string ImdbDatasetStatusText => _imdbAvailable
        ? "Offlineindex bereit"
        : "Offlineindex noch nicht installiert";

    public string ImdbDatasetStatusTooltip => !_imdbAvailable
        ? "Noch keine lokale IMDb-Datenbank vorhanden. Mit 'Jetzt prüfen / aktualisieren' kann sie nach Bestätigung heruntergeladen werden."
        : _imdbDatasetSettings.LastUpdatedUtc is { } updated
            ? $"Lokaler IMDb-Episodenindex: {PortableAppStorage.ImdbDatabaseFilePath}{Environment.NewLine}Zuletzt aktualisiert: {updated.ToLocalTime():g}"
            : $"Lokaler IMDb-Episodenindex: {PortableAppStorage.ImdbDatabaseFilePath}";

    public string TvdbApiKey
    {
        get => _tvdbApiKey;
        set
        {
            var normalized = (value ?? string.Empty).Trim();
            if (_tvdbApiKey == normalized)
            {
                return;
            }

            _tvdbApiKey = normalized;
            OnPropertyChanged();
        }
    }

    public string TvdbPin
    {
        get => _tvdbPin;
        set
        {
            var normalized = (value ?? string.Empty).Trim();
            if (_tvdbPin == normalized)
            {
                return;
            }

            _tvdbPin = normalized;
            OnPropertyChanged();
        }
    }

    public string EmbyServerUrl
    {
        get => _embyServerUrl;
        set
        {
            var normalized = (value ?? string.Empty).Trim();
            if (_embyServerUrl == normalized)
            {
                return;
            }

            _embyServerUrl = normalized;
            OnPropertyChanged();
        }
    }

    public string EmbyApiKey
    {
        get => _embyApiKey;
        set
        {
            var normalized = (value ?? string.Empty).Trim();
            if (_embyApiKey == normalized)
            {
                return;
            }

            _embyApiKey = normalized;
            OnPropertyChanged();
        }
    }

    public int EmbyScanWaitTimeoutSeconds
    {
        get => _embyScanWaitTimeoutSeconds;
        set
        {
            EmbyScanWaitTimeoutSecondsText = value.ToString(CultureInfo.InvariantCulture);
        }
    }

    public string EmbyServerArchiveRootPath
    {
        get => _embyServerArchiveRootPath;
        set { _embyServerArchiveRootPath = value?.Trim() ?? string.Empty; OnPropertyChanged(); }
    }

    public string EmbySeriesLibraryId
    {
        get => _embySeriesLibraryId;
        set { _embySeriesLibraryId = value?.Trim() ?? string.Empty; OnPropertyChanged(); }
    }

    public string EmbyScanWaitTimeoutSecondsText
    {
        get => _embyScanWaitTimeoutSecondsText;
        set
        {
            var normalized = value ?? string.Empty;
            if (_embyScanWaitTimeoutSecondsText == normalized)
            {
                return;
            }

            _embyScanWaitTimeoutSecondsText = normalized;
            if (TryParseEmbyScanWaitTimeout(out var seconds))
            {
                _embyScanWaitTimeoutSeconds = seconds;
                OnPropertyChanged(nameof(EmbyScanWaitTimeoutSeconds));
            }

            OnPropertyChanged();
            RefreshValidationState(nameof(EmbyScanWaitTimeoutSecondsText));
        }
    }

    public string EmbyScanWaitTimeoutHelpText => EmbyScanWaitTimeoutValidationMessage
        ?? $"Zahl zwischen {MinimumEmbyScanWaitTimeoutSeconds} und {MaximumEmbyScanWaitTimeoutSeconds} Sekunden. Die Wartezeit gilt nur für das Nachladen neu sichtbarer Emby-Items nach einem Scan.";

    public string? EmbyScanWaitTimeoutValidationMessage => ValidateEmbyScanWaitTimeout();

    public string StatusText
    {
        get => _statusText;
        private set
        {
            if (_statusText == value)
            {
                return;
            }

            _statusText = value;
            OnPropertyChanged();
        }
    }

    public bool IsInteractive => !_isBusy;

    public bool CanSave => IsInteractive && !HasErrors;

    public bool CanCancel => !_isBusy || _toolCheckCancellationSource is not null;

    /// <summary>Zeigt den gemeinsamen Fortschritt von Ressourcenprüfung und manueller IMDb-Aktualisierung.</summary>
    public StartupProgressWindowViewModel ResourceProgress { get; } = new();

    public bool IsCheckingResources => _toolCheckCancellationSource is not null;

    public bool HasErrors => EmbyScanWaitTimeoutValidationMessage is not null;

    public bool IsArchiveAvailable => _archiveAvailable;

    public string ArchiveStatusText => IsArchiveAvailable ? "Archiv bereit" : "Archiv fehlt";

    public string ArchiveStatusTooltip => IsArchiveAvailable
        ? $"Serienbibliothek erreichbar:{Environment.NewLine}{ArchiveRootDirectory}"
        : $"Serienbibliothek aktuell nicht erreichbar:{Environment.NewLine}{ArchiveRootDirectory}";

    public bool IsFfprobeAvailable => _resolvedFfprobePath is not null;

    public string FfprobeStatusText => _resolvedFfprobePath?.Source switch
    {
        ToolPathResolutionSource.ManualOverride => "ffprobe bereit (Override)",
        ToolPathResolutionSource.ManagedSettings or ToolPathResolutionSource.PortableToolsFallback
            => AutoManageFfprobe ? "ffprobe bereit (automatisch)" : "ffprobe bereit (verwaltet)",
        ToolPathResolutionSource.SystemPath => "ffprobe bereit (PATH)",
        ToolPathResolutionSource.DownloadsFallback => "ffprobe bereit (Fallback)",
        _ when AutoManageFfprobe => "ffprobe wird automatisch verwaltet",
        _ => "ffprobe fehlt"
    };

    public string FfprobeStatusTooltip => BuildFfprobeTooltip();

    public bool IsMkvToolNixAvailable => _resolvedMkvToolNixPaths is not null;

    public string MkvToolNixStatusText => _resolvedMkvToolNixPaths?.Source switch
    {
        ToolPathResolutionSource.ManualOverride => "MKVToolNix bereit (Override)",
        ToolPathResolutionSource.ManagedSettings or ToolPathResolutionSource.PortableToolsFallback
            => AutoManageMkvToolNix ? "MKVToolNix bereit (automatisch)" : "MKVToolNix bereit (verwaltet)",
        ToolPathResolutionSource.DownloadsFallback => "MKVToolNix bereit (Fallback)",
        _ when AutoManageMkvToolNix => "MKVToolNix wird automatisch verwaltet",
        _ => "MKVToolNix unvollständig"
    };

    public string MkvToolNixStatusTooltip => BuildMkvToolNixTooltip();

    public bool IsMediathekViewAvailable => _resolvedMediathekViewPath is not null;

    public string MediathekViewStatusText => _resolvedMediathekViewPath?.Source switch
    {
        ToolPathResolutionSource.ManualOverride => "MediathekView bereit (Override)",
        ToolPathResolutionSource.ManagedSettings => "MediathekView bereit (verwaltet)",
        ToolPathResolutionSource.PortableToolsFallback => "MediathekView bereit (Tools)",
        ToolPathResolutionSource.SystemPath => "MediathekView bereit (PATH)",
        ToolPathResolutionSource.InstalledApplication => "MediathekView bereit (installiert)",
        ToolPathResolutionSource.DownloadsFallback => "MediathekView bereit (portable)",
        _ => AutoManageMediathekView ? "MediathekView wird automatisch bereitgestellt" : "MediathekView fehlt"
    };

    public string MediathekViewStatusTooltip => BuildMediathekViewTooltip();

    public string SettingsFilePath => PortableAppStorage.SettingsFilePath;

    public void SelectArchiveRootDirectory()
    {
        var selectedDirectory = _dialogService.SelectFolder(
            "Standard-Serienbibliothek auswählen",
            ResolveInitialDirectory(ArchiveRootDirectory));
        if (!string.IsNullOrWhiteSpace(selectedDirectory))
        {
            ArchiveRootDirectory = selectedDirectory;
        }
    }

    public void SelectFfprobePath()
    {
        var selectedPath = _dialogService.SelectExecutable(
            "ffprobe.exe auswählen",
            "ffprobe.exe|ffprobe.exe|Ausführbare Dateien (*.exe)|*.exe",
            ResolveInitialDirectory(FfprobePath));
        if (!string.IsNullOrWhiteSpace(selectedPath))
        {
            FfprobePath = selectedPath;
        }
    }

    public void SelectMkvToolNixDirectory()
    {
        var selectedDirectory = _dialogService.SelectFolder(
            "MKVToolNix-Ordner auswählen",
            ResolveInitialDirectory(MkvToolNixDirectoryPath));
        if (!string.IsNullOrWhiteSpace(selectedDirectory))
        {
            MkvToolNixDirectoryPath = selectedDirectory;
        }
    }

    public void SelectMediathekViewPath()
    {
        var selectedPath = _dialogService.SelectExecutable(
            "MediathekView auswählen",
            "MediathekView|MediathekView.exe;MediathekView_Portable.exe|Ausführbare Dateien (*.exe)|*.exe",
            ResolveInitialDirectory(MediathekViewPath));
        if (!string.IsNullOrWhiteSpace(selectedPath))
        {
            MediathekViewPath = selectedPath;
        }
    }

    public async Task TestEmbyConnectionAsync()
    {
        EnsureNotBusy();
        try
        {
            SetBusy(true, "Prüfe Emby-Verbindung...");
            var serverInfo = await _services.EmbySync.TestConnectionAsync(BuildEmbySettings());
            StatusText = $"Emby verbunden: {serverInfo.ServerName} ({serverInfo.Version})";
        }
        catch
        {
            StatusText = "Emby-Verbindung fehlgeschlagen";
            throw;
        }
        finally
        {
            SetBusy(false, StatusText);
        }
    }

    public async Task SaveAndCloseAsync(CancellationToken cancellationToken = default)
    {
        await SaveSettingsAndEnsureManagedToolsAsync(cancellationToken);
        CloseRequested?.Invoke(this, true);
    }

    public void Cancel()
    {
        if (_toolCheckCancellationSource is not null)
        {
            _toolCheckCancellationSource.Cancel();
            StatusText = "Abbruch der Ressourcenprüfung angefordert...";
            return;
        }

        if (_isBusy)
        {
            return;
        }

        CloseRequested?.Invoke(this, false);
    }

    public void SaveSettings()
    {
        EnsureSettingsAreValid();
        var normalizedArchiveRootDirectory = SeriesArchiveService.NormalizeArchiveRootDirectoryForSettings(ArchiveRootDirectory);
        _services.Settings.Update(settings =>
        {
            settings.Archive ??= new AppArchiveSettings();
            settings.Archive.DefaultSeriesArchiveRootPath = normalizedArchiveRootDirectory;

            settings.ToolPaths ??= new AppToolPathSettings();
            settings.ToolPaths.FfprobePath = FfprobePath;
            settings.ToolPaths.FfprobePathExplicitlySelected = !string.IsNullOrWhiteSpace(FfprobePath);
            settings.ToolPaths.MkvToolNixDirectoryPath = MkvToolNixDirectoryPath;
            settings.ToolPaths.MkvToolNixPathExplicitlySelected = !string.IsNullOrWhiteSpace(MkvToolNixDirectoryPath);
            settings.ToolPaths.MediathekViewPath = MediathekViewPath;
            // Runtime version/path/check timestamps belong to the installer, not this dialog snapshot.
            settings.ToolPaths.ManagedFfprobe.AutoManageEnabled = AutoManageFfprobe;
            settings.ToolPaths.ManagedMkvToolNix.AutoManageEnabled = AutoManageMkvToolNix;
            settings.ToolPaths.ManagedMediathekView.AutoManageEnabled = AutoManageMediathekView;

            settings.Metadata ??= new AppMetadataSettings();
            settings.Metadata.TvdbApiKey = TvdbApiKey;
            settings.Metadata.TvdbPin = TvdbPin;
            settings.Metadata.ImdbDataset.AutoManageEnabled = AutoManageImdbDataset;
            settings.Metadata.ImdbDataset.ManagementPreferenceConfigured = true;

            settings.Emby = BuildEmbySettings();
        });
        _services.Archive.ApplyArchiveRootDirectoryForCurrentSession(normalizedArchiveRootDirectory);

        ReloadManagedResourceState();
        RefreshDerivedState();
        StatusText = $"Einstellungen gespeichert: {SettingsFilePath}";
    }

    /// <summary>
    /// Speichert die Dialogwerte und startet danach direkt die automatische Ressourcenbereitstellung.
    /// </summary>
    /// <remarks>
    /// Dadurch ist nach dem Aktivieren von MKVToolNix, ffprobe, MediathekView oder IMDb-Offlineindex kein
    /// App-Neustart nötig. Der Dialog bleibt offen, damit Download-, Import- und Entpackstatus sichtbar bleiben.
    /// </remarks>
    public Task SaveSettingsAndEnsureManagedToolsAsync(CancellationToken cancellationToken = default)
        => RunResourceOperationAsync(imdbOnly: false, cancellationToken);

    /// <summary>
    /// Prüft IMDb sofort erneut, auch nach abgelehntem Startangebot oder bei deaktivierter Automatik.
    /// Der Dialog bleibt offen; noch nicht übernommene Einstellungen werden dabei nicht gespeichert.
    /// </summary>
    public Task UpdateImdbDatasetAsync(CancellationToken cancellationToken = default)
        => RunResourceOperationAsync(imdbOnly: true, cancellationToken);

    private async Task RunResourceOperationAsync(bool imdbOnly, CancellationToken cancellationToken)
    {
        EnsureNotBusy();
        cancellationToken.ThrowIfCancellationRequested();
        var settingsWereSaved = false;
        var progressGate = new object();
        var acceptProgress = true;
        void StopProgress()
        {
            // Progress<T> may dispatch on the thread pool when no UI context was
            // captured. Closing the gate also waits for an already accepted update
            // BEFORE writing terminal status; a reference check alone races here.
            lock (progressGate) acceptProgress = false;
        }
        using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _toolCheckCancellationSource = linkedCancellation;
        OnPropertyChanged(nameof(CanCancel));
        OnPropertyChanged(nameof(IsCheckingResources));

        try
        {
            SetBusy(true, imdbOnly ? "IMDb-Aktualisierung wird geprüft..." : "Einstellungen werden gespeichert...");
            ResourceProgress.Report(new ManagedToolStartupProgress(StatusText, null, null, true));
            if (!imdbOnly)
            {
                SaveSettings();
                settingsWereSaved = true;
                StatusText = "Ressourcen werden geprüft...";
            }

            var progress = new Progress<ManagedToolStartupProgress>(value =>
            {
                lock (progressGate)
                {
                    if (acceptProgress && ReferenceEquals(_toolCheckCancellationSource, linkedCancellation)
                        && !linkedCancellation.IsCancellationRequested)
                    {
                        UpdateManagedToolProgress(value);
                    }
                }
            });
            var toolWarnings = Array.Empty<string>();
            if (!imdbOnly)
            {
                var result = await _services.ManagedTools.EnsureManagedToolsAsync(progress, linkedCancellation.Token);
                toolWarnings = result.Warnings.ToArray();
            }
            linkedCancellation.Token.ThrowIfCancellationRequested();
            var imdbResult = await _services.ImdbDataset.EnsureCurrentAsync(
                progress,
                linkedCancellation.Token,
                forceCheck: imdbOnly);
            linkedCancellation.Token.ThrowIfCancellationRequested();

            StopProgress();
            var warnings = toolWarnings.Concat(imdbResult.Warnings).ToArray();
            if (warnings.Length > 0)
            {
                StatusText = imdbOnly ? "IMDb-Prüfung mit Warnungen abgeschlossen." : "Einstellungen gespeichert; Ressourcenprüfung mit Warnungen.";
                _dialogService.ShowWarning(imdbOnly ? "IMDb-Offlineindex" : "Ressourcenverwaltung", string.Join(Environment.NewLine + Environment.NewLine, warnings));
            }
            else
            {
                StatusText = imdbOnly ? "IMDb-Prüfung abgeschlossen." : "Einstellungen gespeichert; Ressourcen bereit.";
            }
        }
        catch (OperationCanceledException) when (linkedCancellation.IsCancellationRequested)
        {
            StopProgress();
            StatusText = imdbOnly ? "IMDb-Aktualisierung abgebrochen." : settingsWereSaved
                ? "Einstellungen gespeichert; Ressourcenprüfung abgebrochen."
                : "Einstellungen konnten nicht gespeichert werden.";
            throw;
        }
        catch
        {
            StopProgress();
            StatusText = imdbOnly ? "IMDb-Aktualisierung fehlgeschlagen." : settingsWereSaved
                ? "Einstellungen gespeichert; Ressourcenprüfung fehlgeschlagen."
                : "Einstellungen konnten nicht gespeichert werden.";
            throw;
        }
        finally
        {
            StopProgress();
            _toolCheckCancellationSource = null;
            try
            {
                if (settingsWereSaved || imdbOnly)
                {
                    ReloadManagedResourceState();
                    RefreshDerivedState();
                }
            }
            finally
            {
                SetBusy(false, StatusText);
                OnPropertyChanged(nameof(CanCancel));
                OnPropertyChanged(nameof(IsCheckingResources));
            }
        }
    }

    private void EnsureNotBusy()
    {
        if (_isBusy)
        {
            throw new InvalidOperationException("Es laeuft bereits eine Einstellungs- oder Ressourcenpruefung.");
        }
    }

    private void ReloadManagedResourceState()
    {
        var settings = _services.ToolPaths.Load();
        _managedMkvToolNixSettings = settings.ManagedMkvToolNix.Clone();
        _managedFfprobeSettings = settings.ManagedFfprobe.Clone();
        _managedMediathekViewSettings = settings.ManagedMediathekView.Clone();
        _imdbDatasetSettings = _services.EpisodeMetadata.LoadSettings().ImdbDataset.Clone();
    }

    private void RefreshDerivedState()
    {
        RefreshToolResolutionState();
        OnPropertyChanged(nameof(IsArchiveAvailable));
        OnPropertyChanged(nameof(ArchiveStatusText));
        OnPropertyChanged(nameof(ArchiveStatusTooltip));
        OnPropertyChanged(nameof(IsFfprobeAvailable));
        OnPropertyChanged(nameof(FfprobeStatusText));
        OnPropertyChanged(nameof(FfprobeStatusTooltip));
        OnPropertyChanged(nameof(IsMkvToolNixAvailable));
        OnPropertyChanged(nameof(MkvToolNixStatusText));
        OnPropertyChanged(nameof(MkvToolNixStatusTooltip));
        OnPropertyChanged(nameof(IsMediathekViewAvailable));
        OnPropertyChanged(nameof(MediathekViewStatusText));
        OnPropertyChanged(nameof(MediathekViewStatusTooltip));
        OnPropertyChanged(nameof(AutoManageMediathekView));
        OnPropertyChanged(nameof(AutoManageImdbDataset));
        OnPropertyChanged(nameof(ImdbDatasetStatusText));
        OnPropertyChanged(nameof(ImdbDatasetStatusTooltip));
        OnPropertyChanged(nameof(SettingsFilePath));
        RefreshValidationState(nameof(EmbyScanWaitTimeoutSecondsText));
    }

    private AppEmbySettings BuildEmbySettings()
    {
        EnsureSettingsAreValid();
        return new AppEmbySettings
        {
            ServerUrl = string.IsNullOrWhiteSpace(EmbyServerUrl) ? AppEmbySettings.DefaultServerUrl : EmbyServerUrl,
            ApiKey = EmbyApiKey,
            ServerArchiveRootPath = EmbyServerArchiveRootPath,
            SeriesLibraryId = EmbySeriesLibraryId,
            ScanWaitTimeoutSeconds = EmbyScanWaitTimeoutSeconds
        }.Clone();
    }

    public IEnumerable GetErrors(string? propertyName)
    {
        if (string.IsNullOrWhiteSpace(propertyName)
            || propertyName == nameof(EmbyScanWaitTimeoutSecondsText)
            || propertyName == nameof(EmbyScanWaitTimeoutSeconds))
        {
            if (EmbyScanWaitTimeoutValidationMessage is { } validationMessage)
            {
                yield return validationMessage;
            }
        }
    }

    private void EnsureSettingsAreValid()
    {
        if (EmbyScanWaitTimeoutValidationMessage is { } validationMessage)
        {
            throw new InvalidOperationException(validationMessage);
        }
    }

    private void RefreshValidationState(string propertyName)
    {
        OnPropertyChanged(nameof(EmbyScanWaitTimeoutValidationMessage));
        OnPropertyChanged(nameof(EmbyScanWaitTimeoutHelpText));
        OnPropertyChanged(nameof(HasErrors));
        OnPropertyChanged(nameof(CanSave));
        ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(propertyName));
    }

    private string? ValidateEmbyScanWaitTimeout()
    {
        if (!TryParseEmbyScanWaitTimeout(out var seconds))
        {
            return $"Bitte eine ganze Zahl zwischen {MinimumEmbyScanWaitTimeoutSeconds} und {MaximumEmbyScanWaitTimeoutSeconds} Sekunden eintragen.";
        }

        if (seconds < MinimumEmbyScanWaitTimeoutSeconds || seconds > MaximumEmbyScanWaitTimeoutSeconds)
        {
            return $"Erlaubt sind {MinimumEmbyScanWaitTimeoutSeconds} bis {MaximumEmbyScanWaitTimeoutSeconds} Sekunden.";
        }

        return null;
    }

    private bool TryParseEmbyScanWaitTimeout(out int seconds)
    {
        return int.TryParse(
            EmbyScanWaitTimeoutSecondsText.Trim(),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out seconds);
    }

    /// <summary>
    /// Baut einen flüchtigen Settings-Schnappschuss aus dem aktuellen Dialogzustand.
    /// </summary>
    /// <remarks>
    /// Die Settings-UI arbeitet bewusst mit noch nicht gespeicherten Werten. Für Status und Tooltips
    /// wird daher dieselbe Resolver-Logik wie im Produktivcode auf diesen flüchtigen Zustand angewendet.
    /// </remarks>
    private AppToolPathSettings BuildCurrentToolSettings()
    {
        return new AppToolPathSettings
        {
            FfprobePath = FfprobePath,
            FfprobePathExplicitlySelected = _ffprobePathExplicitlySelected,
            MkvToolNixDirectoryPath = MkvToolNixDirectoryPath,
            MkvToolNixPathExplicitlySelected = _mkvToolNixPathExplicitlySelected,
            MediathekViewPath = MediathekViewPath,
            ManagedFfprobe = _managedFfprobeSettings.Clone(),
            ManagedMkvToolNix = _managedMkvToolNixSettings.Clone(),
            ManagedMediathekView = _managedMediathekViewSettings.Clone()
        };
    }

    private void RefreshToolResolutionState()
    {
        var currentSettings = BuildCurrentToolSettings();
        var archive = ArchiveRootDirectory;
        _pathStatus.Request(() => new PathStatus(
            Directory.Exists(archive), File.Exists(PortableAppStorage.ImdbDatabaseFilePath),
            ManagedToolResolution.TryResolveFfprobe(currentSettings),
            ManagedToolResolution.TryResolveMkvToolNix(currentSettings),
            MediathekViewPathResolver.TryResolve(currentSettings)), status =>
        {
            _archiveAvailable = status.ArchiveAvailable;
            _imdbAvailable = status.ImdbAvailable;
            _resolvedFfprobePath = status.Ffprobe;
            _resolvedMkvToolNixPaths = status.MkvToolNix;
            _resolvedMediathekViewPath = status.MediathekView;
            NotifyPathStatusChanged();
        }, error => StatusText = $"Pfadstatus konnte nicht geprüft werden: {error.Message}");
    }

    private void NotifyPathStatusChanged()
    {
        foreach (var property in new[] { nameof(IsArchiveAvailable), nameof(ArchiveStatusText), nameof(ArchiveStatusTooltip),
            nameof(IsFfprobeAvailable), nameof(FfprobeStatusText), nameof(FfprobeStatusTooltip),
            nameof(IsMkvToolNixAvailable), nameof(MkvToolNixStatusText), nameof(MkvToolNixStatusTooltip),
            nameof(IsMediathekViewAvailable), nameof(MediathekViewStatusText), nameof(MediathekViewStatusTooltip),
            nameof(ImdbDatasetStatusText), nameof(ImdbDatasetStatusTooltip) }) OnPropertyChanged(property);
    }

    private sealed record PathStatus(bool ArchiveAvailable, bool ImdbAvailable, ResolvedToolPath? Ffprobe,
        ResolvedMkvToolNixPaths? MkvToolNix, ResolvedToolPath? MediathekView);

    public void Dispose() => _pathStatus.Dispose();

    private string BuildFfprobeTooltip()
    {
        if (_resolvedFfprobePath is not null)
        {
            return _resolvedFfprobePath.Source switch
            {
                ToolPathResolutionSource.ManagedSettings or ToolPathResolutionSource.PortableToolsFallback
                    => BuildManagedToolTooltip("ffprobe", _managedFfprobeSettings, _resolvedFfprobePath.Path, AutoManageFfprobe),
                ToolPathResolutionSource.ManualOverride
                    => BuildOverrideTooltip("Manueller Override aktiv", _resolvedFfprobePath.Path, AutoManageFfprobe),
                ToolPathResolutionSource.SystemPath
                    => BuildExternalSourceTooltip("ffprobe wird aus dem Windows-PATH verwendet", _resolvedFfprobePath.Path, AutoManageFfprobe),
                ToolPathResolutionSource.DownloadsFallback
                    => BuildExternalSourceTooltip("ffprobe wurde aus einem Download-Ordner erkannt", _resolvedFfprobePath.Path, AutoManageFfprobe),
                _ => BuildExternalSourceTooltip("ffprobe wurde erkannt", _resolvedFfprobePath.Path, AutoManageFfprobe)
            };
        }

        if (AutoManageFfprobe)
        {
            return BuildManagedPendingTooltip("ffprobe", _managedFfprobeSettings, FfprobePath);
        }

        return string.IsNullOrWhiteSpace(FfprobePath)
            ? "Optional. Bleibt Auto-Verwaltung deaktiviert und das Feld leer, nutzt die App nur noch Windows-PATH oder Fallback-Suchen."
            : $"Der manuelle ffprobe-Override ist aktuell nicht verwendbar:{Environment.NewLine}{FfprobePath}";
    }

    private string BuildMkvToolNixTooltip()
    {
        if (_resolvedMkvToolNixPaths is not null)
        {
            var installationPath = Path.GetDirectoryName(_resolvedMkvToolNixPaths.MkvMergePath) ?? _resolvedMkvToolNixPaths.MkvMergePath;
            var detail = $"{installationPath}{Environment.NewLine}{Environment.NewLine}mkvmerge.exe:{Environment.NewLine}{_resolvedMkvToolNixPaths.MkvMergePath}{Environment.NewLine}{Environment.NewLine}mkvpropedit.exe:{Environment.NewLine}{_resolvedMkvToolNixPaths.MkvPropEditPath}";

            return _resolvedMkvToolNixPaths.Source switch
            {
                ToolPathResolutionSource.ManagedSettings or ToolPathResolutionSource.PortableToolsFallback
                    => BuildManagedToolTooltip("MKVToolNix", _managedMkvToolNixSettings, detail, AutoManageMkvToolNix),
                ToolPathResolutionSource.ManualOverride
                    => BuildOverrideTooltip("Manueller Override aktiv", detail, AutoManageMkvToolNix),
                ToolPathResolutionSource.DownloadsFallback
                    => BuildExternalSourceTooltip("MKVToolNix wurde aus einem Download-Ordner erkannt", detail, AutoManageMkvToolNix),
                _ => BuildExternalSourceTooltip("MKVToolNix wurde erkannt", detail, AutoManageMkvToolNix)
            };
        }

        if (AutoManageMkvToolNix)
        {
            return BuildManagedPendingTooltip("MKVToolNix", _managedMkvToolNixSettings, MkvToolNixDirectoryPath);
        }

        return string.IsNullOrWhiteSpace(MkvToolNixDirectoryPath)
            ? "Auto-Verwaltung deaktiviert. Optional kann hier ein manueller Override gesetzt werden."
            : $"Aus dem manuellen Override fehlen mkvmerge.exe und/oder mkvpropedit.exe:{Environment.NewLine}{MkvToolNixDirectoryPath}";
    }

    private string BuildMediathekViewTooltip()
    {
        if (_resolvedMediathekViewPath is not null)
        {
            return _resolvedMediathekViewPath.Source switch
            {
                ToolPathResolutionSource.ManagedSettings or ToolPathResolutionSource.PortableToolsFallback
                    => BuildManagedToolTooltip("MediathekView", _managedMediathekViewSettings, _resolvedMediathekViewPath.Path, AutoManageMediathekView),
                ToolPathResolutionSource.ManualOverride
                    => BuildOverrideTooltip("Manueller MediathekView-Pfad", _resolvedMediathekViewPath.Path, AutoManageMediathekView),
                ToolPathResolutionSource.SystemPath
                    => BuildExternalSourceTooltip("MediathekView wurde im Windows-PATH gefunden", _resolvedMediathekViewPath.Path, AutoManageMediathekView),
                ToolPathResolutionSource.InstalledApplication
                    => BuildExternalSourceTooltip("Installierte MediathekView-Version gefunden", _resolvedMediathekViewPath.Path, AutoManageMediathekView),
                ToolPathResolutionSource.DownloadsFallback
                    => BuildExternalSourceTooltip("Portable MediathekView-Version im Downloadordner gefunden", _resolvedMediathekViewPath.Path, AutoManageMediathekView),
                _ => BuildExternalSourceTooltip("MediathekView wurde gefunden", _resolvedMediathekViewPath.Path, AutoManageMediathekView)
            };
        }

        if (AutoManageMediathekView)
        {
            return BuildManagedPendingTooltip("MediathekView", _managedMediathekViewSettings, MediathekViewPath);
        }

        return string.IsNullOrWhiteSpace(MediathekViewPath)
            ? "Optional. Die App sucht zusätzlich nach installierten Versionen, PATH-Einträgen und portablen MediathekView-Ordnern im Downloadverzeichnis. Automatischer Download kann hier bei Bedarf aktiviert werden."
            : $"Der manuelle MediathekView-Pfad ist aktuell nicht verwendbar:{Environment.NewLine}{MediathekViewPath}";
    }

    private static string BuildManagedToolTooltip(
        string toolName,
        ManagedToolSettings settings,
        string installedPath,
        bool autoManageEnabled)
    {
        var lines = new List<string>
        {
            string.IsNullOrWhiteSpace(settings.InstalledVersion)
                ? $"Verwaltetes {toolName}:{Environment.NewLine}{installedPath}"
                : $"Verwaltetes {toolName} ({settings.InstalledVersion}):{Environment.NewLine}{installedPath}"
        };

        lines.Add(string.Empty);
        lines.Add(autoManageEnabled
            ? "Automatische Updates sind aktiv."
            : "Automatische Updates sind deaktiviert; die vorhandene verwaltete Installation bleibt nutzbar.");

        if (settings.LastCheckedUtc is not null)
        {
            lines.Add(string.Empty);
            lines.Add($"Zuletzt erfolgreich geprüft:{Environment.NewLine}{settings.LastCheckedUtc.Value.ToLocalTime():dd.MM.yyyy HH:mm:ss}");
        }

        if (settings.LastFailedCheckUtc is not null)
        {
            lines.Add(string.Empty);
            lines.Add($"Zuletzt fehlgeschlagen:{Environment.NewLine}{settings.LastFailedCheckUtc.Value.ToLocalTime():dd.MM.yyyy HH:mm:ss}");
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string BuildOverrideTooltip(string headline, string path, bool autoManageEnabled)
    {
        var lines = new List<string>
        {
            $"{headline}:{Environment.NewLine}{path}"
        };

        if (autoManageEnabled)
        {
            lines.Add(string.Empty);
            lines.Add("Die automatische Verwaltung bleibt gespeichert, wird aber durch den Override derzeit übersteuert.");
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string BuildExternalSourceTooltip(string headline, string path, bool autoManageEnabled)
    {
        var lines = new List<string>
        {
            $"{headline}:{Environment.NewLine}{path}"
        };

        if (autoManageEnabled)
        {
            lines.Add(string.Empty);
            lines.Add("Diese externe Quelle bleibt ein Fallback. Die automatische Verwaltung kann eine portable Version herunterladen und bevorzugen.");
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string BuildManagedPendingTooltip(string toolName, ManagedToolSettings settings, string manualOverridePath)
    {
        var lines = new List<string>
        {
            $"{toolName} wird nach dem Speichern sowie beim Start automatisch heruntergeladen und aktualisiert."
        };

        if (!string.IsNullOrWhiteSpace(settings.InstalledPath))
        {
            lines.Add(string.Empty);
            lines.Add(string.IsNullOrWhiteSpace(settings.InstalledVersion)
                ? $"Zuletzt bekannte verwaltete Installation:{Environment.NewLine}{settings.InstalledPath}"
                : $"Zuletzt bekannte verwaltete Installation ({settings.InstalledVersion}):{Environment.NewLine}{settings.InstalledPath}");
        }

        if (settings.LastCheckedUtc is not null)
        {
            lines.Add(string.Empty);
            lines.Add($"Zuletzt erfolgreich geprüft:{Environment.NewLine}{settings.LastCheckedUtc.Value.ToLocalTime():dd.MM.yyyy HH:mm:ss}");
        }

        if (settings.LastFailedCheckUtc is not null)
        {
            lines.Add(string.Empty);
            lines.Add($"Zuletzt fehlgeschlagen:{Environment.NewLine}{settings.LastFailedCheckUtc.Value.ToLocalTime():dd.MM.yyyy HH:mm:ss}");
        }

        if (!string.IsNullOrWhiteSpace(manualOverridePath))
        {
            lines.Add(string.Empty);
            lines.Add($"Optionaler manueller Override:{Environment.NewLine}{manualOverridePath}");
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string ResolveInitialDirectory(string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            if (Directory.Exists(configuredPath))
            {
                return configuredPath;
            }

            var parent = Path.GetDirectoryName(configuredPath);
            if (!string.IsNullOrWhiteSpace(parent) && Directory.Exists(parent))
            {
                return parent;
            }
        }

        return PreferredDownloadDirectoryHelper.TryGetDownloadsDirectory()
               ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    }

    private void SetBusy(bool isBusy, string statusText)
    {
        if (_isBusy == isBusy && StatusText == statusText)
        {
            return;
        }

        _isBusy = isBusy;
        StatusText = statusText;
        OnPropertyChanged(nameof(IsInteractive));
        OnPropertyChanged(nameof(CanCancel));
        OnPropertyChanged(nameof(CanSave));
    }

    private void UpdateManagedToolProgress(ManagedToolStartupProgress progress)
    {
        ResourceProgress.Report(progress);
        StatusText = string.IsNullOrWhiteSpace(progress.DetailText)
            ? progress.StatusText
            : $"{progress.StatusText} {progress.DetailText}";
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

}
