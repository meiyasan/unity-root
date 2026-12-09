using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;
using Event = RootView.Physics.Event;

namespace EIC.Tests
{
    /// <summary>
    /// The EIC's reconstruction as a command line: EICrecon on the simulation, or timeframe_builder then
    /// EICrecon with noise, run where EICrecon is installed; each file given whole, quoted for the shell;
    /// laid out one option a line, and the same command, word for word, as it was on one line. And what
    /// the files say of each event: the campaign's statuses, and the event builder's GNN as its files hold it.
    /// </summary>
    public sealed class EICEventDisplayTests
    {
        private const string Output = "/Users/someone/My Project/var/data/reconstruction/pions.reconstructed.root";
        private const string Merged = "/Users/someone/My Project/var/data/reconstruction/pions.reconstructed.merged.edm4hep.root";

        // The calorimeters' simulated hits and their links, kept in EICrecon's output.
        private const string Kept = "-Ppodio:output_include_collections=HcalBarrelHits,HcalBarrelHitsContributions,HcalBarrelRawHitAssociations,HcalBarrelRawHitLinks,EcalEndcapPHits,EcalEndcapPHitsContributions,EcalEndcapPRawHitAssociations,EcalEndcapPRawHitLinks,EcalEndcapNHits,EcalEndcapNHitsContributions,EcalEndcapNRawHitAssociations,EcalEndcapNRawHitLinks,HcalEndcapNHits,HcalEndcapNHitsContributions,HcalEndcapNRawHitAssociations,HcalEndcapNRawHitLinks";

        // The commands as the display wrote them before they were laid out one option a line.
        private const string WithoutNoiseBefore = "eicrecon -Ppodio:output_file={output} -Pjana:nevents={events} " + Kept + " {input}";
        private const string WithNoiseBefore = "timeframe_builder -n {events} -d {frame} --random-seed {seed}"
            + " --source:signal:input_files {input} --source:signal:static_events true --source:signal:events_per_frame 1"
            + " --source:noise:input_files {noise} --source:noise:static_events true --source:noise:events_per_frame {noise_events}"
            + " --source:noise:repeat_on_eof true --source:noise:status_offset 1000 -o {merged} &&\n"
            + "eicrecon -Ppodio:output_file={output} -Pjana:nevents={events} " + Kept + " {merged}";

        // The EIC's command as it was first written, on one line: before EICrecon kept the calorimeters'
        // simulated hits and timeframe_builder set the background apart.
        private const string FormerWithNoise = "timeframe_builder -n {events} -d {frame} --random-seed {seed}"
            + " --source:signal:input_files {input} --source:signal:static_events true --source:signal:events_per_frame 1"
            + " --source:noise:input_files {noise} --source:noise:static_events true --source:noise:events_per_frame {noise_events}"
            + " --source:noise:repeat_on_eof true -o {merged} &&\n"
            + "eicrecon -Ppodio:output_file={output} -Pjana:nevents={events} {merged}";

        private static EICEventDisplay Make(out GameObject holder)
        {
            holder = new GameObject("EIC display under test") { hideFlags = HideFlags.HideAndDontSave };
            var display = holder.AddComponent<EICEventDisplay>();
            display.SimulationFile = "/Users/someone/My Project/var/data/sim/pions.edm4hep.root";
            display.NoiseFile = string.Empty;
            return display;
        }

        // A command as it was before, filled in with the display's values of now.
        private static string Before(EICEventDisplay display, string template)
        {
            string line = CommandTemplate.Expand(template, display.Placeholders(Output), out string problem);
            Assert.That(problem, Is.Null);
            return line;
        }

