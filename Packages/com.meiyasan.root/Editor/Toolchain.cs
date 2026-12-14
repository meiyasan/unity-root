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

        /// <summary>
        /// The environment it was found in, when that is not the editor's: the login shell's after the user's
        /// "toolsSetUp" (a conda environment activated), when its override's path was read there. Null: the editor's.
        /// What it runs (the bridge to ROOT, its build) runs in it, as from a terminal where the set-up was sourced.
        /// </summary>
        public Dictionary<string, string> Environment;
    }

    /// <summary>
    /// A tool RootView looks for, and how it is asked about itself: the package's own (ROOT, cmake, ninja, Geant4) and
    /// those a project's code registers (<see cref="Toolchain.Register"/>), such as an experiment's programs, which the
    /// package never names.
    /// </summary>
    public sealed class ToolSpec
    {
        /// <summary>How RootView refers to it ("root", "geant4"), and its name under "overrides" in the user's settings.</summary>
        public string Key;

        /// <summary>The executable looked for: "root-config".</summary>
        public string Executable;

        /// <summary>The environment variable that conventionally points at its installation ("ROOTSYS"), and the folder under it that holds the executable ("bin"); null: none.</summary>
        public string EnvironmentHint, EnvironmentSubdir;

        /// <summary>What it is needed for, shown when it is missing. A tool registered without one says who registered it ("registered by the experiment X").</summary>
        public string Purpose;

        /// <summary>Who registered it, as the report names it ("X": "Registered by X"); null: RootView's own, or, for a tool registered, the project's.</summary>
        public string Owner;

        /// <summary>What it is asked to print its version, its install prefix and its features; null: not asked.</summary>
        public string[] VersionArgs, PrefixArgs, FeatureArgs;

        /// <summary>RootView cannot do without it: while it is missing, it is looked for again now and then.</summary>
        public bool Required;

        // A copy that later changes to this one do not reach.
        internal ToolSpec Copy()
        {
            var copy = (ToolSpec)MemberwiseClone();
            copy.VersionArgs = (string[])VersionArgs?.Clone();
            copy.PrefixArgs = (string[])PrefixArgs?.Clone();
            copy.FeatureArgs = (string[])FeatureArgs?.Clone();
            return copy;
        }
    }

    /// <summary>
    /// Finds ROOT, Geant4 and the build tools on this machine, each time it is asked; and the programs a project's code
    /// registers (<see cref="Register"/>), an experiment's own, which the package never names.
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
        // The package's own rows: what to look for and how to ask each tool about itself. Adding a tool of RootView's
        // is adding a row; an experiment's programs are registered by the project's own code (Register), never here.
        private static readonly ToolSpec[] BuiltIn =
        {
            new ToolSpec { Key = "root", Executable = "root-config", EnvironmentHint = "ROOTSYS", EnvironmentSubdir = "bin",
                           VersionArgs = new[] { "--version" }, PrefixArgs = new[] { "--prefix" }, FeatureArgs = new[] { "--features" },
                           Required = true, Purpose = "reads geometry, events and histograms; the bridge is built against it" },
            new ToolSpec { Key = "cmake", Executable = "cmake", VersionArgs = new[] { "--version" },
                           Required = true, Purpose = "builds the bridge" },
            new ToolSpec { Key = "ninja", Executable = "ninja", VersionArgs = new[] { "--version" },
                           Purpose = "faster bridge builds (optional; make is used otherwise)" },
            new ToolSpec { Key = "geant4", Executable = "geant4-config", EnvironmentHint = "G4INSTALL", EnvironmentSubdir = "bin",
                           VersionArgs = new[] { "--version" }, PrefixArgs = new[] { "--prefix" },
                           Purpose = "simulates events in the detector through its own bridge (needs a Geant4 built with GDML; optional)" },
        };

        // The rows registered, in the order they were first registered (registered again, a tool keeps its place).
        private static readonly List<ToolSpec> registered = new List<ToolSpec>();

        // Every row: the package's own, then those registered.
        private static IEnumerable<ToolSpec> Specs => BuiltIn.Concat(registered);

        private static Dictionary<string, Tool> tools;
        private static string loginShellPath;
        private static bool loginShellPathAsked;

        /// <summary>
        /// The tools as last discovered: the package's own, then those registered. Discovers on first use; a tool
        /// registered since is looked for now.
        /// </summary>
        public static IReadOnlyCollection<Tool> Tools
        {
            get
            {
                if (tools == null) Recall();
                var listed = new List<Tool>();
                foreach (ToolSpec spec in Specs)
                    listed.Add(tools.TryGetValue(spec.Key, out Tool tool) && tool != null ? tool : LookFor(spec));
                return listed;
            }
        }

        /// <summary>
        /// A tool, by its key: looked for at its first use (one registered since the others were, alone). Null when
        /// RootView knows nothing of that key: neither one of its own nor registered.
        /// </summary>
        public static Tool Get(string key)
        {
            ToolSpec spec = SpecOf(key);
            if (spec == null) return null;
            if (tools == null) Recall();
            if (!tools.TryGetValue(key, out Tool tool) || tool == null) tool = LookFor(spec);
            // A tool that was not found is looked for again, now and then: a discovery made while the
            // machine was asleep or the login shell slow to answer found nothing, and "ROOT is not
            // installed" then stood until the editor was restarted (ten tests inconclusive after a
            // run that had slept). Not on every call: asking a login shell takes a moment.
            // Only for what RootView cannot do without (ROOT, cmake): an optional tool that is not installed
            // stays so until Refresh is asked for — looked for again every half minute from a window's
            // drawing, it froze the editor each time for as long as a login shell takes to answer.
            if (!tool.Found && spec.Required && UnityEditor.EditorApplication.timeSinceStartup - lastRetry > RetrySeconds)
            {
                lastRetry = UnityEditor.EditorApplication.timeSinceStartup;
                Refresh(false);
                tools.TryGetValue(key, out tool);
            }
            return tool;
        }

        /// <summary>
        /// What was found of a tool, without looking for anything: for drawing, where a login shell must never be waited
        /// for. Null when it was never looked for in this session of the editor, or RootView knows nothing of that key.
        /// </summary>
        public static Tool Peek(string key)
        {
            if (SpecOf(key) == null) return null;
            if (tools == null && !peeked)
            {
                peeked = true; // the session's discovery taken up, once, if it stands: nothing is looked for here
                RecallKept();
            }
            return tools != null && tools.TryGetValue(key, out Tool tool) ? tool : null;
        }
        private static bool peeked;

        /// <summary>How long a tool that was not found stays so before it is looked for again, seconds.</summary>
        public const double RetrySeconds = 30;
        private static double lastRetry = double.NegativeInfinity;

        // ---- the tools a project registers -------------------------------------------------------

        /// <summary>
        /// Adds a tool for RootView to look for, or replaces the one registered under its key: a project's own programs
        /// (an experiment's simulation, its reconstruction), registered by its code as the editor loads it
        /// ([InitializeOnLoad]). Registering looks for nothing: the tool is looked for as the package's own are (an
        /// override in the user's settings, its environment variable, the editor's PATH, the login shell's), alone at
        /// its first <see cref="Get"/>, or with the others by <see cref="Tools"/>, <see cref="Report"/> and
        /// <see cref="Refresh()"/>. The package's own rows (root, cmake, ninja, geant4) are not replaced.
        /// </summary>
        public static void Register(ToolSpec spec)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            if (string.IsNullOrWhiteSpace(spec.Key)) throw new ArgumentException("A tool registered needs a key.", nameof(spec));
            if (string.IsNullOrWhiteSpace(spec.Executable)) throw new ArgumentException("The tool " + spec.Key + " needs the name of its executable.", nameof(spec));
            if (IsOwn(spec.Key)) throw new ArgumentException(spec.Key + " is one of RootView's own tools: register yours under another key.", nameof(spec));
            ToolSpec kept = spec.Copy();
            // nothing said of what it is for: who registered it is said instead, so that no row of the report stands empty
            if (string.IsNullOrWhiteSpace(kept.Purpose)) kept.Purpose = "registered by " + Registrant(OwnerOf(kept));
            int at = registered.FindIndex(one => one.Key == kept.Key);
            if (at >= 0) registered[at] = kept;
            else registered.Add(kept);
            Reconcile(kept);
        }

        /// <summary>The tools registered (<see cref="Register"/>), in the order they were first registered; the package's own are not among them.</summary>
        public static IReadOnlyList<ToolSpec> Registered => registered.AsReadOnly();

        /// <summary>Takes back a tool a project registered, and what was found of it; false when none is registered under that key.</summary>
        public static bool Unregister(string key)
        {
            int at = registered.FindIndex(one => one.Key == key);
            if (at < 0) return false;
            registered.RemoveAt(at);
            if (tools != null && tools.Remove(key)) KeepDiscovered();
            return true;
        }

        private static bool IsOwn(string key) => Array.Exists(BuiltIn, own => own.Key == key);

        private static ToolSpec SpecOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            foreach (ToolSpec spec in Specs)
                if (spec.Key == key) return spec;
            return null;
        }

        // A tool kept from an earlier look (the session's, or one made before its row was registered again) stands
        // when it was looked for under the same name, and takes the row's purpose of now; looked for under another
        // name, it is looked for again at its first use.
        private static void Reconcile(ToolSpec spec)
        {
            if (tools == null || !tools.TryGetValue(spec.Key, out Tool tool) || tool == null) return;
            if (tool.Executable != spec.Executable)
            {
                tools.Remove(spec.Key);
                return;
            }
            tool.Purpose = spec.Purpose;
            tool.Required = spec.Required;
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
            if (!RecallKept()) Refresh();
        }

        // The session's discovery taken up again, when it stands: it holds the package's own tools (a tool registered
        // since is looked for alone, at its first use), and what was found is still there (an uninstalled ROOT is
        // looked for again). Looks for nothing.
        private static bool RecallKept()
        {
            string kept = UnityEditor.SessionState.GetString(DiscoveredKey, string.Empty);
            if (string.IsNullOrEmpty(kept)) return false;
            try
            {
                var recalled = JsonConvert.DeserializeObject<Dictionary<string, Tool>>(kept);
                if (recalled == null) return false;
                foreach (ToolSpec own in BuiltIn)
                    if (!recalled.ContainsKey(own.Key)) return false;
                foreach (Tool tool in recalled.Values)
                    if (tool == null || (tool.Found && !File.Exists(tool.Path))) return false;
                tools = recalled;
                foreach (ToolSpec spec in Specs) Reconcile(spec);
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        /// <summary>Looks for everything again: the package's own tools and those registered. Call after installing or switching a tool.</summary>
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
            resolvedOverrides.Clear();
            setUpEnvironments.Clear();
            ToolchainSettings settings = ToolchainSettings.Load();
            var found = new Dictionary<string, Tool>();
            foreach (ToolSpec spec in Specs) found[spec.Key] = Discover(spec, settings);
            tools = found;
            if (asked || RootFound() != rootWas) ForgetBridge();
            KeepDiscovered();
        }

        // One tool looked for alone (registered since the others were looked for), and kept with them.
        private static Tool LookFor(ToolSpec spec)
        {
            string rootWas = RootFound();
            Tool tool = Discover(spec, ToolchainSettings.Load());
            tools[spec.Key] = tool;
            if (RootFound() != rootWas) ForgetBridge();
            KeepDiscovered();
            return tool;
        }

        private static void KeepDiscovered()
        {
            try { UnityEditor.SessionState.SetString(DiscoveredKey, JsonConvert.SerializeObject(tools)); }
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
        public static string BridgePath
        {
            get
            {
                Tool root = Get("root");
                string path = BridgePathFor(root);
                // it runs in the found ROOT's environment, whoever starts it (BridgeClient, BridgeSession): set again
                // when ROOT was looked for again
                if (path != null && !ReferenceEquals(root, environmentSetFor))
                {
                    BridgeEnvironment.Set(path, RunEnvironment(root));
                    environmentSetFor = root;
                }
                return path;
            }
        }
        private static Tool environmentSetFor;

        // Where the bridge for a ROOT lives; null without one found, or without its version. Made once for the ROOT found
        // and its version (asked at each pass of a window, the path was made anew each time).
        private static string BridgePathFor(Tool root)
        {
            if (root == null || !root.Found || string.IsNullOrEmpty(root.Version)) return null;
            Tuple<Tool, string, string> kept = bridgePathKept;
            if (kept != null && ReferenceEquals(root, kept.Item1) && root.Version == kept.Item2) return kept.Item3;
            string path = System.IO.Path.Combine(VarDirectory, "install", "root-" + root.Version, "bin", "root-bridge");
            bridgePathKept = Tuple.Create(root, root.Version, path);
            return path;
        }

        // the ROOT the path was made for, its version, and the path: given as one, whichever thread asks
        private static Tuple<Tool, string, string> bridgePathKept;

        /// <summary>
        /// Whether the bridge for the discovered ROOT is built: its file looked at again every two seconds at most
        /// (<see cref="BridgeLookSeconds"/>; the windows ask at each of their passes), and at once after a build or once the
        /// bridge was forgotten (<see cref="AskBridgeAgain"/>, ROOT looked for again).
        /// </summary>
        public static bool BridgeIsBuilt => BridgePath is string path && FileLooks.Of(path, BridgeLookSeconds).IsFile;

        /// <summary>How long what was seen of a bridge's file is kept, seconds: a bridge built in a terminal is seen within that.</summary>
        public const double BridgeLookSeconds = 2.0;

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
        // the bridge asked, and when its file had been written then
        private static string bridgeCapabilitiesFor;
        private static long bridgeCapabilitiesWritten;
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
            if (changed)
            {
                bridgeChanges++;
                FileLooks.Forget(); // what was kept of the bridge's file is not what it is now
            }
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
            FileLooks.Forget(); // the bridge's file is looked at again at the next ask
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
                if (path == null) return null;
                // the file as last seen (BridgeLookSeconds): asked at each pass of a window, it is not looked at each time
                FileLooks.Look file = FileLooks.Of(path, BridgeLookSeconds);
                if (!file.IsFile) return null;
                long written = file.WrittenUtc.Ticks;
                if (bridgeCapabilitiesFor == path && bridgeCapabilitiesWritten == written && bridgeCapabilitiesAt == bridgeForgotten) return bridgeCapabilities;
                bridgeCapabilities = Capabilities.Query(path, out BridgeResult failure);
                bridgeCapabilitiesFor = path;
                bridgeCapabilitiesWritten = written;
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

            // Built in ROOT's environment (a conda environment's compiler and SDK, as ROOT was built with), the script
            // finding cmake and ninja on PATH: the directories they were found in first.
            Dictionary<string, string> environment = RunEnvironment(root);
            foreach (KeyValuePair<string, string> pair in environment) start.Environment[pair.Key] = pair.Value;
            var path = new List<string> { System.IO.Path.GetDirectoryName(cmake.Path) };
            if (ninja != null && ninja.Found) path.Add(System.IO.Path.GetDirectoryName(ninja.Path));
            path.AddRange(environment["PATH"].Split(':'));
            start.Environment["PATH"] = string.Join(":", path.Distinct());

            return start;
        }

        // ---- discovery -------------------------------------------------------------------------

        // A row looked for, the same way for the package's own and those registered.
        private static Tool Discover(ToolSpec spec, ToolchainSettings settings)
        {
            var tool = new Tool { Key = spec.Key, Executable = spec.Executable, Purpose = spec.Purpose, Required = spec.Required };

            if (settings.Overrides.TryGetValue(spec.Key, out string written) && ResolvedOverride(written, settings.ToolsSetUp) is string forced && IsExecutable(forced))
            {
                tool.Path = forced;
                tool.FoundVia = "override";
                // read after the set-up: it runs in the environment the set-up makes (conda's ROOT needs its compiler on PATH)
                if (written.IndexOf('$') >= 0 && !string.IsNullOrWhiteSpace(settings.ToolsSetUp))
                {
                    tool.Environment = SetUpEnvironment(settings.ToolsSetUp);
                    if (tool.Environment != null) tool.FoundVia = "override, after toolsSetUp";
                }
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
            $"Install it, or point RootView at it by adding \"{key}\": \"/full/path\" under \"overrides\" in {ToolchainSettings.FilePath} "
            + "(the shell's variables are read: \"$CONDA_PREFIX/bin/…\", after the lines of \"toolsSetUp\").";

        // An override's path as written, with its variables read: once a session of the editor for each path and set-up
        // (Refresh asks again). Null when the shell gave nothing.
        private static readonly Dictionary<string, string> resolvedOverrides = new Dictionary<string, string>();

        /// <summary>
        /// An override's path with its variables read: "~/" is the home folder; $NAME, ${NAME} and ${NAME:-default} are read
        /// from the editor's own environment when it has them all and no set-up is asked for, else by the login shell, after
        /// <paramref name="setUp"/> (which may set them: an environment's setup.sh). A path without any is as written.
        /// Null when the login shell could not be asked or gave nothing.
        /// </summary>
        public static string ResolvedOverride(string written, string setUp)
        {
            if (string.IsNullOrWhiteSpace(written)) return null;
            string path = written.Trim();
            if (path == "~" || path.StartsWith("~/", StringComparison.Ordinal))
                path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + path.Substring(1);
            if (path.IndexOf('$') < 0) return path;
            setUp = setUp?.Trim() ?? string.Empty;
            if (setUp.Length == 0 && ExpandedHere(path) is string here) return here;
            string key = setUp + "\n" + path;
            if (resolvedOverrides.TryGetValue(key, out string known)) return known;

            string shell = Environment.GetEnvironmentVariable("SHELL");
            if (string.IsNullOrEmpty(shell) || !File.Exists(shell)) shell = "/bin/bash";
            const string open = "__ROOTVIEW_OVERRIDE_BEGIN__", close = "__ROOTVIEW_OVERRIDE_END__";
            // the path between double quotes: its variables and $(…) are read, its spaces kept
            string quoted = "\"" + path.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("`", "\\`") + "\"";
            string script = (setUp.Length > 0 ? setUp + "\n" : string.Empty) + $"printf '{open}%s{close}' {quoted}";
            string output = Ask(shell, new[] { "-l", "-i", "-c", script }, 30_000);
            string resolved = null;
            if (output != null)
            {
                int a = output.IndexOf(open, StringComparison.Ordinal), b = output.IndexOf(close, StringComparison.Ordinal);
                if (a >= 0 && b > a) resolved = output.Substring(a + open.Length, b - a - open.Length).Trim();
            }
            if (string.IsNullOrEmpty(resolved)) resolved = null;
            resolvedOverrides[key] = resolved;
            return resolved;
        }

        // The login shell's environment after each set-up, once a session of the editor (Refresh asks again).
        private static readonly Dictionary<string, Dictionary<string, string>> setUpEnvironments = new Dictionary<string, Dictionary<string, string>>();

        // What the shell keeps for itself, not the environment of what it runs.
        private static readonly HashSet<string> ShellOwn = new HashSet<string> { "PWD", "OLDPWD", "SHLVL", "_" };

        /// <summary>
        /// The environment the user's login shell has after <paramref name="setUp"/> (an environment's setup.sh sourced): what a
        /// terminal where it was sourced would give a program it runs. Null without a set-up, or when the shell gave nothing.
        /// </summary>
        public static Dictionary<string, string> SetUpEnvironment(string setUp)
        {
            setUp = setUp?.Trim() ?? string.Empty;
            if (setUp.Length == 0) return null;
            if (setUpEnvironments.TryGetValue(setUp, out Dictionary<string, string> known)) return known;

            string shell = Environment.GetEnvironmentVariable("SHELL");
            if (string.IsNullOrEmpty(shell) || !File.Exists(shell)) shell = "/bin/bash";
            const string open = "__ROOTVIEW_ENVIRONMENT_BEGIN__", close = "__ROOTVIEW_ENVIRONMENT_END__";
            // each variable ended by a NUL (env -0): a value's own new lines stay in it
            string script = setUp + $"\nprintf '%s' '{open}'; /usr/bin/env -0; printf '%s' '{close}'";
            string output = Ask(shell, new[] { "-l", "-i", "-c", script }, 30_000);
            Dictionary<string, string> environment = null;
            if (output != null)
            {
                int a = output.IndexOf(open, StringComparison.Ordinal), b = output.IndexOf(close, StringComparison.Ordinal);
                if (a >= 0 && b > a)
                {
                    environment = new Dictionary<string, string>();
                    foreach (string entry in output.Substring(a + open.Length, b - a - open.Length).Split('\0'))
                    {
                        int equals = entry.IndexOf('=');
                        if (equals <= 0) continue;
                        string name = entry.Substring(0, equals).Trim('\n');
                        if (ShellOwn.Contains(name)) continue;
                        environment[name] = entry.Substring(equals + 1);
                    }
                    if (environment.Count == 0) environment = null;
                }
            }
            setUpEnvironments[setUp] = environment;
            return environment;
        }

        /// <summary>
        /// The library folders an environment's set-up gives its own programs, never what a tool's program runs with: ROOT
        /// loads the dictionaries it finds in them, and another build's of the same classes (eic-shell's edm4eic beside conda's)
        /// left the bridge hanging as it read an EICrecon file. What RootView builds finds its libraries by their rpaths.
        /// </summary>
        public static readonly IReadOnlyCollection<string> LibraryPaths = new HashSet<string>
        {
            "LD_LIBRARY_PATH", "DYLD_LIBRARY_PATH", "DYLD_FALLBACK_LIBRARY_PATH", "DYLD_INSERT_LIBRARIES",
        };

        /// <summary>
        /// The variables a program of a tool runs with, over the editor's: the tool's own environment (<see cref="Tool.Environment"/>)
        /// but its library folders (<see cref="LibraryPaths"/>), and, first on PATH, the folder it was found in, where an
        /// environment such as conda's keeps the compiler ROOT's interpreter asks for the standard library's headers. Empty
        /// for a tool not found.
        /// </summary>
        public static Dictionary<string, string> RunEnvironment(Tool tool)
        {
            var variables = new Dictionary<string, string>();
            if (tool == null || !tool.Found) return variables;
            if (tool.Environment != null)
                foreach (KeyValuePair<string, string> pair in tool.Environment)
                    if (!LibraryPaths.Contains(pair.Key)) variables[pair.Key] = pair.Value;
            string path = variables.TryGetValue("PATH", out string theirs) ? theirs : Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin";
            string folder = System.IO.Path.GetDirectoryName(tool.Path);
            variables["PATH"] = string.Join(":", new[] { folder }.Concat(path.Split(':')).Where(part => part.Length > 0).Distinct());
            return variables;
        }

        // $NAME, ${NAME} and ${NAME:-default} read from the editor's environment; null when one of them is not set there
        // (nor has a default), or the path asks for more of the shell ($(…), ${NAME%…}).
        private static string ExpandedHere(string path)
        {
            var result = new StringBuilder();
            for (int i = 0; i < path.Length; i++)
            {
                char c = path[i];
                if (c != '$') { result.Append(c); continue; }
                if (i + 1 >= path.Length) return null;
                string name, fallback = null;
                if (path[i + 1] == '{')
                {
                    int end = path.IndexOf('}', i + 2);
                    if (end < 0) return null;
                    string inside = path.Substring(i + 2, end - i - 2);
                    int dash = inside.IndexOf(":-", StringComparison.Ordinal);
                    name = dash >= 0 ? inside.Substring(0, dash) : inside;
                    if (dash >= 0) fallback = inside.Substring(dash + 2);
                    i = end;
                }
                else
                {
                    int start = i + 1, end = start;
                    while (end < path.Length && (char.IsLetterOrDigit(path[end]) || path[end] == '_')) end++;
                    if (end == start) return null;
                    name = path.Substring(start, end - start);
                    i = end - 1;
                }
                foreach (char n in name)
                    if (!(char.IsLetterOrDigit(n) || n == '_')) return null;
                string value = Environment.GetEnvironmentVariable(name);
                if (string.IsNullOrEmpty(value)) value = fallback != null && fallback.IndexOf('$') < 0 ? fallback : null;
                if (value == null) return null;
                result.Append(value);
            }
            return result.ToString();
        }

        // ---- where an experiment's steps run ---------------------------------------------------

        /// <summary>
        /// What runs an experiment's steps on this computer, as the user set it (Run in, Set up), from the user's
        /// settings: never null, both fields empty while nothing is set (the login shell runs each step's line itself).
        /// Kept per user and per experiment, never in a setup or a scene: a setup taken to another computer does not
        /// carry this one's lines. Read from the settings as kept (<see cref="ToolchainSettings.Shared"/>): each plan of the
        /// steps asks, and a window works out plans at its passes.
        /// </summary>
        public static ToolchainSettings.SavedRunner Runner(string experiment) => ToolchainSettings.Shared.RunnerOf(experiment);

        /// <summary>Keeps what runs an experiment's steps on this computer, in the user's settings (written only when it changes); both empty: forgotten.</summary>
        public static void SetRunner(string experiment, string runIn, string setUp)
        {
            ToolchainSettings settings = ToolchainSettings.Load();
            if (settings.KeepRunner(experiment, runIn, setUp)) settings.Save();
        }

        // ---- reporting -------------------------------------------------------------------------

        /// <summary>
        /// A plain-text account of what was found, for the console and the MCP tool: the package's own tools and the
        /// bridge, then the tools registered, under who registered them ("Registered by X").
        /// </summary>
        public static string Report()
        {
            var text = new StringBuilder();
            text.AppendLine("RootView toolchain");
            IReadOnlyCollection<Tool> all = Tools; // a tool registered since is looked for now
            foreach (Tool tool in all)
                if (IsOwn(tool.Key)) Row(text, tool, "  ", 9);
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
            foreach (string owner in registered.Select(OwnerOf).Distinct().ToList())
            {
                List<Tool> theirs = all.Where(tool => registered.Exists(spec => spec.Key == tool.Key && OwnerOf(spec) == owner)).ToList();
                if (theirs.Count == 0) continue;
                text.AppendLine("  Registered by " + Registrant(owner));
                int width = Math.Max(9, theirs.Max(tool => tool.Key.Length));
                foreach (Tool tool in theirs) Row(text, tool, "    ", width);
            }
            return text.ToString();
        }

        private static string OwnerOf(ToolSpec spec) => spec.Owner?.Trim() ?? string.Empty;

        // Who registered a tool, as said: "X" (an experiment's name); "the project" when it said nothing of itself.
        private static string Registrant(string owner) => owner.Length == 0 ? "the project" : "the " + owner;

        // A tool's line in the report: which and where it was found, or what it is for while it is not.
        private static void Row(StringBuilder text, Tool tool, string indent, int width)
        {
            text.Append(indent).Append(tool.Key.PadRight(width)).Append(' ');
            if (tool.Found)
            {
                text.Append($"{tool.Version ?? "?",-10} {tool.Path}  (via {tool.FoundVia})");
                if (tool.Features != null && tool.Features.Length > 0) text.Append($"  [{tool.Features.Length} features]");
            }
            else text.Append($"{(tool.Required ? "MISSING" : "not found"),-10} {tool.Executable}: {tool.Purpose}");
            text.AppendLine();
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
    /// Per-user choices and state — where tools are, what runs an experiment's steps, what was last open — kept in UserSettings
    /// (which is not committed): where a tool is on this machine is nobody else's business and must never reach the repository.
    /// </summary>
    [Serializable]
    public sealed class ToolchainSettings
    {
        /// <summary>
        /// Tool key to the path of its executable, for tools that should not be searched for. A path may hold the shell's
        /// variables ("$CONDA_PREFIX/bin/root-config", "${EIC_SHELL:-$HOME/Software/eic-shell}/…"), read in the login shell
        /// after <see cref="ToolsSetUp"/>: nothing of this machine need be written in it.
        /// </summary>
        [JsonProperty("overrides")]
        public Dictionary<string, string> Overrides = new Dictionary<string, string>();

        /// <summary>
        /// Lines run in the login shell before the overrides' variables are read (source an environment's setup.sh, which
        /// sets CONDA_PREFIX, say); empty: none.
        /// </summary>
        [JsonProperty("toolsSetUp")]
        public string ToolsSetUp = string.Empty;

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

        /// <summary>
        /// How Geant4 is run from here. (A simulator chosen here before, with its setup script and compact file, is no
        /// longer read: an experiment's simulator is a step of its pipeline. Those settings go at the next save.)
        /// </summary>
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
            /// <summary>Threads Geant4 runs events on (0: one for each core). Several events go in parallel; one event stays on one thread.</summary>
            [JsonProperty("threads")] public int Threads;
        }

        /// <summary>
        /// What runs each experiment's steps on this computer, by experiment (its name): kept for the user here, never in
        /// a setup or a scene (<see cref="Toolchain.Runner"/>).
        /// </summary>
        [JsonProperty("runners")]
        public Dictionary<string, SavedRunner> Runners = new Dictionary<string, SavedRunner>();

        /// <summary>What runs an experiment's steps: a line that each step's line goes into, and lines run before each step.</summary>
        public sealed class SavedRunner
        {
            /// <summary>Run in: a line holding {line}, where each step's line goes as one word (a container's shell, say); empty: the login shell runs the step's line itself.</summary>
            [JsonProperty("runIn")] public string RunIn = string.Empty;
            /// <summary>Set up: lines run before each step's line, in the same shell; empty: none.</summary>
            [JsonProperty("setUp")] public string SetUp = string.Empty;
        }

        /// <summary>What runs an experiment's steps (a copy: changed through <see cref="KeepRunner"/>); never null, its fields empty when nothing is kept.</summary>
        public SavedRunner RunnerOf(string experiment)
        {
            SavedRunner kept = null;
            Runners?.TryGetValue(experiment ?? string.Empty, out kept);
            return new SavedRunner { RunIn = kept?.RunIn ?? string.Empty, SetUp = kept?.SetUp ?? string.Empty };
        }

        /// <summary>
        /// Keeps what runs an experiment's steps (a field of white space alone is empty); both empty, it is forgotten.
        /// True when that changed anything: then <see cref="Save"/>.
        /// </summary>
        public bool KeepRunner(string experiment, string runIn, string setUp)
        {
            string key = experiment ?? string.Empty;
            runIn = string.IsNullOrWhiteSpace(runIn) ? string.Empty : runIn;
            setUp = string.IsNullOrWhiteSpace(setUp) ? string.Empty : setUp;
            Runners ??= new Dictionary<string, SavedRunner>();
            if (runIn.Length == 0 && setUp.Length == 0) return Runners.Remove(key);
            if (Runners.TryGetValue(key, out SavedRunner kept) && kept != null && kept.RunIn == runIn && kept.SetUp == setUp) return false;
            Runners[key] = new SavedRunner { RunIn = runIn, SetUp = setUp };
            return true;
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

        /// <summary>
        /// The settings as the file has them, to read and never to change: the same object while the file stays as it is,
        /// where <see cref="Load"/> gives settings of the caller's own, to change and save, read anew at each call. What a
        /// window reads at each of its passes (the geometry files opened lately, what runs an experiment's steps) reads this:
        /// a Load costs the file's dates and the parsing of its JSON (0.15 to 0.3 ms) each time. The file is looked at again
        /// twice a second at most (<see cref="SharedLookSeconds"/>), and read again once it was written since (here or by
        /// hand) or saved from here.
        /// </summary>
        public static ToolchainSettings Shared => shared.Value;

        /// <summary>How long <see cref="Shared"/> goes without looking at the file, seconds: a change made by hand is seen within that.</summary>
        public const double SharedLookSeconds = 0.5;

        private static readonly KeptRead<ToolchainSettings> shared = new KeptRead<ToolchainSettings>(() => FilePath, _ => Load(), SharedLookSeconds);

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
                read.Runners ??= new Dictionary<string, SavedRunner>();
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
            shared.Forget(); // what is read of them is this, from the next ask on (a save within the file's clock tick too)
            if (!File.Exists(FilePath)) SettingsFileWatch.Note("SAVE ENDED WITHOUT THE FILE");
        }
    }

    /// <summary>
    /// What is known of a file or a folder (whether it is there, which it is, when it was last written), looked at again only
    /// after a moment: a window asks the same of the same paths at each of its passes (several a second, and a dozen paths
    /// each: the bridges, a step's files and log), and each look is a call to the file system. What it finds moves
    /// <see cref="Changes"/> when it is not what was found before. <see cref="Forget()"/> has everything looked at again at
    /// the next ask: once something here wrote what was asked of (a bridge built, a run of steps ended).
    /// </summary>
    public static class FileLooks
    {
        /// <summary>What a look found.</summary>
        public readonly struct Look : IEquatable<Look>
        {
            public Look(bool isFile, bool isFolder, DateTime writtenUtc)
            {
                IsFile = isFile;
                IsFolder = isFolder;
                WrittenUtc = writtenUtc;
            }

            /// <summary>A file is there.</summary>
            public bool IsFile { get; }
            /// <summary>A folder is there.</summary>
            public bool IsFolder { get; }
            /// <summary>A file or a folder is there.</summary>
            public bool There => IsFile || IsFolder;
            /// <summary>When it was last written, UTC; default when nothing is there.</summary>
            public DateTime WrittenUtc { get; }
            /// <summary>When it was last written, the computer's time; default when nothing is there.</summary>
            public DateTime Written => There ? WrittenUtc.ToLocalTime() : default;

            public bool Equals(Look other) => IsFile == other.IsFile && IsFolder == other.IsFolder && WrittenUtc == other.WrittenUtc;
            public override bool Equals(object other) => other is Look look && Equals(look);
            public override int GetHashCode() => (IsFile ? 1 : 0) | (IsFolder ? 2 : 0) | (WrittenUtc.GetHashCode() << 2);
        }

        /// <summary>How long a look is kept by default, seconds: a file put in place by hand is seen within that.</summary>
        public const double Seconds = 1.5;

        // What each path was found to be, and when it was looked at (Stopwatch ticks). More than this many paths: all forgotten.
        private static readonly Dictionary<string, (Look Found, long At)> looks = new Dictionary<string, (Look, long)>(StringComparer.Ordinal);
        private const int MostKept = 512;

        /// <summary>
        /// A number that moves whenever a look finds a path otherwise than the look before it (come, gone, written again): for
        /// what is worked out of those files (a plan of the steps) to be worked out again. A first look moves nothing.
        /// </summary>
        public static long Changes { get; private set; }

        /// <summary>What is at <paramref name="path"/>, as looked at within the last <paramref name="seconds"/> (0: now).</summary>
        public static Look Of(string path, double seconds = Seconds)
        {
            if (string.IsNullOrEmpty(path)) return default;
            long now = Stopwatch.GetTimestamp();
            lock (looks)
            {
                bool known = looks.TryGetValue(path, out var kept);
                if (known && now - kept.At < seconds * Stopwatch.Frequency) return kept.Found;
                Look found = LookAt(path);
                if (known && !kept.Found.Equals(found)) Changes++;
                if (!known && looks.Count >= MostKept) looks.Clear();
                looks[path] = (found, now);
                return found;
            }
        }

        /// <summary>Everything is looked at again at its next ask.</summary>
        public static void Forget()
        {
            lock (looks)
            {
                // kept, but as looked at long ago: a change is still counted against what was found
                var paths = new List<string>(looks.Keys);
                foreach (string path in paths) looks[path] = (looks[path].Found, long.MinValue / 2);
            }
        }

        /// <summary>One path is looked at again at its next ask.</summary>
        public static void Forget(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            lock (looks)
                if (looks.TryGetValue(path, out var kept)) looks[path] = (kept.Found, long.MinValue / 2);
        }

        private static Look LookAt(string path)
        {
            try
            {
                if (File.Exists(path)) return new Look(true, false, File.GetLastWriteTimeUtc(path));
                if (Directory.Exists(path)) return new Look(false, true, Directory.GetLastWriteTimeUtc(path));
            }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException || failure is ArgumentException || failure is NotSupportedException)
            {
            }
            return default;
        }
    }

    /// <summary>
    /// What is read of a file, kept while the file stays as it is: the same object given at each ask, until the file is
    /// written again (its date or its length moves), comes or goes, or <see cref="Forget"/> is called (a save from here, whose
    /// date may fall within the clock tick of the one before). The file is looked at again after <c>seconds</c> at most, not at
    /// each ask. What is given is shared: to be read, never changed.
    /// </summary>
    public sealed class KeptRead<T> where T : class
    {
        private readonly Func<string> pathOf;
        private readonly Func<string, T> read;
        private readonly long ticks;
        private readonly object guard = new object();
        private T kept;
        private string keptPath;
        private bool keptThere;
        private DateTime keptAt;
        private long keptLength;
        private long lookedAt;

        /// <summary>
        /// Reads with <paramref name="read"/> the file at <paramref name="pathOf"/> (asked at each look), given the path; the
        /// file looked at again after <paramref name="seconds"/> (0: at each ask).
        /// </summary>
        public KeptRead(Func<string> pathOf, Func<string, T> read, double seconds)
        {
            this.pathOf = pathOf ?? throw new ArgumentNullException(nameof(pathOf));
            this.read = read ?? throw new ArgumentNullException(nameof(read));
            ticks = (long)(Math.Max(0, seconds) * Stopwatch.Frequency);
        }

        /// <summary>How many times the file was read (each a new object given).</summary>
        public int Reads { get; private set; }

        /// <summary>What was read of the file as it stands.</summary>
        public T Value
        {
            get
            {
                lock (guard)
                {
                    long now = Stopwatch.GetTimestamp();
                    if (kept != null && ticks > 0 && now - lookedAt < ticks) return kept;
                    lookedAt = now;
                    string path = pathOf();
                    bool there = false;
                    DateTime at = default;
                    long length = 0;
                    try
                    {
                        var info = new FileInfo(path);
                        there = info.Exists;
                        if (there)
                        {
                            at = info.LastWriteTimeUtc;
                            length = info.Length;
                        }
                    }
                    catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException || failure is ArgumentException || failure is NotSupportedException)
                    {
                    }
                    if (kept != null && path == keptPath && there == keptThere && at == keptAt && length == keptLength) return kept;
                    kept = read(path);
                    Reads++;
                    keptPath = path;
                    keptThere = there;
                    keptAt = at;
                    keptLength = length;
                    return kept;
                }
            }
        }

        /// <summary>Read again at the next ask, whatever the file's date.</summary>
        public void Forget()
        {
            lock (guard) kept = null;
        }
    }
}
