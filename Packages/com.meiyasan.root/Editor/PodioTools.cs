using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RootView.Bridge;
using RootView.Physics;
using UnityEditor;
using Debug = UnityEngine.Debug;
using RootView.Rendering;

namespace RootView.EditorTools
{
    /// <summary>
    /// Events from podio files — EDM4hep, key4hep's common model, and models built on
    /// it — read by the ROOT bridge (<c>root-bridge podio</c>) with ROOT alone, no podio library,
    /// from a TTree or an RNTuple, and played like any other: the generator's particles, the
    /// simulation's particles and hits, and the reconstruction's hits, clusters and tracks, each under
    /// its own stage, with the file's truth ↔ reconstruction links. Collections are known by their
    /// types, never by an experiment's names. Which events are read can be chosen by an RDataFrame
    /// selection on the file's own columns. The file is never changed.
    /// </summary>
    [InitializeOnLoad]
    public static class PodioTools
    {
        static PodioTools()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return; // an asset import worker: nothing of RootView runs there (see ToolchainSettings.Save)
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
        }

        /// <summary>The file last chosen, and what it holds (null until asked).</summary>
        // Kept for this project alone: another project on the same computer has its own event file and selection.
        private static string FileKey => "RootView.Podio.File:" + UnityEngine.Application.dataPath;
        private static string WhereKey => "RootView.Podio.Where:" + UnityEngine.Application.dataPath;

        public static string File { get; private set; } = EditorPrefs.GetString(FileKey, EditorPrefs.GetString("RootView.Podio.File", string.Empty));
        public static JObject Holds { get; private set; }

        /// <summary>
        /// How the file is read: "podio" (EDM4hep and models on it, by data type), or "flat" (an
        /// ntuple of any experiment, by a map: <see cref="MapFile"/>). One structure comes out of both.
        /// </summary>
        public static string Provider { get; private set; } = "podio";
        /// <summary>The map a flat file is read by (null for podio).</summary>
        public static string MapFile { get; private set; }

        /// <summary>The user's own maps, for formats the package does not bring: one JSON file each.</summary>
        public static string UserMapsDirectory => Path.Combine(Toolchain.ProjectDirectory, "UserSettings", "RootView-maps");