        [Test]
        public void TheCampaignsStatusesSayTheirStreamsProcessOrBackground()
        {
            GeneratorStatusCode code = EICEventDisplay.Campaign;
            string Named(int status) => code.Name(code.Decode(status));
            // streams 10 and up: the processes, a status's class its stream - 10 in the GNN's list
            Assert.That(Named(10001), Is.EqualTo("ncdisq1"));
            Assert.That(Named(15001), Is.EqualTo("ccdisq1000"));
            Assert.That(Named(17001), Is.EqualTo("dvcs"));
            Assert.That(Named(20001), Is.EqualTo("dempq3to10"));
            Assert.That(Named(30001), Is.EqualTo("mesonsf"));
            Assert.That(Named(31001), Is.EqualTo("cohphi"));
            Assert.That(Named(32001), Is.EqualTo("rho"));
            Assert.That(Named(35001), Is.EqualTo("photoprod"));
            Assert.That(Named(35999), Is.EqualTo("photoprod"), "the largest status in the files");
            // streams 1 to 6: the background, in its bands
            Assert.That(Named(2001), Is.EqualTo("synchrotron radiation"));
            Assert.That(Named(3001), Is.EqualTo("electron beam gas"));
            Assert.That(Named(6001), Is.EqualTo("proton beam gas"));
            Assert.That(Named(1001), Is.EqualTo("noise"), "what timeframe_builder lays over the simulation here");
            Assert.That(code.Decode(3001).IsBackground, Is.True);
            Assert.That(code.Decode(17001).IsBackground, Is.False);
            // stream 0: the generator's own code, nothing said
            Assert.That(code.Decode(1).Known, Is.False);
            Assert.That(code.Name(code.Decode(1)), Is.Empty);
            Assert.That(code.Decode(4).Known, Is.False);
            // a collision of the frame, were it said
            GeneratorStatusCode.Origin o = code.Decode(1017001);
            Assert.That((o.Slot, code.Name(o), o.Code), Is.EqualTo((1, "dvcs", 1)), "dvcs, of the frame's collision 1");
            Assert.That(code.Through16Bits, Is.False, "35 999 fits in npsim's 16 bits: nothing to recover");
        }

        // The GNN's collections of hits, in the order of its numbers per hit (the event builder's 21, then the Roman pots').
        private static readonly string[] SegmentedHits =
        {
            "SiBarrelVertexRecHits", "SiBarrelTrackerRecHits", "SiEndcapTrackerRecHits", "B0TrackerRecHits",
            "MPGDBarrelRecHits", "OuterMPGDBarrelRecHits", "BackwardMPGDEndcapRecHits", "ForwardMPGDEndcapRecHits",
            "TOFBarrelRecHits", "TOFEndcapRecHits", "EcalBarrelScFiRecHits", "EcalBarrelImagingRecHits",
            "EcalEndcapNRecHits", "EcalEndcapPRecHits", "EcalFarForwardZDCRecHits", "B0ECalRecHits",
            "HcalBarrelRecHits", "HcalEndcapNRecHits", "HcalEndcapPInsertRecHits", "HcalFarForwardZDCRecHits",
            "LFHCALRecHits", "ForwardRomanPotRecHits",
        };

