using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;
using UnityEngine.Serialization;

namespace RootView.Tests
{
    /// <summary>
    /// What an experiment's event display rests on: the contract every experiment adapts (which files
    /// it declares, what is still to be provided), the events kept as two lists the player never
    /// mixes, the legend's colours as switches, and a reconstructed hit held against the simulation
    /// by its cell before its place.
    /// </summary>
    public sealed class EventDisplayContractTests
    {
        private sealed class TestDisplay : EventDisplay
        {
            [EventInput("Simulation", Required = true)] public string Simulation;
            [EventInput("Noise", Placeholder = "noise")] public string Noise;
            // a setting, not a file; renamed since a setup was saved
            [EventSetting("Frames (n)", Placeholder = "frames", UsedWith = nameof(Noise))]
            [FormerlySerializedAs("FrameCount")] public int Frames = 3;
            [EventSetting("Scale", Placeholder = "scale")] public double Scale = 0.25;
            // shell text: options of the program's, put in as written
            [EventSetting("Options", Placeholder = "options", AsWritten = true)] public string Options = "";

            // the experiment's own command, if it has one
            [System.NonSerialized] public string Default;

            public override string Experiment => "TEST";
            public override string EventFile => Simulation;
            public override string DefaultCommand => Default;
            public override bool HoldsNoise(string collection) => collection == "NoisyHits";

            protected override IEnumerable<CommandVariable> MoreVariables(string output)
            {
                yield return CommandVariable.Computed("made", output + ".made", "Made on the way.");
            }
        }

        private static TestDisplay Make(out GameObject holder)
        {
            holder = new GameObject("test display") { hideFlags = HideFlags.HideAndDontSave };
            return holder.AddComponent<TestDisplay>();
        }

