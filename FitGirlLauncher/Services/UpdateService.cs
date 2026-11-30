using System.IO;
using System.Reflection;
using Velopack;
using Velopack.Sources;

namespace FitGirlLauncher.Services;

/// <summary>
/// Self-updating via Velopack. Checking (on startup, or "Check for updates" in
/// Settings) never downloads: it only finds out whether a newer version exists and
/// remembers it (UpdateAvailable / AvailableVersion). Nothing is downloaded until
/// the user clicks "Download and install", which downloads, then restarts into the
/// new version.
///
/// Everything here is designed to fail silently — an update problem must never
/// take down the launcher. Failures are written to
/// %AppData%\FitGirlLauncher\update.log for diagnosis.
/// </summary>
public sealed class UpdateService
{
    public static UpdateService Instance { get; } = new();

    private readonly UpdateManager _manager = new(new GithubSource(GetRepoUrl(), null, false));
    private readonly object _gate = new();
    private UpdateInfo? _available;
    private bool _busy;

    /// <summary>Raised (on the caller's thread — the UI) when a check finds a newer
    /// version. Args: (currentVersion, newVersion).</summary>
    public event Action<string, string>? UpdateAvailable;

    /// <summary>The running app's version (from the &lt;Version&gt; tag in the csproj).</summary>
    public string CurrentVersion =>
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";

    /// <summary>The newer version the last check found, or null if none / not checked.</summary>
    public string? AvailableVersion
    {
        get { lock (_gate) return _available?.TargetFullRelease.Version.ToString(); }
    }

    /// <summary>False for a dev build run from the project folder — updates only work
    /// in a copy installed with Setup.exe.</summary>
    public bool CanUpdate => _manager.IsInstalled;

    private UpdateService()
    {
        Log($"Started. CurrentVersion={CurrentVersion}, packaged={_manager.IsInstalled}, repo={GetRepoUrl()}");
    }

    /// <summary>
    /// The GitHub repo hosting the Velopack releases. Read from settings.json
    /// (UpdateRepoUrl) so switching repos — e.g. to a test channel — never
    /// needs a rebuild; falls back to the default when missing or blank.
    /// accessToken stays null: the app only reads public releases; the token
    /// lives on the machine that publishes (VPK_TOKEN for `vpk upload`).
    /// </summary>
    private static string GetRepoUrl()
    {
        var url = SettingsStore.Load().UpdateRepoUrl?.Trim();
        return string.IsNullOrWhiteSpace(url) ? AppSettings.DefaultUpdateRepoUrl : url;
    }

    /// <summary>
    /// Checks GitHub for a newer release without downloading anything. Remembers what
    /// it found (<see cref="AvailableVersion"/>) and raises <see cref="UpdateAvailable"/>.
    /// Never throws — returns a user-facing status line.
    /// </summary>
    public async Task<string> CheckAsync()
    {
        if (!CanUpdate)
            return "Updates only work in the installed copy of the launcher (this one was started from the project folder).";

        lock (_gate)
        {
            if (_busy)
                return "Already busy with an update — hang on.";
            _busy = true;
        }

        try
        {
            var newVersion = await _manager.CheckForUpdatesAsync();
            if (newVersion == null)
            {
                Log($"Check: no update available (current {CurrentVersion}).");
                lock (_gate)
                    _available = null;
                return $"You're on the latest version ({CurrentVersion}).";
            }

            var newVersionString = newVersion.TargetFullRelease.Version.ToString();
            lock (_gate)
                _available = newVersion;
            Log($"Check: update {newVersionString} available (current {CurrentVersion}) — waiting for the user to install it.");
            UpdateAvailable?.Invoke(CurrentVersion, newVersionString);
            return $"Version {newVersionString} is available — you're on {CurrentVersion}.";
        }
        catch (Exception ex)
        {
            Log($"Update check failed: {ex}");
            return "Couldn't check for updates right now — try again later.";
        }
        finally
        {
            lock (_gate)
                _busy = false;
        }
    }

    /// <summary>
    /// Downloads the version the last check found (reporting 0–100 progress), then
    /// installs it and restarts — the app exits from here on success. Never throws;
    /// returns an error message if anything fails (the app keeps running).
    /// </summary>
    public async Task<string?> DownloadAndInstallAsync(Action<int>? progress)
    {
        UpdateInfo? update;
        lock (_gate)
        {
            if (_busy)
                return "Already busy with an update — hang on.";
            update = _available;
            if (update is null)
                return "No update to install — click “Check for updates” first.";
            _busy = true;
        }

        var version = update.TargetFullRelease.Version.ToString();
        try
        {
            Log($"Downloading {version}…");
            await _manager.DownloadUpdatesAsync(update, progress, CancellationToken.None);
            Log($"{version} downloaded — installing and restarting.");
            _manager.ApplyUpdatesAndRestart(update);
            return null; // not reached on success: the process exits
        }
        catch (Exception ex)
        {
            Log($"Download/install of {version} failed: {ex}");
            return "The update couldn't be downloaded or installed — try again later. (Details are in update.log in your AppData FitGirlLauncher folder.)";
        }
        finally
        {
            lock (_gate)
                _busy = false;
        }
    }

    /// <summary>Appends a line to the update log. Never throws.</summary>
    public static void Log(string message)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FitGirlLauncher");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "update.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch { /* logging must never take the app down */ }
    }
}