        // An event as the event builder's files hold one: two hits in each of the GNN's collections (each
        // collection's second hit first, as a file need not keep them in order), and its numbers as event
        // headers' weights. The label: dvcs (class 7) with p 0.95, two collisions, accepted. Per hit, in
        // the collections' order and each one's hits by their number: the GNN's collision (-1 for the
        // silicon's, not scored; 1 for the first hit of each other collection, 2 for the second) and the
        // truth's, numbered again (2 and 1; the silicon's 0, background). Without the Roman pots' hits the
        // numbers keep theirs at the end, as the files without them do.
        private static Event Candidate(bool romanPots)
        {
            var predicted = new List<double>();
            var truth = new List<double>();
            var b = new EventBuilder();
            int along = 0;
            foreach (string collection in SegmentedHits)
            {
                bool silicon = collection.StartsWith("Si", System.StringComparison.Ordinal);
                for (int id = 0; id < 2; id++)
                {
                    predicted.Add(silicon ? -1 : id + 1);
                    truth.Add(silicon ? 0 : 2 - id);
                }
                if (!romanPots && collection == "ForwardRomanPotRecHits") continue;
                for (int id = 1; id >= 0; id--)
                    b.Add(new Hit { Stage = Stage.Reconstruction, Collection = collection, Id = id, Position = new Vec3(10 * ++along, id, 0), Energy = 1e-3, Particle = -1 });
            }
            b.Header = new EventHeader
            {
                Source = "chk_prod11rp_disp_o.root", Entry = 3712,
                Values = new EventValues(new List<ValueColumn>
                {
                    new ValueColumn { Collection = "CandidateGNNLabel", Field = "weight", Values = new double[] { 1 } },
                    new ValueColumn { Collection = "CandidateGNNLabel", Field = "weights_begin", Values = new double[] { 0 } },
                    new ValueColumn { Collection = "CandidateGNNLabel", Field = "weights_end", Values = new double[] { 5 } },
                    new ValueColumn { Collection = "CandidateGNNLabel", Field = "weights", Values = new[] { 7, 0.95, 0.01, 2, 1 } },
                    new ValueColumn { Collection = "CandidateGNNSegmentation", Field = "weights", Values = predicted.ToArray() },
                    new ValueColumn { Collection = "CandidateGNNSegmentationTruth", Field = "weights", Values = truth.ToArray() },
                }),
            };
            return b.Build();
        }

        private static int HitOf(Event e, string collection, long id)
        {
            for (int i = 0; i < e.Hits.Count; i++)
                if (e.CollectionName(ItemKind.Hit, i) == collection && e.Hits.Id[i] == id) return i;
            Assert.Fail($"no hit {id} of {collection}");
            return -1;
        }

        [Test]
        public void TheGNNsVerdictIsReadAsTheEventBuildersFilesHoldIt()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                VerdictLayout layout = display.Classifier;
                Assert.That(layout.SegmentationHits, Is.EqualTo(SegmentedHits), "the collections, in the order of the numbers");
                Assert.That(layout.Collections, Is.EqualTo(new[] { "CandidateGNNLabel", "CandidateGNNSegmentation", "CandidateGNNSegmentationTruth" }), "what the reader is asked for");
                Assert.That(layout.ClassNames.Length, Is.EqualTo(26));
                Assert.That((layout.ClassNames[0], layout.ClassNames[7], layout.ClassNames[25]), Is.EqualTo(("ncdisq1", "dvcs", "photoprod")), "the GNN's classes, from 0");
                var withBackground = new List<string> { "background" };
                withBackground.AddRange(layout.ClassNames);
                Assert.That(EICEventDisplay.Campaign.ClassNames, Is.EqualTo(withBackground), "the statuses' classes: the same list, one up");

