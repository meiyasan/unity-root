using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using RootView.Bridge;
using UnityEditor;
using Debug = UnityEngine.Debug;
using RootView.Rendering;

namespace RootView.EditorTools
{
    /// <summary>One external program RootView knows how to look for, and what was found.</summary>
    public sealed class Tool
    {
        /// <summary>How RootView refers to it: "root", "geant4", "cmake".</summary>
        public string Key;

        /// <summary>The executable looked for: "root-config".</summary>
        public string Executable;

        public bool Found => !string.IsNullOrEmpty(Path);
        public string Path;
        public string Version;

        /// <summary>Install prefix, where the tool can report one.</summary>
        public string Prefix;

        public string[] Features = Array.Empty<string>();

        /// <summary>Where it was found: "override", "environment (ROOTSYS)", "PATH", "login shell".</summary>
        public string FoundVia;

        /// <summary>What it is needed for, shown when it is missing.</summary>
        public string Purpose;

        public bool Required;
    }

    /// <summary>
    /// Finds ROOT, Geant4 and the build tools on this machine, each time it is asked.
    ///
    /// Nothing about an installation is written into the package: not a path, not a version. ROOT
    /// and Geant4 are upgraded, installed side by side, and live somewhere different on every
    /// machine, so each tool is located when needed and asked about itself.
    ///
    /// Search order for each tool:
    ///   1. a per-user override in UserSettings/RootView.json (never committed);
    ///   2. the environment variable that conventionally points at it (ROOTSYS, ...);
    ///   3. the editor's own PATH;
    ///   4. the PATH of the user's login shell.
    ///
    /// The fourth matters most on macOS: an editor started from the Hub or the Dock inherits a
    /// minimal PATH and none of what a terminal has, so "it works in my shell" says nothing about
    /// what the editor can see.
    /// </summary>
    public static class Toolchain
    {
        private sealed class Spec
        {
            public string Key, Executable, EnvironmentHint, EnvironmentSubdir, Purpose;
            public string[] VersionArgs, PrefixArgs, FeatureArgs;
            public bool Required;
        }

        // What to look for and how to ask each tool about itself. Adding a tool is adding a row.
        private static readonly Spec[] Specs =
        {
            new Spec { Key = "root", Executable = "root-config", EnvironmentHint = "ROOTSYS", EnvironmentSubdir = "bin",
                       VersionArgs = new[] { "--version" }, PrefixArgs = new[] { "--prefix" }, FeatureArgs = new[] { "--features" },
                       Required = true, Purpose = "reads geometry, events and histograms; the bridge is built against it" },
            new Spec { Key = "cmake", Executable = "cmake", VersionArgs = new[] { "--version" },
                       Required = true, Purpose = "builds the bridge" },
            new Spec { Key = "ninja", Executable = "ninja", VersionArgs = new[] { "--version" },
                       Purpose = "faster bridge builds (optional; make is used otherwise)" },
            new Spec { Key = "geant4", Executable = "geant4-config", EnvironmentHint = "G4INSTALL", EnvironmentSubdir = "bin",
                       VersionArgs = new[] { "--version" }, PrefixArgs = new[] { "--prefix" },
                       Purpose = "simulates events in the detector through its own bridge (needs a Geant4 built with GDML; optional)" },
            new Spec { Key = "eicrecon", Executable = "eicrecon", VersionArgs = new[] { "--version" },
                       Purpose = "produces reconstruction output to display (optional)" },
            new Spec { Key = "ddsim", Executable = "ddsim", Purpose = "produces simulation output to display (optional)" },
            new Spec { Key = "npsim", Executable = "npsim", Purpose = "produces simulation output to display (optional)" },
        };

        private static Dictionary<string, Tool> tools;
        private static string loginShellPath;
        private static bool loginShellPathAsked;

        /// <summary>The tools as last discovered. Discovers on first use.</summary>
        public static IReadOnlyCollection<Tool> Tools
        {
            get
            {
                if (tools == null) Recall();
                return tools.Values;
            }
        }

        public static Tool Get(string key)
        {
            if (tools == null) Recall();
            tools.TryGetValue(key, out Tool tool);
            // A tool that was not found is looked for again, now and then: a discovery made while the
            // machine was asleep or the login shell slow to answer found nothing, and "ROOT is not
            // installed" then stood until the editor was restarted (ten tests inconclusive after a
            // run that had slept). Not on every call: asking a login shell takes a moment.
            // Only for what RootView cannot do without (ROOT, cmake): an optional tool that is not installed
            // stays so until Refresh is asked for — looked for again every half minute from a window's
            // drawing, it froze the editor each time for as long as a login shell takes to answer.
            if ((tool == null || !tool.Found) && IsRequired(key) && UnityEditor.EditorApplication.timeSinceStartup - lastRetry > RetrySeconds)
            {
                lastRetry = UnityEditor.EditorApplication.timeSinceStartup;
                Refresh(false);
                tools.TryGetValue(key, out tool);
            }
            return tool;
        }

        /// <summary>How long a tool that was not found stays so before it is looked for again, seconds.</summary>
        public const double RetrySeconds = 30;
        private static double lastRetry = double.NegativeInfinity;

        private static bool IsRequired(string key)
        {
            foreach (Spec spec in Specs)
                if (spec.Key == key) return spec.Required;
            return false;
        }

        // The ROOT found, where and which (null if none is): the bridge is the one for it.
        private static string RootFound() =>
            tools != null && tools.TryGetValue("root", out Tool root) && root != null && root.Found ? root.Path + "|" + root.Version : null;

        // What was discovered is kept for the editor's session: the scripts are reloaded at every compile
        // and at every play, and looking for eight tools through a login shell each time is a second or
        // more of a frozen editor. Taken up again here; looked for afresh by Refresh.
        private const string DiscoveredKey = "RootView.Toolchain.Discovered";

