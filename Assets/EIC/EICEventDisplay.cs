using System.Collections.Generic;
using System.IO;
using RootView.Rendering;
using UnityEngine;

namespace EIC
{
    /// <summary>
    /// The EIC's event display: a simulation of the ePIC detector (npsim's output, EDM4hep) shown as it
    /// is — its generation and its simulation — and reconstructed by EICrecon, run in the EIC's
    /// container (eic-shell) through Docker. The reconstruction is made from that very simulation, so
    /// the three stages are of the same events.
    /// </summary>
    [AddComponentMenu("EIC/EIC Event Display")]
    public sealed class EICEventDisplay : EventDisplay
    {
        [EventInput("Simulation", Required = true)]
        [Tooltip("npsim's output for the ePIC detector (EDM4hep, .edm4hep.root): the generated particles and what Geant4 made of them.")]
        public string SimulationFile;

        [EventInput("Noise")]
        [Tooltip("A simulation of background (npsim's output too: beam gas, synchrotron radiation…). Its events are laid over each event of the simulation at random times within the frame, before EICrecon, which then reconstructs the two together.")]
        public string NoiseFile;
        [Tooltip("How many events of the noise are laid over each event of the simulation.")]
        [Min(0)] public int NoiseEvents = 4;
        [Tooltip("The frame the noise is spread over at random, ns.")]
        [Min(1)] public double FrameNs = 200;
        [Tooltip("The seed of the random times; 0: another one each time.")]
        public int Seed = 1;

        [Tooltip("The EIC's container image EICrecon is run in (what eic-shell starts).")]
        public string Image = "eicweb/eic_xl:nightly";
        [Tooltip("The platform the image is run as. The EIC's images are built for linux/amd64; on an Apple chip they run emulated, slower.")]
        public string Platform = "linux/amd64";
        [Tooltip("The detector's configuration EICrecon reconstructs in (DETECTOR_CONFIG); empty: the image's own.")]
        public string DetectorConfig = "";
        [Tooltip("More of EICrecon's parameters, as on its command line (-Pname=value …).")]
        public string Parameters = "";

        public override string Experiment => "EIC";
        public override string EventFile => SimulationFile;

        public override EventDisplayCommand Reconstruction(string output)
        {
            string input = ExperimentScene.Absolute(SimulationFile);
            if (string.IsNullOrEmpty(input)) return null;
            int events = Events;
            var command = new EventDisplayCommand
            {
                Program = "docker",
                Output = output,
                Says = $"EICrecon on {events} event" + (events == 1 ? "" : "s") + $" of {Path.GetFileName(input)}…",
            };
            // The simulation is seen in the container under /in, and what is written comes out of /out.
            command.Arguments.AddRange(new[] { "run", "--rm" });
            if (!string.IsNullOrWhiteSpace(Platform)) command.Arguments.AddRange(new[] { "--platform", Platform.Trim() });
            command.Arguments.AddRange(new[] { "-v", Path.GetDirectoryName(input) + ":/in:ro", "-v", Path.GetDirectoryName(output) + ":/out" });
            if (!string.IsNullOrWhiteSpace(DetectorConfig)) command.Arguments.AddRange(new[] { "-e", "DETECTOR_CONFIG=" + DetectorConfig.Trim() });

            var recon = new List<string> { "eicrecon", "-Ppodio:output_file=/out/" + Path.GetFileName(output), "-Pjana:nevents=" + events };
            foreach (string parameter in (Parameters ?? string.Empty).Split(new[] { ' ', '\n', '\t' }, System.StringSplitOptions.RemoveEmptyEntries))
                recon.Add(parameter);

            string noise = WithNoise ? ExperimentScene.Absolute(NoiseFile) : null;
            if (noise == null)
            {
                command.Arguments.Add(Image);
                command.Arguments.AddRange(recon);
                command.Arguments.Add("/in/" + Path.GetFileName(input));
                return command;
            }
            // With noise: the EIC's timeframe builder first lays the noise over each event at random times;
            // EICrecon then reconstructs what it wrote. (The builder can mark the noise's particles by an offset
            // on their generator status; the reader takes any status above zero for the generator's, so it is
            // not asked for until the reader knows a particle's source.)
            string merged = "/out/" + Path.GetFileNameWithoutExtension(output) + ".merged.edm4hep.root";
            command.Says = $"Noise over {events} event" + (events == 1 ? "" : "s") + $" of {Path.GetFileName(input)}, then EICrecon…";
            command.Arguments.AddRange(new[] { "-v", Path.GetDirectoryName(noise) + ":/noise:ro" });
            var number = System.Globalization.CultureInfo.InvariantCulture;
            var build = new List<string>
            {
                "timeframe_builder", "-n", events.ToString(number), "-d", FrameNs.ToString("R", number), "--random-seed", Seed.ToString(number),
                "--source:signal:input_files", "/in/" + Path.GetFileName(input), "--source:signal:static_events", "true", "--source:signal:events_per_frame", "1",
                "--source:noise:input_files", "/noise/" + Path.GetFileName(noise), "--source:noise:static_events", "true",
                "--source:noise:events_per_frame", NoiseEvents.ToString(number),
                "--source:noise:repeat_on_eof", "true", "-o", merged,
            };
            recon.Add(merged);
            command.Arguments.Add(Image);
            command.Arguments.AddRange(new[] { "bash", "-c", Quoted(build) + " && " + Quoted(recon) });
            return command;
        }

        // EICrecon adds the electronics noise of the silicon trackers to what it digitises
        // (SiBarrelNoiseRawHits, SiEndcapTrackerNoiseRawHits, SiBarrelVertexNoiseRawHits…).
        public override bool HoldsNoise(string collection) =>
            collection != null && collection.StartsWith("Si", System.StringComparison.Ordinal) && collection.EndsWith("RecHits", System.StringComparison.Ordinal);

        // ePIC's own types that are known here and hold nothing an event display draws: raw signals without a
        // place in space, and numbers about the whole event. (A type is taken off this list of "other" when it
        // is read as something drawn.)
        private static readonly string[] NotDrawn =
        {
            "edm4eic::RawTrackerHitData", "edm4eic::RawCALOROCHitData", "edm4hep::RawCalorimeterHitData", "edm4eic::SimPulseData",
            "edm4eic::InclusiveKinematicsData", "edm4eic::HadronicFinalStateData",
        };

        public override IEnumerable<KeyValuePair<string, string>> Types
        {
            get
            {
                foreach (string type in NotDrawn) yield return new KeyValuePair<string, string>(type, "other");
            }
        }

        private bool WithNoise => !string.IsNullOrEmpty(NoiseFile) && NoiseEvents > 0;

        // Words as one line of a shell, each kept whole.
        private static string Quoted(List<string> words)
        {
            var line = new System.Text.StringBuilder();
            foreach (string word in words)
            {
                if (line.Length > 0) line.Append(' ');
                line.Append('\'').Append(word.Replace("'", "'\\''")).Append('\'');
            }
            return line.ToString();
        }

        public override string NoReconstruction => "Choose a simulation first: EICrecon reconstructs what npsim wrote.";
    }
}