                foreach (bool romanPots in new[] { true, false })
                {
                    Event e = Candidate(romanPots);
                    string which = romanPots ? "with the Roman pots" : "without the Roman pots' hits";
                    Verdict v = Verdict.Of(e, layout);
                    Assert.That(v, Is.Not.Null, which);
                    Assert.That(v.Line, Is.EqualTo("Classified by the GNN as dvcs (p = 0.95)"), which);
                    foreach (string collection in SegmentedHits)
                    {
                        if (!romanPots && collection == "ForwardRomanPotRecHits") continue;
                        bool silicon = collection.StartsWith("Si", System.StringComparison.Ordinal);
                        for (int id = 0; id < 2; id++)
                        {
                            int hit = HitOf(e, collection, id);
                            Assert.That(v.SlotOf(e, hit), Is.EqualTo(silicon ? -1 : id + 1), $"{which}: {collection} {id}: the GNN's collision; -1 not scored");
                            Assert.That(v.TrueSlotOf(e, hit), Is.EqualTo(silicon ? 0 : 2 - id), $"{which}: {collection} {id}: the truth's");
                        }
                    }

                    // held against the truth the file gives: the GNN's 1 is the truth's 2, and every scored hit right
                    SegmentationQuality s = SegmentationQuality.Judge(e, v, null, null);
                    Assert.That(s, Is.Not.Null, which + ": no simulated hits needed");
                    Assert.That((s.CollisionOfSlot(1), s.CollisionOfSlot(2)), Is.EqualTo((2, 1)), which);
                    int scored = 2 * (romanPots ? 19 : 18);
                    Assert.That((s.Right, s.Wrong, s.Shared, s.NotJudged), Is.EqualTo((scored, 0, 0, 0)), which + ": the silicon's hits, not scored, not counted");
                    Assert.That(s.OfHit(HitOf(e, "SiBarrelVertexRecHits", 0)), Is.EqualTo(Segmented.Unknown), which);
                }
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void ACollisionsTrueQ2SaysWhichOfTheCampaignsClassesItCanBe()
        {
            IReadOnlyList<string> Of(double q2, bool cc = false, bool whole = false) =>
                EICEventDisplay.CampaignClasses(new Kinematics { Q2 = q2, ChargedCurrent = cc, HadronWhole = whole });
            Assert.That(Of(7.4), Is.EqualTo(new[] { "ncdisq1" }));
            Assert.That(Of(50), Is.EqualTo(new[] { "ncdisq1", "ncdisq10" }), "the samples overlap: both said");
            Assert.That(Of(2000), Is.EqualTo(new[] { "ncdisq1", "ncdisq10", "ncdisq100", "ncdisq1000" }));
            Assert.That(Of(0.3), Is.EqualTo(new[] { "photoprod" }));
            Assert.That(Of(500, cc: true), Is.EqualTo(new[] { "ccdisq100" }));
            Assert.That(Of(50, cc: true), Is.Empty);
            Assert.That(Of(50, whole: true), Is.Empty, "exclusive or diffractive: not told by Q² alone");
        }

        [Test]
        public void WithoutNoiseEICreconReconstructsTheSimulation()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                Assert.That(display.DefaultCommand, Is.EqualTo("eicrecon \\\n  -Ppodio:output_file={output} \\\n  -Pjana:nevents={events} \\\n  " + Kept + " \\\n  {input}"));
                EventDisplayCommand asked = display.Reconstruction(Output);
                Assert.That(asked.Problem, Is.Null);
                Assert.That(asked.Line, Is.EqualTo(
                    $"eicrecon \\\n  -Ppodio:output_file='{Output}' \\\n  -Pjana:nevents={display.Events} \\\n  {Kept} \\\n  '/Users/someone/My Project/var/data/sim/pions.edm4hep.root'"));
                Assert.That(asked.Line, Does.Not.Contain("docker").And.Not.Contain("/in/").And.Not.Contain("/out/"));
                Assert.That(CommandTemplate.Words(asked.Line), Is.EqualTo(CommandTemplate.Words(Before(display, WithoutNoiseBefore))), "word for word the line of before");

