using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Physics;
using UnityEditor;

namespace RootView.Tests
{
    /// <summary>
    /// The ROOT Writer: one picked row writes that one event, and what the last writes came to is kept for
    /// the session, so that a script reload keeps it.
    /// </summary>
    public class WriterTests
    {
        private const BindingFlags HiddenStatic = BindingFlags.NonPublic | BindingFlags.Static;

        private static Physics.Event Fired(long entry)
        {
            var b = new EventBuilder();
            b.Header = new EventHeader { Entry = entry, Source = "Particle gun" };
            b.Add(new Particle { Stage = Stage.Generator, Collection = ParticleGun.Collection, Pdg = -211, Charge = -1, Status = ParticleStatus.Primary, Momentum = new Vec3(0, 1, 0), Parent = -1 });
            return b.Build();
        }

        // one of the ways Writer > Events writes (the one shown, those picked, all fired), by its name
        private static int Way(string name) => (int)typeof(WriterWindow).GetField(name, HiddenStatic).GetRawConstantValue();

        [Test]
        public void OnePickedRowWritesOne()
        {
            MethodInfo whichToWrite = typeof(WriterWindow).GetMethod("WhichToWrite", HiddenStatic), eventsToWrite = typeof(WriterWindow).GetMethod("EventsToWrite", HiddenStatic);
            Assert.That(whichToWrite, Is.Not.Null);
            Assert.That(eventsToWrite, Is.Not.Null);
            int shownOne = Way("ShownOne"), pickedOnes = Way("PickedOnes"), allFired = Way("AllFired");
            using (new KeptSession())
            {
                EventPlayer.Listen();
                EventPlayer.Clear();
                EventPlayer.Add(Fired(0));
                EventPlayer.Add(Fired(1));
                EventPlayer.Add(Fired(2));
                Assert.That(EventPlayer.Show(0));
                List<Physics.Event> fired = PodioWriter.GunEvents();
                Assert.That(fired.Count, Is.EqualTo(3), "three fired events");
                Physics.Event shown = EventQueue.Current;
                Assert.That(shown, Is.SameAs(fired[0]), "the first one shown");
                var picked = new List<Physics.Event> { fired[1] };

                // one row picked: Picked at first, before the one shown, and that one event alone
                int way = (int)whichToWrite.Invoke(null, new object[] { -1, true, picked.Count });
                Assert.That(way, Is.EqualTo(pickedOnes), "one picked is Picked, not the one shown");
                var written = (List<Physics.Event>)eventsToWrite.Invoke(null, new object[] { way, shown, picked, fired });
                Assert.That(written, Is.EqualTo(picked), "the one picked row, and it alone");

                // the one shown, when asked for and fired
                way = (int)whichToWrite.Invoke(null, new object[] { shownOne, true, picked.Count });
                Assert.That(way, Is.EqualTo(shownOne));
                written = (List<Physics.Event>)eventsToWrite.Invoke(null, new object[] { way, shown, picked, fired });
                Assert.That(written, Is.EqualTo(new[] { fired[0] }));

                // Picked asked for with none picked: every one fired
                way = (int)whichToWrite.Invoke(null, new object[] { pickedOnes, true, 0 });
                Assert.That(way, Is.EqualTo(allFired), "none picked: all fired");
                written = (List<Physics.Event>)eventsToWrite.Invoke(null, new object[] { way, shown, new List<Physics.Event>(), fired });
                Assert.That(written, Is.EqualTo(fired));
            }
        }

