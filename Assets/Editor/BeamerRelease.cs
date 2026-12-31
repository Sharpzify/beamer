using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;
using Beamer.Core;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Beamer.EditorTools
{
    /// <summary>
    /// Beamer > Release New Version: builds the Windows game, checks it for personal details, pushes the project and puts the
    /// game on GitHub as a release. Every copy of the game that is already out there then offers the update.
    /// </summary>
    public sealed class BeamerRelease : EditorWindow
    {
        private const string Repo = "Sharpzify/beamer", Folder = "Builds/Beamer", Zip = "Builds/" + GameUpdate.Package, News = "Assets/Resources/UI/WhatsNew.txt";
        private string version, notes = "";

        [MenuItem("Beamer/Release New Version...")]
        private static void Open()
        {
            BeamerRelease window = GetWindow<BeamerRelease>(true, "Release New Version");
            window.minSize = new Vector2(420f, 250f);
        }

        private void OnEnable()
        {
            version = PlayerSettings.bundleVersion;
            if (Version.TryParse(version, out Version now)) version = new Version(now.Major, now.Minor, Mathf.Max(0, now.Build) + 1).ToString();
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Last version made here", PlayerSettings.bundleVersion);
            version = EditorGUILayout.TextField("New version", version);
            EditorGUILayout.LabelField("What is new, one line each (players see it after the update)");
            notes = EditorGUILayout.TextArea(notes, GUILayout.Height(80f));
            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling))
            {
                if (GUILayout.Button("Only build it here (nothing leaves this PC)")) { Run(false); GUIUtility.ExitGUI(); }
                if (GUILayout.Button("Build and publish on GitHub", GUILayout.Height(32f))) { Run(true); GUIUtility.ExitGUI(); }
            }
        }

        private void Run(bool publish)
        {
            try
            {
                if (!Version.TryParse(version, out Version parsed) || parsed.Build < 0) throw new Exception("Write the version as three numbers, for example 0.2.0.");
                if (publish && !Ready(parsed)) return;
                PlayerSettings.bundleVersion = version;
                File.WriteAllText(News, notes.Trim() + "\n"); // the note the game shows after the update
                AssetDatabase.ImportAsset(News);
                string size = Build();
                if (publish) Publish();
                EditorUtility.DisplayDialog(publish ? "Released" : "Built", publish ? "Version " + version + " is on GitHub. Other PCs offer it the next time the game starts." : "The game is in " + Folder + " (" + size + " zipped).", "OK");
            }
            catch (Exception problem)
            {
                UnityEngine.Debug.LogError("Release stopped: " + problem.Message);
                EditorUtility.DisplayDialog("Release stopped", problem.Message, "OK");
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        /// <summary>Everything that can go wrong is looked at before the long build, and the user sees what will be pushed.</summary>
        private bool Ready(Version next)
        {
            EditorUtility.DisplayProgressBar("Release", "Asking GitHub", 0.05f);
            if (Tool("git", "branch --show-current").Trim() != "main") throw new Exception("The project is not on the main branch.");
            Tool("git", "fetch origin main");
            if (Tool("git", "rev-list --count HEAD..origin/main").Trim() != "0") throw new Exception("GitHub has changes that are not on this PC. Pull them first.");
            foreach (string line in Tool("gh", "release list -R " + Repo + " --limit 100 --json tagName --jq .[].tagName").Split('\n'))
                if (Version.TryParse(line.Trim().TrimStart('v'), out Version old) && old >= next) throw new Exception("Version " + old + " is already on GitHub. Choose a higher number.");
            bool hidden = Tool("gh", "repo view " + Repo + " --json isPrivate --jq .isPrivate").Trim() == "true";
            string[] changed = Tool("git", "status --short").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            string list = changed.Length == 0 ? "No changed files." : changed.Length + " changed files are saved and pushed too:\n" + string.Join("\n", changed, 0, Mathf.Min(12, changed.Length)) + (changed.Length > 12 ? "\n..." : "");
            EditorUtility.ClearProgressBar();
            return EditorUtility.DisplayDialog("Publish version " + next + "?", list + (hidden ? "\n\nThe repo is still private, so other PCs will not find this update until it is public." : "\n\nThe repo is public: everybody can see and download this."), "Publish", "Cancel");
        }

        /// <summary>Builds into an empty folder and zips it. Returns the size of the package.</summary>
        public static string Build()
        {
            ForgetOwner();
            EditorUtility.DisplayProgressBar("Release", "Building the game", 0.2f);
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
            if (File.Exists(Zip)) File.Delete(Zip);
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = Array.ConvertAll(EditorBuildSettings.scenes, s => s.path),
                locationPathName = Folder + "/" + PlayerSettings.productName + ".exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("The build failed. The console says why.");
            foreach (string part in Directory.GetDirectories(Folder))
                if (part.EndsWith("_DoNotShip", StringComparison.Ordinal) || part.EndsWith("_BackUpThisFolder_ButDontShipItWithYourGame", StringComparison.Ordinal)) Directory.Delete(part, true);
            EditorUtility.DisplayProgressBar("Release", "Looking for personal details", 0.7f);
            Blank(Folder + "/" + PlayerSettings.productName + "_Data/Managed");
            List<string> found = Personal(Folder);
            if (found.Count > 0) throw new Exception("Your Windows user name is inside:\n" + string.Join("\n", found));
            EditorUtility.DisplayProgressBar("Release", "Packing", 0.8f);
            ZipFile.CreateFromDirectory(Folder, Zip, System.IO.Compression.CompressionLevel.Optimal, false);
            return (new FileInfo(Zip).Length / 1048576f).ToString("F0") + " MB";
        }

        /// <summary>Unity writes the name of the account into the project settings. The game does not use Unity's online services, so it can go.</summary>
        public static void ForgetOwner()
        {
            SerializedObject settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            foreach (string field in new[] { "organizationId", "cloudProjectId" })
            {
                SerializedProperty property = settings.FindProperty(field);
                if (property != null) property.stringValue = "";
            }
            settings.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// The compiler writes paths of this PC into the code: where the debug file was, and where some rendering calls stand.
        /// The game never opens them, so the user name in them is crossed out.
        /// </summary>
        private static void Blank(string folder)
        {
            foreach (string file in Directory.GetFiles(folder, "*.dll"))
            {
                byte[] data = File.ReadAllBytes(file);
                bool changed = false;
                foreach (Encoding way in new[] { Encoding.UTF8, Encoding.Unicode })
                {
                    byte[] path = way.GetBytes("\\Users\\" + Environment.UserName + "\\"), crossed = way.GetBytes("\\Users\\" + new string('x', Environment.UserName.Length) + "\\");
                    if (crossed.Length != path.Length) continue; // the check afterwards still finds it
                    for (int at = Array.IndexOf(data, path[0]); at >= 0 && at + path.Length <= data.Length; at = Array.IndexOf(data, path[0], at + 1))
                    {
                        int same = 1;
                        while (same < path.Length && data[at + same] == path[same]) same++;
                        if (same < path.Length) continue;
                        crossed.CopyTo(data, at);
                        changed = true;
                    }
                }
                if (changed) File.WriteAllBytes(file, data);
            }
        }

        /// <summary>Files that contain the user folder of this PC, in either way Windows programs write text.</summary>
        private static List<string> Personal(string folder)
        {
            List<string> found = new List<string>();
            string name = Environment.UserName;
            if (name.Length < 3) return found;
            Encoding plain = Encoding.GetEncoding(28591); // one letter per byte, so nothing gets lost
            List<string> wanted = new List<string>();
            foreach (string slash in new[] { "\\", "/", "\\\\" })
            {
                string path = "Users" + slash + name;
                wanted.Add(plain.GetString(Encoding.UTF8.GetBytes(path)));
                wanted.Add(plain.GetString(Encoding.Unicode.GetBytes(path)));
            }
            foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            {
                string text = plain.GetString(File.ReadAllBytes(file));
                if (wanted.Exists(w => text.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)) found.Add(file);
            }
            return found;
        }

        private void Publish()
        {
            string tag = "v" + version, note = Path.GetFullPath("Builds/notes.txt");
            File.WriteAllText(note, notes.Trim().Length > 0 ? notes.Trim() : "Beamer " + version);
            EditorUtility.DisplayProgressBar("Release", "Sending the project to GitHub", 0.88f);
            Tool("git", "add -A");
            if (Tool("git", "status --porcelain").Trim().Length > 0) Tool("git", "commit -m \"Release " + version + "\"");
            Tool("git", "push origin main");
            EditorUtility.DisplayProgressBar("Release", "Sending the game to GitHub", 0.94f);
            Tool("gh", "release create " + tag + " \"" + Path.GetFullPath(Zip) + "\" -R " + Repo + " --target main --title \"Beamer " + version + "\" --notes-file \"" + note + "\"");
        }

        private static string Tool(string program, string arguments)
        {
            ProcessStartInfo start = new ProcessStartInfo(program, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(Application.dataPath) };
            start.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
            StringBuilder errors = new StringBuilder();
            Process process;
            try { process = Process.Start(start); }
            catch (System.ComponentModel.Win32Exception) { throw new Exception(program + " is not installed on this PC."); }
            using (process)
            {
                process.ErrorDataReceived += (_, line) => { if (line.Data != null) errors.AppendLine(line.Data); };
                process.BeginErrorReadLine();
                string output = process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0) throw new Exception(program + " " + arguments.Split(' ')[0] + " failed:\n" + errors);
                return output;
            }
        }
    }
}