                // a configuration and parameters of the user's go on EICrecon's line
                display.DetectorConfig = "epic_craterlake_10x100";
                display.Parameters = "-Pdd4hep:xml_files=a.xml\n  -Pjana:debug_plugin_loading=1";
                Assert.That(display.DefaultCommand, Is.EqualTo(
                    "DETECTOR_CONFIG={detector_config} eicrecon \\\n  -Ppodio:output_file={output} \\\n  -Pjana:nevents={events} \\\n  " + Kept + " \\\n  {parameters} \\\n  {input}"));
                asked = display.Reconstruction(Output);
                Assert.That(asked.Line, Does.StartWith("DETECTOR_CONFIG=epic_craterlake_10x100 eicrecon \\\n"));
                Assert.That(asked.Line, Does.Contain("\\\n  -Pdd4hep:xml_files=a.xml   -Pjana:debug_plugin_loading=1 \\\n"), "the parameters as written, on one line");
                string before = "DETECTOR_CONFIG={detector_config} eicrecon -Ppodio:output_file={output} -Pjana:nevents={events} " + Kept + " -Pdd4hep:xml_files=a.xml   -Pjana:debug_plugin_loading=1 {input}";
                Assert.That(CommandTemplate.Words(asked.Line), Is.EqualTo(CommandTemplate.Words(Before(display, before))));
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void WithNoiseTimeframeBuilderLaysItOverTheSimulationBeforeEICrecon()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                display.NoiseFile = "/Users/someone/My Project/var/data/sim/noise.edm4hep.root";
                display.NoiseEvents = 4;
                display.Frame = 200;
                display.Seed = 1;
                Assert.That(display.DefaultCommand, Is.EqualTo(
                    "timeframe_builder \\\n"
                    + "  -n {events} \\\n"
                    + "  -d {frame} \\\n"
                    + "  --random-seed {seed} \\\n"
                    + "  --source:signal:input_files {input} \\\n"
                    + "  --source:signal:static_events true \\\n"
                    + "  --source:signal:events_per_frame 1 \\\n"
                    + "  --source:noise:input_files {noise} \\\n"
                    + "  --source:noise:static_events true \\\n"
                    + "  --source:noise:events_per_frame {noise_events} \\\n"
                    + "  --source:noise:repeat_on_eof true \\\n"
                    + "  --source:noise:status_offset 1000 \\\n"
                    + "  -o {merged} && \\\n"
                    + "eicrecon \\\n"
                    + "  -Ppodio:output_file={output} \\\n"
                    + "  -Pjana:nevents={events} \\\n"
                    + "  " + Kept + " \\\n"
                    + "  {merged}"));
                EventDisplayCommand asked = display.Reconstruction(Output);
                Assert.That(asked.Problem, Is.Null);
                Assert.That(asked.Line, Does.Contain("\\\n  --source:signal:input_files '/Users/someone/My Project/var/data/sim/pions.edm4hep.root' \\\n"));
                Assert.That(asked.Line, Does.Contain($"\\\n  -o '{Merged}' && \\\neicrecon \\\n"));
                Assert.That(CommandTemplate.Words(asked.Line), Is.EqualTo(CommandTemplate.Words(Before(display, WithNoiseBefore))), "word for word the line of before");

                Assert.That(display.SourceStatusStep, Is.EqualTo(1000), "the noise's particles read back as background, source 1");

                display.Frame = 12.5;
                Assert.That(display.Reconstruction(Output).Line, Does.Contain("\\\n  -d 12.5 \\\n"), "a number with a point");
                display.NoiseEvents = 0;
                Assert.That(display.DefaultCommand, Does.StartWith("eicrecon "), "no noise events: no noise");
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void TheSettingsAreVariablesOfTheCommandWithTheValuesTheyHad()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                List<CommandVariable> rows = display.Variables(Output);
                Assert.That(rows.ConvertAll(one => one.Name), Is.EqualTo(new[]
                {
                    "input", "output", "events", "project", "noise", "merged", "noise_events", "frame", "seed", "detector_config", "parameters",
                }));
                CommandVariable merged = rows.Find(one => one.Name == "merged");
                Assert.That((merged.Kind, merged.Value), Is.EqualTo((CommandVariableKind.Computed, Merged)));
                Assert.That(merged.From, Does.Contain("timeframe_builder"));
                var settings = rows.FindAll(one => one.Kind == CommandVariableKind.Setting);
                Assert.That(settings.ConvertAll(one => (one.Name, one.Field, one.Value, one.AsWritten)), Is.EqualTo(new[]
                {
                    ("noise_events", "NoiseEvents", "4", false), ("frame", "Frame", "200", false), ("seed", "Seed", "1", false),
                    ("detector_config", "DetectorConfig", "", false), ("parameters", "Parameters", "", true),
                }), "the values of before, kept under the fields' names");
                Assert.That(settings.ConvertAll(one => one.Label), Is.EqualTo(new[] { "Noise events", "Frame (ns)", "Seed", "Detector config", "Parameters" }));
                Assert.That(settings.ConvertAll(one => one.Used), Is.EqualTo(new[] { false, false, false, true, true }), "the noise's greyed without its file");
                Assert.That(settings[1].From, Does.Contain("The time frame the noise is spread over at random."), "its tooltip");
                display.NoiseFile = "/Users/someone/My Project/var/data/sim/noise.edm4hep.root";
                Assert.That(display.Variables(Output).FindAll(one => one.Kind == CommandVariableKind.Setting).ConvertAll(one => one.Used), Is.All.True);

