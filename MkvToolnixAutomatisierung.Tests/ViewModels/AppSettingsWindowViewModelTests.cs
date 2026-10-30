using System.IO;
using System.Net.Http;
using System.Windows;
using MkvToolnixAutomatisierung.Services;
using MkvToolnixAutomatisierung.Services.Emby;
using MkvToolnixAutomatisierung.Services.Metadata;
using MkvToolnixAutomatisierung.Tests.TestInfrastructure;
using MkvToolnixAutomatisierung.ViewModels;
using Xunit;

namespace MkvToolnixAutomatisierung.Tests.ViewModels;

[Collection("PortableStorage")]
public sealed class AppSettingsWindowViewModelTests : IDisposable
{
    private readonly PortableStorageFixture _storageFixture;
    private readonly string _tempDirectory;

    public AppSettingsWindowViewModelTests(PortableStorageFixture storageFixture)
    {
        _storageFixture = storageFixture;
        _storageFixture.Reset();
        _tempDirectory = Path.Combine(Path.GetTempPath(), "mkv-auto-app-settings-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    [Fact]
    public async Task SaveSettings_PersistsAllManagedSettings()
    {
        var archiveRoot = CreateDirectory("archive");
        var mkvToolNixDirectory = CreateDirectory("mkvtoolnix");
        _ = CreateFile(Path.Combine("mkvtoolnix", "mkvmerge.exe"));
        _ = CreateFile(Path.Combine("mkvtoolnix", "mkvpropedit.exe"));
        var ffprobePath = CreateFile(Path.Combine("ffmpeg", "ffprobe.exe"));
        var mediathekViewPath = CreateFile(Path.Combine("mediathekview", "MediathekView.exe"));
        var settingsStore = new AppSettingsStore();
        settingsStore.Save(new CombinedAppSettings
        {
            ToolPaths = new AppToolPathSettings
            {
                ManagedMkvToolNix = new ManagedToolSettings
                {
                    AutoManageEnabled = true,
                    InstalledPath = @"C:\managed\mkvtoolnix",
                    InstalledVersion = "98.0"
                },
                ManagedFfprobe = new ManagedToolSettings
                {
                    AutoManageEnabled = true,
                    InstalledPath = @"C:\managed\ffprobe.exe",
                    InstalledVersion = "2026-04-18T13-04-00Z"
                },
                ManagedMediathekView = new ManagedToolSettings
                {
                    AutoManageEnabled = true,
                    InstalledPath = @"C:\managed\MediathekView_Portable.exe",
                    InstalledVersion = "14.5.0"
                }
            },
            Metadata = new AppMetadataSettings
            {
                ImdbDataset = new ImdbDatasetSettings
                {
                    AutoManageEnabled = false,
                    InstalledVersion = "imdb-revision"
                }
            }
        });
        var viewModel = CreateViewModel(settingsStore: settingsStore);

        viewModel.ArchiveRootDirectory = $"  {archiveRoot}  ";
        viewModel.MkvToolNixDirectoryPath = $"  {mkvToolNixDirectory}  ";
        viewModel.FfprobePath = $"  {ffprobePath}  ";
        viewModel.MediathekViewPath = $"  {mediathekViewPath}  ";
        viewModel.AutoManageMkvToolNix = false;
        viewModel.AutoManageFfprobe = false;
        viewModel.AutoManageMediathekView = false;
        viewModel.AutoManageImdbDataset = true;
        viewModel.TvdbApiKey = "  tvdb-key  ";
        viewModel.TvdbPin = "  1234  ";
        viewModel.EmbyServerUrl = "  http://emby-test:8096  ";
        viewModel.EmbyApiKey = "  emby-key  ";
        viewModel.EmbyScanWaitTimeoutSeconds = 300;

        viewModel.SaveSettings();

        var savedSettings = new AppSettingsStore().Load();
        Assert.Equal(archiveRoot, savedSettings.Archive?.DefaultSeriesArchiveRootPath);
        Assert.Equal(mkvToolNixDirectory, savedSettings.ToolPaths?.MkvToolNixDirectoryPath);
        Assert.Equal(ffprobePath, savedSettings.ToolPaths?.FfprobePath);
        Assert.Equal(mediathekViewPath, savedSettings.ToolPaths?.MediathekViewPath);
        Assert.False(savedSettings.ToolPaths?.ManagedMkvToolNix.AutoManageEnabled);
        Assert.False(savedSettings.ToolPaths?.ManagedFfprobe.AutoManageEnabled);
        Assert.False(savedSettings.ToolPaths?.ManagedMediathekView.AutoManageEnabled);
        Assert.True(savedSettings.Metadata?.ImdbDataset.AutoManageEnabled);
        Assert.True(savedSettings.Metadata?.ImdbDataset.ManagementPreferenceConfigured);
        Assert.Equal("imdb-revision", savedSettings.Metadata?.ImdbDataset.InstalledVersion);
        Assert.Equal(@"C:\managed\mkvtoolnix", savedSettings.ToolPaths?.ManagedMkvToolNix.InstalledPath);
        Assert.Equal("98.0", savedSettings.ToolPaths?.ManagedMkvToolNix.InstalledVersion);
        Assert.Equal(@"C:\managed\ffprobe.exe", savedSettings.ToolPaths?.ManagedFfprobe.InstalledPath);
        Assert.Equal("2026-04-18T13-04-00Z", savedSettings.ToolPaths?.ManagedFfprobe.InstalledVersion);
        Assert.Equal(@"C:\managed\MediathekView_Portable.exe", savedSettings.ToolPaths?.ManagedMediathekView.InstalledPath);
        Assert.Equal("14.5.0", savedSettings.ToolPaths?.ManagedMediathekView.InstalledVersion);
        Assert.Equal("tvdb-key", savedSettings.Metadata?.TvdbApiKey);
        Assert.Equal("1234", savedSettings.Metadata?.TvdbPin);
        Assert.Equal("http://emby-test:8096", savedSettings.Emby?.ServerUrl);
        Assert.Equal("emby-key", savedSettings.Emby?.ApiKey);
        Assert.Equal(300, savedSettings.Emby?.ScanWaitTimeoutSeconds);
        await viewModel.PendingStatusCheck;
        Assert.True(viewModel.IsArchiveAvailable);
        await viewModel.PendingStatusCheck;
        Assert.True(viewModel.IsFfprobeAvailable);
        await viewModel.PendingStatusCheck;
        Assert.True(viewModel.IsMkvToolNixAvailable);
        await viewModel.PendingStatusCheck;
        Assert.True(viewModel.IsMediathekViewAvailable);
        Assert.Contains("Einstellungen gespeichert", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("4")]
    [InlineData("601")]
    public void SaveSettings_ShowsValidationAndBlocksSave_WhenEmbyTimeoutIsInvalid(string invalidValue)
    {
        var settingsStore = new AppSettingsStore();
        var viewModel = CreateViewModel(settingsStore: settingsStore);

        viewModel.EmbyScanWaitTimeoutSecondsText = invalidValue;

        Assert.True(viewModel.HasErrors);
        Assert.False(viewModel.CanSave);
        Assert.NotNull(viewModel.EmbyScanWaitTimeoutValidationMessage);
        Assert.Contains("Sekunden", viewModel.EmbyScanWaitTimeoutHelpText, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => viewModel.SaveSettings());
    }

    [Fact]
    public async Task TestEmbyConnectionAsync_UpdatesStatusTextFromServerInfo()
    {
        var viewModel = CreateViewModel(new StubEmbyClient(new EmbyServerInfo("Test-Emby", "4.9.0", "emby-1")));
        viewModel.EmbyApiKey = "emby-key";

        await viewModel.TestEmbyConnectionAsync();

        Assert.True(viewModel.IsInteractive);
        Assert.Contains("Test-Emby", viewModel.StatusText, StringComparison.Ordinal);
        Assert.Contains("4.9.0", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TestEmbyConnectionAsync_ResetsBusyStateAndFailureStatusOnError()
    {
        var viewModel = CreateViewModel(new ThrowingEmbyClient());
        viewModel.EmbyApiKey = "emby-key";

        await Assert.ThrowsAsync<InvalidOperationException>(() => viewModel.TestEmbyConnectionAsync());

        Assert.True(viewModel.IsInteractive);
        Assert.Equal("Emby-Verbindung fehlgeschlagen", viewModel.StatusText);
    }

    [Fact]
    public async Task SaveAndCloseAsync_SavesSettingsAndEnsuresManagedTools()
    {
        var installer = new RecordingManagedToolInstaller();
        var settingsStore = new AppSettingsStore();
        var viewModel = CreateViewModel(settingsStore: settingsStore, managedToolInstaller: installer);
        var closedWithAcceptedResult = false;
        viewModel.CloseRequested += (_, accepted) => closedWithAcceptedResult = accepted;

        viewModel.AutoManageMkvToolNix = true;
        await viewModel.SaveAndCloseAsync();

        Assert.Equal(1, installer.CallCount);
        Assert.True(closedWithAcceptedResult);
        Assert.True(viewModel.IsInteractive);
        Assert.True(settingsStore.Load().ToolPaths?.ManagedMkvToolNix.AutoManageEnabled);
        Assert.Contains("Ressourcen bereit", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancel_DuringManagedToolCheck_AbortsAndKeepsDialogOpen()
    {
        var installer = new CancellableManagedToolInstaller();
        var settingsStore = new AppSettingsStore();
        var viewModel = CreateViewModel(settingsStore: settingsStore, managedToolInstaller: installer);
        var closeRequested = false;
        viewModel.CloseRequested += (_, _) => closeRequested = true;

        viewModel.AutoManageMkvToolNix = true;
        var saveTask = viewModel.SaveAndCloseAsync();
        await installer.Started.Task;

        Assert.False(viewModel.IsInteractive);
        Assert.True(viewModel.CanCancel);
        viewModel.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => saveTask);
        Assert.True(viewModel.IsInteractive);
        Assert.False(closeRequested);
        Assert.Contains("Ressourcenprüfung abgebrochen", viewModel.StatusText, StringComparison.Ordinal);
        Assert.True(settingsStore.Load().ToolPaths?.ManagedMkvToolNix.AutoManageEnabled);
    }

    [Fact]
    public async Task ToolStatus_ShowsManagedInstallationEvenWhenAutoManageIsDisabled()
    {
        var mkvToolNixDirectory = CreateDirectory("managed-mkvtoolnix");
        _ = CreateFile(Path.Combine("managed-mkvtoolnix", "mkvmerge.exe"));
        _ = CreateFile(Path.Combine("managed-mkvtoolnix", "mkvpropedit.exe"));
        var ffprobePath = CreateFile(Path.Combine("managed-ffprobe", "ffprobe.exe"));
        var settingsStore = new AppSettingsStore();
        settingsStore.Save(new CombinedAppSettings
        {
            ToolPaths = new AppToolPathSettings
            {
                ManagedMkvToolNix = new ManagedToolSettings
                {
                    AutoManageEnabled = false,
                    InstalledPath = mkvToolNixDirectory,
                    InstalledVersion = "98.0"
                },
                ManagedFfprobe = new ManagedToolSettings
                {
                    AutoManageEnabled = false,
                    InstalledPath = ffprobePath,
                    InstalledVersion = "2026-04-18T13-04-00Z"
                }
            }
        });

        var viewModel = CreateViewModel(settingsStore: settingsStore);

        await viewModel.PendingStatusCheck;
        Assert.True(viewModel.IsMkvToolNixAvailable);
        await viewModel.PendingStatusCheck;
        Assert.True(viewModel.IsFfprobeAvailable);
        await viewModel.PendingStatusCheck;
        Assert.Equal("MKVToolNix bereit (verwaltet)", viewModel.MkvToolNixStatusText);
        await viewModel.PendingStatusCheck;
        Assert.Equal("ffprobe bereit (verwaltet)", viewModel.FfprobeStatusText);
        Assert.Contains("Automatische Updates sind deaktiviert", viewModel.MkvToolNixStatusTooltip, StringComparison.Ordinal);
        Assert.Contains("Automatische Updates sind deaktiviert", viewModel.FfprobeStatusTooltip, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToolStatus_ShowsSystemPathFallbackForFfprobe()
    {
        var pathDirectory = CreateDirectory("path-tools");
        var ffprobePath = CreateFile(Path.Combine("path-tools", "ffprobe.exe"));
        var originalPath = Environment.GetEnvironmentVariable("PATH");

        try
        {
            Environment.SetEnvironmentVariable("PATH", $"{pathDirectory}{Path.PathSeparator}{originalPath}");
            var viewModel = CreateViewModel();

            await viewModel.PendingStatusCheck;
            Assert.True(viewModel.IsFfprobeAvailable);
            await viewModel.PendingStatusCheck;
            Assert.Equal("ffprobe bereit (PATH)", viewModel.FfprobeStatusText);
            Assert.Contains(ffprobePath, viewModel.FfprobeStatusTooltip, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", originalPath);
        }
    }

    [Fact]
    public async Task ToolStatus_ShowsDownloadsFallbackForMkvToolNix()
    {
        var userProfileDirectory = CreateDirectory("sandbox-profile");
        var downloadsDirectory = Path.Combine(userProfileDirectory, "Downloads");
        var fallbackRoot = Path.Combine(downloadsDirectory, $"mkvtoolnix-64-bit-999.0-codex-{Guid.NewGuid():N}");
        var toolDirectory = Path.Combine(fallbackRoot, "mkvtoolnix");
        var originalUserProfile = Environment.GetEnvironmentVariable("USERPROFILE");
        var originalHome = Environment.GetEnvironmentVariable("HOME");

        try
        {
            Environment.SetEnvironmentVariable("USERPROFILE", userProfileDirectory);
            Environment.SetEnvironmentVariable("HOME", userProfileDirectory);
            Directory.CreateDirectory(toolDirectory);
            var mkvMergePath = Path.Combine(toolDirectory, "mkvmerge.exe");
            var mkvPropEditPath = Path.Combine(toolDirectory, "mkvpropedit.exe");
            File.WriteAllText(mkvMergePath, "tool");
            File.WriteAllText(mkvPropEditPath, "tool");
            Directory.SetLastWriteTimeUtc(fallbackRoot, DateTime.UtcNow.AddMinutes(5));

            var viewModel = CreateViewModel();

            await viewModel.PendingStatusCheck;
            Assert.True(viewModel.IsMkvToolNixAvailable);
            await viewModel.PendingStatusCheck;
            Assert.Equal("MKVToolNix bereit (Fallback)", viewModel.MkvToolNixStatusText);
            Assert.Contains(mkvMergePath, viewModel.MkvToolNixStatusTooltip, StringComparison.Ordinal);
            Assert.Contains(mkvPropEditPath, viewModel.MkvToolNixStatusTooltip, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable("USERPROFILE", originalUserProfile);
            Environment.SetEnvironmentVariable("HOME", originalHome);
            if (Directory.Exists(fallbackRoot))
            {
                Directory.Delete(fallbackRoot, recursive: true);
            }
        }
    }

    [Fact]
    public async Task ToolStatus_ShowsPortableDownloadsFallbackForMediathekView()
    {
        var userProfileDirectory = CreateDirectory("sandbox-profile-mediathekview");
        var downloadsDirectory = Path.Combine(userProfileDirectory, "Downloads");
        var portableDirectory = Path.Combine(downloadsDirectory, "MediathekView");
        var originalUserProfile = Environment.GetEnvironmentVariable("USERPROFILE");
        var originalHome = Environment.GetEnvironmentVariable("HOME");

        try
        {
            Environment.SetEnvironmentVariable("USERPROFILE", userProfileDirectory);
            Environment.SetEnvironmentVariable("HOME", userProfileDirectory);
            Directory.CreateDirectory(portableDirectory);
            var mediathekViewPath = Path.Combine(portableDirectory, "MediathekView_Portable.exe");
            File.WriteAllText(mediathekViewPath, "tool");

            var viewModel = CreateViewModel();

            await viewModel.PendingStatusCheck;
            Assert.True(viewModel.IsMediathekViewAvailable);
            await viewModel.PendingStatusCheck;
            Assert.Equal("MediathekView bereit (portable)", viewModel.MediathekViewStatusText);
            Assert.Contains(mediathekViewPath, viewModel.MediathekViewStatusTooltip, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable("USERPROFILE", originalUserProfile);
            Environment.SetEnvironmentVariable("HOME", originalHome);
        }
    }

    [Fact]
    public async Task ToolStatus_PrefersManualOverrideEvenWhenAutoManageRemainsEnabled()
    {
        var manualMkvToolNixDirectory = CreateDirectory("manual-mkvtoolnix");
        _ = CreateFile(Path.Combine("manual-mkvtoolnix", "mkvmerge.exe"));
        _ = CreateFile(Path.Combine("manual-mkvtoolnix", "mkvpropedit.exe"));
        var managedMkvToolNixDirectory = CreateDirectory("managed-mkvtoolnix");
        _ = CreateFile(Path.Combine("managed-mkvtoolnix", "mkvmerge.exe"));
        _ = CreateFile(Path.Combine("managed-mkvtoolnix", "mkvpropedit.exe"));
        var settingsStore = new AppSettingsStore();
        settingsStore.Save(new CombinedAppSettings
        {
            ToolPaths = new AppToolPathSettings
            {
                MkvToolNixDirectoryPath = manualMkvToolNixDirectory,
                ManagedMkvToolNix = new ManagedToolSettings
                {
                    AutoManageEnabled = true,
                    InstalledPath = managedMkvToolNixDirectory,
                    InstalledVersion = "98.0"
                }
            }
        });

        var viewModel = CreateViewModel(settingsStore: settingsStore);

        await viewModel.PendingStatusCheck;
        Assert.True(viewModel.IsMkvToolNixAvailable);
        await viewModel.PendingStatusCheck;
        Assert.Equal("MKVToolNix bereit (Override)", viewModel.MkvToolNixStatusText);
        Assert.Contains("übersteuert", viewModel.MkvToolNixStatusTooltip, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToolStatus_TreatsLegacyDownloadOverrideAsFallbackWhenAutoManageIsEnabled()
    {
        var userProfileDirectory = CreateDirectory("sandbox-profile");
        var downloadsDirectory = Path.Combine(userProfileDirectory, "Downloads");
        var legacyMkvRoot = Path.Combine(downloadsDirectory, "mkvtoolnix-64-bit-999.0-legacy");
        var legacyMkvToolDirectory = Path.Combine(legacyMkvRoot, "mkvtoolnix");
        Directory.CreateDirectory(legacyMkvToolDirectory);
        var legacyFfprobeDirectory = Path.Combine(downloadsDirectory, "ffmpeg", "bin");
        Directory.CreateDirectory(legacyFfprobeDirectory);
        var originalUserProfile = Environment.GetEnvironmentVariable("USERPROFILE");
        var originalHome = Environment.GetEnvironmentVariable("HOME");

        try
        {
            Environment.SetEnvironmentVariable("USERPROFILE", userProfileDirectory);
            Environment.SetEnvironmentVariable("HOME", userProfileDirectory);

            var mkvMergePath = Path.Combine(legacyMkvToolDirectory, "mkvmerge.exe");
            var mkvPropEditPath = Path.Combine(legacyMkvToolDirectory, "mkvpropedit.exe");
            var ffprobePath = Path.Combine(legacyFfprobeDirectory, "ffprobe.exe");
            File.WriteAllText(mkvMergePath, "tool");
            File.WriteAllText(mkvPropEditPath, "tool");
            File.WriteAllText(ffprobePath, "tool");

            var settingsStore = new AppSettingsStore();
            settingsStore.Save(new CombinedAppSettings
            {
                ToolPaths = new AppToolPathSettings
                {
                    MkvToolNixDirectoryPath = legacyMkvToolDirectory,
                    FfprobePath = ffprobePath,
                    ManagedMkvToolNix = new ManagedToolSettings
                    {
                        AutoManageEnabled = true
                    },
                    ManagedFfprobe = new ManagedToolSettings
                    {
                        AutoManageEnabled = true
                    }
                }
            });

            var viewModel = CreateViewModel(settingsStore: settingsStore);

            await viewModel.PendingStatusCheck;
            Assert.Equal("MKVToolNix bereit (Fallback)", viewModel.MkvToolNixStatusText);
            await viewModel.PendingStatusCheck;
            Assert.Equal("ffprobe bereit (Fallback)", viewModel.FfprobeStatusText);
            Assert.DoesNotContain("übersteuert", viewModel.MkvToolNixStatusTooltip, StringComparison.Ordinal);
            Assert.DoesNotContain("übersteuert", viewModel.FfprobeStatusTooltip, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable("USERPROFILE", originalUserProfile);
            Environment.SetEnvironmentVariable("HOME", originalHome);
        }
    }

    [Fact]
    public async Task SaveSettings_PreservesRuntimeStateUpdatedAfterOpeningDialog()
    {
        var store = new AppSettingsStore();
        var viewModel = CreateViewModel(settingsStore: store);
        var installedPath = CreateFile("updated/ffprobe.exe");
        var checkedAt = DateTimeOffset.UtcNow;
        store.Update(settings =>
        {
            settings.ToolPaths!.ManagedFfprobe.InstalledPath = installedPath;
            settings.ToolPaths.ManagedFfprobe.InstalledVersion = "new-version";
            settings.ToolPaths.ManagedFfprobe.LastCheckedUtc = checkedAt;
            settings.Metadata!.ImdbDataset.LastUpdatedUtc = checkedAt;
        });

        viewModel.AutoManageFfprobe = false;
        viewModel.SaveSettings();

        var saved = store.Load();
        Assert.Equal(installedPath, saved.ToolPaths!.ManagedFfprobe.InstalledPath);
        Assert.Equal("new-version", saved.ToolPaths.ManagedFfprobe.InstalledVersion);
        Assert.Equal(checkedAt, saved.ToolPaths.ManagedFfprobe.LastCheckedUtc);
        Assert.Equal(checkedAt, saved.Metadata!.ImdbDataset.LastUpdatedUtc);
        Assert.False(saved.ToolPaths.ManagedFfprobe.AutoManageEnabled);
        await viewModel.PendingStatusCheck;
        Assert.Contains("new-version", viewModel.FfprobeStatusTooltip, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveSettingsAndEnsureManagedToolsAsync_DoesNotSaveWhenAlreadyCancelled()
    {
        var store = new AppSettingsStore();
        var installer = new RecordingManagedToolInstaller();
        var viewModel = CreateViewModel(settingsStore: store, managedToolInstaller: installer);
        var originalPath = store.Load().ToolPaths!.FfprobePath;
        viewModel.FfprobePath = CreateFile("cancelled/ffprobe.exe");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            viewModel.SaveSettingsAndEnsureManagedToolsAsync(cancellation.Token));

        Assert.Equal(originalPath, store.Load().ToolPaths!.FfprobePath);
        Assert.Equal(0, installer.CallCount);
        Assert.True(viewModel.IsInteractive);
    }

    [Fact]
    public async Task SaveSettingsAndEnsureManagedToolsAsync_RejectsConcurrentOperations()
    {
        var installer = new CancellableManagedToolInstaller();
        var viewModel = CreateViewModel(managedToolInstaller: installer);
        var first = viewModel.SaveSettingsAndEnsureManagedToolsAsync();
        await installer.Started.Task;
        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => viewModel.SaveSettingsAndEnsureManagedToolsAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => viewModel.TestEmbyConnectionAsync());
            Assert.False(viewModel.IsInteractive);
        }
        finally
        {
            viewModel.Cancel();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.True(viewModel.IsInteractive);
    }

    [Fact]
    public async Task SaveSettingsAndEnsureManagedToolsAsync_QueuedProgressCannotOverwriteCompletion()
    {
        await WpfTestHost.RunAsync(async () =>
        {
            var viewModel = CreateViewModel(managedToolInstaller: new RecordingManagedToolInstaller());

            await viewModel.SaveSettingsAndEnsureManagedToolsAsync();
            var completedStatus = viewModel.StatusText;
            await WpfTestHost.WaitForIdleAsync();

            Assert.Equal("Einstellungen gespeichert; Ressourcen bereit.", completedStatus);
            Assert.Equal(completedStatus, viewModel.StatusText);
        });
    }

    [Fact]
    public async Task UpdateImdbDatasetAsync_OnlyChecksImdbAndPreservesUnsavedDialogValues()
    {
        await WpfTestHost.RunAsync(async () =>
        {
            var store = new AppSettingsStore();
            var handler = new ImdbCheckHttpHandler();
            using var client = new HttpClient(handler);
            var installer = new RecordingManagedToolInstaller();
            var manager = new ImdbDatasetManager(new AppMetadataStore(store), client, new ImdbDatasetIndexBuilder(),
                new DecliningImdbDatasetConsent(), _tempDirectory, Path.Combine(_tempDirectory, "manual.sqlite"));
            using var viewModel = CreateViewModel(settingsStore: store, managedToolInstaller: installer, imdbDatasetManager: manager);
            var savedKey = store.Load().Metadata!.TvdbApiKey;
            viewModel.TvdbApiKey = "unsaved-key";
            viewModel.EmbyScanWaitTimeoutSecondsText = "invalid";
            var closed = false;
            viewModel.CloseRequested += (_, _) => closed = true;

            await viewModel.UpdateImdbDatasetAsync();
            await viewModel.UpdateImdbDatasetAsync();
            await WpfTestHost.WaitForIdleAsync();

            Assert.Equal(6, handler.RequestCount);
            Assert.Equal(0, installer.CallCount);
            Assert.Equal(savedKey, store.Load().Metadata!.TvdbApiKey);
            Assert.Equal("unsaved-key", viewModel.TvdbApiKey);
            Assert.False(store.Load().Metadata!.ImdbDataset.AutoManageEnabled);
            Assert.False(closed);
            Assert.True(viewModel.IsInteractive);
            Assert.False(viewModel.IsCheckingResources);
            Assert.Equal("IMDb-Prüfung abgeschlossen.", viewModel.StatusText);
        });
    }

    [Fact]
    public async Task UpdateImdbDatasetAsync_CanCancelAndRetry_AndBlocksConcurrentOperations()
    {
        var store = new AppSettingsStore();
        var handler = new ImdbCheckHttpHandler { WaitForCancellation = true };
        using var client = new HttpClient(handler);
        var manager = new ImdbDatasetManager(new AppMetadataStore(store), client, new ImdbDatasetIndexBuilder(),
            new DecliningImdbDatasetConsent(), _tempDirectory, Path.Combine(_tempDirectory, "cancelled-manual.sqlite"));
        using var viewModel = CreateViewModel(settingsStore: store, imdbDatasetManager: manager);
        var operation = viewModel.UpdateImdbDatasetAsync();
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            Assert.True(viewModel.IsCheckingResources);
            Assert.True(viewModel.CanCancel);
            Assert.False(viewModel.CanSave);
            await Assert.ThrowsAsync<InvalidOperationException>(() => viewModel.UpdateImdbDatasetAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => viewModel.SaveSettingsAndEnsureManagedToolsAsync());
        }
        finally
        {
            viewModel.Cancel();
        }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation);
        Assert.Equal("IMDb-Aktualisierung abgebrochen.", viewModel.StatusText);
        Assert.False(viewModel.IsCheckingResources);
        Assert.True(viewModel.IsInteractive);

        handler.WaitForCancellation = false;
        await viewModel.UpdateImdbDatasetAsync();

        Assert.Equal("IMDb-Prüfung abgeschlossen.", viewModel.StatusText);
        Assert.True(viewModel.IsInteractive);
    }

    [Theory]
    [InlineData("success", "Einstellungen gespeichert; Ressourcen bereit.")]
    [InlineData("failure", "Einstellungen gespeichert; Ressourcenprüfung fehlgeschlagen.")]
    [InlineData("cancel", "Einstellungen gespeichert; Ressourcenprüfung abgebrochen.")]
    public async Task InFlightResourceProgressCannotOverwriteTerminalStatus(string outcome, string expectedStatus)
    {
        var installer = new ControlledManagedToolInstaller();
        using var model = CreateViewModel(managedToolInstaller: installer);
        using var canceled = new CancellationTokenSource();
        using var releaseProgress = new ManualResetEventSlim();
        var progressEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var progressApplied = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var terminalSeen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var callbackTimedOut = false;
        model.ResourceProgress.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName != nameof(StartupProgressWindowViewModel.StatusText)
                || model.ResourceProgress.StatusText != "paused progress") return;
            // Suspend after the VM's progress guard, but BEFORE that callback writes
            // the outer StatusText. Completion must wait for this in-flight update.
            progressEntered.TrySetResult();
            callbackTimedOut = !releaseProgress.Wait(TimeSpan.FromSeconds(10));
        };
        model.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName != nameof(AppSettingsWindowViewModel.StatusText)) return;
            if (model.StatusText == "paused progress") progressApplied.TrySetResult();
            if (model.StatusText == expectedStatus) terminalSeen.TrySetResult();
        };

        var operation = Task.Run(() => model.SaveSettingsAndEnsureManagedToolsAsync(canceled.Token));
        Task? release = null;
        try
        {
            await installer.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            installer.Progress!.Report(new("paused progress", null, 50, false));
            await progressEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            // The old implementation completes while the callback is suspended;
            // the fixed implementation holds completion until it can close its gate.
            release = Task.Run(async () =>
            {
                await Task.WhenAny(terminalSeen.Task, Task.Delay(200));
                releaseProgress.Set();
            });
            if (outcome == "cancel") canceled.Cancel();
            else if (outcome == "failure") installer.Completion.SetException(new IOException("test failure"));
            else installer.Completion.SetResult(new([]));

            if (outcome == "cancel") await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation.WaitAsync(TimeSpan.FromSeconds(5)));
            else if (outcome == "failure") await Assert.ThrowsAsync<IOException>(() => operation.WaitAsync(TimeSpan.FromSeconds(5)));
            else await operation.WaitAsync(TimeSpan.FromSeconds(5));
            await progressApplied.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.False(callbackTimedOut);
            Assert.Equal(expectedStatus, model.StatusText);
            Assert.True(model.IsInteractive);
        }
        finally
        {
            releaseProgress.Set();
            if (release is not null) await release;
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private AppSettingsWindowViewModel CreateViewModel(
        IEmbyClient? embyClient = null,
        AppSettingsStore? settingsStore = null,
        IManagedToolInstallerService? managedToolInstaller = null,
        ImdbDatasetManager? imdbDatasetManager = null)
    {
        settingsStore ??= new AppSettingsStore();
        var metadataStore = new AppMetadataStore(settingsStore);
        metadataStore.Update(settings =>
        {
            settings.ImdbDataset.AutoManageEnabled = false;
            settings.ImdbDataset.ManagementPreferenceConfigured = true;
        });
        var services = new AppSettingsModuleServices(
            settingsStore,
            new SeriesArchiveService(new MkvMergeProbeService(), new AppArchiveSettingsStore(settingsStore)),
            new AppToolPathStore(settingsStore),
            new EpisodeMetadataLookupService(metadataStore, new ThrowingTvdbClient()),
            new AppEmbySettingsStore(settingsStore),
            new EmbyMetadataSyncService(embyClient ?? new StubEmbyClient(new EmbyServerInfo("Test-Emby", "4.9.0", "emby-1")), new EmbyNfoProviderIdService()),
            managedToolInstaller ?? new RecordingManagedToolInstaller(),
            imdbDatasetManager ?? CreateDisabledImdbDatasetManager(metadataStore));
        return new AppSettingsWindowViewModel(services, new NullDialogService(), AppSettingsPage.Archive);
    }

    private static ImdbDatasetManager CreateDisabledImdbDatasetManager(IAppMetadataStore metadataStore)
        => new(metadataStore, new HttpClient(), new ImdbDatasetIndexBuilder(), new DecliningImdbDatasetConsent());

    private sealed class DecliningImdbDatasetConsent : IImdbDatasetUpdateConsent
    {
        public bool ConfirmUpdate(ImdbDatasetUpdateOffer offer) => false;
    }

    private string CreateDirectory(string relativePath)
    {
        var path = Path.Combine(_tempDirectory, relativePath);
        Directory.CreateDirectory(path);
        return path;
    }

    private string CreateFile(string relativePath, string content = "tool")
    {
        var path = Path.Combine(_tempDirectory, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private sealed class RecordingManagedToolInstaller : IManagedToolInstallerService
    {
        public int CallCount { get; private set; }

        public Task<ManagedToolStartupResult> EnsureManagedToolsAsync(
            IProgress<ManagedToolStartupProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            progress?.Report(new ManagedToolStartupProgress("Werkzeuge bereit", "Test", 100d, false));
            return Task.FromResult(new ManagedToolStartupResult([]));
        }
    }

    private sealed class ControlledManagedToolInstaller : IManagedToolInstallerService
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<ManagedToolStartupResult> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public IProgress<ManagedToolStartupProgress>? Progress { get; private set; }

        public Task<ManagedToolStartupResult> EnsureManagedToolsAsync(IProgress<ManagedToolStartupProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            Progress = progress;
            Started.TrySetResult();
            return Completion.Task.WaitAsync(cancellationToken);
        }
    }

    private sealed class CancellableManagedToolInstaller : IManagedToolInstallerService
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<ManagedToolStartupResult> EnsureManagedToolsAsync(
            IProgress<ManagedToolStartupProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();
            progress?.Report(new ManagedToolStartupProgress("Werkzeuge werden geprüft", "Test", null, true));
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return new ManagedToolStartupResult([]);
        }
    }

    private sealed class StubEmbyClient(EmbyServerInfo serverInfo) : IEmbyClient
    {
        public Task<IReadOnlyList<EmbyLibraryFolder>> GetLibrariesAsync(AppEmbySettings settings, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<EmbyLibraryFolder>>([]);

        public Task<EmbyServerInfo> GetSystemInfoAsync(AppEmbySettings settings, CancellationToken cancellationToken = default)
            => Task.FromResult(serverInfo);

        public Task TriggerLibraryScanAsync(AppEmbySettings settings, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task TriggerItemFileScanAsync(AppEmbySettings settings, string itemId, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<EmbyItem?> FindItemByPathAsync(AppEmbySettings settings, string mediaFilePath, CancellationToken cancellationToken = default)
            => Task.FromResult<EmbyItem?>(null);

        public Task RefreshItemMetadataAsync(AppEmbySettings settings, string itemId, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public void Dispose()
        {
        }
    }

    private sealed class ThrowingEmbyClient : IEmbyClient
    {
        public Task<IReadOnlyList<EmbyLibraryFolder>> GetLibrariesAsync(AppEmbySettings settings, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<EmbyServerInfo> GetSystemInfoAsync(AppEmbySettings settings, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("boom");

        public Task TriggerLibraryScanAsync(AppEmbySettings settings, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task TriggerItemFileScanAsync(AppEmbySettings settings, string itemId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<EmbyItem?> FindItemByPathAsync(AppEmbySettings settings, string mediaFilePath, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task RefreshItemMetadataAsync(AppEmbySettings settings, string itemId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public void Dispose()
        {
        }
    }

    private sealed class ThrowingTvdbClient : ITvdbClient
    {
        public Task<IReadOnlyList<TvdbSeriesSearchResult>> SearchSeriesAsync(string apiKey, string? pin, string query, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<TvdbEpisodeRecord>> GetSeriesEpisodesAsync(string apiKey, string? pin, int seriesId, string? language = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<string?> GetEpisodeImdbIdAsync(string apiKey, string? pin, int episodeId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public void Dispose()
        {
        }
    }

    private sealed class NullDialogService : IUserDialogService
    {
        public string? SelectMainVideo(string initialDirectory) => null;
        public string? SelectAudioDescription(string initialDirectory) => null;
        public string[]? SelectSubtitles(string initialDirectory) => null;
        public string[]? SelectAttachments(string initialDirectory) => null;
        public string? SelectOutput(string initialDirectory, string fileName) => null;
        public string? SelectFolder(string title, string initialDirectory) => null;
        public string? SelectExecutable(string title, string filter, string initialDirectory) => null;
        public string? SelectFile(string title, string filter, string initialDirectory) => null;
        public string[]? SelectFiles(string title, string filter, string initialDirectory) => null;
        public MessageBoxResult AskAudioDescriptionChoice() => MessageBoxResult.Cancel;
        public MessageBoxResult AskSubtitlesChoice() => MessageBoxResult.Cancel;
        public MessageBoxResult AskAttachmentChoice() => MessageBoxResult.Cancel;
        public bool ConfirmMuxStart() => false;
        public bool ConfirmBatchExecution(int itemCount, int archiveFileCount, long archiveTotalBytes) => false;
        public bool ConfirmApplyBatchSelectionToAllItems(bool selectItems) => false;
        public bool ConfirmArchiveCopy(MkvToolnixAutomatisierung.Modules.SeriesEpisodeMux.FileCopyPlan copyPlan) => false;
        public bool ConfirmSingleEpisodeCleanup(IReadOnlyList<string> usedFiles, IReadOnlyList<string> unusedFiles) => false;
        public bool ConfirmBatchRecycleDoneFiles(int fileCount, string doneDirectory) => false;
        public bool AskOpenDoneDirectory(string doneDirectory) => false;
        public bool ConfirmPlanReview(string episodeTitle, string reviewText) => false;
        public bool TryOpenFilesWithDefaultApp(IEnumerable<string> filePaths) => false;
        public void OpenPathWithDefaultApp(string path) { }
        public MessageBoxResult AskSourceReviewResult(string fileName, bool canTryAlternative) => MessageBoxResult.Cancel;
        public void ShowInfo(string title, string message) { }
        public void ShowWarning(string title, string message) { }
        public void ShowError(string message) { }
    }
}