        private static void Recall()
        {
            string kept = UnityEditor.SessionState.GetString(DiscoveredKey, string.Empty);
            if (!string.IsNullOrEmpty(kept))
            {
                try
                {
                    var recalled = JsonConvert.DeserializeObject<Dictionary<string, Tool>>(kept);
                    // what was found is still there (an uninstalled ROOT is looked for again)
                    bool stands = recalled != null && recalled.Count == Specs.Length;
                    if (stands)
                        foreach (Tool tool in recalled.Values)
                            if (tool == null || (tool.Found && !File.Exists(tool.Path))) { stands = false; break; }
                    if (stands) { tools = recalled; return; }
                }
                catch (JsonException) { }
            }
            Refresh();
        }

        /// <summary>Looks for everything again. Call after installing or switching a tool.</summary>
        public static void Refresh() => Refresh(true);

        // Asked for (a menu, a tool chosen), the bridge is asked again too. Not asked for (a tool RootView cannot do
        // without, missing and looked for again at most every half minute: ROOT as a window is drawn, cmake as a
        // build is made ready), only if ROOT is found somewhere else: the bridge is the found ROOT's, and finding
        // anything else changes nothing it said.
        private static void Refresh(bool asked)
        {
            string rootWas = RootFound();
            loginShellPathAsked = false;
            loginShellPath = null;
            ToolchainSettings settings = ToolchainSettings.Load();
            var found = new Dictionary<string, Tool>();
            foreach (Spec spec in Specs) found[spec.Key] = Discover(spec, settings);
            tools = found;
            if (asked || RootFound() != rootWas) ForgetBridge();
            try { UnityEditor.SessionState.SetString(DiscoveredKey, JsonConvert.SerializeObject(found)); }
            catch (JsonException) { }
        }

        // ---- the project's own directories -----------------------------------------------------

        /// <summary>The Unity project folder (the parent of Assets).</summary>
        public static string ProjectDirectory => System.IO.Path.GetDirectoryName(UnityEngine.Application.dataPath);

        /// <summary>Build products and caches: outside Assets and Packages, so Unity never imports them.</summary>
        public static string VarDirectory => System.IO.Path.Combine(ProjectDirectory, "var");

        /// <summary>Where this package is on disk, wherever it was installed from.</summary>
        public static string PackageDirectory
        {
            get
            {
                var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(Toolchain).Assembly);
                return info != null ? info.resolvedPath : null;
            }
        }

        public static string NativeSourceDirectory => System.IO.Path.Combine(PackageDirectory ?? string.Empty, "Native~");

        // ---- the bridge ------------------------------------------------------------------------

        /// <summary>
        /// Where the bridge for the discovered ROOT lives. One bridge per ROOT version, side by
        /// side, so switching ROOT can never run a binary built against another one.
        /// </summary>
        public static string BridgePath => BridgePathFor(Get("root"));

        // Where the bridge for a ROOT lives; null without one found, or without its version.
        private static string BridgePathFor(Tool root) =>
            root == null || !root.Found || string.IsNullOrEmpty(root.Version) ? null
            : System.IO.Path.Combine(VarDirectory, "install", "root-" + root.Version, "bin", "root-bridge");

        public static bool BridgeIsBuilt => BridgePath != null && File.Exists(BridgePath);

        /// <summary>True when the bridge built is older than its sources in the package (the package was updated since): build again.</summary>
        public static bool BridgeIsStale => IsOlderThanSources(BridgePath, System.IO.Path.Combine(NativeSourceDirectory, "src"));

        // Looked at now and then, not at every drawing: it reads the dates of a folder of sources.
        private static readonly Dictionary<string, (double At, bool Older)> staleness = new Dictionary<string, (double, bool)>();