                // the scene's own fields, which hold the values set before
                var serialized = new SerializedObject(display);
                foreach (string field in new[] { "NoiseEvents", "Frame", "Seed", "DetectorConfig", "Parameters" })
                    Assert.That(serialized.FindProperty(field), Is.Not.Null, field);
                Assert.That(display.YourVariables, Is.Empty, "none of the user's until they add one");
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void ACommandOfTheUsersThatAsksForNoNoiseChosenDoesNotRun()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                var serialized = new SerializedObject(display);
                serialized.FindProperty(EventDisplay.CommandField).stringValue = "timeframe_builder --source:noise:input_files {noise} -o {merged} && eicrecon {merged}";
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EventDisplayCommand asked = display.Reconstruction(Output);
                Assert.That(asked.Line, Is.Null);
                Assert.That(asked.Problem, Does.StartWith("{noise} has no value"));
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void ASetupSavedWhenEICreconRanInDockerIsReadAsItWas()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                var said = JObject.Parse(@"{
                    ""SimulationFile"": ""var/data/sim/pions.edm4hep.root"", ""NoiseFile"": ""var/data/sim/noise.edm4hep.root"",
                    ""NoiseEvents"": 6, ""FrameNs"": 150.0, ""Seed"": 3,
                    ""Image"": ""eic-shell-container"", ""Platform"": ""linux/amd64"", ""DetectorConfig"": """", ""Parameters"": """" }");
                EventDisplaySetup.ApplyTo(display, said);
                Assert.That((display.NoiseEvents, display.Frame, display.Seed), Is.EqualTo((6, 150.0, 3)), "the frame under its name of now");
                Assert.That(display.CommandIsDefault, Is.True);
                Assert.That(display.YourVariables, Is.Empty);
                var now = new JObject { ["reconstruction"] = JObject.Parse(JsonUtility.ToJson(display)) };
                var saved = new JObject { ["reconstruction"] = said };
                Assert.That(EventDisplaySetup.Differs(saved, now, null, display.GetType(), display.DefaultCommand), Is.False, "the Docker settings gone, the rest the same");
                Assert.That(display.Reconstruction(Output).Line, Does.StartWith("timeframe_builder \\\n  -n "), "with its noise");
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void ASetupThatKeptTheEICsCommandOnOneLineHasTheEICsOwn()
        {
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                display.NoiseFile = "/Users/someone/My Project/var/data/sim/noise.edm4hep.root";
                var said = JObject.Parse(JsonUtility.ToJson(display));
                said[EventDisplay.CommandField] = FormerWithNoise;
                Assert.That(CommandTemplate.SameWords(FormerWithNoise, display.DefaultCommand), Is.False, "a command of before, not the EIC's of now");
                var now = new JObject { ["reconstruction"] = JObject.Parse(JsonUtility.ToJson(display)) };
                Assert.That(EventDisplaySetup.Differs(new JObject { ["reconstruction"] = said }, now, null, display.GetType(), display.DefaultCommand, display.FormerDefaultCommands), Is.False,
                    "the setup is not changed for the EIC's command of before");
                EventDisplaySetup.ApplyTo(display, said);
                Assert.That(display.CommandIsDefault, Is.True, "the EIC's own, not the user's: no Reset");
                Assert.That(display.Command, Does.StartWith("timeframe_builder \\\n  -n {events} \\\n"), "laid out one option a line");
                Assert.That(display.Command, Does.Contain("--source:noise:status_offset").And.Contain(EICEventDisplay.KeptCollections), "the EIC's of now");
                Assert.That(new SerializedObject(display).FindProperty(EventDisplay.CommandField).stringValue, Is.Empty);
                // a line of the user's, near it, stays theirs
                said[EventDisplay.CommandField] = FormerWithNoise.Replace("-n {events}", "-n 3");
                EventDisplaySetup.ApplyTo(display, said);
                Assert.That(display.CommandIsDefault, Is.False);
                said[EventDisplay.CommandField] = string.Empty;
                EventDisplaySetup.ApplyTo(display, said);
                // and it follows the settings again
                display.NoiseFile = string.Empty;
                Assert.That(display.Command, Does.StartWith("eicrecon \\\n"));
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void TheLineLaidOutRunsAsTheLineOfBefore()
        {
            if (Application.platform == RuntimePlatform.WindowsEditor) Assert.Ignore("POSIX shells only.");
            EICEventDisplay display = Make(out GameObject holder);
            try
            {
                display.NoiseFile = "/Users/someone/My Project/var/data/sim/noise.edm4hep.root";
                display.DetectorConfig = "epic_craterlake";
                display.Parameters = "-Pjana:debug_plugin_loading=1 -Pname='a b'";
                EventDisplayCommand made = display.Reconstruction(Output);
                string line = made.Line;
                // shown in colours, it is the line as it runs: the colours only around what the variables gave
                Assert.That(System.Text.RegularExpressions.Regex.Replace(PanelStyle.Coloured(line, made.Filled, PanelStyle.CodeVariable), "</?color[^>]*>", string.Empty), Is.EqualTo(line));
                Assert.That(made.Filled.Exists(span => line.Substring(span.Start, span.Length) == "'" + display.NoiseFile + "'"), Is.True, "the noise file, as it went in");
                string before = Before(display, WithNoiseBefore.Replace("{merged} &&\neicrecon -P", "{merged} &&\nDETECTOR_CONFIG={detector_config} eicrecon -P")
                    .Replace(Kept + " {merged}", Kept + " -Pjana:debug_plugin_loading=1 -Pname='a b' {merged}"));
                // the two programs as functions that say what they are given
                const string Programs = "timeframe_builder() { printf 'timeframe_builder'; printf '|%s' \"$@\"; printf '\\n'; }\n"
                    + "eicrecon() { printf 'eicrecon %s' \"$DETECTOR_CONFIG\"; printf '|%s' \"$@\"; printf '\\n'; }\n";
                foreach (string shell in new[] { "/bin/sh", "/bin/bash", "/bin/zsh" })
                {
                    if (!System.IO.File.Exists(shell)) continue;
                    string said = RunIn(shell, Programs + line);
                    Assert.That(said, Does.Contain("|-o|" + Merged + "\n").And.Contain("eicrecon epic_craterlake|-Ppodio:output_file=" + Output + "|-Pjana:nevents="), shell);
                    Assert.That(said, Does.Contain("|-Pjana:debug_plugin_loading=1|-Pname=a b|" + Merged), shell + ": the parameters as written");
                    Assert.That(said, Is.EqualTo(RunIn(shell, Programs + before)), shell + ": as the line of before");
                }
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        private static string RunIn(string shell, string line)
        {
            var start = new System.Diagnostics.ProcessStartInfo(shell) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add(line);
            using (var run = System.Diagnostics.Process.Start(start))
            {
                string said = run.StandardOutput.ReadToEnd();
                Assert.That(run.WaitForExit(10000), Is.True, shell);
                return said;
            }
        }
    }
}