        [Test]
        public void ASettingRenamedSinceASetupWasSavedIsReadUnderItsNewName()
        {
            TestDisplay display = Make(out GameObject holder);
            try
            {
                var said = JObject.Parse("{\"Simulation\": \"var/data/sim/a.edm4hep.root\", \"FrameCount\": 7}");
                JsonUtility.FromJsonOverwrite(EventDisplaySetup.UnderNamesOfNow(said, display.GetType()).ToString(), display);
                Assert.That(display.Frames, Is.EqualTo(7), "the old name is read as the new one");
                Assert.That(display.Simulation, Is.EqualTo("var/data/sim/a.edm4hep.root"));
                Assert.That(said["FrameCount"], Is.Not.Null, "what the setup said is left as it was");
                // saved under both names (a setup written since): the name of now wins
                said["Frames"] = 9;
                JsonUtility.FromJsonOverwrite(EventDisplaySetup.UnderNamesOfNow(said, display.GetType()).ToString(), display);
                Assert.That(display.Frames, Is.EqualTo(9));
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        private static readonly Dictionary<string, string> Values = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
        {
            ["input"] = "/data/My Simulations/pions.edm4hep.root",
            ["output"] = "/data/out/pions.reconstructed.root",
            ["events"] = "10",
            ["quoted"] = "it's \"here\" $HOME `date` *",
            ["noise"] = "",
        };

        [Test]
        public void APlaceholderIsReplacedByItsValueAsOneWordOfTheShell()
        {
            Assert.That(CommandTemplate.Quote("/data/out/pions.reconstructed.root"), Is.EqualTo("/data/out/pions.reconstructed.root"), "nothing in it the shell reads: as it is");
            Assert.That(CommandTemplate.Quote("/data/My Simulations/a.root"), Is.EqualTo("'/data/My Simulations/a.root'"));
            Assert.That(CommandTemplate.Quote("it's"), Is.EqualTo("'it'\\''s'"), "a single quote closed, escaped, opened again");
            Assert.That(CommandTemplate.Quote(""), Is.EqualTo("''"));
            Assert.That(CommandTemplate.Quote("=reconstruct"), Is.EqualTo("'=reconstruct'"), "zsh would take =name for a program's path");
            Assert.That(CommandTemplate.Quote("~/a.root"), Is.EqualTo("'~/a.root'"));
            Assert.That(CommandTemplate.Quote("-Pname=value"), Is.EqualTo("-Pname=value"));

            string line = CommandTemplate.Expand("reconstruct --output={output} --events={Events} {input} ${HOME} \"{input}\"", Values, out string problem);
            Assert.That(problem, Is.Null);
            Assert.That(line, Is.EqualTo("reconstruct --output=/data/out/pions.reconstructed.root --events=10 '/data/My Simulations/pions.edm4hep.root' ${HOME} '/data/My Simulations/pions.edm4hep.root'"),
                "the case of a name aside; the shell's own ${HOME} left alone; a placeholder in quotes of its own taken with them");
            Assert.That(CommandTemplate.Used("a {input} {output} {INPUT} ${HOME} '{events}'"), Is.EqualTo(new[] { "input", "output", "events" }));
        }

        [Test]
        public void APlaceholderThatIsUnknownOrHasNoValueStopsTheCommandBeforeItRuns()
        {
            Assert.That(CommandTemplate.Expand("reconstruct {input} {nosuch}", Values, out string problem), Is.Null);
            Assert.That(problem, Does.Contain("{nosuch}").And.Contain("{input}"), "what it is and what is known");
            Assert.That(CommandTemplate.Expand("merge {noise} {input}", Values, out problem), Is.Null, "no noise chosen");
            Assert.That(problem, Does.StartWith("{noise} has no value"));
            Assert.That(CommandTemplate.Expand("  \n", Values, out problem), Is.Null);
            Assert.That(problem, Is.Not.Empty);
        }

        [Test]
        public void TheShellReadsEachValueBackAsItWas()
        {
            if (Application.platform == RuntimePlatform.WindowsEditor) Assert.Ignore("POSIX shells only.");
            var values = new Dictionary<string, string>
            {
                ["a"] = "/data/My Simulations/pions.edm4hep.root",
                ["b"] = "it's \"here\" $HOME `date` * ; & | < > ( ) { } [ ] ! # ~ =x",
                ["c"] = "two\nlines",
                ["d"] = "=start",
            };
            string line = CommandTemplate.Expand("printf '%s|' {a} {b} {c} {d} \"{a}\" x{d}", values, out string problem);
            Assert.That(problem, Is.Null);
            string expected = values["a"] + "|" + values["b"] + "|" + values["c"] + "|" + values["d"] + "|" + values["a"] + "|x" + values["d"] + "|";
            foreach (string shell in new[] { "/bin/sh", "/bin/bash", "/bin/zsh" })
            {
                if (!System.IO.File.Exists(shell)) continue;
                var start = new System.Diagnostics.ProcessStartInfo(shell) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
                start.ArgumentList.Add("-c");
                start.ArgumentList.Add(line);
                using (var run = System.Diagnostics.Process.Start(start))
                {
                    string said = run.StandardOutput.ReadToEnd();
                    Assert.That(run.WaitForExit(10000), Is.True, shell);
                    Assert.That(said, Is.EqualTo(expected), shell);
                }
            }
        }

        [Test]
        public void APlaceholderWithinTheQuotesOfALongerWordGoesInWithoutQuotesOfItsOwn()
        {
            var values = new Dictionary<string, string>
            {
                ["project"] = "/Users/someone/My Project",
                ["odd"] = "it's \"here\" $HOME `date` \\ end",
            };
            string line = CommandTemplate.Expand("-Px=\"{project}/geo.xml\" '{project}/y'", values, out string problem);
            Assert.That(problem, Is.Null);
            Assert.That(line, Is.EqualTo("-Px=\"/Users/someone/My Project/geo.xml\" '''/Users/someone/My Project''/y'"),
                "within \"…\" as it is; within '…' the quote closed, the value quoted, the quote opened again");
            if (Application.platform == RuntimePlatform.WindowsEditor) Assert.Ignore("POSIX shells only.");
            line = CommandTemplate.Expand("printf '%s|' \"{project}/x\" -P=\"{odd}/x\" '{project}/y' 'a{odd}b'", values, out problem);
            Assert.That(problem, Is.Null);
            string expected = values["project"] + "/x|-P=" + values["odd"] + "/x|" + values["project"] + "/y|a" + values["odd"] + "b|";
            // handed to the shell as a reconstruction is
            using (var run = System.Diagnostics.Process.Start(EventDisplayRun.ShellStart("/bin/sh", line, false)))
            {
                string said = run.StandardOutput.ReadToEnd();
                Assert.That(run.WaitForExit(10000), Is.True);
                Assert.That(said, Is.EqualTo(expected), line);
            }
        }

        [Test]
        public void TheCommandIsTheExperimentsUntilTheUserWritesTheirOwn()
        {
            TestDisplay display = Make(out GameObject holder);
            try
            {
                display.Simulation = "/data/sim/pions.edm4hep.root";
                string output = "/data/My Output/pions.reconstructed.root";
                Assert.That(display.Reconstruction(output), Is.Null, "no command: nothing to run");

                display.Default = "run {input} -o {output} -n {events} --scale {scale}";
                Dictionary<string, string> values = display.Placeholders(output);
                Assert.That(values["input"], Is.EqualTo("/data/sim/pions.edm4hep.root"));
                Assert.That(values["Output"], Is.EqualTo(output), "names, case aside");
                Assert.That(values["frames"], Is.EqualTo("3"), "a setting the experiment names one for");
                Assert.That(values["scale"], Is.EqualTo("0.25"), "a number with a point, whatever the computer's language");
                Assert.That(values["noise"], Is.Empty, "a file not set");
                Assert.That(values["made"], Is.EqualTo(output + ".made"), "the experiment's own");
                Assert.That(values["project"], Is.EqualTo(System.IO.Path.GetDirectoryName(Application.dataPath)));

                Assert.That(display.CommandIsDefault, Is.True);
                EventDisplayCommand asked = display.Reconstruction(output);
                Assert.That(asked.Problem, Is.Null);
                Assert.That(asked.Line, Is.EqualTo($"run /data/sim/pions.edm4hep.root -o '/data/My Output/pions.reconstructed.root' -n {display.Events} --scale 0.25"));
                Assert.That(asked.Output, Is.EqualTo(output));
                Assert.That(asked.WorkingDirectory, Is.EqualTo(System.IO.Path.GetDirectoryName(Application.dataPath)), "run in the project's folder");

                // the user's own: kept, and the experiment's again once it is written back as it was
                var serialized = new UnityEditor.SerializedObject(display);
                serialized.FindProperty(EventDisplay.CommandField).stringValue = display.CommandKept("mine {input} {noise}");
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(display.CommandIsDefault, Is.False);
                Assert.That(display.Command, Is.EqualTo("mine {input} {noise}"));
                asked = display.Reconstruction(output);
                Assert.That(asked.Line, Is.Null, "{noise} has no value: nothing runs");
                Assert.That(asked.Problem, Does.Contain("{noise}"));
                Assert.That(JsonUtility.ToJson(display), Does.Contain("mine {input} {noise}"), "kept with the setup");
                Assert.That(display.CommandKept("  " + display.Default + "\n"), Is.Empty, "the experiment's own, as it stands: not kept");
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void AShellThatFindsNoProgramIsSaidPlainly()
        {
            Assert.That(EventDisplayRun.NotFoundSaid("zsh:1: command not found: reconstruct\n"), Does.StartWith("reconstruct was not found (exit code 127)"));
            Assert.That(EventDisplayRun.NotFoundSaid("bash: line 1: merge: command not found\n"), Does.StartWith("merge was not found"));
            Assert.That(EventDisplayRun.NotFoundSaid("sh: 1: reconstruct: not found"), Does.StartWith("reconstruct was not found"));
            Assert.That(EventDisplayRun.NotFoundSaid(""), Does.StartWith("A program of the command was not found").And.Contain("Read result"));
            if (Application.platform != RuntimePlatform.WindowsEditor)
                Assert.That(System.IO.File.Exists(EventDisplayRun.Shell()), Is.True, "a shell to run the line in");
        }

        [Test]
        public void ASetupIsNotChangedBySettingsRenamedOrTakenAwaySinceItWasSaved()
        {
            TestDisplay display = Make(out GameObject holder);
            try
            {
                display.Simulation = "var/data/sim/a.edm4hep.root";
                display.Frames = 7;
                var now = new JObject { ["display"] = "TEST", ["reconstruction"] = JObject.Parse(JsonUtility.ToJson(display)) };
                // saved before: Frames under its old name, a setting since taken away, no command
                var saved = new JObject
                {
                    ["display"] = "TEST",
                    ["reconstruction"] = JObject.Parse("{\"Simulation\": \"var/data/sim/a.edm4hep.root\", \"Noise\": \"\", \"FrameCount\": 7, \"Scale\": 0.25, \"Options\": \"\", \"Image\": \"gone\"}"),
                };
                Assert.That(EventDisplaySetup.Differs(saved, now, null, display.GetType()), Is.False);
                display.Frames = 8;
                now["reconstruction"] = JObject.Parse(JsonUtility.ToJson(display));
                Assert.That(EventDisplaySetup.Differs(saved, now, null, display.GetType()), Is.True, "a setting changed");
                display.Frames = 7;
                var serialized = new UnityEditor.SerializedObject(display);
                serialized.FindProperty(EventDisplay.CommandField).stringValue = "mine {input}";
                serialized.ApplyModifiedPropertiesWithoutUndo();
                now["reconstruction"] = JObject.Parse(JsonUtility.ToJson(display));
                Assert.That(EventDisplaySetup.Differs(saved, now, null, display.GetType()), Is.True, "a command of the user's is not the experiment's");
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void ASettingAddedSinceASetupWasSavedIsNoChangeWhileItHoldsWhatItIsMadeWith()
        {
            // the simulation's settings, saved before "withoutHidden" was one of them: it holds what it is made with, true
            JObject fresh = JObject.FromObject(new ToolchainSettings.SavedGeant4());
            var before = (JObject)fresh.DeepClone();
            before.Remove("withoutHidden");
            var saved = new JObject { ["simulation"] = before };
            var now = new JObject { ["simulation"] = (JObject)fresh.DeepClone() };
            Assert.That(EventDisplaySetup.Differs(saved, now, null, null), Is.False, "true, as it is made: nothing set");
            now["simulation"]["withoutHidden"] = false;
            Assert.That(EventDisplaySetup.Differs(saved, now, null, null), Is.True, "not what it is made with: to save");
            now["simulation"]["withoutHidden"] = true;
            now["simulation"]["physicsList"] = "QGSP_BERT";
            Assert.That(EventDisplaySetup.Differs(saved, now, null, null), Is.True, "a setting saved, changed");

            // the defaults given, by part; a part without them: a setting added since is no change while it holds nothing
            var generationSaved = new JObject { ["generation"] = JObject.Parse("{\"Pdg\": 211, \"Count\": 1}") };
            var generationNow = new JObject { ["generation"] = JObject.Parse("{\"Pdg\": 211, \"Count\": 1, \"ScoreSurfaces\": true}") };
            var defaults = new JObject { ["generation"] = JObject.Parse("{\"Pdg\": 211, \"Count\": 1, \"ScoreSurfaces\": true}") };
            Assert.That(EventDisplaySetup.Differs(generationSaved, generationNow, null, null, defaults: defaults), Is.False);
            Assert.That(EventDisplaySetup.Differs(generationSaved, generationNow, null, null, defaults: new JObject()), Is.True, "none given: true is a value set");
            generationNow["generation"]["ScoreSurfaces"] = false;
            Assert.That(EventDisplaySetup.Differs(generationSaved, generationNow, null, null, defaults: new JObject()), Is.False, "none given: false holds nothing");
            Assert.That(EventDisplaySetup.Differs(generationSaved, generationNow, null, null, defaults: defaults), Is.True, "not what it is made with: to save");
        }

        [Test]
        public void ASetupSavedBeforeTheScoringSurfacesWereAChoiceIsNotChangedByTheirDefault()
        {
            // the generation as Current() writes it (Unity's engine): a new FireSetup scores its surfaces
            JObject defaults = EventDisplaySetup.Defaults();
            Assert.That(defaults["generation"]?[nameof(EventTools.FireSetup.ScoreSurfaces)]?.Value<bool>(), Is.True);
            JObject now = JObject.Parse(JsonUtility.ToJson(new EventTools.FireSetup()));
            var before = (JObject)now.DeepClone();
            before.Remove(nameof(EventTools.FireSetup.ScoreSurfaces));
            Assert.That(EventDisplaySetup.Differs(new JObject { ["generation"] = before }, new JObject { ["generation"] = now }, null, null), Is.False);
            now[nameof(EventTools.FireSetup.ScoreSurfaces)] = false;
            Assert.That(EventDisplaySetup.Differs(new JObject { ["generation"] = before }, new JObject { ["generation"] = now }, null, null), Is.True, "switched off since: to save");
            now[nameof(EventTools.FireSetup.ScoreSurfaces)] = true;
            now[nameof(EventTools.FireSetup.Count)] = 5;
            Assert.That(EventDisplaySetup.Differs(new JObject { ["generation"] = before }, new JObject { ["generation"] = now }, null, null), Is.True, "a setting saved, changed");
        }

        // ---- the command's variables ---------------------------------------------------------------

        private const string Output = "/data/My Output/pions.reconstructed.root";

        // The user's own variables, as the table's + and − leave them.
        private static void SetVariables(EventDisplay display, params (string Name, string Value)[] variables)
        {
            var serialized = new UnityEditor.SerializedObject(display);
            UnityEditor.SerializedProperty list = serialized.FindProperty(EventDisplay.VariablesField);
            list.arraySize = variables.Length;
            for (int i = 0; i < variables.Length; i++)
            {
                list.GetArrayElementAtIndex(i).FindPropertyRelative(nameof(EventDisplay.Variable.Name)).stringValue = variables[i].Name;
                list.GetArrayElementAtIndex(i).FindPropertyRelative(nameof(EventDisplay.Variable.Value)).stringValue = variables[i].Value;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // The command kept as it is written, whatever it is.
        private static void SetCommand(EventDisplay display, string command)
        {
            var serialized = new UnityEditor.SerializedObject(display);
            serialized.FindProperty(EventDisplay.CommandField).stringValue = command;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static List<CommandVariable> Yours(EventDisplay display) =>
            display.Variables(Output).FindAll(one => one.Kind == CommandVariableKind.Yours);

        private static JObject Saved(EventDisplay display) => new JObject { ["reconstruction"] = JObject.Parse(JsonUtility.ToJson(display)) };

        // What a POSIX shell runs of a line, by what it prints.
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

        private static readonly string[] Shells = { "/bin/sh", "/bin/bash", "/bin/zsh" };

        [Test]
        public void AVariableOfTheUsersGoesInAsWrittenItsOwnVariablesFilledIn()
        {
            TestDisplay display = Make(out GameObject holder);
            try
            {
                display.Simulation = "/data/My Simulations/pions.edm4hep.root";
                SetVariables(display, ("flags", "-v --level {level}"), ("level", "3"), ("log", "{output}.log"), ("empty", ""));
                SetCommand(display, "run {flags} {input} --log \"{log}\" {empty}--end");
                EventDisplayCommand asked = display.Reconstruction(Output);
                Assert.That(asked.Problem, Is.Null);
                Assert.That(asked.Line, Is.EqualTo($"run -v --level 3 '/data/My Simulations/pions.edm4hep.root' --log '{Output}'.log --end"),
                    "several words as written, a path in it quoted, an empty one nothing");
                SetCommand(display, "run \"{flags}\"");
                Assert.That(display.Reconstruction(Output).Line, Is.EqualTo("run '-v --level 3'"), "in quotes of its own, several words are one");

                // a value changed changes the line at once
                SetVariables(display, ("flags", "-q"), ("level", "3"), ("log", "{output}.log"), ("empty", ""));
                Assert.That(display.Reconstruction(Output).Line, Is.EqualTo("run -q"));

                // after the display's own, in their order, each with its value as written
                List<CommandVariable> rows = display.Variables(Output);
                Assert.That(rows.FindIndex(one => one.Kind == CommandVariableKind.Yours), Is.GreaterThan(rows.FindLastIndex(one => one.Kind != CommandVariableKind.Yours)));
                Assert.That(Yours(display).ConvertAll(one => (one.Name, one.Value, one.AsWritten, one.Problem)),
                    Is.EqualTo(new[] { ("flags", "-q", true, (string)null), ("level", "3", true, null), ("log", "{output}.log", true, null), ("empty", "", true, null) }));

                if (Application.platform == RuntimePlatform.WindowsEditor) return;
                SetCommand(display, "printf '%s|' {flags} \"{log}\" {log}");
                string line = display.Reconstruction(Output).Line;
                foreach (string shell in Shells)
                    if (System.IO.File.Exists(shell))
                        Assert.That(RunIn(shell, line), Is.EqualTo($"-q|{Output}.log|{Output}.log|"), shell);
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void AVariableThatComesBackToItselfOrNamesAnUnknownOneIsSaidOnItsRow()
        {
            TestDisplay display = Make(out GameObject holder);
            try
            {
                display.Simulation = "/data/sim/pions.edm4hep.root";
                SetVariables(display, ("a", "x {b}"), ("b", "y {a}"), ("c", "{c}"), ("d", "{nosuch}"), ("e", "fine {input}"));
                List<CommandVariable> rows = Yours(display);
                Assert.That(rows[0].Problem, Is.EqualTo("{a} comes back to itself: {a} → {b} → {a}."));
                Assert.That(rows[1].Problem, Is.EqualTo("{b} comes back to itself: {b} → {a} → {b}."));
                Assert.That(rows[2].Problem, Is.EqualTo("{c} comes back to itself: {c} → {c}."));
                Assert.That(rows[3].Problem, Does.StartWith("{nosuch} (in {d}) is not a variable of this command.").And.Contain("{input}").And.Contain("{e}"));
                Assert.That(rows[4].Problem, Is.Null);

                SetCommand(display, "run {e}");
                Assert.That(display.Reconstruction(Output).Line, Is.EqualTo("run fine /data/sim/pions.edm4hep.root"), "a variable that is wrong stops only a line that uses it");
                SetCommand(display, "run {e} {a}");
                EventDisplayCommand asked = display.Reconstruction(Output);
                Assert.That(asked.Line, Is.Null);
                Assert.That(asked.Problem, Is.EqualTo("{a} comes back to itself: {a} → {b} → {a}."));
                SetCommand(display, "run {d}");
                Assert.That(display.Reconstruction(Output).Problem, Does.StartWith("{nosuch} (in {d})"));
                SetCommand(display, "run {e} {Noise}");
                Assert.That(display.Reconstruction(Output).Problem, Does.StartWith("{Noise} has no value"), "a file not set, as before");
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void AVariablesNameIsLettersDigitsAndUnderscoreUniqueAndNotTheCommandsOwn()
        {
            TestDisplay display = Make(out GameObject holder);
            try
            {
                display.Simulation = "/data/sim/pions.edm4hep.root";
                SetVariables(display, ("", "x"), ("9lives", "x"), ("has space", "x"), ("in-put", "x"), ("INPUT", "x"), ("made", "x"), ("options", "x"),
                    ("mine", "1"), ("Mine", "2"), (" padded ", "3"), ("_under_2", "4"));
                List<CommandVariable> rows = Yours(display);
                Assert.That(rows[0].Problem, Is.EqualTo("A variable needs a name."));
                Assert.That(rows[1].Problem, Does.Contain("cannot be a name").And.Contain("letters, digits and _"));
                Assert.That(rows[2].Problem, Does.Contain("cannot be a name"));
                Assert.That(rows[3].Problem, Does.Contain("cannot be a name"));
                Assert.That(rows[4].Problem, Is.EqualTo("{INPUT} is one of the command's own: choose another name."), "case aside");
                Assert.That(rows[5].Problem, Does.Contain("one of the command's own"), "the experiment's own");
                Assert.That(rows[6].Problem, Does.Contain("one of the command's own"), "a setting's");
                Assert.That(rows[7].Problem, Is.Null);
                Assert.That(rows[8].Problem, Is.EqualTo("Another variable above is named {Mine}: choose another name."));
                Assert.That((rows[9].Name, rows[9].Problem), Is.EqualTo(("padded", (string)null)), "spaces about a name are not part of it");
                Assert.That(rows[10].Problem, Is.Null);
                Assert.That(rows.ConvertAll(one => one.Named), Is.EqualTo(new[] { false, false, false, false, false, false, false, true, false, true, true }));

                // a variable with a name that cannot be is not used: the command's own stays the command's
                SetCommand(display, "run {mine} {padded} {_under_2} {INPUT}");
                Assert.That(display.Reconstruction(Output).Line, Is.EqualTo("run 1 3 4 /data/sim/pions.edm4hep.root"), "the first of two of one name");
                Assert.That(display.Placeholders(Output)["input"], Is.EqualTo("/data/sim/pions.edm4hep.root"));
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void AVariableTakenAwayIsNoLongerInTheLineNorInTheSetup()
        {
            TestDisplay display = Make(out GameObject holder);
            try
            {
                display.Simulation = "/data/sim/pions.edm4hep.root";
                SetVariables(display, ("a", "1"), ("b", "2"));
                SetCommand(display, "run {a} {b}");
                Assert.That(display.Reconstruction(Output).Line, Is.EqualTo("run 1 2"));
                Assert.That(JsonUtility.ToJson(display), Does.Contain("\"Name\":\"a\""), "kept with the setup");

                var serialized = new UnityEditor.SerializedObject(display);
                serialized.FindProperty(EventDisplay.VariablesField).DeleteArrayElementAtIndex(0);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(display.YourVariables.Count, Is.EqualTo(1));
                Assert.That(display.YourVariables[0].Name, Is.EqualTo("b"));
                EventDisplayCommand asked = display.Reconstruction(Output);
                Assert.That(asked.Line, Is.Null);
                Assert.That(asked.Problem, Does.StartWith("{a} is not a variable of this command."));
                Assert.That(JsonUtility.ToJson(display), Does.Not.Contain("\"Name\":\"a\"").And.Contain("\"Name\":\"b\""));
                Assert.That(Yours(display).Count, Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void TheDisplaysVariablesComeFirstEachWithWhereItComesFrom()
        {
            TestDisplay display = Make(out GameObject holder);
            try
            {
                display.Simulation = "/data/sim/pions.edm4hep.root";
                display.Options = "-a {scale}  -b";
                List<CommandVariable> rows = display.Variables(Output);
                Assert.That(rows.ConvertAll(one => one.Name), Is.EqualTo(new[] { "input", "output", "events", "project", "noise", "made", "frames", "scale", "options" }));
                Assert.That(rows.ConvertAll(one => one.Kind), Is.EqualTo(new[]
                {
                    CommandVariableKind.Computed, CommandVariableKind.Computed, CommandVariableKind.Computed, CommandVariableKind.Computed,
                    CommandVariableKind.Computed, CommandVariableKind.Computed, CommandVariableKind.Setting, CommandVariableKind.Setting, CommandVariableKind.Setting,
                }));
                foreach (CommandVariable one in rows) Assert.That(one.From, Is.Not.Empty, one.Name + ": where it comes from");
                CommandVariable frames = rows.Find(one => one.Name == "frames");
                Assert.That((frames.Field, frames.Label, frames.Value, frames.Used), Is.EqualTo(("Frames", "Frames (n)", "3", false)), "greyed while its file is not set");
                Assert.That(frames.From, Does.Contain("Used only with a Noise file."));
                display.Noise = "/data/sim/noise.edm4hep.root";
                Assert.That(display.Variables(Output).Find(one => one.Name == "frames").Used, Is.True);

                // a setting that is shell text goes in as written, its own variables filled in
                CommandVariable options = rows.Find(one => one.Name == "options");
                Assert.That((options.AsWritten, options.Problem), Is.EqualTo((true, (string)null)));
                display.Default = "run {options} \"{options}\" {scale}";
                Assert.That(display.Reconstruction(Output).Line, Is.EqualTo("run -a 0.25  -b '-a 0.25  -b' 0.25"));
                display.Options = "-a {nosuch}";
                Assert.That(display.Variables(Output).Find(one => one.Name == "options").Problem, Does.StartWith("{nosuch} (in {options})"));
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void ASetupKeepsTheVariablesAndOneSavedBeforeThemHasNone()
        {
            TestDisplay display = Make(out GameObject holder);
            TestDisplay other = Make(out GameObject otherHolder);
            try
            {
                display.Simulation = "var/data/sim/a.edm4hep.root";
                SetVariables(display, ("extra", "-v"));
                // saved before variables were kept: none of the user's, and not changed for that
                var before = JObject.Parse("{\"Simulation\": \"var/data/sim/a.edm4hep.root\", \"Noise\": \"\", \"Frames\": 3, \"Scale\": 0.25, \"Options\": \"\"}");
                EventDisplaySetup.ApplyTo(display, before);
                Assert.That(display.YourVariables, Is.Empty);
                Assert.That(display.CommandIsDefault, Is.True);
                Assert.That(EventDisplaySetup.Differs(new JObject { ["reconstruction"] = before }, Saved(display), null, display.GetType(), display.DefaultCommand), Is.False);

                // saved with them: taken in whole, in their order
                SetVariables(display, ("extra", "-v"), ("level", "{frames}"));
                JObject with = JObject.Parse(JsonUtility.ToJson(display));
                Assert.That(with[EventDisplay.VariablesField], Has.Count.EqualTo(2));
                EventDisplaySetup.ApplyTo(other, with);
                Assert.That(Yours(other).ConvertAll(one => (one.Name, one.Value)), Is.EqualTo(new[] { ("extra", "-v"), ("level", "{frames}") }));
                Assert.That(EventDisplaySetup.Differs(new JObject { ["reconstruction"] = with }, Saved(other), null, other.GetType(), other.DefaultCommand), Is.False);
                Assert.That(EventDisplaySetup.Differs(new JObject { ["reconstruction"] = before }, Saved(other), null, other.GetType(), other.DefaultCommand), Is.True, "a variable added");
                SetVariables(other, ("extra", "-vv"), ("level", "{frames}"));
                Assert.That(EventDisplaySetup.Differs(new JObject { ["reconstruction"] = with }, Saved(other), null, other.GetType(), other.DefaultCommand), Is.True, "a value changed");
            }
            finally
            {
                Object.DestroyImmediate(holder);
                Object.DestroyImmediate(otherHolder);
            }
        }

        [Test]
        public void ACommandKeptThatIsTheExperimentsButForItsLayoutIsTheExperiments()
        {
            TestDisplay display = Make(out GameObject holder);
            try
            {
                display.Simulation = "var/data/sim/a.edm4hep.root";
                display.Default = "run \\\n  {input} \\\n  -o {output} && \\\nshow {output}";
                const string OnOneLine = "run {input} -o {output} &&\nshow {output}";
                // a setup saved when the experiment wrote its command on one line
                JObject said = JObject.Parse(JsonUtility.ToJson(display));
                said[EventDisplay.CommandField] = OnOneLine;
                EventDisplaySetup.ApplyTo(display, said);
                Assert.That(display.CommandIsDefault, Is.True, "no Reset offered: it is the experiment's");
                Assert.That(display.Command, Is.EqualTo(display.Default), "shown laid out as the experiment lays it out now");
                Assert.That(new UnityEditor.SerializedObject(display).FindProperty(EventDisplay.CommandField).stringValue, Is.Empty, "forgotten: it follows the settings again");
                JObject asDefault = Saved(display);
                Assert.That(EventDisplaySetup.Differs(new JObject { ["reconstruction"] = said }, asDefault, null, display.GetType(), display.DefaultCommand), Is.False);

                // kept so (in a scene), it is the experiment's too
                SetCommand(display, OnOneLine);
                Assert.That((display.CommandIsDefault, display.Command), Is.EqualTo((true, display.Default)));
                Assert.That(display.CommandKept("run   {input} -o {output} && show {output}"), Is.Empty);

                // a word of the user's: theirs
                said[EventDisplay.CommandField] = OnOneLine + " -v";
                EventDisplaySetup.ApplyTo(display, said);
                Assert.That(display.CommandIsDefault, Is.False);
                Assert.That(display.Command, Is.EqualTo(OnOneLine + " -v"));
                Assert.That(EventDisplaySetup.Differs(new JObject { ["reconstruction"] = said }, Saved(display), null, display.GetType(), display.DefaultCommand), Is.False);
                Assert.That(EventDisplaySetup.Differs(new JObject { ["reconstruction"] = said }, asDefault, null, display.GetType(), display.DefaultCommand), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void ALineIsTheShellsWordsWhateverItsLayout()
        {
            Assert.That(CommandTemplate.Words("a 'x  y' \"p \\\" q\" \\\n  b\\ c # a comment"), Is.EqualTo(new[] { "a", "'x  y'", "\"p \\\" q\"", "b\\ c" }));
            Assert.That(CommandTemplate.SameWords("a -x 1 &&\nb {input}", "a \\\n  -x 1 && \\\nb \\\n  {input}"), Is.True);
            Assert.That(CommandTemplate.SameWords("a  b\n", "a b"), Is.True);
            Assert.That(CommandTemplate.SameWords("a\nb", "a b"), Is.False, "a line that ends a command");
            Assert.That(CommandTemplate.SameWords("a 'x y'", "a x y"), Is.False, "quotes are part of a word");
            Assert.That(CommandTemplate.Continued("p", new[] { "-a 1", "{x}" }), Is.EqualTo("p \\\n  -a 1 \\\n  {x}"));
        }

        [Test]
        public void TheLineShownColoursExactlyWhatTheVariablesGave()
        {
            TestDisplay display = Make(out GameObject holder);
            try
            {
                display.Simulation = "/data/My Simulations/pions.edm4hep.root";
                SetVariables(display, ("flags", "-v --level {level}"), ("level", "3"), ("empty", ""));
                SetCommand(display, "run \\\n  {flags} \\\n  {input} -n {scale} \"{input}\" {empty}--out={output}");
                EventDisplayCommand asked = display.Reconstruction(Output);
                Assert.That(asked.Problem, Is.Null);
                string input = "'/data/My Simulations/pions.edm4hep.root'";
                Assert.That(asked.Line, Is.EqualTo("run \\\n  -v --level 3 \\\n  " + input + " -n 0.25 " + input + " --out=" + CommandTemplate.Quote(Output)),
                    "the template's own lines and indentation kept");
                Assert.That(asked.Filled.ConvertAll(span => span.Name), Is.EqualTo(new[] { "flags", "input", "scale", "input", "output" }), "an empty value has no span");
                Assert.That(asked.Filled.ConvertAll(span => asked.Line.Substring(span.Start, span.Length)),
                    Is.EqualTo(new[] { "-v --level 3", input, "0.25", input, CommandTemplate.Quote(Output) }), "each span is the value as it went in, quotes included");
                // what is not a value is the template's own text, in its order
                var rest = new System.Text.StringBuilder();
                int at = 0;
                foreach (CommandSpan span in asked.Filled)
                {
                    rest.Append(asked.Line, at, span.Start - at).Append('|');
                    at = span.Start + span.Length;
                }
                rest.Append(asked.Line, at, asked.Line.Length - at);
                Assert.That(rest.ToString(), Is.EqualTo("run \\\n  | \\\n  | -n | | --out=|"));

                // drawn in colours: the marks only around the values, the text otherwise the line as it runs (and as it is copied)
                string rich = PanelStyle.Coloured(asked.Line, asked.Filled, PanelStyle.CodeVariable);
                var coloured = new List<string>();
                foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(rich, "<color=#[0-9A-F]{6}>(.*?)</color>", System.Text.RegularExpressions.RegexOptions.Singleline))
                    coloured.Add(match.Groups[1].Value);
                Assert.That(coloured, Is.EqualTo(asked.Filled.ConvertAll(span => asked.Line.Substring(span.Start, span.Length))));
                Assert.That(System.Text.RegularExpressions.Regex.Replace(rich, "</?color[^>]*>", string.Empty), Is.EqualTo(asked.Line));
                Assert.That(PanelStyle.Coloured("cat < {input}", CommandTemplate.Written("cat < {input}"), Color.white), Is.Null, "a text that could be read as marks is shown plain");

                // the template's variables, where they are written
                Assert.That(CommandTemplate.Written("a {x} '{y}' ${HOME} {z}").ConvertAll(span => span.ToString()), Is.EqualTo(new[] { "x@2+3", "y@6+5", "z@20+3" }));

                // a line that cannot be made has no spans
                SetCommand(display, "run {input} {nosuch}");
                asked = display.Reconstruction(Output);
                Assert.That(asked.Line, Is.Null);
                Assert.That(asked.Filled, Is.Empty);
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void ADisplayDeclaresItsFilesAndSaysWhatIsMissing()
        {
            TestDisplay display = Make(out GameObject holder);
            try
            {
                Assert.That(holder.GetComponent<ExperimentScene>(), Is.Not.Null, "a display stands beside the scene's experiment");
                Assert.That(display.Title, Is.EqualTo("TEST Event Display"));
                List<EventDisplay.InputFile> inputs = display.Inputs();
                Assert.That(inputs.Count, Is.EqualTo(2), "the two files, not the setting");
                Assert.That((inputs[0].Is.Label, inputs[0].Is.Required), Is.EqualTo(("Simulation", true)));
                Assert.That((inputs[1].Is.Label, inputs[1].Is.Required), Is.EqualTo(("Noise", false)));

                Assert.That(display.Missing(), Does.StartWith("Simulation"), "the required file is asked for");
                display.Simulation = "var/data/no-such-file.edm4hep.root";
                Assert.That(display.Missing(), Does.Contain("not on this computer"));
                Assert.That(display.Inputs()[0].There, Is.False);
                // an optional file left unset is not missed; set and absent, it is
                display.Noise = "var/data/no-such-noise.root";
                display.Simulation = Application.dataPath; // there, whatever it is
                Assert.That(display.Inputs()[0].Set, Is.True);

                display.Simulation = "var/data/sim/pions.edm4hep.root";
                Assert.That(System.IO.Path.GetFileName(display.ReconstructionOutput), Is.EqualTo("pions.reconstructed.root"));
                Assert.That(display.Reconstruction(display.ReconstructionOutput), Is.Null, "none unless the experiment gives one");
                Assert.That(display.NoReconstruction, Is.Not.Empty);
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void ADisplayMergesNothingUnlessItSaysHow()
        {
            TestDisplay display = Make(out GameObject holder);
            try
            {
                Assert.That(display.SourceStatusStep, Is.Zero, "every particle the event's own");
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void TheDisplaySaysWhichCollectionsHoldNoise()
        {
            var was = RecoQuality.NoiseIn;
            TestDisplay display = Make(out GameObject holder);
            try
            {
                RecoQuality.NoiseIn = display.HoldsNoise;
                var b = new EventBuilder();
                b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
                b.Add(new Hit { Stage = Stage.Simulation, Collection = "Sim", Position = new Vec3(10, 0, 0), Particle = 0 });
                int noise = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "NoisyHits", Position = new Vec3(-60, -60, -60), Particle = -1 });
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(10, 0, 0), Particle = -1 });
                int ghost = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(-70, -70, -70), Particle = -1 });
                RecoQuality q = RecoQuality.Compare(b.Build());
                Assert.That(q.OfHit(noise), Is.EqualTo(Reconstructed.Noise), "nothing simulated about it, in a collection that holds noise");
                Assert.That(q.OfHit(ghost), Is.EqualTo(Reconstructed.Wrong), "elsewhere, beside a hit that stands for something simulated, the same is a mistake");
                Assert.That((q.Noise, q.Wrong), Is.EqualTo((1, 1)));
            }
            finally
            {
                RecoQuality.NoiseIn = was;
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void AReconstructedHitStandsForTheSimulatedHitOfItsCellWhereverItsCentreIs()
        {
            var b = new EventBuilder();
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
            // a calorimeter cell: the deposit at its edge, the reconstructed hit at its centre, metres apart
            int deposit = b.Add(new Hit { Stage = Stage.Simulation, Collection = "Sim", Position = new Vec3(100, 0, 0), Particle = 0, CellId = 42 });
            int cell = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(100, 30, 30), Particle = -1, CellId = 42 });
            int other = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "Rec", Position = new Vec3(100, 30, 30), Particle = -1, CellId = 43 });
            RecoQuality q = RecoQuality.Compare(b.Build());
            Assert.That(q.OfHit(cell), Is.EqualTo(Reconstructed.Good), "the same cell");
            Assert.That(q.OfHit(other), Is.EqualTo(Reconstructed.Wrong), "another cell, and nothing simulated near");
            Assert.That(q.HitMissed(deposit), Is.False);
        }

        [Test]
        public void EachColourOfTheLegendIsASwitch()
        {
            bool missed = StageColours.ShowMissed;
            var shown = new bool[6];
            var shownSegmented = new bool[4];
            for (int q = 0; q < shown.Length; q++) shown[q] = StageColours.Shows((Reconstructed)q);
            for (int j = 0; j < shownSegmented.Length; j++) shownSegmented[j] = StageColours.Shows((Segmented)j);
            try
            {
                StageColours.ShowAll();
                Assert.That(StageColours.AnyHidden, Is.False);
                StageColours.Show(Reconstructed.Noise, false);
                Assert.That(StageColours.Shows(Reconstructed.Noise), Is.False);
                Assert.That(StageColours.Shows(Reconstructed.Good), Is.True, "one colour out, the others stay");
                Assert.That(StageColours.AnyHidden, Is.True);
                StageColours.Show(Reconstructed.Noise, true);
                Assert.That(StageColours.AnyHidden, Is.False);
                StageColours.ShowMissed = false;
                StageColours.Show(Reconstructed.Wrong, false);
                Assert.That(StageColours.AnyHidden, Is.True);
                StageColours.ShowAll();
                Assert.That((StageColours.ShowMissed, StageColours.Shows(Reconstructed.Wrong)), Is.EqualTo((true, true)));
                StageColours.Show(Segmented.Wrong, false);
                StageColours.ShowAll();
                Assert.That(StageColours.Shows(Segmented.Wrong), Is.True, "the segmented hits' colours too");
            }
            finally
            {
                // the legend's colours as the user left them
                for (int q = 0; q < shown.Length; q++) StageColours.Show((Reconstructed)q, shown[q]);
                for (int j = 0; j < shownSegmented.Length; j++) StageColours.Show((Segmented)j, shownSegmented[j]);
                StageColours.ShowMissed = missed;
            }
        }

        private static Physics.Event From(string source, long entry)
        {
            var b = new EventBuilder();
            b.Header = new EventHeader { Entry = entry, Source = source };
            b.Add(new Particle { Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1 });
            return b.Build();
        }

        [Test]
        public void ThePlayerStepsWithinTheListOfTheEventShown()
        {
            var sameWas = EventPlayer.SameList;
            using (new KeptSession())
            {
                try
                {
                    EventPlayer.SameList = (a, b) => a.Header.Source == b.Header.Source;
                    EventPlayer.Listen();
                    EventPlayer.Clear();
                    // two lists, as they come: a file's events and a gun's, one among the other
                    EventPlayer.Add(From("file.root", 0)); // 0
                    EventPlayer.Add(From("gun", 0));       // 1
                    EventPlayer.Add(From("file.root", 1)); // 2
                    EventPlayer.Add(From("gun", 1));       // 3
                    EventPlayer.Add(From("file.root", 2)); // 4

                    EventPlayer.Show(0);
                    Assert.That(EventPlayer.InItsList, Is.EqualTo((0, 3)), "the first of the file's three");
                    Assert.That(EventPlayer.Next());
                    Assert.That(EventPlayer.Index, Is.EqualTo(2), "over the gun's event");
                    Assert.That(EventPlayer.Next());
                    Assert.That(EventPlayer.Index, Is.EqualTo(4));
                    Assert.That(EventPlayer.Next());
                    Assert.That(EventPlayer.Index, Is.EqualTo(0), "after the last of the list, its first");
                    Assert.That(EventPlayer.Previous());
                    Assert.That(EventPlayer.Index, Is.EqualTo(4), "before the first, the last");

                    EventPlayer.Show(1);
                    Assert.That(EventPlayer.InItsList, Is.EqualTo((0, 2)));
                    Assert.That(EventPlayer.Next());
                    Assert.That(EventPlayer.Index, Is.EqualTo(3));
                    Assert.That(EventPlayer.Next());
                    Assert.That(EventPlayer.Index, Is.EqualTo(1));

                    // alone in its list, an event has no other to go to
                    EventPlayer.Add(From("another.root", 0)); // 5
                    EventPlayer.Show(5);
                    Assert.That(EventPlayer.Next(), Is.False);
                    Assert.That(EventPlayer.Previous(), Is.False);
                    Assert.That(EventPlayer.Index, Is.EqualTo(5));

                    EventPlayer.SameList = null;
                    EventPlayer.Show(0);
                    Assert.That(EventPlayer.Next());
                    Assert.That(EventPlayer.Index, Is.EqualTo(1), "with no lists told apart, the one after");
                }
                finally
                {
                    EventPlayer.SameList = sameWas;
                }
            }
        }

        // ---- the experiment's steps --------------------------------------------------------------------

        // A display that declares its steps, with stand-in programs: Simulate (with a Generation file), Mix (with a Noise file
        // and frames above 0; off, its file is the simulation) and Reconstruct (always on).
        private sealed class StepsDisplay : EventDisplay
        {
            [EventInput("Simulation", Required = true)] public string Simulation;
            [EventInput("Noise", Placeholder = "noise")] public string Noise;
            [EventInput("Generation", Placeholder = "generation", Extension = "")] public string Generation;
            [EventSetting("Frames (n)", Placeholder = "frames", UsedWith = nameof(Noise))] public int Frames = 3;

            // Mix's line as the experiment wrote it before, its options in another order
            public const string MixOfBefore = "mix --frames {frames} -n {events} --signal {input} --noise {noise} -o {mixed}";

            public override string Experiment => "TEST";
            public override string EventFile => Simulation;

            public override IReadOnlyList<PipelineStep> Steps => new[]
            {
                new PipelineStep("simulate", "Simulate", "sim")
                {
                    Line = "sim --in {generation} -o {input} -n {events}",
                    Takes = Stage.Generator,
                    Makes = Stage.Simulation,
                    Reads = { "generation" },
                    Writes = { { "input", ".simulated.root" } },
                    OnlyWith = { "generation" },
                },
                new PipelineStep("mix", "Mix", "mix")
                {
                    Line = CommandTemplate.Continued("mix", new[] { "-n {events}", "--frames {frames}", "--signal {input}", "--noise {noise}", "-o {mixed}" }),
                    Takes = Stage.Simulation,
                    Makes = Stage.Simulation,
                    Reads = { "input", "noise" },
                    Writes = { { "mixed", ".mixed.root" } },
                    OnlyWith = { "noise", "frames" },
                    OffGives = { { "mixed", "input" } },
                    InCommand = true,
                    FormerLines = { MixOfBefore },
                },
                new PipelineStep("reconstruct", "Reconstruct", "reco")
                {
                    Line = "reco -n {events} -o {output} {mixed}",
                    Reads = { "mixed" },
                    Writes = { { "output", ".reconstructed.root" } },
                    InCommand = true,
                    CanSwitch = false,
                },
            };
        }

        private static StepsDisplay MakeSteps(out GameObject holder)
        {
            holder = new GameObject("test display with steps") { hideFlags = HideFlags.HideAndDontSave };
            return holder.AddComponent<StepsDisplay>();
        }

        // What is kept of the steps, as a scene or a setup keeps it: written into the field as it is, whatever it is.
        private static void SetSteps(EventDisplay display, params StepKept[] kept)
        {
            var serialized = new UnityEditor.SerializedObject(display);
            UnityEditor.SerializedProperty list = serialized.FindProperty(EventDisplay.StepsField);
            list.arraySize = kept.Length;
            for (int i = 0; i < kept.Length; i++)
            {
                list.GetArrayElementAtIndex(i).FindPropertyRelative(nameof(StepKept.Id)).stringValue = kept[i].Id;
                list.GetArrayElementAtIndex(i).FindPropertyRelative(nameof(StepKept.Off)).boolValue = kept[i].Off;
                list.GetArrayElementAtIndex(i).FindPropertyRelative(nameof(StepKept.Line)).stringValue = kept[i].Line;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static bool DiffersFrom(JObject said, EventDisplay display) =>
            EventDisplaySetup.Differs(new JObject { ["reconstruction"] = said }, Saved(display), null, display.GetType(), display.DefaultCommand, display.FormerDefaultCommands, display.Steps);

        // While a test plans: no Run in nor Set up (the user's, kept on this computer, are put back after).
        private sealed class NoRunner : System.IDisposable
        {
            private readonly System.Func<string, (string RunIn, string SetUp)> was = Pipeline.RunnerOf;

            public NoRunner() => Pipeline.RunnerOf = null;

            public void Dispose() => Pipeline.RunnerOf = was;
        }

        [Test]
        public void ADisplayOfBeforeIsOneStepAndRunsAsBefore()
        {
            TestDisplay display = Make(out GameObject holder);
            var runner = new NoRunner();
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rootview-before-" + System.Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                // a file that is there: a plan says when what a step reads is not
                System.IO.Directory.CreateDirectory(folder);
                display.Simulation = System.IO.Path.Combine(folder, "pions.edm4hep.root");
                System.IO.File.WriteAllText(display.Simulation, "the events\n");
                Assert.That(display.Steps, Is.Null, "it declares none");
                Assert.That(display.StepsInUse.Count, Is.EqualTo(1));
                PipelineStep one = display.StepsInUse[0];
                Assert.That((one.Id, one.Title, one.Line, one.LineHint), Is.EqualTo((Pipeline.CommandId, "Reconstruct", (string)null, display.NoReconstruction)),
                    "no command: its one step has no line, and says why");
                Assert.That(display.PlanFor().Cannot, Is.EqualTo(display.NoReconstruction));
                Assert.That(display.Reconstruction(Output), Is.Null, "nothing to run, as before");

                display.Default = "run {input} -o {output} -n {events}";
                display.ForgetPlan(); // the test's command is not serialized: the plan kept a second does not see it
                one = display.StepsInUse[0];
                Assert.That((one.Line, one.Program, one.CanSwitch, one.InCommand), Is.EqualTo((display.Default, "run", false, true)));
                Assert.That((one.Reads.Count, one.Reads[0], one.Writes.First), Is.EqualTo((1, "input", "output")));
                Pipeline plan = display.PlanFor();
                Assert.That((plan.Steps.Count, plan.Running.Count, plan.Cannot), Is.EqualTo((1, 1, (string)null)));
                Assert.That(plan.Value("output"), Is.EqualTo(display.ReconstructionOutput), "the file of before");
                Assert.That(plan.Command().Template, Is.EqualTo(display.Command));

                // what runs is the command of before, filled in as before, in the project's folder
                EventDisplayCommand asked = display.Reconstruction(display.ReconstructionOutput);
                Assert.That(asked.Template, Is.EqualTo(display.Default));
                Assert.That(asked.Line, Is.EqualTo(plan.Steps[0].Command.Line), "the plan's line is the command's");
                Assert.That(asked.WorkingDirectory, Is.EqualTo(System.IO.Path.GetDirectoryName(Application.dataPath)));
                Assert.That(display.Variables(Output).ConvertAll(row => row.Name), Is.EqualTo(new[] { "input", "output", "events", "project", "noise", "made", "frames", "scale", "options" }),
                    "its table as before: no row of a step's own");
                Assert.That(display.Simulator, Is.Null);
                Assert.That(display.FileToShow, Is.EqualTo(display.Simulation));

                // the user's own command takes the step's place, as it took the command's
                SetCommand(display, "mine {input} -o {output}");
                plan = display.PlanFor();
                PlannedStep yours = plan.Steps[0];
                Assert.That((plan.Steps.Count, yours.Step.Id, yours.Step.Title, yours.Yours, yours.Template),
                    Is.EqualTo((1, Pipeline.CommandId, "Reconstruct", true, "mine {input} -o {output}")));
                Assert.That(display.Reconstruction(Output).Template, Is.EqualTo("mine {input} -o {output}"));
            }
            finally
            {
                runner.Dispose();
                Object.DestroyImmediate(holder);
                if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
            }
        }

        [Test]
        public void AStepsOwnLineIsForgottenButForItsLayout()
        {
            StepsDisplay display = MakeSteps(out GameObject holder);
            var runner = new NoRunner();
            try
            {
                display.Simulation = "var/data/sim/a.edm4hep.root";
                PipelineStep mix = display.StepOf("mix");
                const string OnOneLine = "mix -n {events} --frames {frames} --signal {input} --noise {noise} -o {mixed}";
                Assert.That(display.IsOwnLine("mix", OnOneLine), Is.True, "its own, laid out otherwise");
                Assert.That(display.IsOwnLine("mix", StepsDisplay.MixOfBefore), Is.True, "its own of before");
                Assert.That(display.IsOwnLine("reconstruct", OnOneLine), Is.False, "another step's");
                Assert.That(display.StepLineKept("mix", OnOneLine), Is.Empty);
                Assert.That(display.StepLineKept("mix", OnOneLine + " -v"), Is.EqualTo(OnOneLine + " -v"), "a word of the user's: theirs");

                // kept so (a scene, a setup of before): the experiment's, shown as it lays it out now, then forgotten
                SetSteps(display, new StepKept { Id = "mix", Line = OnOneLine }, new StepKept { Id = "reconstruct", Off = true });
                Assert.That(display.StepIsDefault("mix"), Is.True);
                Assert.That(display.StepIsDefault("reconstruct"), Is.True, "a step that cannot be switched is never off");
                Assert.That(display.IsOff("reconstruct"), Is.False);
                Pipeline plan = display.PlanFor();
                Assert.That((plan["mix"].Yours, plan["mix"].Line), Is.EqualTo((false, mix.Line)));
                Assert.That(plan["reconstruct"].On, Is.True);
                display.ForgetStepsIfDefault();
                Assert.That(display.StepsKept, Is.Empty, "it follows the settings again");

                // through the Pipeline block: the step's own line keeps nothing; a line of the user's is kept, and Reset forgets it
                display.KeepStep("mix", false, StepsDisplay.MixOfBefore);
                Assert.That(display.StepsKept, Is.Empty);
                display.KeepStep("mix", false, OnOneLine + " -v");
                Assert.That(display.StepsKept.Count, Is.EqualTo(1));
                Assert.That((display.StepsKept[0].Id, display.StepsKept[0].Off, display.StepsKept[0].Line), Is.EqualTo(("mix", false, OnOneLine + " -v")));
                Assert.That(display.StepIsDefault("mix"), Is.False);
                Assert.That((display.PlanFor()["mix"].Yours, display.PlanFor()["mix"].Line), Is.EqualTo((true, OnOneLine + " -v")));
                display.ResetStep("mix");
                Assert.That((display.StepsKept.Count, display.StepIsDefault("mix"), display.PlanFor()["mix"].Yours), Is.EqualTo((0, true, false)));
            }
            finally
            {
                runner.Dispose();
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void TheStepsChangedAreKeptWithTheSetup()
        {
            StepsDisplay display = MakeSteps(out GameObject holder);
            StepsDisplay other = MakeSteps(out GameObject otherHolder);
            var runner = new NoRunner();
            try
            {
                display.Simulation = "var/data/sim/a.edm4hep.root";
                const string Mine = "reco -v -n {events} -o {output} {mixed}";
                display.KeepStep("simulate", true, null);
                display.KeepStep("reconstruct", true, Mine);
                Assert.That((display.IsOff("simulate"), display.IsOff("reconstruct")), Is.EqualTo((true, false)), "a step that cannot be switched keeps only its line");
                JObject said = JObject.Parse(JsonUtility.ToJson(display));
                Assert.That(said[EventDisplay.StepsField], Has.Count.EqualTo(2), "kept with the setup");

                // taken in elsewhere: the same steps
                EventDisplaySetup.ApplyTo(other, said);
                Assert.That(other.IsOff("simulate"), Is.True);
                Assert.That(other.StepIsDefault("reconstruct"), Is.False);
                Pipeline plan = other.PlanFor();
                Assert.That((plan["simulate"].SwitchedOff, plan["simulate"].Off), Is.EqualTo((true, "Switched off.")));
                Assert.That((plan["reconstruct"].Yours, plan["reconstruct"].On), Is.EqualTo((true, true)));
                Assert.That(plan["reconstruct"].Template, Is.EqualTo("reco -v -n {events} -o {output} {input}"), "its line, the simulation passed on while Mix is off");
                Assert.That(DiffersFrom(said, other), Is.False);

                // a step's own line laid out otherwise, or the switch of a step that cannot be switched, keeps nothing: no change
                var laidOut = (JObject)said.DeepClone();
                ((JArray)laidOut[EventDisplay.StepsField]).Add(new JObject { [nameof(StepKept.Id)] = "mix", [nameof(StepKept.Off)] = false, [nameof(StepKept.Line)] = StepsDisplay.MixOfBefore });
                Assert.That(DiffersFrom(laidOut, other), Is.False);

                // what the user changed since is a change, to save
                other.ResetStep("simulate");
                Assert.That(DiffersFrom(said, other), Is.True, "switched on again");
                other.KeepStep("simulate", true, null);
                other.KeepStep("reconstruct", false, Mine + " -q");
                Assert.That(DiffersFrom(said, other), Is.True, "another line");
                other.KeepStep("reconstruct", false, Mine);
                Assert.That(DiffersFrom(said, other), Is.False, "the same, kept in another order");
            }
            finally
            {
                runner.Dispose();
                Object.DestroyImmediate(holder);
                Object.DestroyImmediate(otherHolder);
            }
        }

        [Test]
        public void ASetupSavedBeforeStepsHasTheExperimentsSteps()
        {
            StepsDisplay display = MakeSteps(out GameObject holder);
            var runner = new NoRunner();
            try
            {
                display.KeepStep("simulate", true, null);
                // saved before steps were kept, and before the Generation file was declared
                var before = JObject.Parse("{\"Simulation\": \"var/data/sim/a.edm4hep.root\", \"Noise\": \"var/data/sim/noise.edm4hep.root\", \"Frames\": 3, \"command\": \"\", \"variables\": []}");
                Assert.That(EventDisplaySetup.ForDisplay(before, display.GetType())[EventDisplay.StepsField], Is.EqualTo(new JArray()), "none of the user's");
                EventDisplaySetup.ApplyTo(display, before);
                Assert.That(display.StepsKept, Is.Empty, "the experiment's steps");
                Assert.That(display.IsOff("simulate"), Is.False);
                Pipeline plan = display.PlanFor();
                Assert.That((plan["simulate"].On, plan["mix"].On, plan["reconstruct"].On), Is.EqualTo((false, true, true)), "as the files and settings make them");
                Assert.That(display.Command, Is.EqualTo(display.DefaultCommand));
                Assert.That(display.DefaultCommand, Is.EqualTo(display.StepOf("mix").Line + " && \\\n" + display.StepOf("reconstruct").Line), "the steps of the command, joined");

                // not changed for that, nor for the file declared since while it holds nothing
                Assert.That(DiffersFrom(before, display), Is.False);
                display.Generation = "var/data/gen/collisions.hepmc3";
                Assert.That(DiffersFrom(before, display), Is.True, "a file chosen since: to save");
                display.Generation = string.Empty;
                display.KeepStep("mix", true, null);
                Assert.That(DiffersFrom(before, display), Is.True, "a step switched off");
            }
            finally
            {
                runner.Dispose();
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void ARequiredFileAStepMakesIsNotMissing()
        {
            StepsDisplay display = MakeSteps(out GameObject holder);
            string generation = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rootview-generation-" + System.Guid.NewGuid().ToString("N").Substring(0, 8) + ".hepmc3");
            var runner = new NoRunner();
            try
            {
                Assert.That(display.Missing(), Is.EqualTo("Simulation: to be chosen."), "nothing makes it");
                System.IO.File.WriteAllText(generation, "generated\n");
                display.Generation = generation;
                Pipeline plan = display.PlanFor();
                Assert.That(plan["simulate"].Here, Is.True, "a Generation file: Simulate makes the simulation");
                Assert.That(display.Missing(), Is.Null, "the simulation is made first");
                Assert.That(plan.Cannot, Is.Null);
                Assert.That(display.FileToShow, Is.EqualTo(plan.Value("input")).And.EndWith(".simulated.root"), "Read file reads what Simulate makes");

                // switched off, nothing makes it again
                display.KeepStep("simulate", true, null);
                Assert.That(display.Missing(), Is.EqualTo("Simulation: to be chosen."));
                // an optional file set and not there is missed, as before
                display.ResetStep("simulate");
                display.Generation = generation + ".gone";
                Assert.That(display.Missing(), Does.StartWith("Generation: not on this computer"));
            }
            finally
            {
                runner.Dispose();
                Object.DestroyImmediate(holder);
                if (System.IO.File.Exists(generation)) System.IO.File.Delete(generation);
            }
        }

        [Test]
        public void LineIsTheRunnersName()
        {
            TestDisplay display = Make(out GameObject holder);
            StepsDisplay withSteps = MakeSteps(out GameObject stepsHolder);
            var runner = new NoRunner();
            try
            {
                display.Simulation = "/data/sim/pions.edm4hep.root";
                SetVariables(display, ("line", "x"), ("Line", "y"), ("lines", "z"));
                List<CommandVariable> rows = Yours(display);
                Assert.That(rows[0].Problem, Is.EqualTo("{line} is the runner's: choose another name."));
                Assert.That(rows[1].Problem, Is.EqualTo("{Line} is the runner's: choose another name."), "case aside");
                Assert.That((rows[2].Problem, rows[2].Named), Is.EqualTo(((string)null, true)), "another name");
                Assert.That((rows[0].Named, rows[1].Named), Is.EqualTo((false, false)), "not used");

                // a display with steps says the same on its row
                SetVariables(withSteps, ("line", "x"));
                Assert.That(Yours(withSteps)[0].Problem, Is.EqualTo("{line} is the runner's: choose another name."));

                // where it stands: in Run in, for each step's line, as one word
                Assert.That(Pipeline.LineName, Is.EqualTo("line"));
                Assert.That(Pipeline.Wrap("run -a 'b c'", null, "sh -c {line}", null, out string problem), Is.EqualTo("sh -c 'run -a '\\''b c'\\'''"));
                Assert.That(problem, Is.Null);
                Assert.That(Pipeline.Wrap("run", null, "sh -c", null, out problem), Is.Null);
                Assert.That(problem, Is.EqualTo("Run in needs {line}: where each step's line goes."));
            }
            finally
            {
                runner.Dispose();
                Object.DestroyImmediate(holder);
                Object.DestroyImmediate(stepsHolder);
            }
        }
    }
}