        internal static bool IsOlderThanSources(string binary, string sources)
        {
            if (string.IsNullOrEmpty(binary)) return false;
            double now = UnityEditor.EditorApplication.timeSinceStartup;
            if (staleness.TryGetValue(binary, out var known) && now - known.At < 5.0) return known.Older;
            bool older = false;
            try
            {
                if (File.Exists(binary) && Directory.Exists(sources))
                {
                    DateTime built = File.GetLastWriteTimeUtc(binary);
                    foreach (string file in Directory.EnumerateFiles(sources, "*", SearchOption.AllDirectories))
                        if (!file.EndsWith(".meta") && File.GetLastWriteTimeUtc(file) > built) { older = true; break; }
                }
            }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException) { }
            staleness[binary] = (now, older);
            return older;
        }

        private static Capabilities bridgeCapabilities;
        private static string bridgeCapabilitiesFor;
        private static int bridgeCapabilitiesAt = -1;
        // Moved by ForgetBridge alone: the memo of what the bridge can do asks again then. (A new file it sees by its
        // own key, where and when written: the watch counting that file too does not have it asked a second time.)
        private static int bridgeForgotten;
        private static int bridgeChanges;
        // The watch over the bridge's file: the file as last seen (null: not looked at yet, or it could not be looked
        // at), when it was looked at, and when the counter was last read.
        private static string bridgeSeen;
        private static double bridgeLookedAt = double.NegativeInfinity, bridgeChangesRead = double.NegativeInfinity;

        // How long the bridge's file is still looked at after the counter was last read, seconds: while nothing
        // reads it, nothing is looked at.
        private const double BridgeWatchedFor = 10;

        /// <summary>
        /// Changes whenever the bridge may have changed — built (here, or in a terminal: while something reads this,
        /// its file is looked at every two seconds, between the editor's events), asked again
        /// (<see cref="AskBridgeAgain"/>), ROOT looked for again on request or found somewhere else: what was asked of
        /// it (the particle table; ROOT's palettes, while none were found) is asked again. Reading it looks at
        /// nothing: the count moves between the editor's events, or when ROOT is looked for.
        /// </summary>
        public static int BridgeChanges
        {
            get
            {
                bridgeChangesRead = UnityEditor.EditorApplication.timeSinceStartup;
                return bridgeChanges;
            }
        }

        // Between the editor's events (BridgeWatch): the bridge's file looked at every two seconds while something
        // reads the counter, and at once after the bridge was forgotten. Once it moved, the windows draw again with
        // what the bridge says now. Not while a bridge is being built here: the bridge to ROOT is counted as its
        // build ends (ForgetBridge), not a moment before by its new file as well.
        internal static void WatchBridge()
        {
            double now = UnityEditor.EditorApplication.timeSinceStartup;
            if (now - bridgeChangesRead > BridgeWatchedFor || now - bridgeLookedAt < 2.0 || BridgeBuild.Running) return;
            bridgeLookedAt = now;
            if (LookAtBridge()) UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        // The bridge's file looked at once; true if it is not the one last seen, and the counter moved. The first
        // look after a reload notes the file as it is; after the bridge was forgotten, the file it was forgotten
        // with is the one compared: a new bridge is counted once.
        // Nothing is looked for here (no login shell is asked): the ROOT found last is the one, and before anything
        // was found, nothing is noted.
        private static bool LookAtBridge()
        {
            string seen = BridgeFileNow();
            if (seen == null) return false; // the tools not looked for yet, or the file could not be looked at: at the next look
            bool changed = bridgeSeen != null && seen != bridgeSeen;
            if (changed) bridgeChanges++;
            bridgeSeen = seen;
            return changed;
        }

        // The bridge's file as it is now ("path|time", "none" when ROOT or its bridge is not found), or null before
        // the tools were looked for, or when it cannot be looked at.
        private static string BridgeFileNow()
        {
            if (tools == null) return null;
            tools.TryGetValue("root", out Tool root);
            string path = BridgePathFor(root);
            try
            {
                return path != null && File.Exists(path) ? path + "|" + File.GetLastWriteTimeUtc(path).Ticks : "none";
            }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>
        /// What the bridge said is asked again at the next use — what it can do, the particle table, ROOT's palettes
        /// if none were found — without looking for the tools again (see <see cref="Refresh()"/>): after a failure
        /// that may have passed.
        /// </summary>
        public static void AskBridgeAgain() => ForgetBridge();

        private static void ForgetBridge()
        {
            bridgeForgotten++;
            bridgeChanges++;
            // Counted here: the file as it is now is the one asked again, and a later look counts only a newer one.
            // (When it cannot be looked at, the next look notes it as it is then.)
            bridgeSeen = BridgeFileNow();
            bridgeLookedAt = double.NegativeInfinity;
        }

        /// <summary>
        /// What the built bridge reports about itself, or null if there is none or it will not run. Asked once — a
        /// bridge that does not answer too, or it would be started again at every drawing of a window — and again
        /// once it may have changed: its file written again (built here or elsewhere), asked again
        /// (<see cref="AskBridgeAgain"/>), or ROOT looked for again on request or found somewhere else.
        /// </summary>
        public static Capabilities BridgeCapabilities
        {
            get
            {
                string path = BridgePath;
                if (path == null || !File.Exists(path)) return null;
                string asked = path + "|" + File.GetLastWriteTimeUtc(path).Ticks;
                if (bridgeCapabilitiesFor == asked && bridgeCapabilitiesAt == bridgeForgotten) return bridgeCapabilities;
                bridgeCapabilities = Capabilities.Query(path, out BridgeResult failure);
                bridgeCapabilitiesFor = asked;
                bridgeCapabilitiesAt = bridgeForgotten;
                if (bridgeCapabilities == null && failure != null)
                    Debug.LogWarning($"RootView: the bridge at {path} did not answer: {failure.Error}\n{failure.Stderr}\nAsked again after {Where.ReportToConsole} or {Where.BuildBridge}.");
                return bridgeCapabilities;
            }
        }

        /// <summary>Whether the bridge is built, answers, and runs a command.</summary>
        public static bool BridgeSupports(string command) => BridgeCapabilities?.Supports(command) ?? false;

        /// <summary>Whether the bridge is built, answers, and has a feature (a library of ROOT's, a way of drawing).</summary>
        public static bool BridgeHas(string feature) => BridgeCapabilities?.Has(feature) ?? false;

        /// <summary>Runs a bridge command with the discovered bridge.</summary>
        public static BridgeResult RunBridge(params string[] arguments)
        {
            string path = BridgePath;
            if (path == null)
                return new BridgeResult { Error = "ROOT was not found, so there is no bridge. Open ROOT > Toolchain > Report To Console." };
            if (!File.Exists(path))
                return new BridgeResult { Error = "The bridge has not been built for this ROOT yet. Use " + Where.BuildBridge + "." };
            return BridgeClient.Run(path, GeometryUnits.Arguments(arguments));
        }

        /// <summary>
        /// Runs a bridge command without holding up the editor. ROOT can take tens of seconds on a
        /// large detector, and an editor whose main thread is waiting on a child process looks dead
        /// to everything talking to it. The bridge's location is resolved here, on the calling
        /// (main) thread; only the waiting happens elsewhere.
        /// </summary>
        public static System.Threading.Tasks.Task<BridgeResult> RunBridgeAsync(params string[] arguments)
        {
            string path = BridgePath;
            if (path == null || !File.Exists(path)) return System.Threading.Tasks.Task.FromResult(RunBridge(arguments));
            arguments = GeometryUnits.Arguments(arguments);
            return System.Threading.Tasks.Task.Run(() => BridgeClient.Run(path, arguments, 30 * 60 * 1000));
        }

        /// <summary>
        /// Builds the bridge against the discovered ROOT by running the package's build script.
        /// Returns the script's combined output; <paramref name="succeeded"/> says how it went.
        /// </summary>
        public static string BuildBridge(out bool succeeded, bool runTests = false)
        {
            succeeded = false;
            ProcessStartInfo start = PrepareBuild(runTests, out string problem);
            if (start == null) return problem;
            (bool ok, string log) = BridgeBuild.Run(start);
            succeeded = ok;
            ForgetBridge();
            return log;
        }

        /// <summary>
        /// The same build without waiting for it: the editor stays usable, the build shows in its background
        /// tasks, and <paramref name="then"/> is told on the editor's thread whether it worked, with its output.
        /// False (and why) if it cannot start.
        /// </summary>
        public static bool BuildBridgeInBackground(Action<bool, string> then, out string problem)
        {
            if (BridgeBuild.Running) { problem = "A bridge is already being built (" + BridgeBuild.What + ")."; return false; }
            ProcessStartInfo start = PrepareBuild(false, out problem);
            if (start == null) return false;
            return BridgeBuild.Start("the bridge to ROOT", start, (ok, log) =>
            {
                ForgetBridge();
                then?.Invoke(ok, log);
            });
        }

        // What the build runs, made on the editor's thread (it asks Unity where the package is).
        private static ProcessStartInfo PrepareBuild(bool runTests, out string problem)
        {
            problem = null;
            Tool root = Get("root"), cmake = Get("cmake"), ninja = Get("ninja");
            if (root == null || !root.Found) { problem = "ROOT was not found (no root-config). " + MissingHint("root"); return null; }
            if (cmake == null || !cmake.Found) { problem = "CMake was not found. " + MissingHint("cmake"); return null; }
            string script = System.IO.Path.Combine(NativeSourceDirectory, "build.sh");
            if (!File.Exists(script)) { problem = "The bridge's sources were not found at " + NativeSourceDirectory; return null; }

            var start = new ProcessStartInfo
            {
                FileName = "/bin/bash",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            start.ArgumentList.Add(script);
            start.ArgumentList.Add("--root-config");
            start.ArgumentList.Add(root.Path);
            start.ArgumentList.Add("--var");
            start.ArgumentList.Add(VarDirectory);
            if (runTests) start.ArgumentList.Add("--test");

            // The script finds cmake and ninja on PATH; give it the directories they were found in,
            // ahead of whatever minimal PATH the editor has.
            var path = new List<string> { System.IO.Path.GetDirectoryName(cmake.Path) };
            if (ninja != null && ninja.Found) path.Add(System.IO.Path.GetDirectoryName(ninja.Path));
            path.Add(Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin");
            start.Environment["PATH"] = string.Join(":", path.Distinct());

            return start;
        }

        // ---- discovery -------------------------------------------------------------------------

        private static Tool Discover(Spec spec, ToolchainSettings settings)
        {
            var tool = new Tool { Key = spec.Key, Executable = spec.Executable, Purpose = spec.Purpose, Required = spec.Required };

            if (settings.Overrides.TryGetValue(spec.Key, out string forced) && IsExecutable(forced))
            {
                tool.Path = forced;
                tool.FoundVia = "override";
            }
            if (!tool.Found && spec.EnvironmentHint != null)
            {
                string home = Environment.GetEnvironmentVariable(spec.EnvironmentHint);
                if (!string.IsNullOrEmpty(home))
                {
                    string candidate = System.IO.Path.Combine(home, spec.EnvironmentSubdir ?? string.Empty, spec.Executable);
                    if (IsExecutable(candidate))
                    {
                        tool.Path = candidate;
                        tool.FoundVia = $"environment ({spec.EnvironmentHint})";
                    }
                }
            }
            if (!tool.Found)
            {
                string onPath = SearchPath(spec.Executable, Environment.GetEnvironmentVariable("PATH"));
                if (onPath != null)
                {
                    tool.Path = onPath;
                    tool.FoundVia = "PATH";
                }
            }
            if (!tool.Found)
            {
                string viaShell = SearchPath(spec.Executable, LoginShellPath());
                if (viaShell != null)
                {
                    tool.Path = viaShell;
                    tool.FoundVia = "login shell";
                }
            }
            if (!tool.Found) return tool;

            if (spec.VersionArgs != null) tool.Version = CleanVersion(Ask(tool.Path, spec.VersionArgs));
            if (spec.PrefixArgs != null)
            {
                // Tools report their prefix however they computed it ("<bin>/.." is common).
                string prefix = FirstLine(Ask(tool.Path, spec.PrefixArgs));
                tool.Prefix = string.IsNullOrEmpty(prefix) ? null : System.IO.Path.GetFullPath(prefix);
            }
            if (spec.FeatureArgs != null)
                tool.Features = (Ask(tool.Path, spec.FeatureArgs) ?? string.Empty)
                    .Split(new[] { ' ', '\n', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            return tool;
        }

        private static bool IsExecutable(string path) => !string.IsNullOrEmpty(path) && File.Exists(path);

        /// <summary>The PATH a terminal of the user's would have (the editor's own is short when started from the Finder); the editor's if it cannot be asked.</summary>
        public static string TerminalPath => LoginShellPath() ?? Environment.GetEnvironmentVariable("PATH");

        /// <summary>
        /// A program by its name, where the editor's PATH or a terminal's has it;
        /// a path is taken as it is. Null if it is not on this computer.
        /// </summary>
        public static string Find(string program)
        {
            if (string.IsNullOrEmpty(program)) return null;
            if (program.IndexOf(System.IO.Path.DirectorySeparatorChar) >= 0) return File.Exists(program) ? program : null;
            return SearchPath(program, Environment.GetEnvironmentVariable("PATH")) ?? SearchPath(program, LoginShellPath());
        }

        private static string SearchPath(string executable, string pathVariable)
        {
            if (string.IsNullOrEmpty(pathVariable)) return null;
            foreach (string directory in pathVariable.Split(System.IO.Path.PathSeparator))
            {
                if (directory.Length == 0) continue;
                string candidate = System.IO.Path.Combine(directory, executable);
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }

        /// <summary>
        /// The PATH a terminal would have. Asked of the user's own shell, run as a login and
        /// interactive shell so that both profile and rc files are read; the value is fenced with
        /// markers because such a shell may print anything else it likes.
        /// </summary>
        private static string LoginShellPath()
        {
            if (loginShellPathAsked) return loginShellPath;
            loginShellPathAsked = true;
            string shell = Environment.GetEnvironmentVariable("SHELL");
            if (string.IsNullOrEmpty(shell) || !File.Exists(shell)) shell = "/bin/zsh";
            if (!File.Exists(shell)) shell = "/bin/bash";
            if (!File.Exists(shell)) return null;

            const string open = "__ROOTVIEW_PATH_BEGIN__", close = "__ROOTVIEW_PATH_END__";
            string output = Ask(shell, new[] { "-l", "-i", "-c", $"printf '{open}%s{close}' \"$PATH\"" }, 15_000);
            if (output == null) return null;
            int a = output.IndexOf(open, StringComparison.Ordinal), b = output.IndexOf(close, StringComparison.Ordinal);
            if (a < 0 || b <= a) return null;
            loginShellPath = output.Substring(a + open.Length, b - a - open.Length);
            return loginShellPath;
        }

        /// <summary>Runs a program and returns what it printed on stdout, or null if it could not be run.</summary>
        internal static string Ask(string executable, string[] arguments, int timeoutMs = 10_000)
        {
            var start = new ProcessStartInfo
            {
                FileName = executable,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                CreateNoWindow = true,
            };
            foreach (string argument in arguments) start.ArgumentList.Add(argument);
            var output = new StringBuilder();
            try
            {
                using (var process = new Process { StartInfo = start })
                {
                    process.OutputDataReceived += (_, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
                    process.ErrorDataReceived += (_, e) => { };
                    process.Start();
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    process.StandardInput.Close();
                    if (!process.WaitForExit(timeoutMs))
                    {
                        try { process.Kill(); } catch (InvalidOperationException) { }
                        return null;
                    }
                    process.WaitForExit();
                }
            }
            catch (Exception failure) when (failure is System.ComponentModel.Win32Exception || failure is InvalidOperationException)
            {
                return null;
            }
            lock (output) return output.ToString();
        }

        private static string FirstLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            foreach (string line in text.Split('\n'))
            {
                string trimmed = line.Trim();
                if (trimmed.Length > 0) return trimmed;
            }
            return null;
        }

        /// <summary>
        /// The version number out of whatever a tool prints: "6.39.01", "cmake version 3.30.3".
        /// ROOT writes patch levels with a slash on older
        /// releases ("6.28/04"); that becomes a dot so the version can name a directory.
        /// </summary>
        private static string CleanVersion(string text)
        {
            string line = FirstLine(text);
            if (line == null) return null;
            foreach (string word in line.Split(' ', ','))
            {
                string candidate = word.Trim().Replace('/', '.');
                if (candidate.Length > 0 && char.IsDigit(candidate[0]) && candidate.Contains(".")) return candidate;
            }
            return line.Replace('/', '.');
        }

        private static string MissingHint(string key) =>
            $"Install it, or point RootView at it by adding \"{key}\": \"/full/path\" under \"overrides\" in {ToolchainSettings.FilePath}.";

        // ---- reporting -------------------------------------------------------------------------

        /// <summary>A plain-text account of what was found, for the console and the MCP tool.</summary>
        public static string Report()
        {
            var text = new StringBuilder();
            text.AppendLine("RootView toolchain");
            foreach (Tool tool in Tools)
            {
                if (tool.Found)
                {
                    text.Append($"  {tool.Key,-9} {tool.Version ?? "?",-10} {tool.Path}  (via {tool.FoundVia})");
                    if (tool.Features.Length > 0) text.Append($"  [{tool.Features.Length} features]");
                    text.AppendLine();
                }
                else
                {
                    text.AppendLine($"  {tool.Key,-9} {(tool.Required ? "MISSING" : "not found"),-10} {tool.Executable}: {tool.Purpose}");
                }
            }
            string bridge = BridgePath;
            if (bridge == null) text.AppendLine("  bridge    none       (needs ROOT)");
            else if (!File.Exists(bridge)) text.AppendLine($"  bridge    not built  {bridge}");
            else
            {
                Capabilities c = BridgeCapabilities;
                if (c == null) text.AppendLine($"  bridge    BROKEN     {bridge}");
                else
                {
                    text.AppendLine($"  bridge    {c.BridgeVersion,-10} {bridge}");
                    text.AppendLine($"            protocol {c.Protocol}, ROOT {c.RootRuntimeVersion}, features: {string.Join(", ", c.Features.OrderBy(f => f))}");
                    if (c.Problem != null) text.AppendLine("            PROBLEM: " + c.Problem);
                }
            }
            return text.ToString();
        }

        /// <summary>What was looked for, and where, written to the Console.</summary>
        [MenuItem("ROOT/Toolchain/Report To Console", priority = 20)]
        internal static void ReportToConsole()
        {
            Refresh();
            Debug.Log(Report());
        }

        /// <summary>Builds the bridge to ROOT in the background; how it went is said in the Console.</summary>
        [MenuItem("ROOT/Toolchain/Build Bridge", priority = 21)]
        internal static void BuildBridgeAsked()
        {
            Refresh();
            if (!BuildBridgeInBackground((ok, log) =>
                {
                    if (ok) Debug.Log("RootView: bridge built.\n" + Report() + "\n" + log);
                    else Debug.LogError("RootView: the bridge did not build.\n" + log);
                }, out string problem))
                Debug.LogError("RootView: the bridge was not built. " + problem);
        }

        [MenuItem("ROOT/Toolchain/Build Bridge", true)]
        private static bool BuildBridgeMenuValidate() => !BridgeBuild.Running;
    }

    /// <summary>
    /// The bridge's file looked at between the editor's events, while something reads
    /// <see cref="Toolchain.BridgeChanges"/>: a bridge built again in a terminal is asked again, and the windows that
    /// showed what it said before draw again.
    /// </summary>
    [InitializeOnLoad]
    internal static class BridgeWatch
    {
        static BridgeWatch()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess() || UnityEngine.Application.isBatchMode) return;
            EditorApplication.update -= Toolchain.WatchBridge;
            EditorApplication.update += Toolchain.WatchBridge;
        }
    }

    /// <summary>
    /// Per-user choices and state — where tools are, what was last open — kept in UserSettings (which is not committed): where a
    /// tool is on this machine is nobody else's business and must never reach the repository.
    /// </summary>
    [Serializable]
    public sealed class ToolchainSettings
    {
        /// <summary>Tool key to full path of its executable, for tools that should not be searched for.</summary>
        [JsonProperty("overrides")]
        public Dictionary<string, string> Overrides = new Dictionary<string, string>();

        /// <summary>The geometry bundle last shown, relative to the project, so it can be put back after a restart.</summary>
        [JsonProperty("lastBundle")]
        public string LastBundle;

        [JsonProperty("lastVisLevel")]
        public int LastVisLevel = -1;

        /// <summary>
        /// Scene objects hidden in the Scene view while a detector is shown, as global object ids,
        /// so that closing the detector shows exactly those again and nothing the user hid.
        /// </summary>
        [JsonProperty("hiddenForDetector")]
        public List<string> HiddenForDetector = new List<string>();

        /// <summary>
        /// How the transient detector was last being looked at: its cuts, exploded view and axis.
        /// The view component is not saved with any scene, so this is where it lives between sessions.
        /// </summary>
        [JsonProperty("view")]
        public SavedView View;

        /// <summary>
        /// Where the far views begin along the beam, cm: "Far +z" frames the parts lying wholly beyond
        /// <see cref="FarForwardFromCm"/>, "Far −z" those wholly before <see cref="FarBackwardFromCm"/>
        /// (a negative number). 0: from the detector — twice the half-length of the widest part about
        /// the collision point.
        /// </summary>
        [JsonProperty("farForwardFromCm")] public double FarForwardFromCm;
        [JsonProperty("farBackwardFromCm")] public double FarBackwardFromCm;

        public sealed class SavedView
        {
            [JsonProperty("axis")] public string Axis = "Auto";
            [JsonProperty("sectional")] public bool Sectional;
            [JsonProperty("openingDegrees")] public float OpeningDegrees = 90f;
            [JsonProperty("rotationDegrees")] public float RotationDegrees;
            [JsonProperty("followOffsetDegrees")] public float FollowOffsetDegrees;
            [JsonProperty("openingSide")] public int OpeningSide = 1;
            [JsonProperty("followCamera")] public bool FollowCamera = true;
            [JsonProperty("sectionAxes")] public string SectionAxes = "Auto";
            [JsonProperty("planeOffset")] public float PlaneOffset;
            [JsonProperty("planeFlip")] public bool PlaneFlip;
            [JsonProperty("outlineRemoved")] public bool OutlineRemoved;
            [JsonProperty("outlineInner")] public bool OutlineInner = true;
            [JsonProperty("hasGrid")] public bool HasGrid;
            [JsonProperty("gridFloor")] public bool GridFloor = true;
            [JsonProperty("gridAcross")] public bool GridAcross;
            [JsonProperty("gridAlong")] public bool GridAlong;
            [JsonProperty("floorHeight")] public float FloorHeight;
            [JsonProperty("gridFacing")] public bool GridFacing = true;
            [JsonProperty("outlineColour")] public string OutlineColour = "FFFFFF";
            [JsonProperty("outlineDash")] public float OutlineDash = 9f;
            [JsonProperty("outlineOpacity")] public float OutlineOpacity = 0.8f;
            [JsonProperty("cameraCut")] public bool CameraCut;
            [JsonProperty("cameraCutDistance")] public float CameraCutDistance = 1f;
            [JsonProperty("exploded")] public bool Exploded;
            [JsonProperty("separation")] public float Separation = 0.6f;
            [JsonProperty("explodeAxis")] public string ExplodeAxis = "Auto";
            [JsonProperty("explosionSeconds")] public float ExplosionSeconds = RootView.Rendering.DetectorView.DefaultExplosionSeconds;
            /// <summary>Where the human figure stands (the detector object's frame, metres), for which bundle, and the cut it carries.</summary>
            [JsonProperty("figureFor")] public string FigureFor;
            [JsonProperty("figurePosition")] public float[] FigurePosition;
            [JsonProperty("figureCut")] public bool FigureCut;
            [JsonProperty("figureCutRadius")] public float FigureCutRadius = 1.5f;
            /// <summary>The figure's cut's shape (0 sphere, 1 box, 2 cylinder) and, for a box or cylinder, its proportions.</summary>
            [JsonProperty("figureCutShape")] public int FigureCutShape;
            [JsonProperty("figureCutProportions")] public float[] FigureCutProportions = { 1f, 1f, 1f };
        }

        /// <summary>The magnetic field in use: none, uniform, or a map file.</summary>
        [JsonProperty("field")]
        public SavedField Field;

        public sealed class SavedField
        {
            [JsonProperty("source")] public FieldSource Source = FieldSource.None;
            /// <summary>Uniform: along +z, tesla; optionally only inside a cylinder (cm).</summary>
            [JsonProperty("tesla")] public double Tesla = 1;
            [JsonProperty("limited")] public bool Limited;
            [JsonProperty("radiusCm")] public double RadiusCm = 160;
            [JsonProperty("halfLengthCm")] public double HalfLengthCm = 200;
            /// <summary>Map: the file, and what multiplies it.</summary>
            [JsonProperty("mapPath")] public string MapPath;
            [JsonProperty("scale")] public double Scale = 1;
            /// <summary>Whether the field is drawn in the scene, and how strongly.</summary>
            [JsonProperty("show")] public bool Show = true;
            [JsonProperty("opacity")] public float Opacity = 0.35f;
            [JsonProperty("lines")] public int Lines = 24;
            /// <summary>Isolines, haze or both; the tesla between isolines; their width; the wash between them; the slice they are on.</summary>
            [JsonProperty("look")] public int Look;
            [JsonProperty("isoStep")] public float IsoStep = 0.25f;
            [JsonProperty("isoWidth")] public float IsoWidth = 1.5f;
            [JsonProperty("sliceWash")] public float SliceWash;
            [JsonProperty("slicePlane")] public int SlicePlane = 3; // on the section's cut faces
            /// <summary>
            /// The magnets a detector description defines (a beamline's dipoles and quadrupoles), as
            /// DD4hep evaluated them (dd4hep_fields.C → JSON), added to the field above when on.
            /// </summary>
            [JsonProperty("magnetsPath")] public string MagnetsPath;
            [JsonProperty("magnets")] public bool Magnets = true;
            /// <summary>Whether each magnet's field region is drawn in the scene.</summary>
            [JsonProperty("showMagnets")] public bool ShowMagnets = true;
            /// <summary>Each magnet's name and kind written beside it.</summary>
            [JsonProperty("magnetLabels")] public bool MagnetLabels = true;
            /// <summary>
            /// Further maps added to the field — a dipole's or a quadrupole's own map, standing where its
            /// magnet stands and turned with it (the B0 dipole, the luminosity monitor's): each a file,
            /// where its origin is (cm, detector frame), how it is turned (degrees about x, then y, then z)
            /// and what multiplies it.
            /// </summary>
            [JsonProperty("furtherMaps")] public List<FurtherMap> FurtherMaps = new List<FurtherMap>();
            /// <summary>The palette everything coloured by a value is drawn through (one of ROOT's, by name); empty: ROOT's default.</summary>
            [JsonProperty("palette")] public string Palette = string.Empty;
            /// <summary>Field lines: drawn or not, and how many start points.</summary>
            [JsonProperty("fieldLines")] public bool FieldLines;
            [JsonProperty("fieldLineCount")] public int FieldLineCount = 16;
            /// <summary>The value of each isoline written beside it in the Scene view.</summary>
            [JsonProperty("isoLabels")] public bool IsoLabels = true;
            /// <summary>The isolines themselves (lines of equal |B| on the slice); off with the haze off, only the field lines (if on) are drawn.</summary>
            [JsonProperty("isolines")] public bool Isolines = true;
        }

        public sealed class FurtherMap
        {
            [JsonProperty("path")] public string Path = string.Empty;
            [JsonProperty("on")] public bool On = true;
            [JsonProperty("originCm")] public double[] OriginCm = { 0, 0, 0 };
            [JsonProperty("turnDegrees")] public double[] TurnDegrees = { 0, 0, 0 };
            [JsonProperty("scale")] public double Scale = 1;
        }

        /// <summary>How Geant4 is run from here.</summary>
        [JsonProperty("geant4")]
        public SavedGeant4 Geant4;

        public sealed class SavedGeant4
        {
            [JsonProperty("physicsList")] public string PhysicsList = "FTFP_BERT";
            [JsonProperty("seed")] public long Seed = 1;
            /// <summary>Secondaries born with less kinetic energy than this are not recorded as particles (their deposits still are).</summary>
            [JsonProperty("minKineticMeV")] public double MinKineticMeV = 10;
            /// <summary>Nothing is followed beyond this time, ns (0: no end).</summary>
            [JsonProperty("maxTimeNs")] public double MaxTimeNs = 200;
            /// <summary>Simulate without the parts that are hidden in the scene.</summary>
            [JsonProperty("withoutHidden")] public bool WithoutHidden = true;
            /// <summary>
            /// Which simulation: "geant4", RootView's own run of the discovered Geant4 on the geometry as
            /// shown; or "npsim" / "ddsim", the user's own (their experiment's DD4hep description) — never
            /// installed by RootView, found on PATH or where the user says (the toolchain's override of that name).
            /// </summary>
            [JsonProperty("simulator")] public string Simulator = "geant4";
            /// <summary>Threads Geant4 runs events on (0: one for each core). Several events go in parallel; one event stays on one thread.</summary>
            [JsonProperty("threads")] public int Threads;
            /// <summary>A script sourced before npsim runs (the geometry's own setup script, or a container shell's); empty: npsim as found.</summary>
            [JsonProperty("npsimSetup")] public string NpsimSetup = string.Empty;
            /// <summary>The detector's compact XML for npsim; empty: $DETECTOR_PATH/$DETECTOR_CONFIG.xml from the setup.</summary>
            [JsonProperty("npsimCompact")] public string NpsimCompact = string.Empty;
        }

        /// <summary>Field map files used lately, newest first, as full paths.</summary>
        [JsonProperty("recentFields")]
        public List<string> RecentFields = new List<string>();

        /// <summary>Geometry files opened lately, newest first, as full paths.</summary>
        [JsonProperty("recentGeometry")]
        public List<string> RecentGeometry = new List<string>();

        public static string FilePath => System.IO.Path.Combine(Toolchain.ProjectDirectory, "UserSettings", "RootView.json");

        /// <summary>The last good copy, kept beside the file by every save.</summary>
        public static string BackupPath => FilePath + ".bak";

        public static ToolchainSettings Load()
        {
            if (!File.Exists(FilePath))
            {
                // Gone, though a good copy was kept: something removed the file (it happened twice on
                // 2026-10-07, around test runs, by a hand not found). The copy is taken and put back,
                // rather than starting from defaults that the next save would write over everything.
                if (File.Exists(BackupPath) && TryRead(BackupPath, out ToolchainSettings kept, out _))
                {
                    Debug.LogWarning($"RootView: {FilePath} was missing; the last good copy ({BackupPath}, {File.GetLastWriteTime(BackupPath):yyyy-MM-dd HH:mm:ss}) is used and put back.");
                    try { File.Copy(BackupPath, FilePath, false); }
                    catch (IOException) { }
                    return kept;
                }
                return new ToolchainSettings();
            }
            // Asked for on every drawing of a window: the file is read again only when it has changed.
            // (Each caller still gets settings of its own to change and save: only the reading is spared.)
            var stamp = new FileInfo(FilePath);
            if (readText != null && readAt == stamp.LastWriteTimeUtc && readLength == stamp.Length && TryParse(readText, out ToolchainSettings again, out _)) return again;
            if (TryRead(FilePath, out ToolchainSettings loaded, out string problem)) return loaded;
            // The file is there but cannot be read — empty, cut short, mangled. Read as "no settings"
            // it once lost every setting at the next save (2026-10-07: the Geant4 override, the
            // field, the last geometry): the last good copy is taken instead, and said so.
            if (File.Exists(BackupPath) && TryRead(BackupPath, out ToolchainSettings backup, out _))
            {
                Debug.LogWarning($"RootView: {FilePath} could not be read ({problem}); the last good copy ({BackupPath}) is used.");
                return backup;
            }
            Debug.LogWarning($"RootView: {FilePath} could not be read ({problem}), and there is no good copy: the settings start from their defaults.");
            return new ToolchainSettings();
        }

        private static string readText;
        private static DateTime readAt;
        private static long readLength;

        private static bool TryRead(string path, out ToolchainSettings read, out string problem)
        {
            read = null;
            problem = null;
            try
            {
                var stamp = new FileInfo(path);
                DateTime at = stamp.LastWriteTimeUtc;
                long length = stamp.Length;
                string text = File.ReadAllText(path);
                if (!TryParse(text, out read, out problem)) return false;
                if (path == FilePath) { readText = text; readAt = at; readLength = length; }
                return true;
            }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException)
            {
                problem = failure.Message;
                return false;
            }
        }

        private static bool TryParse(string text, out ToolchainSettings read, out string problem)
        {
            read = null;
            problem = null;
            try
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    problem = "it is empty";
                    return false;
                }
                read = JsonConvert.DeserializeObject<ToolchainSettings>(text);
                if (read == null)
                {
                    problem = "it holds no settings";
                    return false;
                }
                read.Overrides ??= new Dictionary<string, string>();
                read.HiddenForDetector ??= new List<string>();
                read.RecentGeometry ??= new List<string>();
                read.RecentFields ??= new List<string>();
                return true;
            }
            catch (JsonException failure)
            {
                problem = failure.Message;
                return false;
            }
        }

        /// <summary>
        /// Written beside and moved into place, so that the file is never seen half written; the copy
        /// it replaces is kept as <see cref="BackupPath"/> if it was good.
        ///
        /// Never from an asset import worker. Unity runs background processes for the project
        /// (AssetImportWorker…) that load the editor's code and run its start-up hooks; RootView's
        /// ran there too — they showed the detector in each worker, and saved the view each had
        /// read at start-up. Two processes saving at once, one deleted the file the other had just
        /// moved into place and then found its own gone: UserSettings/RootView.json vanished
        /// (twice on 2026-10-07; seen in Logs/AssetImportWorker3.log as FileNotFoundException on
        /// RootView.json.partial), and the view kept going back to old values. Every start-up hook
        /// of RootView now returns at once in a worker, and saving is refused there as well.
        /// </summary>
        public void Save()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            // Where the save came from, for the record that is kept while the file's disappearance is not understood.
            string caller = new System.Diagnostics.StackTrace(1, false).GetFrame(0)?.GetMethod() is System.Reflection.MethodBase m ? m.DeclaringType?.Name + "." + m.Name : "?";
            SettingsFileWatch.Note("save from " + caller);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath));
            string partial = FilePath + ".partial";
            File.WriteAllText(partial, JsonConvert.SerializeObject(this, Formatting.Indented));
            if (File.Exists(FilePath) && TryRead(FilePath, out _, out _)) File.Copy(FilePath, BackupPath, true);
            // put in place in one step: there is no moment at which the file is not there
            if (File.Exists(FilePath)) File.Replace(partial, FilePath, null);
            else File.Move(partial, FilePath);
            readText = null;
            if (!File.Exists(FilePath)) SettingsFileWatch.Note("SAVE ENDED WITHOUT THE FILE");
        }
    }
}
