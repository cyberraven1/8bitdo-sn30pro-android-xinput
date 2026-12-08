using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;

namespace SN30ProXInput;

/// <summary>
/// Asks GitHub (at most once a day) whether a newer release exists and tells the user.
/// It only reads the public "latest release" record: nothing about the user or PC is sent,
/// and nothing is downloaded or installed automatically.
/// </summary>
static class UpdateCheck
{
    public const string Repo = "cyberraven1/8bitdo-sn30pro-android-xinput";
    public static string ReleasesPage => $"https://github.com/{Repo}/releases/latest";

    /// <summary>Newer version found (e.g. "2.5.0"), or null.</summary>
    public static volatile string? Available;

    public static void Start(CancellationToken ct)
    {
        Task.Run(async () =>
        {
            try { await Task.Delay(TimeSpan.FromSeconds(20), ct); } catch { return; }
            while (!ct.IsCancellationRequested)
            {
                if (Settings.Current.CheckForUpdates && (DateTime.UtcNow - Settings.Current.LastUpdateCheckUtc).TotalHours >= 20)
                    await CheckNow(notifyIfCurrent: false);
                try { await Task.Delay(TimeSpan.FromHours(1), ct); } catch { return; }
            }
        });
    }

    /// <summary>Returns a message for the user (used by the tray menu's "Check for updates").</summary>
    public static async Task<string> CheckNow(bool notifyIfCurrent)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("SN30ProXInput");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            string json = await http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest");
            using var doc = JsonDocument.Parse(json);
            string tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            Settings.Update(s => s.LastUpdateCheckUtc = DateTime.UtcNow);

            if (IsNewer(tag, Program.AppVersion))
            {
                string v = tag.TrimStart('v', 'V');
                bool first = Available != v;
                Available = v;
                if (first || notifyIfCurrent)
                {
                    Log.Info($"Update available: {v} (running {Program.AppVersion})");
                    Live.Notices.Enqueue($"SN30ProXInput {v} is available. Right-click the tray icon > Download update.");
                }
                return $"Version {v} is available (you have {Program.AppVersion}).";
            }
            Available = null;
            return $"You have the latest version ({Program.AppVersion}).";
        }
        catch (Exception e)
        {
            Log.Error("Update check failed", e);
            return "Couldn't check for updates (no internet connection?).";
        }
    }

    /// <summary>True if release tag "v2.5.0" is newer than "2.4" / "2.4.1".</summary>
    public static bool IsNewer(string tag, string current)
    {
        return Version.TryParse(Normalize(tag), out var latest)
            && Version.TryParse(Normalize(current), out var mine)
            && latest > mine;

        static string Normalize(string v)
        {
            v = v.Trim().TrimStart('v', 'V');
            int cut = v.IndexOfAny(new[] { '-', '+', ' ' });
            if (cut >= 0) v = v[..cut];
            var parts = v.Split('.').ToList();
            while (parts.Count < 3) parts.Add("0");
            return string.Join('.', parts.Take(3));
        }
    }

    public static void OpenDownloadPage()
    {
        try { Process.Start(new ProcessStartInfo(ReleasesPage) { UseShellExecute = true }); } catch { }
    }
}