        [Test]
        public void WriterResultsSurviveAReload()
        {
            // A reload empties every static field and keeps what SessionState holds: what the last write said,
            // its file and whether it failed are read back from there.
            PropertyInfo status = typeof(PodioWriter).GetProperty(nameof(PodioWriter.Status)), lastFile = typeof(PodioWriter).GetProperty(nameof(PodioWriter.LastFile)), lastFailed = typeof(PodioWriter).GetProperty(nameof(PodioWriter.LastFailed));
            string statusKey = (string)typeof(PodioWriter).GetField("StatusKey", HiddenStatic).GetRawConstantValue();
            string fileKey = (string)typeof(PodioWriter).GetField("FileKey", HiddenStatic).GetRawConstantValue();
            string failedKey = (string)typeof(PodioWriter).GetField("FailedKey", HiddenStatic).GetRawConstantValue();
            MethodInfo said = typeof(WriterWindow).GetMethod("Said", HiddenStatic), result = typeof(WriterWindow).GetMethod("Result", HiddenStatic);
            PropertyInfo lastWritten = typeof(WriterWindow).GetProperty("LastWritten", HiddenStatic);
            Assert.That(said, Is.Not.Null);
            Assert.That(result, Is.Not.Null);
            Assert.That(lastWritten, Is.Not.Null);

            string statusWas = PodioWriter.Status, fileWas = PodioWriter.LastFile;
            bool failedWas = PodioWriter.LastFailed;
            var pictureWas = ((string Text, string Path, bool Failed))result.Invoke(null, new object[] { WriterWindow.Section.Picture });
            string lastWas = (string)lastWritten.GetValue(null);
            try
            {
                const string Written = "Written: kept.edm4hep.root, 2 events (4 particles, 0 hits, 3 collections).";
                status.SetValue(null, Written);
                lastFile.SetValue(null, "/nowhere/kept.edm4hep.root");
                lastFailed.SetValue(null, false);
                Assert.That(SessionState.GetString(statusKey, null), Is.EqualTo(Written), "the line, kept for the session");
                Assert.That(SessionState.GetString(fileKey, null), Is.EqualTo("/nowhere/kept.edm4hep.root"), "the file, kept for the session");
                Assert.That(SessionState.GetBool(failedKey, true), Is.False);

                // as a reload leaves them: in SessionState alone
                SessionState.SetString(statusKey, "The events could not be written: the disk is full.");
                SessionState.SetString(fileKey, "/nowhere/earlier.edm4hep.root");
                SessionState.SetBool(failedKey, true);
                Assert.That(PodioWriter.Status, Is.EqualTo("The events could not be written: the disk is full."));
                Assert.That(PodioWriter.LastFile, Is.EqualTo("/nowhere/earlier.edm4hep.root"));
                Assert.That(PodioWriter.LastFailed, Is.True);

                // the Writer's other sections likewise; a file written is the one the top of the Writer names
                said.Invoke(null, new object[] { WriterWindow.Section.Picture, "Written: kept.png, 800 × 600, no background.", "/nowhere/kept.png", false });
                var picture = ((string Text, string Path, bool Failed))result.Invoke(null, new object[] { WriterWindow.Section.Picture });
                Assert.That(picture.Text, Is.EqualTo("Written: kept.png, 800 × 600, no background."));
                Assert.That(picture.Path, Is.EqualTo("/nowhere/kept.png"));
                Assert.That(picture.Failed, Is.False);
                Assert.That(lastWritten.GetValue(null), Is.EqualTo("/nowhere/kept.png"));
                said.Invoke(null, new object[] { WriterWindow.Section.Picture, "The picture could not be written: no room.", "/nowhere/again.png", true });
                Assert.That(((string Text, string Path, bool Failed))result.Invoke(null, new object[] { WriterWindow.Section.Picture }), Is.EqualTo(("The picture could not be written: no room.", "/nowhere/again.png", true)));
                Assert.That(lastWritten.GetValue(null), Is.EqualTo("/nowhere/kept.png"), "a write that failed is not the last written");
            }
            finally
            {
                status.SetValue(null, statusWas);
                lastFile.SetValue(null, fileWas);
                lastFailed.SetValue(null, failedWas);
                said.Invoke(null, new object[] { WriterWindow.Section.Picture, pictureWas.Text, pictureWas.Path, pictureWas.Failed });
                lastWritten.SetValue(null, lastWas);
            }
        }
    }
}
