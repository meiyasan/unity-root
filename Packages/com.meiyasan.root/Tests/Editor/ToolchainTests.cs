using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using RootView.Bridge;
using RootView.EditorTools;

namespace RootView.Tests
{
    /// <summary>
    /// The toolchain and the bridge, exercised for real on whatever is installed. Nothing here
    /// names a path or a version: the tests ask the machine, as the plugin does. Where ROOT or the
    /// bridge is absent the tests are inconclusive, not failed — that is a fact about the machine.
    /// </summary>
    public sealed class ToolchainTests
    {
        private static void NeedBridge()
        {
            // Each test sees the bridge as it is: a query that failed once in an earlier test is not kept for this one.
            Toolchain.AskBridgeAgain();
            Tool root = Toolchain.Get("root");
            Assume.That(root != null && root.Found, "ROOT (root-config) is not installed on this machine");
            Assume.That(Toolchain.BridgeIsBuilt, "the bridge has not been built: ROOT > Toolchain > Build Bridge");
        }

        [OneTimeSetUp]
        public void Discover() => Toolchain.Refresh();

        /// <summary>
        /// An override is written with the shell's variables, not this machine's paths: "~/", $NAME, ${NAME:-default} read
        /// from the editor's environment, and what a set-up sets (an environment's setup.sh: CONDA_PREFIX) read in the login
        /// shell after it. A path without any is as written.
        /// </summary>
        [Test]
        public void AnOverridesVariablesAreReadAfterTheToolsSetUp()
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Assert.That(Toolchain.ResolvedOverride("/opt/tool/bin/tool", ""), Is.EqualTo("/opt/tool/bin/tool"), "nothing to read");
            Assert.That(Toolchain.ResolvedOverride("~/bin/tool", ""), Is.EqualTo(home + "/bin/tool"));
            Assert.That(Toolchain.ResolvedOverride("$HOME/bin/tool", ""), Is.EqualTo(home + "/bin/tool"), "from the editor's environment");
            Assert.That(Toolchain.ResolvedOverride("${ROOTVIEW_NO_SUCH_VARIABLE:-/fallback}/tool", ""), Is.EqualTo("/fallback/tool"), "its default");
            if (Path.DirectorySeparatorChar == '\\') Assert.Ignore("POSIX shells only.");
            string name = "ROOTVIEW_TEST_PREFIX_" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
            Assert.That(Toolchain.ResolvedOverride("$" + name + "/bin/root-config", "export " + name + "=\"/an env/of tests\""),
                Is.EqualTo("/an env/of tests/bin/root-config"), "set by the set-up, read in the login shell, its spaces kept");
            Assert.That(Toolchain.ResolvedOverride("$" + name + "/bin/root-config", ""), Is.EqualTo("/bin/root-config").Or.Null,
                "without the set-up the shell has nothing for it");
        }

        /// <summary>
        /// A tool found after the set-up runs in the environment the set-up makes (conda's ROOT asks its own compiler for the
        /// standard library's headers, on the PATH of the environment activated), with the folder it was found in first on
        /// PATH; one found anywhere else, in the editor's, its folder still first.
        /// </summary>
        [Test]
        public void AToolFoundAfterTheSetUpRunsInTheEnvironmentItMakes()
        {
            if (Path.DirectorySeparatorChar == '\\') Assert.Ignore("POSIX shells only.");
            string name = "ROOTVIEW_TEST_ENV_" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
            Dictionary<string, string> made = Toolchain.SetUpEnvironment("export " + name + "=\"two\nlines\"; export PATH=\"/a set-up/bin:$PATH\"; export LD_LIBRARY_PATH=/a-set-up/lib");
            Assert.That(made, Is.Not.Null, "the login shell answered");
            Assert.That(made[name], Is.EqualTo("two\nlines"), "a value's own new line kept");
            Assert.That(made["PATH"], Does.StartWith("/a set-up/bin:"));
            Assert.That(made.ContainsKey("PWD"), Is.False, "the shell's own left out");
            Assert.That(Toolchain.SetUpEnvironment("  "), Is.Null, "no set-up, nothing");

            var tool = new Tool { Key = "root", Path = "/an env/bin/root-config", Environment = made };
            Dictionary<string, string> runs = Toolchain.RunEnvironment(tool);
            Assert.That(runs[name], Is.EqualTo("two\nlines"));
            Assert.That(made.ContainsKey("LD_LIBRARY_PATH"), Is.True);
            Assert.That(runs.ContainsKey("LD_LIBRARY_PATH"), Is.False, "the set-up's library folders are its own programs'");
            Assert.That(runs["PATH"], Does.StartWith("/an env/bin:/a set-up/bin:"), "its folder first, then the set-up's PATH");

            tool.Environment = null;
            runs = Toolchain.RunEnvironment(tool);
            Assert.That(runs.Keys, Is.EquivalentTo(new[] { "PATH" }), "the editor's environment, but PATH");
            Assert.That(runs["PATH"], Does.StartWith("/an env/bin:"));
            Assert.That(Toolchain.RunEnvironment(new Tool { Key = "root" }), Is.Empty, "not found: nothing");
        }

