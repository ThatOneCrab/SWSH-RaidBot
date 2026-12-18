using Newtonsoft.Json.Linq;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SysBot.Pokemon.WinForms
{
    /// <summary>
    /// Checks the GitHub releases of this repo for a newer version and replaces the running exe with the release's exe asset.
    /// </summary>
    internal static class UpdateChecker
    {
        private const string Owner = "ThatOneCrab";
        private const string Repo = "SWSH-RaidBot";
        private const string LatestUrl = "https://api.github.com/repos/" + Owner + "/" + Repo + "/releases/latest";

        public static async Task CheckAsync(IWin32Window owner, bool showUpToDate = false)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                using var client = new HttpClient();
                client.DefaultRequestHeaders.UserAgent.ParseAdd(Repo);

                var json = JObject.Parse(await client.GetStringAsync(LatestUrl).ConfigureAwait(true));
                var tag = json.Value<string>("tag_name") ?? string.Empty;
                if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest))
                    return;

                var current = Assembly.GetExecutingAssembly().GetName().Version;
                if (latest <= current)
                {
                    if (showUpToDate)
                        MessageBox.Show(owner, "You are on the latest version.", "Updates");
                    return;
                }

                var asset = json["assets"]?.FirstOrDefault(a => a.Value<string>("name")?.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == true);
                var url = asset?.Value<string>("browser_download_url");
                if (url is null)
                    return;

                var notes = json.Value<string>("body") ?? string.Empty;
                var prompt = $"Version {tag} is available (you have {current}).\n\n{notes}\n\nUpdate now? The program will restart.";
                if (MessageBox.Show(owner, prompt, "Update available", MessageBoxButtons.YesNo) != DialogResult.Yes)
                    return;

                var exe = Application.ExecutablePath;
                var temp = exe + ".new";
                var data = await client.GetByteArrayAsync(url).ConfigureAwait(true);
                File.WriteAllBytes(temp, data);

                var script = Path.Combine(Path.GetTempPath(), "swsh_raidbot_update.cmd");
                File.WriteAllText(script,
                    "@echo off\r\n" +
                    "timeout /t 2 /nobreak >nul\r\n" +
                    $":retry\r\nmove /y \"{temp}\" \"{exe}\" >nul 2>&1\r\n" +
                    "if errorlevel 1 (timeout /t 1 /nobreak >nul & goto retry)\r\n" +
                    $"start \"\" \"{exe}\"\r\n" +
                    "del \"%~f0\"\r\n");

                Process.Start(new ProcessStartInfo(script) { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
                Application.Exit();
            }
            catch (Exception ex) when (ex is HttpRequestException or WebException or IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
            {
                if (showUpToDate)
                    MessageBox.Show(owner, $"Update check failed: {ex.Message}", "Updates");
            }
        }
    }
}
