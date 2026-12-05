using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace RootView.Rendering
{
    /// <summary>
    /// Marks a field of an <see cref="EventDisplay"/> as a file the experiment's display needs: the
    /// Inspector shows it with its state (there, missing) and a button to choose it.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class EventInputAttribute : PropertyAttribute
    {
        /// <summary>The name shown before the file.</summary>
        public readonly string Label;
        /// <summary>Without it the display has nothing to show.</summary>
        public bool Required;
        /// <summary>The extension a file chooser offers ("root"); empty: any. A folder is chosen with "/".</summary>
        public string Extension = "root";

        public EventInputAttribute(string label) => Label = label;
    }

    /// <summary>A program an experiment's display runs to make a file of events (its reconstruction, say).</summary>
    public sealed class EventDisplayCommand
    {
        /// <summary>The program, by name (found on the user's PATH) or by path.</summary>
        public string Program;
        public readonly List<string> Arguments = new List<string>();
        public string WorkingDirectory;
        /// <summary>The file of events the program writes, read when it ends well.</summary>
        public string Output;
        /// <summary>What is going on, in a line for the user ("EICrecon on 10 events of …").</summary>
        public string Says;
        /// <summary>After this long the program is stopped.</summary>
        public int TimeoutSeconds = 3600;
    }

    /// <summary>
    /// An experiment's event display: the contract every experiment adapts. The package draws events of
    /// any experiment — generated, simulated, reconstructed — and knows none; a class of the project
    /// (Assets/EIC/, Assets/ATLAS/…) says, for its experiment, which files are to be provided and how
    /// its own reconstruction is run. Put beside the scene's <see cref="ExperimentScene"/>, which always
    /// gives the geometry and the field; its Inspector lists what is to be loaded and runs the chain.
    /// </summary>
    [RequireComponent(typeof(ExperimentScene))]
    [DisallowMultipleComponent]
    [ExecuteAlways]
    public abstract class EventDisplay : MonoBehaviour
    {
        /// <summary>The experiment's name ("EIC").</summary>
        public abstract string Experiment { get; }

        /// <summary>The display's name, as its Inspector heads it.</summary>
        public virtual string Title => Experiment + " Event Display";

        /// <summary>The file of events shown as it is: generation, simulation and whatever else it holds.</summary>
        public abstract string EventFile { get; }

        /// <summary>How many events of a file are read at once.</summary>
        public virtual int Events => GetComponent<ExperimentScene>() is ExperimentScene scene ? Mathf.Max(1, scene.EventsToRead) : 10;

        /// <summary>
        /// The program that reconstructs <see cref="EventFile"/> into <paramref name="output"/>, or null
        /// when this experiment's display has none (<see cref="NoReconstruction"/> then says why).
        /// </summary>
        public virtual EventDisplayCommand Reconstruction(string output) => null;

        /// <summary>
        /// The types of the experiment's own data model this display takes care of, each with the kind it is
        /// read as (the reader's kinds: "trackerHits", "clusters", … or "other" for one that is known and has
        /// nothing to draw). A type named here is no longer listed as unknown; what the user chose for it wins.
        /// </summary>
        public virtual IEnumerable<KeyValuePair<string, string>> Types => Array.Empty<KeyValuePair<string, string>>();

        /// <summary>
        /// Whether a collection of reconstructed hits holds the detector's own noise (electronics noise the
        /// experiment's reconstruction adds): such hits with nothing simulated about them are shown as noise,
        /// apart from what was wrongly reconstructed.
        /// </summary>
        public virtual bool HoldsNoise(string collection) => false;

        protected virtual void OnEnable() => RootView.Physics.RecoQuality.NoiseIn = HoldsNoise;

        protected virtual void OnDisable()
        {
            if (RootView.Physics.RecoQuality.NoiseIn == (Func<string, bool>)HoldsNoise) RootView.Physics.RecoQuality.NoiseIn = null;
        }

        /// <summary>Why <see cref="Reconstruction"/> gives nothing, for the user.</summary>
        public virtual string NoReconstruction => "This experiment's display runs no reconstruction: the event file is shown with what it holds.";

        /// <summary>Where the reconstruction of <see cref="EventFile"/> is written: beside the project's data, under the file's name.</summary>
        public virtual string ReconstructionOutput
        {
            get
            {
                string name = Path.GetFileName(EventFile ?? string.Empty);
                foreach (string ending in new[] { ".edm4hep.root", ".root" })
                    if (name.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) { name = name.Substring(0, name.Length - ending.Length); break; }
                if (name.Length == 0) name = "events";
                return ExperimentScene.Absolute(Path.Combine("var", "data", "reconstruction", name + ".reconstructed.root"));
            }
        }

        /// <summary>A file this display declares (<see cref="EventInputAttribute"/>): its field, what it is called, its path as set.</summary>
        public readonly struct InputFile
        {
            public readonly FieldInfo Field;
            public readonly EventInputAttribute Is;
            public readonly string Path;

            public InputFile(FieldInfo field, EventInputAttribute attribute, string path)
            {
                Field = field;
                Is = attribute;
                Path = path;
            }

            public bool Set => !string.IsNullOrEmpty(Path);
            public string Full => ExperimentScene.Absolute(Path);
            public bool There => Set && (Is.Extension == "/" ? Directory.Exists(Full) : File.Exists(Full));
        }

        /// <summary>The files this display declares, in the order of its fields.</summary>
        public List<InputFile> Inputs()
        {
            var found = new List<InputFile>();
            foreach (FieldInfo field in GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.FieldType != typeof(string)) continue;
                var attribute = field.GetCustomAttribute<EventInputAttribute>();
                if (attribute != null) found.Add(new InputFile(field, attribute, field.GetValue(this) as string));
            }
            return found;
        }

        /// <summary>What is still to be provided before anything can be shown, in a line; null when all is there.</summary>
        public virtual string Missing()
        {
            foreach (InputFile input in Inputs())
            {
                if (!input.Is.Required && !input.Set) continue;
                if (!input.Set) return $"{input.Is.Label}: to be chosen.";
                if (!input.There) return $"{input.Is.Label}: not on this computer ({input.Full}).";
            }
            return null;
        }

        private static EventDisplay lastFound;

        /// <summary>The event display of the active scene's experiment, or null.</summary>
        public static EventDisplay OfActiveScene()
        {
            ExperimentScene scene = ExperimentScene.OfActiveScene();
            if (scene == null) return lastFound = null;
            if (lastFound != null && lastFound.gameObject == scene.gameObject) return lastFound;
            return lastFound = scene.GetComponent<EventDisplay>();
        }
    }
}