        /// <summary>
        /// A bridge built again — here, or in a terminal — is counted once, and only between the editor's events: a
        /// window reads the count in its layout and again as it draws, and a count that moved in between would draw a
        /// row it had not laid out. No bridge is needed: the file the watch last saw is set to another.
        /// </summary>
        [Test]
        public void ABridgeBuiltAgainIsCountedOnceAndNeverWhileTheCountIsRead()
        {
            object building = typeof(Toolchain).Assembly.GetType("RootView.EditorTools.BridgeBuild")?.GetProperty("Running", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            Assume.That(!(building is true), "a bridge is being built here: it is counted as its build ends, not by the watch");
            Toolchain.AskBridgeAgain();
            int forgotten = Toolchain.BridgeChanges;
            Watch();
            Assert.That(Toolchain.BridgeChanges, Is.EqualTo(forgotten), "counted as it was forgotten: the look that follows notes the file as it is");

            // the file last seen is another, as when the bridge was built again in a terminal
            SetWatch("bridgeSeen", "an older build");
            SetWatch("bridgeLookedAt", double.NegativeInfinity);
            SetWatch("bridgeChangesRead", double.NegativeInfinity);
            Watch();
            Assert.That(Toolchain.BridgeChanges, Is.EqualTo(forgotten), "not looked at while nothing reads the count");
            Assert.That(Toolchain.BridgeChanges, Is.EqualTo(forgotten), "reading the count looks at nothing");
            Watch();
            Assert.That(Toolchain.BridgeChanges, Is.EqualTo(forgotten + 1), "looked at between events once the count is read: a new file, counted");
            SetWatch("bridgeLookedAt", double.NegativeInfinity);
            Watch();
            Assert.That(Toolchain.BridgeChanges, Is.EqualTo(forgotten + 1), "the same file is not counted again");
        }

        // The watch over the bridge's file, run as the editor's update runs it, and what it keeps (not public).
        private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static;

        private static void Watch()
        {
            MethodInfo watch = typeof(Toolchain).GetMethod("WatchBridge", Hidden);
            if (watch == null) throw new MissingMemberException(nameof(Toolchain), "WatchBridge"); // moved or renamed: said, not passed over
            watch.Invoke(null, null);
        }

        private static void SetWatch(string field, object value)
        {
            FieldInfo kept = typeof(Toolchain).GetField(field, Hidden);
            if (kept == null) throw new MissingMemberException(nameof(Toolchain), field);
            kept.SetValue(null, value);
        }

        [Test]
        public void EveryToolIsEitherFoundWithAPathOrReportedMissing()
        {
            Assert.That(Toolchain.Tools, Is.Not.Empty);
            foreach (Tool tool in Toolchain.Tools)
            {
                if (tool.Found)
                {
                    Assert.That(File.Exists(tool.Path), $"{tool.Key} was reported at {tool.Path}");
                    Assert.That(tool.FoundVia, Is.Not.Null.And.Not.Empty);
                }
                else
                {
                    Assert.That(tool.Purpose, Is.Not.Null.And.Not.Empty, $"{tool.Key} is missing and nothing says what it is for");
                }
            }
            StringAssert.Contains("RootView toolchain", Toolchain.Report());
        }

        // ---- tools a project registers -----------------------------------------------------------

        // A key no project uses: each test that registers it takes it back.
        private static string TestKey() => "rootview-test-" + Guid.NewGuid().ToString("N").Substring(0, 8);

        /// <summary>
        /// A program a project registers is looked for as the package's own are, alone, at its first use (registering
        /// looks for nothing), and reported under who registered it. Registered twice, it is one row.
        /// </summary>
        [Test]
        public void ARegisteredToolIsLookedForAsThePackagesOwn()
        {
            string key = TestKey();
            try
            {
                Toolchain.Register(new ToolSpec { Key = key, Executable = "sh", Owner = "tests", Purpose = "a shell every computer has" });
                Assert.That(Toolchain.Peek(key), Is.Null, "registering looks for nothing");
                Tool sh = Toolchain.Get(key);
                Assert.That(sh, Is.Not.Null);
                Assert.That(sh.Found, "sh is on every computer");
                Assert.That(File.Exists(sh.Path), sh.Path);
                Assert.That(sh.FoundVia, Is.EqualTo("PATH").Or.EqualTo("login shell"));
                Assert.That(Toolchain.Peek(key), Is.SameAs(sh), "what was found, kept: Peek looks for nothing");

                Toolchain.Register(new ToolSpec { Key = key, Executable = "sh", Owner = "tests", Purpose = "registered again" });
                Assert.That(Toolchain.Registered.Count(spec => spec.Key == key), Is.EqualTo(1), "registered twice: one row");
                Assert.That(Toolchain.Tools.Count(tool => tool.Key == key), Is.EqualTo(1));
                Assert.That(Toolchain.Get(key), Is.SameAs(sh), "looked for the same way: what was found stands");
                Assert.That(sh.Purpose, Is.EqualTo("registered again"), "with the purpose registered last");

                string report = Toolchain.Report();
                int under = report.IndexOf("Registered by the tests", StringComparison.Ordinal);
                Assert.That(under, Is.GreaterThan(0), report);
                Assert.That(report.IndexOf(key, StringComparison.Ordinal), Is.GreaterThan(under), "listed under who registered it:\n" + report);
            }
            finally
            {
                Toolchain.Unregister(key);
            }
            Assert.That(Toolchain.Registered.Any(spec => spec.Key == key), Is.False);
            Assert.That(Toolchain.Tools.Any(tool => tool.Key == key), Is.False);
            Assert.That(Toolchain.Get(key), Is.Null, "taken back: RootView knows nothing of it");
        }

        /// <summary>
        /// The package's own rows are ROOT, cmake, ninja and Geant4. An experiment's programs (its simulation, its
        /// reconstruction) are registered by the experiment's own code.
        /// </summary>
        [Test]
        public void ThePackageLooksForNoExperimentsPrograms()
        {
            var registered = new HashSet<string>(Toolchain.Registered.Select(spec => spec.Key));
            string[] own = Toolchain.Tools.Select(tool => tool.Key).Where(key => !registered.Contains(key)).ToArray();
            Assert.That(own, Is.EqualTo(new[] { "root", "cmake", "ninja", "geant4" }));
            Assert.That(Toolchain.Report(), Does.Contain("  root "), "the package's own, in the report");
        }

        /// <summary>A registration that names no program, or one of the package's own rows, is refused; a key never registered is nobody's.</summary>
        [Test]
        public void ARegistrationThatCannotStandIsRefused()
        {
            foreach (string own in new[] { "root", "cmake", "ninja", "geant4" })
                Assert.Throws<ArgumentException>(() => Toolchain.Register(new ToolSpec { Key = own, Executable = "sh" }), own + " is the package's own");
            Assert.Throws<ArgumentException>(() => Toolchain.Register(new ToolSpec { Key = TestKey() }), "no executable");
            Assert.Throws<ArgumentException>(() => Toolchain.Register(new ToolSpec { Executable = "sh" }), "no key");
            Assert.Throws<ArgumentNullException>(() => Toolchain.Register(null));
            Assert.That(Toolchain.Registered.Any(spec => spec.Executable == "sh" && string.IsNullOrEmpty(spec.Key)), Is.False);

            string never = TestKey();
            Assert.That(Toolchain.Get(never), Is.Null, "a key nobody registered: nothing is looked for");
            Assert.That(Toolchain.Peek(never), Is.Null);
            Assert.That(Toolchain.Unregister(never), Is.False);
        }

        /// <summary>A tool registered without saying what it is for says who registered it: no row of the report stands empty.</summary>
        [Test]
        public void ARegisteredToolAlwaysSaysWhatItIsFor()
        {
            string ours = TestKey(), theirs = TestKey();
            try
            {
                Toolchain.Register(new ToolSpec { Key = ours, Executable = "sh", Owner = "tests" });
                Toolchain.Register(new ToolSpec { Key = theirs, Executable = "sh", Purpose = " " });
                Assert.That(Toolchain.Registered.Single(spec => spec.Key == ours).Purpose, Is.EqualTo("registered by the tests"));
                Assert.That(Toolchain.Registered.Single(spec => spec.Key == theirs).Purpose, Is.EqualTo("registered by the project"));
            }
            finally
            {
                Toolchain.Unregister(ours);
                Toolchain.Unregister(theirs);
            }
        }

        /// <summary>
        /// A registered tool is looked for as the package's own are, the user's override first: a program kept outside
        /// every PATH is found where the user says. Looked for with settings of the test's own: the user's are never written.
        /// </summary>
        [Test]
        public void AnOverrideOfARegisteredToolIsHonoured()
        {
            string key = TestKey();
            try
            {
                Toolchain.Register(new ToolSpec { Key = key, Executable = "rootview-no-such-program", Owner = "tests", Purpose = "found only where the user says" });
                ToolSpec spec = Toolchain.Registered.Single(one => one.Key == key);
                var settings = new ToolchainSettings();
                settings.Overrides[key] = "/bin/sh";
                Tool found = Discover(spec, settings);
                Assert.That(found.Key, Is.EqualTo(key));
                Assert.That(found.Found, "found where the override says");
                Assert.That(found.Path, Is.EqualTo("/bin/sh"));
                Assert.That(found.FoundVia, Is.EqualTo("override"));

                settings.Overrides[key] = Path.Combine(Path.GetTempPath(), "rootview-no-such-" + Guid.NewGuid().ToString("N"), "sh");
                Tool notThere = Discover(spec, settings);
                Assert.That(notThere.Found, Is.False, "an override that is not there is passed over, and the program is on no PATH");
                Assert.That(notThere.Purpose, Is.EqualTo("found only where the user says"));
            }
            finally
            {
                Toolchain.Unregister(key);
            }
        }

        // How a row is looked for (not public), with settings of the test's own.
        private static Tool Discover(ToolSpec spec, ToolchainSettings settings)
        {
            MethodInfo discover = typeof(Toolchain).GetMethod("Discover", Hidden, null, new[] { typeof(ToolSpec), typeof(ToolchainSettings) }, null);
            if (discover == null) throw new MissingMemberException(nameof(Toolchain), "Discover"); // moved or renamed: said, not passed over
            return (Tool)discover.Invoke(null, new object[] { spec, settings });
        }

        // ---- where an experiment's steps run ----------------------------------------------------

        /// <summary>
        /// What runs an experiment's steps is empty until the user sets it, kept per experiment in the user's settings
        /// (as "runners": { "TEST": { "runIn", "setUp" } }) and forgotten when both are emptied. On settings of the test's
        /// own: the user's are never written.
        /// </summary>
        [Test]
        public void TheRunnerIsEmptyUntilTheUserSetsIt()
        {
            // settings written before runners were kept
            var settings = JsonConvert.DeserializeObject<ToolchainSettings>("{ \"overrides\": {}, \"lastVisLevel\": 3 }");
            ToolchainSettings.SavedRunner none = settings.RunnerOf("TEST");
            Assert.That(none, Is.Not.Null);
            Assert.That(none.RunIn, Is.Empty);
            Assert.That(none.SetUp, Is.Empty);
            Assert.That(settings.KeepRunner("TEST", string.Empty, " \n "), Is.False, "nothing set: nothing kept");
            Assert.That(settings.Runners, Is.Empty);

            const string runIn = "some-runner --mount \"{project}:{project}\" bash -lc {line}";
            const string setUp = "export A=1\nexport B='two words'";
            Assert.That(settings.KeepRunner("TEST", runIn, setUp), Is.True);
            Assert.That(settings.KeepRunner("TEST", runIn, setUp), Is.False, "the same again changes nothing: nothing to save");
            ToolchainSettings.SavedRunner kept = settings.RunnerOf("TEST");
            Assert.That(kept.RunIn, Is.EqualTo(runIn));
            Assert.That(kept.SetUp, Is.EqualTo(setUp));
            Assert.That(settings.RunnerOf("OTHER").RunIn, Is.Empty, "per experiment");
            kept.RunIn = "changed";
            Assert.That(settings.RunnerOf("TEST").RunIn, Is.EqualTo(runIn), "a copy: what is kept changes only through KeepRunner");

            // as the file has it, and read back
            JObject written = JObject.Parse(JsonConvert.SerializeObject(settings));
            Assert.That(written["runners"]?["TEST"]?.Value<string>("runIn"), Is.EqualTo(runIn));
            Assert.That(written["runners"]?["TEST"]?.Value<string>("setUp"), Is.EqualTo(setUp));
            var read = JsonConvert.DeserializeObject<ToolchainSettings>(written.ToString());
            Assert.That(read.RunnerOf("TEST").RunIn, Is.EqualTo(runIn));
            Assert.That(read.RunnerOf("TEST").SetUp, Is.EqualTo(setUp));

            // one of the two alone is kept; both emptied, forgotten
            Assert.That(settings.KeepRunner("TEST", string.Empty, setUp), Is.True);
            Assert.That(settings.RunnerOf("TEST").RunIn, Is.Empty);
            Assert.That(settings.RunnerOf("TEST").SetUp, Is.EqualTo(setUp));
            Assert.That(settings.KeepRunner("TEST", string.Empty, string.Empty), Is.True);
            Assert.That(settings.Runners, Is.Empty);
            Assert.That(settings.RunnerOf("TEST").RunIn, Is.Empty);

            // a file written by hand: nothing missing is an error
            foreach (string odd in new[] { "{ \"runners\": null }", "{ \"runners\": { \"TEST\": null } }", "{ \"runners\": { \"TEST\": { \"runIn\": null } } }" })
            {
                var oddly = JsonConvert.DeserializeObject<ToolchainSettings>(odd);
                Assert.That(oddly.RunnerOf("TEST").RunIn, Is.Empty, odd);
                Assert.That(oddly.RunnerOf(null).SetUp, Is.Empty, odd);
                Assert.That(oddly.KeepRunner("TEST", runIn, string.Empty), Is.True, odd);
                Assert.That(oddly.RunnerOf("TEST").RunIn, Is.EqualTo(runIn), odd);
            }
        }

        /// <summary>
        /// The simulator once chosen beside Geant4 (with its setup script and compact file) is no longer read: the
        /// user's settings load with it and drop it at the next save, an override of that program stays (it is the
        /// registered tool's), and a setup saved with it is not changed for it.
        /// </summary>
        [Test]
        public void TheOldSimulatorChoiceIsIgnored()
        {
            const string simulationBefore = "{ \"physicsList\": \"QGSP_BERT\", \"seed\": 5, \"minKineticMeV\": 10.0, \"maxTimeNs\": 200.0, \"withoutHidden\": true, "
                                            + "\"simulator\": \"ddsim\", \"threads\": 2, \"npsimSetup\": \"source setup.sh\", \"npsimCompact\": \"detector.xml\" }";
            var settings = JsonConvert.DeserializeObject<ToolchainSettings>("{ \"overrides\": { \"ddsim\": \"/bin/sh\" }, \"geant4\": " + simulationBefore + " }");
            Assert.That(settings.Geant4.PhysicsList, Is.EqualTo("QGSP_BERT"));
            Assert.That(settings.Geant4.Seed, Is.EqualTo(5));
            Assert.That(settings.Geant4.Threads, Is.EqualTo(2));
            Assert.That(settings.Overrides["ddsim"], Is.EqualTo("/bin/sh"), "an override stays: it is the registered tool's");
            var saved = (JObject)JObject.Parse(JsonConvert.SerializeObject(settings))["geant4"];
            foreach (string gone in new[] { "simulator", "npsimSetup", "npsimCompact" })
                Assert.That(saved[gone], Is.Null, gone + " is dropped at the next save");

            // a setup's simulation of before, taken into the settings in use, and compared with them
            var inUse = new ToolchainSettings.SavedGeant4();
            JsonConvert.PopulateObject(simulationBefore, inUse);
            Assert.That(inUse.PhysicsList, Is.EqualTo("QGSP_BERT"));
            var setup = new JObject { ["simulation"] = JObject.Parse(simulationBefore) };
            var now = new JObject { ["simulation"] = JObject.FromObject(inUse) };
            Assert.That(EventDisplaySetup.Differs(setup, now, null, null), Is.False, "the setup is not changed for settings that no longer exist");
            inUse.PhysicsList = "FTFP_BERT";
            Assert.That(EventDisplaySetup.Differs(setup, new JObject { ["simulation"] = JObject.FromObject(inUse) }, null, null), Is.True, "a setting that does exist still counts");
        }

        [Test]
        public void RootIsAskedForItsOwnVersionPrefixAndFeatures()
        {
            Tool root = Toolchain.Get("root");
            Assume.That(root != null && root.Found, "ROOT is not installed on this machine");
            Assert.That(root.Version, Does.Match(@"^\d+\.\d+"));
            Assert.That(Directory.Exists(root.Prefix), $"prefix {root.Prefix}");
            Assert.That(root.Features, Is.Not.Empty);
        }

        [Test]
        public void TheBridgeLivesInADirectoryNamedAfterTheRootItWasBuiltFor()
        {
            Tool root = Toolchain.Get("root");
            Assume.That(root != null && root.Found, "ROOT is not installed on this machine");
            StringAssert.Contains("root-" + root.Version, Toolchain.BridgePath);
            Assert.That(Toolchain.BridgePath, Does.StartWith(Toolchain.VarDirectory));
        }

        [Test]
        public void TheBridgeSpeaksThisProtocolAndRunsTheRootItWasBuiltAgainst()
        {
            NeedBridge();
            Capabilities c = Toolchain.BridgeCapabilities;
            Assert.That(c, Is.Not.Null);
            Assert.That(c.Problem, Is.Null);
            Assert.That(c.Protocol, Is.EqualTo(Capabilities.SupportedProtocol));
            Assert.That(c.RootRuntimeVersion, Is.EqualTo(Toolchain.Get("root").Version));
            Assert.That(c.Supports("inspect"));
        }

        [Test]
        public void RootsLookIsQueriedNotAssumed()
        {
            NeedBridge();
            BridgeResult style = Toolchain.RunBridge("style");
            Assert.That(style.Ok, style.Error);
            Assert.That(((JArray)style.Json["colors"]).Count, Is.GreaterThan(100));
            Assert.That(((JArray)style.Json["palettes"]).Count, Is.GreaterThan(10));
            var defaultPalette = (JObject)style.Json["defaultPalette"];
            Assert.That(defaultPalette.Value<string>("name"), Is.Not.Empty, "ROOT's startup palette was identified by name");
            // Style 1 is solid; every other defined style is a list of on/off lengths.
            var lineStyles = (JArray)style.Json["lineStyles"];
            Assert.That(lineStyles[0].Value<string>("dash"), Is.Empty);
            foreach (JToken dashed in lineStyles.Skip(1))
                Assert.That(dashed.Value<string>("dash"), Does.Match(@"^\d+( \d+)+$"));
        }

        [Test]
        public void TheParticleTableComesFromRoot()
        {
            NeedBridge();
            Assume.That(Toolchain.BridgeHas("pdg"), "this ROOT has no particle database");
            BridgeResult pdg = Toolchain.RunBridge("pdg");
            Assert.That(pdg.Ok, pdg.Error);
            JToken proton = pdg.Json["particles"].First(p => p.Value<int>("pdg") == 2212);
            Assert.That(proton.Value<double>("charge"), Is.EqualTo(1));
            Assert.That(proton.Value<double>("mass"), Is.EqualTo(0.938).Within(0.001));
            JToken electron = pdg.Json["particles"].First(p => p.Value<int>("pdg") == 11);
            Assert.That(electron.Value<double>("charge"), Is.EqualTo(-1));
        }

        [Test]
        public void AGeometryWrittenHereIsLoadedCountedAndMeshed()
        {
            NeedBridge();
            Assume.That(Toolchain.BridgeHas("gdml"), "this ROOT cannot read GDML");

            // World box holding a tube with a box cut through it: a primitive, and a boolean when
            // the bridge can do them. Volumes in closed form: tube pi r^2 h = pi * 25 * 20.
            string gdml = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<gdml>
 <define/>
 <materials>
  <element name=""H"" formula=""H"" Z=""1""><atom value=""1.008""/></element>
  <material name=""Gas""><D value=""1e-5""/><fraction n=""1"" ref=""H""/></material>
 </materials>
 <solids>
  <box name=""worldBox"" x=""100"" y=""100"" z=""100"" lunit=""cm""/>
  <tube name=""pipe"" rmax=""5"" z=""20"" deltaphi=""360"" aunit=""deg"" lunit=""cm""/>
  <box name=""slot"" x=""2"" y=""2"" z=""40"" lunit=""cm""/>
  <subtraction name=""slotted""><first ref=""pipe""/><second ref=""slot""/></subtraction>
 </solids>
 <structure>
  <volume name=""Pipe""><materialref ref=""Gas""/><solidref ref=""pipe""/></volume>
  <volume name=""Slotted""><materialref ref=""Gas""/><solidref ref=""slotted""/></volume>
  <volume name=""World""><materialref ref=""Gas""/><solidref ref=""worldBox""/>
   <physvol name=""a""><volumeref ref=""Pipe""/><position name=""pa"" x=""-20"" unit=""cm""/></physvol>
   <physvol name=""b""><volumeref ref=""Pipe""/><position name=""pb"" x=""0"" unit=""cm""/></physvol>
   <physvol name=""c""><volumeref ref=""Slotted""/><position name=""pc"" x=""20"" unit=""cm""/></physvol>
  </volume>
 </structure>
 <setup name=""Default"" version=""1.0""><world ref=""World""/></setup>
</gdml>";
            string file = Path.Combine(Path.GetTempPath(), "rootview-test-" + Guid.NewGuid().ToString("N") + ".gdml");
            File.WriteAllText(file, gdml);
            try
            {
                // A fixed segment count, so the faceted volumes below are known in closed form.
                BridgeResult result = Toolchain.RunBridge("inspect", file, "--per-shape", "--nseg", "24");
                Assert.That(result.Ok, result.Error + "\n" + result.Stderr);
                Assert.That(result.RootErrors, Is.EqualTo(0), string.Join("\n", result.RootMessages));
                JToken counts = result.Json["counts"], meshes = result.Json["meshes"];

                Assert.That(result.Json.Value<string>("lengthUnit"), Is.EqualTo("cm"));
                Assert.That(counts.Value<int>("placedNodes"), Is.EqualTo(4), "the world and three placements");
                Assert.That(counts.Value<int>("uniqueVolumes"), Is.EqualTo(3), "the pipe is one volume placed twice");
                Assert.That(counts.Value<int>("uniqueShapes"), Is.EqualTo(3));
                Assert.That(counts.Value<int>("rootCountNodes"), Is.EqualTo(4), "the same count by ROOT's own method");

                bool booleans = Toolchain.BridgeHas("csg");
                Assert.That(meshes.Value<int>("meshed"), Is.EqualTo(booleans ? 3 : 2));
                Assert.That(meshes.Value<int>("closed"), Is.EqualTo(meshes.Value<int>("meshed")));

                int n = meshes.Value<int>("nsegments");
                double faceted = n / (2 * Math.PI) * Math.Sin(2 * Math.PI / n);
                JToken pipe = meshes["perShape"].First(s => s.Value<string>("name") == "pipe");
                Assert.That(pipe.Value<double>("volume"), Is.EqualTo(Math.PI * 25 * 20 * faceted).Within(1e-6),
                    "a tube meshed as an n-gon prism has exactly the n-gon's share of the circle");
                Assert.That(pipe.Value<string>("capacityMethod"), Is.EqualTo("analytic"));

                if (booleans)
                {
                    JToken slotted = meshes["perShape"].First(s => s.Value<string>("name") == "slotted");
                    Assert.That(slotted.Value<string>("route"), Is.EqualTo("csg"));
                    Assert.That(slotted.Value<bool>("closed"));
                    Assert.That(slotted.Value<double>("volume"), Is.EqualTo((Math.PI * 25 * faceted - 4) * 20).Within(1e-3),
                        "the tube less a 2 x 2 slot along its whole length");
                    Assert.That(slotted.Value<string>("capacityMethod"), Is.EqualTo("sampled"),
                        "ROOT only estimates the volume of a boolean, and the report says so");
                }
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Test]
        public void AFileRootCannotReadComesBackAsAReasonNotACrash()
        {
            NeedBridge();
            string file = Path.Combine(Path.GetTempPath(), "rootview-test-" + Guid.NewGuid().ToString("N") + ".gdml");
            File.WriteAllText(file, "<gdml><solids><box name= \"b\" x=\"1\"/></solids>");
            try
            {
                BridgeResult result = Toolchain.RunBridge("inspect", file);
                Assert.That(result.Ok, Is.False);
                Assert.That(result.Json, Is.Not.Null, "the bridge always answers");
                Assert.That(result.Error, Is.Not.Empty);
                Assert.That(result.RootMessages, Is.Not.Empty, "ROOT's own explanation is passed on");
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Test]
        public void AMissingFileIsAFailureDocument()
        {
            NeedBridge();
            BridgeResult result = Toolchain.RunBridge("inspect", Path.Combine(Path.GetTempPath(), "no-such-" + Guid.NewGuid().ToString("N") + ".gdml"));
            Assert.That(result.Ok, Is.False);
            StringAssert.Contains("not found", result.Error);
        }

        [Test]
        public void NoInstallPathOrToolVersionIsWrittenIntoTheCode()
        {
            // ROOT and Geant4 change version and live somewhere different on every machine. A path
            // or version that works here and is typed into the source is a bug waiting for the next
            // upgrade; everything of the kind must be discovered or asked for.
            string package = Toolchain.PackageDirectory;
            Assert.That(package, Is.Not.Null);
            // A Windows drive is a single letter standing alone before ":\" and a folder name;
            // "describes:\n" in a log message is not one.
            var forbiddenPath = new Regex(@"(/Users/|/home/|/opt/|/usr/local/|/Applications/|(?<![A-Za-z])[A-Za-z]:\\{1,2}[A-Za-z0-9_]{2,})");
            var versionLiteral = new Regex("\"[^\"\\n]*\\b\\d+\\.\\d+[./]\\d+[^\"\\n]*\"");
            var offences = new List<string>();
            foreach (string folder in new[] { "Runtime", "Editor" })
            {
                foreach (string file in Directory.GetFiles(Path.Combine(package, folder), "*.cs", SearchOption.AllDirectories))
                {
                    string[] lines = File.ReadAllLines(file);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string code = StripComment(lines[i]);
                        if (forbiddenPath.IsMatch(code) || versionLiteral.IsMatch(code))
                            offences.Add($"{Path.GetFileName(file)}:{i + 1}: {lines[i].Trim()}");
                    }
                }
            }
            Assert.That(offences, Is.Empty, "hard-coded install paths or tool versions:\n" + string.Join("\n", offences));
        }

        private static string StripComment(string line)
        {
            bool inString = false;
            for (int i = 0; i + 1 < line.Length; i++)
            {
                if (line[i] == '"' && (i == 0 || line[i - 1] != '\\')) inString = !inString;
                if (!inString && line[i] == '/' && line[i + 1] == '/') return line.Substring(0, i);
            }
            return line;
        }
    }
}
