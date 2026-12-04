using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Rendering;

namespace RootView.Tests
{
    /// <summary>
    /// How RootView sits in the editor: what its texts send the user to exists, the settings a caller
    /// loads are its own, and what can be asked for at any time (a stop with nothing running) is harmless.
    /// </summary>
    public class IntegrationTests
    {
        // Windows, tabs and menus that were once there and are not: a text naming one sends the user nowhere.
        private static readonly string[] GonePlaces =
        {
            "ROOT > Detectors", "ROOT > Detector,", "ROOT > Physics", "ROOT > Plots", "Detectors window", "Detector window", "Physics window",
            "Events window", "Gun tab", "Magnets tab", "Fields tab", "Detector view overlay", "Magnet section", "speed slider", "Window > ROOT > Viewer",
        };

        [Test]
        public void NoTextSendsToAPlaceThatIsGone()
        {
            string package = Toolchain.PackageDirectory;
            Assert.That(package, Is.Not.Null);
            var literal = new Regex("\"(?:[^\"\\\\]|\\\\.)*\"");
            var offences = new List<string>();
            foreach (string folder in new[] { "Runtime", "Editor" })
                foreach (string file in Directory.GetFiles(Path.Combine(package, folder), "*.cs", SearchOption.AllDirectories))
                {
                    string[] lines = File.ReadAllLines(file);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i];
                        if (line.TrimStart().StartsWith("//")) continue;
                        foreach (Match text in literal.Matches(line))
                            foreach (string gone in GonePlaces)
                                if (text.Value.Contains(gone)) offences.Add($"{Path.GetFileName(file)}:{i + 1}: \"{gone}\"");
                    }
                }
            Assert.That(offences, Is.Empty, "texts naming places that no longer exist (use RootView.Rendering.Where):\n" + string.Join("\n", offences));
        }

        [Test]
        public void EveryPlaceNamedIsUnderAMenuThatExists()
        {
            int seen = 0;
            foreach (FieldInfo place in typeof(Where).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (!place.IsLiteral) continue;
                string said = (string)place.GetRawConstantValue();
                Assert.That(said.StartsWith("ROOT > ") || said.StartsWith("Window > ROOT > "), Is.True, place.Name + ": " + said);
                seen++;
            }
            Assert.That(seen, Is.GreaterThan(10));
            // the viewer's own menu item is the one every "ROOT > Viewer > …" starts from
            Assert.That(UnityEditor.Menu.GetEnabled("ROOT/Viewer"), Is.True);
        }

        [Test]
        public void SettingsLoadedAreTheCallersOwn()
        {
            // The file is read once and then only when it changes; what a caller does to the settings it
            // was given, without saving, is not what the next caller is given.
            ToolchainSettings first = ToolchainSettings.Load();
            string marker = "/not/a/real/geometry-" + System.Guid.NewGuid().ToString("N");
            first.RecentGeometry.Add(marker);
            first.LastBundle = marker;
            ToolchainSettings second = ToolchainSettings.Load();
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(second.RecentGeometry, Has.No.Member(marker));
            Assert.That(second.LastBundle, Is.Not.EqualTo(marker));
        }

        [Test]
        public void StoppingWithNothingRunningDoesNothing()
        {
            if (Geant4Tools.Running) Assert.Inconclusive("A Geant4 run is going on.");
            Assert.That(Geant4Tools.CanStop, Is.False);
            string status = Geant4Tools.Status;
            Geant4Tools.Stop();
            Assert.That(Geant4Tools.Running, Is.False);
            Assert.That(Geant4Tools.Status, Is.EqualTo(status));
        }

        [Test]
        public void TheGunsSettingsAreTheSessions()
        {
            // one object for the editor's session: what the Physics page sets is what is kept
            Assert.That(EventTools.FireSettings, Is.Not.Null);
            Assert.That(EventTools.FireSettings, Is.SameAs(EventTools.FireSettings));
            Assert.That(EventTools.FireSettings.Count, Is.GreaterThan(0));
            Assert.That(EventTools.FireSettings.Events, Is.GreaterThan(0));
        }
    }
}
