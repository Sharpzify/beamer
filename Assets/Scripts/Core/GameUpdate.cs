using System;
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace Beamer.Core
{
    /// <summary>
    /// Asks GitHub once at start-up whether there is a newer release, and puts it in place of this copy when the player wants it.
    /// Only the finished Windows game can replace itself. Saves are kept by Windows and not in the game folder, so they stay.
    /// </summary>
    public sealed class GameUpdate : MonoBehaviour
    {
        public const string Page = "https://github.com/Sharpzify/beamer";
        /// <summary>The file every release must have. BeamerRelease makes it.</summary>
        public const string Package = "Beamer-Windows.zip";
        private const string Latest = "https://api.github.com/repos/Sharpzify/beamer/releases/latest";

        public enum Step { Checking, UpToDate, Unknown, Available, Downloading, Unpacking, Restarting, Failed }

        [Serializable] private sealed class Release { public string tag_name; public Asset[] assets; }
        [Serializable] private sealed class Asset { public string name, browser_download_url, digest; }

        public Step Now { get; private set; } = Step.Checking;
        private string version, link, hash;
        private UnityWebRequest download;

        public static void OpenPage() => Application.OpenURL(Page);

        /// <summary>What the button in the main menu says.</summary>
        public string Text
        {
            get
            {
                switch (Now)
                {
                    case Step.Checking: return "Looking for updates...";
                    case Step.UpToDate: return "v" + Application.version + "  Up to date";
                    case Step.Available: return "Update to v" + version;
                    case Step.Downloading: return "Downloading " + Mathf.RoundToInt(Progress * 100f) + "%";
                    case Step.Unpacking: return "Installing...";
                    case Step.Restarting: return "Restarting...";
                    case Step.Failed: return "Update failed. Try again";
                    default: return "v" + Application.version;
                }
            }
        }

        /// <summary>The version that is being offered or installed.</summary>
        public string Next => version;
        public float Progress => Now == Step.Downloading ? Mathf.Clamp01(download != null ? download.downloadProgress : 0f) : 1f;
        public bool Busy => Now == Step.Downloading || Now == Step.Unpacking || Now == Step.Restarting;
        public bool CanPress => Now == Step.Available || Now == Step.Failed;

        private void Start() => StartCoroutine(Check());

        private void OnDestroy() => download?.Dispose();

        private IEnumerator Check()
        {
            using UnityWebRequest ask = UnityWebRequest.Get(Latest);
            ask.SetRequestHeader("Accept", "application/vnd.github+json");
            ask.timeout = 15;
            yield return ask.SendWebRequest();
            Now = Step.Unknown; // no internet or no release yet: the game simply goes on
            if (ask.result != UnityWebRequest.Result.Success) yield break;
            Release release = null;
            try { release = JsonUtility.FromJson<Release>(ask.downloadHandler.text); }
            catch (ArgumentException) { }
            if (release == null || !Version.TryParse((release.tag_name ?? "").TrimStart('v'), out Version there) || !Version.TryParse(Application.version, out Version here)) yield break;
            if (there <= here) { Now = Step.UpToDate; yield break; }
            Asset file = release.assets == null ? null : Array.Find(release.assets, a => a.name == Package);
            // Nothing is ever loaded from anywhere else, or without a checksum to compare it with.
            if (file == null || file.browser_download_url == null || !file.browser_download_url.StartsWith(Page + "/releases/download/", StringComparison.Ordinal)
                || file.digest == null || !file.digest.StartsWith("sha256:", StringComparison.Ordinal)) yield break;
            version = there.ToString();
            link = file.browser_download_url;
            hash = file.digest.Substring(7);
            Now = Step.Available;
        }

        public void Install()
        {
            if (!CanPress) return;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            StartCoroutine(Fetch());
#else
            OpenPage(); // the project itself is updated with git
#endif
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private IEnumerator Fetch()
        {
            Now = Step.Downloading;
            string home = Path.GetDirectoryName(Path.GetFullPath(Application.dataPath)), data = Path.GetFileName(Application.dataPath);
            string game = data.Substring(0, data.Length - "_Data".Length) + ".exe";
            string work = Path.Combine(Path.GetFullPath(Application.temporaryCachePath), "update"), zip = Path.Combine(work, Package), fresh = Path.Combine(work, "new");
            if (!Prepare(home, work)) { Now = Step.Failed; yield break; }

            download = new UnityWebRequest(link, UnityWebRequest.kHttpVerbGET) { downloadHandler = new DownloadHandlerFile(zip) { removeFileOnAbort = true } };
            yield return download.SendWebRequest();
            bool complete = download.result == UnityWebRequest.Result.Success;
            if (!complete) Debug.LogWarning("Update download failed: " + download.error);
            download.Dispose();
            download = null;
            if (!complete) { Now = Step.Failed; yield break; }

            Now = Step.Unpacking;
            string wanted = hash;
            Task unpack = Task.Run(() =>
            {
                using (FileStream stream = File.OpenRead(zip))
                using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                    if (!string.Equals(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""), wanted, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The checksum is wrong.");
                System.IO.Compression.ZipFile.ExtractToDirectory(zip, fresh);
                if (!File.Exists(Path.Combine(fresh, game)) || !Directory.Exists(Path.Combine(fresh, data))) throw new InvalidDataException("The game is missing in the package.");
            });
            while (!unpack.IsCompleted) yield return null;
            if (unpack.IsFaulted) { Debug.LogWarning("Update failed: " + unpack.Exception.GetBaseException().Message); Now = Step.Failed; yield break; }
            if (!Swap(home, work, fresh, data, game)) { Now = Step.Failed; yield break; }
            PlayerPrefs.Save();
            Now = Step.Restarting;
            yield return new WaitForSecondsRealtime(4f); // long enough to read that it comes back by itself
            Application.Quit();
        }

        /// <summary>An empty folder to work in, and a check that the game folder may be changed at all.</summary>
        private static bool Prepare(string home, string work)
        {
            try
            {
                if (Directory.Exists(work)) Directory.Delete(work, true);
                Directory.CreateDirectory(work);
                string probe = Path.Combine(home, "update-test.tmp");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return true;
            }
            catch (Exception problem) when (problem is IOException || problem is UnauthorizedAccessException)
            {
                Debug.LogWarning("Cannot update here: " + problem.Message);
                return false;
            }
        }

        /// <summary>A running game cannot overwrite itself, so a small script waits for it to close, copies the new files and starts it again.</summary>
        private static bool Swap(string home, string work, string fresh, string data, string game)
        {
            string[] lines =
            {
                "@echo off",
                "set tries=0",
                "set tools=%SystemRoot%\\System32", // other programs may bring their own find
                ":wait",
                "\"%tools%\\tasklist.exe\" /FI \"PID eq %BEAMER_PID%\" /NH 2>nul | \"%tools%\\find.exe\" \"%BEAMER_PID%\" >nul",
                "if errorlevel 1 goto copy",
                "set /a tries+=1",
                "if %tries% GEQ 60 exit /b 1",
                "\"%tools%\\ping.exe\" -n 2 127.0.0.1 >nul",
                "goto wait",
                ":copy",
                // Only the game's own data folder is mirrored; other files next to the game are left alone.
                "\"%tools%\\robocopy.exe\" \"%BEAMER_NEW%\\%BEAMER_DATA%\" \"%BEAMER_HOME%\\%BEAMER_DATA%\" /MIR /R:10 /W:1 >\"%BEAMER_WORK%\\copy.log\"",
                "if errorlevel 8 goto failed",
                "\"%tools%\\robocopy.exe\" \"%BEAMER_NEW%\" \"%BEAMER_HOME%\" /E /R:10 /W:1 >>\"%BEAMER_WORK%\\copy.log\"",
                "if errorlevel 8 goto failed",
                "start \"\" /D \"%BEAMER_HOME%\" \"%BEAMER_HOME%\\%BEAMER_GAME%\"",
                "exit /b 0",
                ":failed",
                "start \"\" \"" + Page + "/releases/latest\"",
                "exit /b 1"
            };
            try
            {
                string script = Path.Combine(work, "update.cmd");
                File.WriteAllText(script, string.Join("\r\n", lines) + "\r\n");
                System.Diagnostics.ProcessStartInfo start = new System.Diagnostics.ProcessStartInfo("cmd.exe", "/d /c .\\update.cmd") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = work };
                // Handed over as variables, so any letters and signs in the folder names are fine.
                start.EnvironmentVariables["BEAMER_PID"] = System.Diagnostics.Process.GetCurrentProcess().Id.ToString();
                start.EnvironmentVariables["BEAMER_NEW"] = fresh;
                start.EnvironmentVariables["BEAMER_HOME"] = home;
                start.EnvironmentVariables["BEAMER_WORK"] = work;
                start.EnvironmentVariables["BEAMER_DATA"] = data;
                start.EnvironmentVariables["BEAMER_GAME"] = game;
                return System.Diagnostics.Process.Start(start) != null;
            }
            catch (Exception problem) when (problem is IOException || problem is UnauthorizedAccessException || problem is System.ComponentModel.Win32Exception)
            {
                Debug.LogWarning("Cannot start the update: " + problem.Message);
                return false;
            }
        }
#endif
    }
}