        // Every map there is: the package's (beside the bridge), then the user's — "--map FILE" each.
        private static List<string> MapArguments()
        {
            var words = new List<string>();
            var dirs = new List<string>();
            string bridge = Toolchain.BridgePath;
            if (bridge != null) dirs.Add(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(bridge)), "share", "rootview", "maps"));
            dirs.Add(UserMapsDirectory);
            foreach (string dir in dirs)
                if (Directory.Exists(dir))
                    foreach (string map in Directory.GetFiles(dir, "*.json")) { words.Add("--map"); words.Add(map); }
            return words;
        }

        // The command that reads the file chosen, by its provider.
        private static List<string> ReadCommand()
        {
            if (Provider == "flat" && !string.IsNullOrEmpty(MapFile)) return new List<string> { "flat", File, "--map", MapFile };
            var words = new List<string> { "podio", File };
            words.AddRange(TypesArguments());
            words.AddRange(ValuesArguments());
            words.AddRange(SourceArguments());
            return words;
        }

        // "--statuses": the particles' generator statuses as the file has them, when the scene's experiment
        // says what else they hold (EventDisplay.StatusCode: the process, the collision, the band of background),
        // decoded here (Truth) rather than by the reader. Otherwise "--source-step N": how its chain marks what it
        // merges into an event (EventDisplay.SourceStatusStep), for the reader to tell the background apart;
        // none if it merges nothing.
        private static IEnumerable<string> SourceArguments()
        {
            RootView.Rendering.EventDisplay display = RootView.Rendering.EventDisplay.OfActiveScene();
            if (display?.StatusCode != null) return new[] { "--statuses" };
            int step = display?.SourceStatusStep ?? 0;
            return step > 0 ? new[] { "--source-step", step.ToString(CultureInfo.InvariantCulture) } : new string[0];
        }

        // Events as read, their particles' statuses decoded with the scene's experiment's scheme (Truth): the
        // background told apart by its band, before anything is drawn of them.
        private static List<Event> Decoded(List<Event> events)
        {
            RootView.Physics.GeneratorStatusCode code = RootView.Rendering.EventDisplay.OfActiveScene()?.StatusCode;
            if (code != null)
                foreach (Event one in events) RootView.Physics.Truth.Of(one, code);
            return events;
        }

        // "--values A,B": the collections where the scene's experiment says its reconstruction writes
        // what it made of an event (EventDisplay.Classifier), read as numbers; none if it says nothing.
        private static IEnumerable<string> ValuesArguments()
        {
            RootView.Physics.VerdictLayout layout = RootView.Rendering.EventDisplay.OfActiveScene()?.Classifier;
            if (layout == null) return new string[0];
            var names = new List<string>(layout.Collections);
            return names.Count == 0 ? new string[0] : new[] { "--values", string.Join(",", names) };
        }
        public static string Status { get; private set; } = string.Empty;
        public static bool LastFailed { get; private set; }
        /// <summary>How many reads were started (this session of scripts), those that could not start included.</summary>
        internal static int Reads { get; private set; }
        public static bool Reading => task != null;

        /// <summary>Which events are read: an RDataFrame expression on the file's columns, or empty for all.</summary>
        public static string Where
        {
            get => where;
            set
            {
                where = (value ?? string.Empty).Trim();
                EditorPrefs.SetString(WhereKey, where);
                Selected = -1;
            }
        }

        /// <summary>How many events the selection keeps, once counted; -1 until then.</summary>
        public static long Selected { get; private set; } = -1;

        private static string where = EditorPrefs.GetString(WhereKey, EditorPrefs.GetString("RootView.Podio.Where", string.Empty));
        private static Task<BridgeResult> task;
        private static bool counting;
        private static string output;
        private static double startedAt;

        /// <summary>A selection written for the file chosen, from its own collections: an example, not a default.</summary>
        public static string ExampleSelection()
        {
            if (!(Holds?["collections"] is JArray list)) return string.Empty;
            string Named(string kind)
            {
                foreach (JToken c in list)
                    if (c.Value<string>("kind") == kind) return c.Value<string>("name");
                return null;
            }
            string tracks = Named("tracks"), particles = Named("particles");
            if (tracks != null) return $"{tracks}.chi2.size() >= 2";
            if (particles != null) return $"Sum({particles}.generatorStatus == 1) > 10";
            return string.Empty;
        }

        /// <summary>Counts the events the selection keeps, off the main thread.</summary>
        public static bool Select()
        {
            if (Reading || string.IsNullOrEmpty(File) || string.IsNullOrWhiteSpace(Where)) return false;
            if (Provider != "podio") { Status = "Counting a selection's events is for podio files; a flat file's selection applies when its events are read."; return false; }
            string bridge = Toolchain.BridgePath;
            if (bridge == null) return false;
            var list = new List<string> { "podio", File, "--where", Where };
            list.AddRange(TypesArguments());
            string[] arguments = list.ToArray();
            startedAt = EditorApplication.timeSinceStartup;
            counting = true;
            LastFailed = false;
            Status = "Counting the events the selection keeps…";
            task = Task.Run(() => BridgeClient.Run(bridge, arguments, 30 * 60 * 1000));
            return true;
        }

        /// <summary>
        /// The user's own types file: how collections of types the bridge does not know (an
        /// experiment's own data model on top of EDM4hep) are read. Beside the project's other
        /// per-user settings, never in the package.
        /// </summary>
        public static string TypesFile => Path.Combine(Toolchain.ProjectDirectory, "UserSettings", "RootView-podio-types.json");

        /// <summary>The kinds a type can be read as, as the bridge names them (the EDM4hep kind whose fields are read).</summary>
        public static readonly string[] Kinds =
        {
            "particles", "simTrackerHits", "simCalorimeterHits", "calorimeterContributions", "trackerHits", "calorimeterHits",
            "clusters", "reconstructedParticles", "helixTracks", "tracks", "trackSegments", "associations", "other",
        };

        /// <summary>Element types of a data model in the chosen file that no types file maps.</summary>
        public static IReadOnlyList<string> UnknownTypes
        {
            get
            {
                var found = new List<string>();
                IReadOnlyDictionary<string, string> ofDisplay = DisplayTypes;
                if (Holds?["unknownTypes"] is JArray list)
                    foreach (JToken t in list)
                        if (!ofDisplay.ContainsKey(t.ToString())) found.Add(t.ToString());
                return found;
            }
        }

        /// <summary>What the user's types file says a type is read as, or null.</summary>
        public static string KindOf(string type)
        {
            JObject file = ReadTypesFile();
            return file?["types"]?[type]?.ToString();
        }

        /// <summary>Writes to the user's types file how a type is read, and asks the bridge about the file again.</summary>
        public static void AssignType(string type, string kind)
        {
            JObject file = ReadTypesFile() ?? new JObject();
            if (!(file["types"] is JObject types)) file["types"] = types = new JObject();
            if (string.IsNullOrEmpty(kind)) types.Remove(type);
            else types[type] = kind;
            Directory.CreateDirectory(Path.GetDirectoryName(TypesFile));
            System.IO.File.WriteAllText(TypesFile, file.ToString());
            if (!string.IsNullOrEmpty(File)) Choose(File);
        }

        private static JObject ReadTypesFile()
        {
            try
            {
                return System.IO.File.Exists(TypesFile) ? JObject.Parse(System.IO.File.ReadAllText(TypesFile)) : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // "--types FILE" when the user has one.
        private static IEnumerable<string> TypesArguments()
        {
            // The experiment's display says how its own types are read; what the user chose for a type comes over it.
            IReadOnlyDictionary<string, string> ofDisplay = DisplayTypes;
            if (ofDisplay.Count == 0)
            {
                if (System.IO.File.Exists(TypesFile)) return new[] { "--types", TypesFile };
                return new string[0];
            }
            JObject merged = ReadTypesFile() ?? new JObject();
            if (!(merged["types"] is JObject types)) merged["types"] = types = new JObject();
            foreach (KeyValuePair<string, string> one in ofDisplay)
                if (types[one.Key] == null) types[one.Key] = one.Value;
            string file = Path.Combine(Toolchain.ProjectDirectory, "Library", "RootView", "podio-types.json");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string text = merged.ToString();
            if (!System.IO.File.Exists(file) || System.IO.File.ReadAllText(file) != text) System.IO.File.WriteAllText(file, text);
            return new[] { "--types", file };
        }

        /// <summary>The types the active scene's event display takes care of, and the kind each is read as.</summary>
        public static IReadOnlyDictionary<string, string> DisplayTypes
        {
            get
            {
                var found = new Dictionary<string, string>();
                RootView.Rendering.EventDisplay display = RootView.Rendering.EventDisplay.OfActiveScene();
                if (display == null) return found;
                foreach (KeyValuePair<string, string> one in display.Types)
                    if (!string.IsNullOrEmpty(one.Key) && Array.IndexOf(Kinds, one.Value) >= 0) found[one.Key] = one.Value;
                return found;
            }
        }

        /// <summary>Chooses a file and asks the bridge what it holds (quick: no event is read).</summary>
        public static void Choose(string path)
        {
            File = path ?? string.Empty;
            EditorPrefs.SetString(FileKey, File);
            Holds = null;
            Provider = "podio";
            MapFile = null;
            if (string.IsNullOrEmpty(File)) return;
            var words = new List<string> { "podio", File };
            words.AddRange(TypesArguments());
            BridgeResult result = Toolchain.RunBridge(words.ToArray());
            if (!result.Ok)
            {
                // not podio: a flat ntuple, if one of the maps fits it
                var flat = new List<string> { "flat", File };
                flat.AddRange(MapArguments());
                BridgeResult byMap = flat.Count > 2 ? Toolchain.RunBridge(flat.ToArray()) : null;
                if (byMap != null && byMap.Ok && byMap.Json.Value<bool>("fits"))
                {
                    Provider = "flat";
                    MapFile = byMap.Json.Value<string>("map");
                    Holds = byMap.Json;
                    LastFailed = false;
                    Status = Describe(Holds);
                    return;
                }
                LastFailed = true;
                Status = "The file could not be read: " + result.Error +
                         (byMap != null && byMap.Ok ? ". No map fits it either (" + Trees(byMap.Json) + "): a map for it can be written in UserSettings/RootView-maps (see the package's maps beside the bridge)." : "");
                return;
            }
            LastFailed = false;
            Holds = result.Json;
            Status = Describe(Holds);
        }

        // A file's trees in a few words: what a map would have to name.
        private static string Trees(JObject reply)
        {
            var said = new List<string>();
            if (reply?["trees"] is JArray trees)
                foreach (JToken t in trees) said.Add($"tree \"{t.Value<string>("name")}\", {t.Value<long>("entries"):N0} entries, {(t["branches"] as JArray)?.Count ?? 0} branches");
            return said.Count > 0 ? string.Join("; ", said) : "no tree";
        }

        /// <summary>What a file holds, in a line: events, and how many collections of each kind.</summary>
        public static string Describe(JObject holds)
        {
            if (holds == null) return string.Empty;
            if (holds.Value<string>("mapName") is string mapName)
            {
                int problems = (holds["problems"] as JArray)?.Count ?? 0;
                return $"{holds.Value<long>("entries"):N0} events, read by the map \"{mapName}\" ({holds.Value<string>("layout")}): " +
                       $"{(holds["collections"] as JArray)?.Count ?? 0} collections" + (problems > 0 ? $"; {problems} of the map's not in this file" : "");
            }
            var parts = new List<string>();
            if (holds["kinds"] is JObject kinds)
                foreach (JProperty kind in kinds.Properties())
                    if (kind.Name != "other") parts.Add($"{kind.Value} {Words(kind.Name)}");
            string versions = string.Empty;
            if (holds["versions"] is JObject v && v.Count > 0)
            {
                var said = new List<string>();
                foreach (JProperty p in v.Properties()) said.Add(p.Name.Replace("___Version", string.Empty).Replace("PodioBuildVersion", "podio") + " " + p.Value);
                versions = " (" + string.Join(", ", said) + ")";
            }
            string layout = holds.Value<string>("layout");
            return $"{holds.Value<long>("entries"):N0} events{versions}" + (string.IsNullOrEmpty(layout) ? "" : $" in a {layout}") + ": " +
                   (parts.Count > 0 ? string.Join(", ", parts) : "no collection RootView reads");
        }

        private static string Words(string kind)
        {
            switch (kind)
            {
                case "particles": return "particle collection";
                case "simTrackerHits": return "simulated tracker hit collections";
                case "simCalorimeterHits": return "simulated calorimeter hit collections";
                case "calorimeterContributions": return "contribution collections";
                case "trackerHits": return "reconstructed tracker hit collections";
                case "calorimeterHits": return "reconstructed calorimeter hit collections";
                case "clusters": return "cluster collections";
                case "reconstructedParticles": return "reconstructed particle collections";
                case "tracks":
                case "helixTracks": return "track collections";
                case "trackSegments": return "track segment collections";
                case "associations": return "truth ↔ reconstruction link collections";
                default: return kind;
            }
        }

        /// <summary>
        /// The generator stage of some entries of the chosen file, as events of their own. The file's
        /// simulation and its reconstruction are both left out: the reconstruction was made from that
        /// simulation, and beside another one it would describe an event that is not the one drawn.
        /// What Fire generates from when told to take a file's generation. Read at once (a second or so per entry); null and why if it cannot.
        /// </summary>
        public static List<Event> ReadGeneration(long first, int count, out string problem)
        {
            problem = null;
            if (string.IsNullOrEmpty(File)) { problem = "No event file is chosen (Event file, above)."; return null; }
            if (!System.IO.File.Exists(File)) { problem = "The event file is no longer where it was: " + File; return null; }
            string path = Path.Combine(Path.GetTempPath(), "rootview-generation-" + Guid.NewGuid().ToString("N") + ".rve");
            var number = CultureInfo.InvariantCulture;
            var words = ReadCommand();
            words.AddRange(new[] { "--first", first.ToString(number), "--count", count.ToString(number), "--out", path });
            if (!string.IsNullOrWhiteSpace(where)) words.AddRange(new[] { "--where", where });
            try
            {
                BridgeResult result = Toolchain.RunBridge(words.ToArray());
                if (!result.Ok) { problem = "The event file could not be read: " + result.Error; return null; }
                var made = new List<Event>();
                IField field = FieldTools.Current;
                foreach (Event one in Decoded(EventIO.Load(path)))
                {
                    // the generation alone: the file's simulation is what Fire makes again, and its
                    // reconstruction belongs to the simulation left behind
                    Event generation = EventMerge.StageOnly(one, Stage.Generator);
                    if (generation.Particles.Count == 0) continue;
                    Paths.BeamLeadCm = EventTools.Gun.Beams.LeadCm;
                    made.Add(Paths.Fill(generation, field, out _, out _));
                }
                if (made.Count == 0) problem = $"Entries {first}–{first + count - 1} of {Path.GetFileName(File)} hold no generator particles.";
                return made;
            }
            finally
            {
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            }
        }

        /// <summary>
        /// Some entries of any podio file (not only the one chosen), whole, read at once; null and why
        /// if they cannot be. What Fire's collisions are taken from (<see cref="Collisions"/>). With
        /// <paramref name="where"/>, an RDataFrame selection on the file's own columns: the first
        /// <paramref name="count"/> entries it keeps from <paramref name="first"/> on.
        /// </summary>
        public static List<Event> ReadEntries(string file, long first, int count, out string problem, string where = null)
        {
            problem = null;
            if (string.IsNullOrEmpty(file) || !System.IO.File.Exists(file)) { problem = "No such file: " + file; return null; }
            string path = Path.Combine(Path.GetTempPath(), "rootview-entries-" + Guid.NewGuid().ToString("N") + ".rve");
            var number = CultureInfo.InvariantCulture;
            var words = new List<string> { "podio", file };
            words.AddRange(TypesArguments());
            words.AddRange(ValuesArguments());
            words.AddRange(SourceArguments());
            words.AddRange(new[] { "--first", first.ToString(number), "--count", count.ToString(number), "--out", path });
            if (!string.IsNullOrWhiteSpace(where)) words.AddRange(new[] { "--where", where });
            try
            {
                BridgeResult result = Toolchain.RunBridge(words.ToArray());
                if (!result.Ok) { problem = Path.GetFileName(file) + " could not be read: " + result.Error; return null; }
                return Decoded(EventIO.Load(path));
            }
            finally
            {
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            }
        }

        /// <summary>
        /// An event as read, made ready to draw and play: the file keeps each particle's vertex and end, not its steps,
        /// and a track's fit at the vertex, so paths are traced through the field in use (<see cref="Paths.Fill"/>).
        /// </summary>
        internal static Event Filled(Event one, IField field, out int traced, out int ended)
        {
            Paths.BeamLeadCm = EventTools.Gun.Beams.LeadCm; // the file's beams are seen from as far as the gun's
            return Paths.Fill(one, field, out traced, out ended);
        }

        /// <summary>The same, without the counts.</summary>
        internal static Event Filled(Event one, IField field) => Filled(one, field, out _, out _);

        /// <summary>
        /// Every candidate of a time frame a file holds, read at once and made ready to draw: the entries whose
        /// EventHeader.eventNumber is frame × <paramref name="k"/> + a candidate below <paramref name="k"/>. Null and why
        /// if they cannot be read. Said in <see cref="Status"/>.
        /// </summary>
        public static List<Event> ReadFrame(string file, long frame, int k, out string problem)
        {
            problem = null;
            if (k <= 0) { problem = "The scene's layout says its events are no candidates of time frames."; return null; }
            Status = $"Reading frame {frame}…";
            // the header is one item per event: its number the first of the column (none in a file without a header)
            string where = string.Format(CultureInfo.InvariantCulture, "EventHeader.eventNumber.size() > 0 && EventHeader.eventNumber[0] / {0} == {1}", k, frame);
            List<Event> read = ReadEntries(file, 0, k, out problem, where);
            if (read == null)
            {
                Status = $"Frame {frame} could not be read: {problem}";
                return null;
            }
            IField field = FieldTools.Current;
            var filled = new List<Event>(read.Count);
            foreach (Event one in read) filled.Add(Filled(one, field));
            Status = $"Frame {frame}: {filled.Count} candidate" + (filled.Count == 1 ? "" : "s") + " read";
            return filled;
        }

        /// <summary>Reads events of the chosen file into the player, off the main thread. False if one is being read or none is chosen.</summary>
        public static bool Read(long first, int count) => Read(first, count, false);

        /// <summary>The events last read from a file, as they are kept (empty after a read that failed).</summary>
        public static IReadOnlyList<Event> LastRead => lastRead;
        private static List<Event> lastRead = new List<Event>();
        private static bool readInPlace;

        /// <summary>The same; with <paramref name="inPlace"/>, the events kept before are forgotten once the new ones are there.</summary>
        public static bool Read(long first, int count, bool inPlace)
        {
            if (Reading || string.IsNullOrEmpty(File)) return false;
            Reads++;
            lastRead = new List<Event>();
            readInPlace = inPlace;
            if (!System.IO.File.Exists(File))
            {
                LastFailed = true;
                Status = "The file is no longer where it was: " + File;
                return false;
            }
            string bridge = Toolchain.BridgePath;
            if (bridge == null)
            {
                LastFailed = true;
                Status = "The bridge to ROOT has not been built (" + RootView.Rendering.Where.BuildBridge + ").";
                return false;
            }
            var number = CultureInfo.InvariantCulture;
            output = Path.Combine(Path.GetTempPath(), "rootview-podio-" + Guid.NewGuid().ToString("N") + ".rve");
            var arguments = ReadCommand();
            arguments.AddRange(new[] { "--first", first.ToString(number), "--count", count.ToString(number), "--out", output });
            if (!string.IsNullOrWhiteSpace(Where)) { arguments.Add("--where"); arguments.Add(Where); }
            // EDM4hep's tracks give a curvature, not a momentum: the field along z at the centre turns one into the other.
            double bz = (FieldTools.Current ?? NoField.Instance).At(new Vec3(0, 0, 0)).Z;
            if (bz != 0) { arguments.Add("--bz"); arguments.Add(bz.ToString("R", number)); }
            startedAt = EditorApplication.timeSinceStartup;
            counting = false;
            LastFailed = false;
            Status = $"Reading {count} event" + (count == 1 ? "" : "s") + (string.IsNullOrWhiteSpace(Where) ? "" : " kept by the selection") + $" from {Path.GetFileName(File)}…";
            string[] words = arguments.ToArray();
            task = Task.Run(() => BridgeClient.Run(bridge, words, 30 * 60 * 1000));
            return true;
        }

        /// <summary>
        /// Every event shown goes through <see cref="ShowStagesOf"/>: stages carried over from another
        /// experiment's events, or saved before (a stale choice), would otherwise hide all its tracks
        /// until "Show all", or its latest stage under the highlight.
        /// </summary>
        [InitializeOnLoadMethod]
        private static void FollowEventsShown()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            EventQueue.Published -= StagesOfEventShown;
            EventQueue.Published += StagesOfEventShown;
        }

        private static void StagesOfEventShown(Event shown) => ShowStagesOf(shown);

        /// <summary>
        /// What an event shown has shown of its stages: every stage it holds when the filter shows none of them
        /// (<see cref="ShowStagesHeld"/>), and the stage highlighted when it holds it and the filter hides it
        /// (<see cref="ShowHighlightHeld"/>).
        /// </summary>
        public static void ShowStagesOf(Event shown)
        {
            if (shown == null || shown.IsEmpty) return;
            ShowStagesHeld(new[] { shown });
            ShowHighlightHeld(shown);
        }

        /// <summary>
        /// The stage picked to highlight the event by (<see cref="StageColours.HighlightPickedFor"/>: the stage highlighted,
        /// or the reconstruction, as by default, while the background is highlighted and the event holds none) is shown when
        /// the event holds it and the filter hides it: the reconstruction, the default, stands for the latest stage each
        /// event holds, and an event builder's frame read after a Geant4 event (which left the filter at the generator and
        /// the simulation) was otherwise highlighted by the simulation its file holds, its reconstruction hidden; a stage
        /// picked by hand likewise. As the Player's categories do when they are clicked. Nothing changes with nothing
        /// highlighted (nor with the background highlighted in an event that holds it), or every stage switched off (the
        /// user's choice).
        /// </summary>
        public static void ShowHighlightHeld(Event shown)
        {
            int picked = StageColours.LitPickedFor(shown);
            EventFilter filter = EventFilter.Current;
            if (picked == 0 || shown == null || shown.IsEmpty || filter.StagesShown == 0) return;
            // several stages lit: none is forced while one of them that the event holds is shown
            var hidden = new List<Stage>();
            for (int k = 0; k < 3; k++)
            {
                var stage = (Stage)k;
                if ((picked & (1 << k)) == 0 || !StageColours.Holds(shown, stage)) continue;
                if (filter.Passes(stage)) return;
                hidden.Add(stage);
            }
            if (hidden.Count == 0) return;
            foreach (Stage stage in hidden) filter.Show(stage);
            EventFilter.NotifyChanged();
        }

        /// <summary>Whether an event holds anything of a stage: particles, tracks, hits or clusters.</summary>
        public static bool HasStage(Event e, Stage s) => e != null && EventsWindow.ItemsOf(e, s) > 0;

        /// <summary>
        /// A stage that events just read hold and none kept before did is switched on: a file with a
        /// reconstruction read after events that had none (fired, simulated here) showed nothing of it,
        /// its switch left off from before. A stage the kept events already had stays as the user set it.
        /// </summary>
        public static void ShowStagesNew(IReadOnlyList<Event> read, IReadOnlyList<Event> before)
        {
            EventFilter filter = EventFilter.Current;
            bool changed = false;
            foreach (Stage stage in new[] { Stage.Generator, Stage.Simulation, Stage.Reconstruction })
            {
                if (filter.Passes(stage)) continue;
                bool now = false, was = false;
                foreach (Event e in read) now |= HasStage(e, stage);
                foreach (Event e in before) was |= HasStage(e, stage);
                if (!now || was) continue;
                if (stage == Stage.Generator) filter.Generator = true;
                else if (stage == Stage.Simulation) filter.Simulation = true;
                else filter.Reconstruction = true;
                changed = true;
            }
            if (changed) EventFilter.NotifyChanged();
        }

        /// <summary>
        /// Events read that hold nothing of the stages shown would draw nothing — a file of
        /// reconstructed objects alone (NanoAOD, an ATLAS or ALICE ntuple) under the generator and
        /// simulation switches. Then every stage they do hold is shown instead: the highlight
        /// (<see cref="StageColours.HighlightOf"/>) draws the latest of them in its colours and the others
        /// grey under it, so that one picture is seen at a time. A choice that shows something is left as it is.
        /// </summary>
        public static void ShowStagesHeld(IReadOnlyList<Event> read)
        {
            EventFilter filter = EventFilter.Current;
            bool Has(Event e, Stage s) => e.Count(ItemKind.Particle, s) > 0 || e.Count(ItemKind.Track, s) > 0 ||
                                          e.Count(ItemKind.Hit, s) > 0 || e.Count(ItemKind.Cluster, s) > 0;
            bool generator = false, simulation = false, reconstruction = false;
            foreach (Event e in read)
            {
                generator |= Has(e, Stage.Generator);
                simulation |= Has(e, Stage.Simulation);
                reconstruction |= Has(e, Stage.Reconstruction);
            }
            if (!generator && !simulation && !reconstruction) return;
            if (filter.StagesShown == 0) return; // every stage switched off: the user's choice, kept
            if ((filter.Generator && generator) || (filter.Simulation && simulation) || (filter.Reconstruction && reconstruction)) return;
            filter.Generator = generator;
            filter.Simulation = simulation;
            filter.Reconstruction = reconstruction;
            EventFilter.NotifyChanged();
        }

        private static void Poll()
        {
            if (task == null || !task.IsCompleted) return;
            BridgeResult result = task.Status == TaskStatus.RanToCompletion ? task.Result : new BridgeResult { Error = task.Exception?.GetBaseException().Message ?? "stopped" };
            task = null;
            double took = EditorApplication.timeSinceStartup - startedAt;
            if (counting)
            {
                counting = false;
                LastFailed = !result.Ok;
                if (!result.Ok) Status = "The selection could not be applied: " + result.Error;
                else
                {
                    Selected = result.Json.Value<long>("selected");
                    Status = $"The selection keeps {Selected:N0} of {result.Json.Value<long>("entries"):N0} events ({took:F1} s).";
                }
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
                return;
            }
            try
            {
                if (!result.Ok)
                {
                    LastFailed = true;
                    Status = "The events could not be read: " + result.Error;
                    Debug.LogWarning("RootView: " + Status + "\n" + result.Stderr);
                    return;
                }
                List<Event> read = Decoded(EventIO.Load(output));
                var before = new List<Event>(EventPlayer.Events);
                if (readInPlace && read.Count > 0)
                {
                    // in place of the events read before: what the particle gun fired is another list
                    var ofFiles = new HashSet<Event>();
                    foreach (Event one in before)
                        if (!FireRun.OfTheGun(one)) ofFiles.Add(one);
                    if (ofFiles.Count > 0) EventPlayer.Remove(ofFiles);
                }
                int at = EventPlayer.Events.Count, traced = 0, onHits = 0;
                // The file keeps each particle's vertex and end, not its steps, and a track's fit at the
                // vertex: paths through the field in use (Paths), so that the events can be drawn and played.
                IField field = FieldTools.Current;
                foreach (Event one in read)
                {
                    Event filled = Filled(one, field, out int some, out int ended);
                    EventPlayer.Add(filled);
                    lastRead.Add(filled);
                    traced += some;
                    onHits += ended;
                }
                EventTools.LayerOnDetector();
                EventTools.HitsOnDetector();
                ShowStagesNew(read, readInPlace ? new List<Event>() : before);
                ShowStagesHeld(read);
                if (EventPlayer.Events.Count > at) EventPlayer.Show(at, EventPlayer.KeepTime); // brought by the read, not gone to by hand: never plays on
                JObject j = result.Json;
                long tracks = j.Value<long>("tracks");
                // the hits and links as read: without the hits that repeat another exactly (ExactRepeats), said beside them,
                // nor the links of theirs that the copy kept has too; each counted as the bridge counts them
                long hitsRead = 0, links = 0, oneEnded = 0, ofRelations = 0, withoutParticle = 0;
                int repeats = 0;
                foreach (Event one in read)
                {
                    hitsRead += one.Hits.Count;
                    repeats += ExactRepeats.Of(one);
                    CountLinks(one, ref links, ref oneEnded, ref ofRelations);
                    for (int i = 0; i < one.Hits.Count; i++)
                        if (one.Hits.Stage[i] == Stage.Simulation && one.Hits.Particle[i] < 0) withoutParticle++;
                }
                long linksLeftOut = repeats > 0 ? Math.Max(0, j.Value<long>("links") - links) : 0;
                // what the links are, in one parenthesis: those of one item alone, those of the relations (what the
                // reconstruction made an item of), the associations left out, and the exact repeats' left out
                long unresolved = j.Value<long>("linksUnresolved");
                var linksAre = new List<string>();
                if (oneEnded > 0) linksAre.Add($"{oneEnded:N0} of one item alone: the file does not hold the other");
                if (ofRelations > 0) linksAre.Add($"{ofRelations:N0} of what the reconstruction made an item of");
                if (unresolved > 0) linksAre.Add($"{unresolved:N0} associations point to collections the file does not hold, left out");
                if (linksLeftOut > 0) linksAre.Add($"{linksLeftOut:N0} of the exact repeats left out: the copy kept has the same");
                // the whole of it: the bridge's reading, then the paths traced through the field
                took = EditorApplication.timeSinceStartup - startedAt;
                Status = $"{read.Count} event" + (read.Count == 1 ? "" : "s") + $" of {Path.GetFileName(File)} read in {took:F1} s" +
                         (string.IsNullOrWhiteSpace(Where) ? "" : " (kept by the selection: entries " + string.Join(", ", (j["read"] as JArray)?.Values<long>() ?? new long[0]) + ")") + ": " +
                         $"{j.Value<long>("particles"):N0} particles" + (j.Value<long>("background") > 0 ? $" ({j.Value<long>("background"):N0} background)" : "") + $", {hitsRead:N0} hits" +
                         (repeats > 0 ? $" ({ExactRepeats.Said(repeats)})" : "") +
                         (j.Value<long>("clusters") > 0 ? $", {j.Value<long>("clusters"):N0} clusters" : "") +
                         (tracks > 0 ? $", {tracks:N0} reconstructed tracks ({onHits:N0} followed through the field to their last hit)" : "") +
                         (links > 0 || linksAre.Count > 0 ? $", {links:N0} links" + (linksAre.Count > 0 ? " (" + string.Join("; ", linksAre) + ")" : "") : "") +
                         (j.Value<long>("tracksWithoutField") > 0 ? $"; {j.Value<long>("tracksWithoutField"):N0} tracks have no momentum: no field is in use to turn their curvature into one" : "") +
                         (withoutParticle > 0 ? $"; {withoutParticle:N0} simulated hits without a particle" : "") +
                         $"; {traced:N0} paths traced through the field in use (the file keeps no steps)";
                SceneView.RepaintAll();
            }
            catch (Exception failure)
            {
                LastFailed = true;
                Status = "What the bridge wrote could not be read: " + failure.Message;
            }
            finally
            {
                if (!string.IsNullOrEmpty(output) && System.IO.File.Exists(output)) System.IO.File.Delete(output);
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            }
        }

        // An event's links, counted as the bridge counts them: all of them, those of one item alone (the file does not hold
        // the other), and those of the relations, named "<collection>.<relation>" after a collection the event holds items of.
        private static void CountLinks(Event e, ref long all, ref long oneEnded, ref long ofRelations)
        {
            var l = e.Links;
            all += l.Count;
            if (l.Count == 0) return;
            var ofItems = new bool[e.Collections.Count];
            foreach (ItemKind kind in new[] { ItemKind.Particle, ItemKind.TrackPoint, ItemKind.Hit, ItemKind.Cluster, ItemKind.Track })
            {
                var t = e.Table(kind);
                for (int i = 0; i < t.Count; i++) ofItems[t.Collection[i]] = true;
            }
            var named = new HashSet<string>(StringComparer.Ordinal);
            for (int c = 0; c < ofItems.Length; c++)
                if (ofItems[c]) named.Add(e.Collections[c]);
            var relation = new bool[e.Collections.Count];
            for (int c = 0; c < relation.Length; c++)
            {
                string name = e.Collections[c];
                int dot = name.LastIndexOf('.');
                relation[c] = dot > 0 && named.Contains(name.Substring(0, dot));
            }
            for (int i = 0; i < l.Count; i++)
                if (!l.From[i].IsValid || !l.To[i].IsValid) oneEnded++;
                else if (relation[l.Collection[i]]) ofRelations++;
        }
    }
}
