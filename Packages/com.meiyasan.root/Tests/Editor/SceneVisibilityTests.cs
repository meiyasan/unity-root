using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Rendering;
using UnityEngine;
using Object = UnityEngine.Object;
using Vec3 = RootView.Physics.Vec3;

namespace RootView.Tests
{
    /// <summary>
    /// The answers kept behind the Hierarchy's eye and hand: as a thing says for itself, else as the first thing above it
    /// that says (<see cref="Followed{T}"/>), asked once and then looked up, forgotten when the eye or the hand changes;
    /// and, for what is made again and again in the same places (a detector's parts), kept by place
    /// (<see cref="ByPlace{T}"/>). Runs without the engine.
    /// </summary>
    public sealed class SceneVisibilityCacheTests
    {
        private sealed class Thing
        {
            public Thing Above;
            public bool? Own; // null: it says nothing for itself
            public string Name;
            public override string ToString() => Name;
        }

        private static Followed<Thing> Followed() => new Followed<Thing>(t => t.Own, t => t.Above);

        [Test]
        public void WhatIsSoOfAnOwnerIsSoOfEverythingUnderIt()
        {
            var owner = new Thing { Name = "owner", Own = true };
            var holder = new Thing { Name = "holder", Above = owner };
            var mesh = new Thing { Name = "mesh", Above = holder };
            var apart = new Thing { Name = "apart", Above = new Thing { Name = "another owner", Own = false } };
            Followed<Thing> followed = Followed();
            Assert.That(followed.Of(mesh), Is.True, "through what it hangs under, up to its owner");
            Assert.That(followed.Of(holder), Is.True);
            Assert.That(followed.Of(owner), Is.True);
            Assert.That(followed.Of(apart), Is.False);
            Assert.That(followed.Of(null), Is.False);
            holder.Own = true;
            owner.Own = false;
            Assert.That(Followed().Of(mesh), Is.True, "or of anything between");
            Assert.That(Followed().Of(owner), Is.False, "never of what is above");
        }

        [Test]
        public void AThingThatSaysForItselfIsTakenAtItsWord()
        {
            // a part shown inside a hidden detector (as an isolation leaves it): drawn, with what hangs under it
            var owner = new Thing { Name = "owner", Own = true };
            var holder = new Thing { Name = "holder", Above = owner, Own = true };
            var part = new Thing { Name = "part", Above = holder, Own = false };
            var mesh = new Thing { Name = "mesh", Above = part };
            var other = new Thing { Name = "other part", Above = holder };
            Followed<Thing> followed = Followed();
            Assert.That(followed.Of(mesh), Is.False, "as the part it hangs under says");
            Assert.That(followed.Of(part), Is.False);
            Assert.That(followed.Of(other), Is.True, "a part that says nothing: as what it hangs under");
            Assert.That(new Followed<Thing>(t => null, t => t.Above).Of(mesh), Is.False, "nothing says: no");
        }

        [Test]
        public void AnswersAreKeptUntilForgotten()
        {
            var owner = new Thing { Name = "owner", Own = true };
            var holder = new Thing { Name = "holder", Above = owner };
            var mesh = new Thing { Name = "mesh", Above = holder };
            Followed<Thing> followed = Followed();
            Assert.That(followed.Of(mesh), Is.True);
            Assert.That(followed.LookedAt, Is.EqualTo(3), "the mesh, its holder, the owner");
            Assert.That(followed.Known, Is.EqualTo(3), "an answer kept for each");
            for (int i = 0; i < 100; i++) followed.Of(mesh);
            Assert.That(followed.LookedAt, Is.EqualTo(3), "asked again: looked up, no walk");

            // made after the answers were kept (a rebuild): looked at itself only, what it hangs under known
            var rebuilt = new Thing { Name = "rebuilt", Above = holder };
            Assert.That(followed.Of(rebuilt), Is.True);
            Assert.That(followed.LookedAt, Is.EqualTo(4));

            // the eye clicked again: kept answers stand until forgotten, then are asked afresh
            owner.Own = false;
            Assert.That(followed.Of(mesh), Is.True, "kept");
            followed.Forget();
            Assert.That(followed.Known, Is.Zero);
            Assert.That(followed.Of(mesh), Is.False);
            Assert.That(followed.LookedAt, Is.EqualTo(7));
        }

        [Test]
        public void AChainThatLoopsEndsAtTheGuard()
        {
            var a = new Thing { Name = "a" };
            var b = new Thing { Name = "b", Above = a };
            a.Above = b;
            Followed<Thing> followed = Followed();
            Assert.That(followed.Of(a), Is.False);
            Assert.That(followed.LookedAt, Is.LessThanOrEqualTo(64));
        }

        private const string CaloPlace = "7/Detector (generated)/calo_0";

        [Test]
        public void APartMadeAgainAnswersAsTheOneBeforeItUntilTheHierarchyIsSureOfIt()
        {
            var places = new ByPlace<Thing>();
            var part = new Thing { Name = "part" };
            Assert.That(places.Of(part, CaloPlace, t => true), Is.Null, "a place never taken says nothing: the part answers as what it hangs under");

            // first taken, nothing said of it: as what it hangs under
            places.Begin(true);
            Assert.That(places.Take(part, CaloPlace, own: false, above: false, setAgain: false), Is.False);
            places.End();
            Assert.That(places.Of(part, CaloPlace, t => false), Is.False);

            // hidden, alone or with the detector: the Hierarchy is sure of it (a new object is never hidden)
            places.Begin(true);
            Assert.That(places.Take(part, CaloPlace, own: true, above: false, setAgain: false), Is.True);
            places.End();
            Assert.That(places.AnyYes, Is.True);

            // rebuilt: Unity shows the part made again, its place keeps it hidden
            var rebuilt = new Thing { Name = "part made again" };
            Assert.That(places.Of(rebuilt, CaloPlace, t => false), Is.True, "made again: as the one before, until taken");
            places.Begin(true);
            Assert.That(places.Take(rebuilt, CaloPlace, own: false, above: false, setAgain: false), Is.True, "taken: still as the one before");
            places.End();
            Assert.That(places.Of(rebuilt, CaloPlace, t => false), Is.True);

            // shown again with what it hangs under (the detector's eye opened): sure, taken at its word
            places.Begin(true);
            Assert.That(places.Take(rebuilt, CaloPlace, own: false, above: false, setAgain: true), Is.False);
            places.End();
            Assert.That(places.Of(rebuilt, CaloPlace, t => false), Is.False);
            Assert.That(places.AnyYes, Is.False);
        }

        [Test]
        public void APartShownAloneAfterARebuildTakesTwoClicks()
        {
            var places = new ByPlace<Thing>();
            places.Begin(true);
            places.Take(new Thing { Name = "part" }, CaloPlace, own: true, above: false, setAgain: false);
            places.End();
            var rebuilt = new Thing { Name = "part made again" };
            places.Begin(true);
            places.Take(rebuilt, CaloPlace, own: false, above: false, setAgain: false);
            places.End();
            // the Hierarchy shows its eye open: a click hides it (sure), the next shows it (sure before, the same part)
            places.Begin(true);
            Assert.That(places.Take(rebuilt, CaloPlace, own: true, above: false, setAgain: false), Is.True);
            places.End();
            places.Begin(true);
            Assert.That(places.Take(rebuilt, CaloPlace, own: false, above: true, setAgain: false), Is.False, "taken at its word: shown");
            places.End();
            Assert.That(places.Of(rebuilt, CaloPlace, t => false), Is.False);
            Assert.That(places.Of(rebuilt, CaloPlace, t => true), Is.True, "asked of the part itself while it stands there");
        }

        [Test]
        public void PlacesNotTakenAreForgottenOnlyWhenEveryThingWasTaken()
        {
            var places = new ByPlace<Thing>();
            places.Begin(true);
            places.Take(new Thing { Name = "a" }, "1/a", own: true, above: false, setAgain: false);
            places.Take(new Thing { Name = "b" }, "1/b", own: false, above: false, setAgain: false);
            places.End();
            Assert.That(places.Places, Is.EqualTo(2));

            places.Begin(false); // some things only (a test's)
            places.Take(new Thing { Name = "c" }, "2/c", own: false, above: true, setAgain: false);
            places.End();
            Assert.That(places.Places, Is.EqualTo(3), "the other places kept");
            Assert.That(places.Of(new Thing(), "1/a", t => false), Is.True);
            Assert.That(places.Of(new Thing(), "2/c", t => false), Is.True, "first taken: as what it hangs under");

            places.Begin(true); // every thing: the places of a detector gone are forgotten
            places.Take(new Thing { Name = "b" }, "1/b", own: false, above: false, setAgain: false);
            places.End();
            Assert.That(places.Places, Is.EqualTo(1));
            Assert.That(places.AnyYes, Is.False);
        }

        [Test]
        public void WhatIsRememberedComesBackAfterAReload()
        {
            var places = new ByPlace<Thing>();
            places.Begin(true);
            places.Take(new Thing { Name = "hidden" }, CaloPlace, own: true, above: false, setAgain: false);
            places.Take(new Thing { Name = "shown" }, "7/Detector (generated)/tracker_0", own: false, above: false, setAgain: false);
            places.Take(new Thing { Name = "odd" }, "7/Detector (generated)/two\nlines", own: true, above: false, setAgain: false);
            places.End();

            var reloaded = new ByPlace<Thing>();
            reloaded.Load("not a place\n" + places.Text);
            Assert.That(reloaded.Places, Is.EqualTo(2), "neither a name of two lines nor a line that is no place");
            Assert.That(reloaded.AnyYes, Is.True);
            var madeAgain = new Thing { Name = "made again" };
            Assert.That(reloaded.Of(madeAgain, CaloPlace, t => false), Is.True, "made again after the reload: hidden as before");
            Assert.That(reloaded.Of(madeAgain, "7/Detector (generated)/tracker_0", t => true), Is.False);
            reloaded.Begin(true);
            Assert.That(reloaded.Take(madeAgain, CaloPlace, own: false, above: false, setAgain: false), Is.True, "and taken so");
            reloaded.End();

            reloaded.Load("");
            Assert.That(reloaded.Places, Is.Zero);
            Assert.That(reloaded.AnyYes, Is.False);
        }
    }

    /// <summary>
    /// Needs the editor (objects, cameras, a detector built): the Hierarchy's eye and hand as RootView's drawing and
    /// picking see them. The editor's own tests (<see cref="SceneViewVisibility.OwnHidden"/> and the rest) are stood in for
    /// by the test's, which hides and makes unpickable only the test's own objects (the rest of the scenes as the
    /// Hierarchy says); each change taken as the editor takes it (<see cref="SceneViewVisibility.Take"/>). Put back after
    /// each test, and what the Hierarchy says taken again.
    /// </summary>
    public sealed class SceneVisibilityInEditorTests
    {
        private Func<GameObject, bool> ownHidden, ownPickingOff;
        private Func<bool> applied;
        private readonly List<GameObject> mine = new List<GameObject>();
        private readonly List<string> folders = new List<string>();

        [SetUp]
        public void Keep()
        {
            ownHidden = SceneViewVisibility.OwnHidden;
            ownPickingOff = SceneViewVisibility.OwnPickingOff;
            applied = SceneViewVisibility.Applied;
            mine.Clear();
            folders.Clear();
        }

        [TearDown]
        public void PutBack()
        {
            SceneVisibilitySync.SwitchBackOn();
            foreach (GameObject made in mine)
                if (made != null) Object.DestroyImmediate(made);
            mine.Clear();
            foreach (string folder in folders)
                try { Directory.Delete(folder, true); } catch (IOException) { }
            folders.Clear();
            SceneViewVisibility.OwnHidden = ownHidden;
            SceneViewVisibility.OwnPickingOff = ownPickingOff;
            SceneViewVisibility.Applied = applied;
            SceneVisibilitySync.Refresh();
        }

        private static readonly GameObject[] Nothing = new GameObject[0];

        private bool Mine(GameObject target) => target != null && mine.Contains(target.transform.root.gameObject);

        // The eye hiding these of the test's objects and the hand those, nothing else of the test's; the view's own switch
        // for the eye on. Then taken, as the editor takes a click (it does so for the detectors' objects only): isolated,
        // an isolation just begun.
        private void Say(GameObject[] hidden, GameObject[] pickingOff, bool isolated = false)
        {
            SceneViewVisibility.OwnHidden = o => Mine(o) ? Array.IndexOf(hidden, o) >= 0 : ownHidden != null && ownHidden(o);
            SceneViewVisibility.OwnPickingOff = o => Mine(o) ? Array.IndexOf(pickingOff, o) >= 0 : ownPickingOff != null && ownPickingOff(o);
            SceneViewVisibility.Applied = null;
            SceneViewVisibility.Take(Everything(mine.ToArray()), isolated, false);
            SceneViewVisibility.Changed(hidden.Length > 0, pickingOff.Length > 0);
        }

        // Every object under these, each before what hangs under it: what a click on an eye sets, unless Alt is held.
        private static List<GameObject> Everything(params GameObject[] roots)
        {
            var all = new List<GameObject>();
            foreach (GameObject root in roots)
                if (root != null)
                    foreach (Transform each in root.GetComponentsInChildren<Transform>(true)) all.Add(each.gameObject);
            return all;
        }

        // All of them but an object and what hangs under it: what an eye opened again on that object leaves.
        private static GameObject[] Without(List<GameObject> all, GameObject kept)
        {
            var rest = new List<GameObject>();
            foreach (GameObject each in all)
                if (each != null && !each.transform.IsChildOf(kept.transform)) rest.Add(each);
            return rest.ToArray();
        }

        private Camera Eye(CameraType type)
        {
            var made = new GameObject("visibility test eye") { hideFlags = HideFlags.HideAndDontSave };
            mine.Add(made);
            var camera = made.AddComponent<Camera>();
            camera.enabled = false;
            camera.cameraType = type;
            return camera;
        }

        private GameObject Made(string name, Transform under, bool outOfHierarchy = false)
        {
            var made = new GameObject(name) { hideFlags = outOfHierarchy ? HideFlags.DontSave | HideFlags.HideInHierarchy : HideFlags.DontSave };
            if (under != null) made.transform.SetParent(under, false);
            else mine.Add(made);
            return made;
        }

        // A detector of a tracker in front of a calorimeter, far from anything of the user's scene.
        private DetectorRenderer Detector(out int tracker, out int calo)
        {
            string folder = Path.Combine(Path.GetTempPath(), "rootview-visibility-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            folders.Add(folder);
            string path = Path.Combine(folder, "layered.rvb");
            File.WriteAllBytes(path, PickLevelTests.LayeredDetector());
            GameObject host = Made("visibility test detector", null);
            host.transform.position = new Vector3(5000f, 5000f, 5000f);
            DetectorRenderer detector = host.AddComponent<DetectorRenderer>();
            detector.ColourSource = ColourSource.File;
            detector.VisLevel = 3;
            detector.BundlePath = path;
            detector.Rebuild();
            Assert.That(detector.Bundle, Is.Not.Null, detector.LastReport.Error);
            tracker = calo = -1;
            for (int i = 0; i < detector.Subsystems.Count; i++)
            {
                if (detector.Subsystems[i].Name == "tracker_0") tracker = i;
                if (detector.Subsystems[i].Name == "calo_0") calo = i;
            }
            Assert.That(tracker >= 0 && calo >= 0);
            return detector;
        }

        // The part a ray along the beam at x = 30 cm meets first (a module of the tracker, then a tower of the calorimeter
        // behind it), as a camera sees the detector (toSelect: as a click picks); -1 for nothing of it.
        private static int Met(Camera eye, DetectorRenderer detector, bool toSelect)
        {
            Transform host = detector.transform;
            var ray = new Ray(host.TransformPoint(DetectorFrame.Point(new Vec3(30, 0, -1000))), host.TransformDirection(DetectorFrame.Direction(0, 0, 1)));
            bool met = toSelect
                ? DetectorSceneInput.TryPickToSelect(eye, ray, out _, out DetectorRenderer which, out DetectorRenderer.Hit hit)
                : DetectorSceneInput.TryPick(eye, ray, out _, out which, out hit);
            return met && which == detector ? hit.Subsystem : -1;
        }

        // How many of the renderers that draw a part are switched off, and of how many.
        private static int SwitchedOff(DetectorRenderer detector, int part, out int all)
        {
            int off = 0;
            all = 0;
            GameObject own = detector.ObjectOf(part);
            if (own == null) return 0;
            foreach (MeshRenderer drawing in own.GetComponentsInChildren<MeshRenderer>(true))
            {
                all++;
                if (drawing.forceRenderingOff) off++;
            }
            return off;
        }

        [Test]
        public void WhatIsGeneratedUnderAHiddenObjectIsHiddenInTheSceneViewOnly()
        {
            GameObject owner = Made("visibility test owner", null), holder = Made("generated", owner.transform), mesh = Made("mesh", holder.transform, true);
            GameObject apart = Made("visibility test apart", null);
            Camera scene = Eye(CameraType.SceneView), game = Eye(CameraType.Game);

            Say(new[] { owner }, Nothing);
            Assert.That(SceneViewVisibility.Hidden(mesh), Is.True, "through what it hangs under, up to its owner");
            Assert.That(SceneViewVisibility.HiddenFrom(scene, mesh), Is.True);
            Assert.That(SceneViewVisibility.HiddenFrom(game, mesh), Is.False, "the Game view draws it");
            Assert.That(SceneViewVisibility.HiddenFrom(scene, apart), Is.False);
            Assert.That(SceneViewVisibility.PickableFrom(scene, mesh), Is.False, "hidden: not picked either");

            GameObject rebuilt = Made("rebuilt", holder.transform, true);
            Assert.That(SceneViewVisibility.HiddenFrom(scene, rebuilt), Is.True, "made after the eye was clicked, hidden with the rest");

            SceneViewVisibility.Applied = () => false;
            Assert.That(SceneViewVisibility.HiddenFrom(scene, mesh), Is.False, "the view's switch for the eye off: drawn");
            SceneViewVisibility.Applied = null;

            Say(Nothing, Nothing);
            Assert.That(SceneViewVisibility.HiddenFrom(scene, mesh), Is.False, "shown again");
            Assert.That(SceneViewVisibility.HiddenFrom(scene, rebuilt), Is.False);
        }

        [Test]
        public void TheHandTurnsPickingOffAndLeavesTheDrawing()
        {
            GameObject owner = Made("visibility test owner", null), mesh = Made("mesh", owner.transform, true);
            Camera scene = Eye(CameraType.SceneView), game = Eye(CameraType.Game);
            Say(Nothing, new[] { owner });
            Assert.That(SceneViewVisibility.PickingOff(mesh), Is.True);
            Assert.That(SceneViewVisibility.PickableFrom(scene, mesh), Is.False);
            Assert.That(SceneViewVisibility.PickableFrom(game, mesh), Is.True, "the hand says nothing outside the Scene view");
            Assert.That(SceneViewVisibility.HiddenFrom(scene, mesh), Is.False, "drawn all the same");
            Say(Nothing, Nothing);
            Assert.That(SceneViewVisibility.PickableFrom(scene, mesh), Is.True, "picking on again");
        }

        [Test]
        public void ASceneViewLeavesOutTheGeneratedRenderersOfWhatIsHidden()
        {
            GameObject owner = Made("visibility test owner", null), mesh = Made("mesh", owner.transform, true);
            GameObject apart = Made("visibility test apart", null), apartMesh = Made("mesh", apart.transform, true);
            MeshRenderer drawn = mesh.AddComponent<MeshRenderer>(), drawnApart = apartMesh.AddComponent<MeshRenderer>();
            Camera scene = Eye(CameraType.SceneView), game = Eye(CameraType.Game);

            Say(new[] { owner }, Nothing);
            Assert.That(SceneVisibilitySync.SwitchOffFor(scene), Is.GreaterThanOrEqualTo(1));
            Assert.That(drawn.forceRenderingOff, Is.True, "left out while the Scene view's camera renders");
            Assert.That(drawnApart.forceRenderingOff, Is.False);
            Assert.That(SceneVisibilitySync.HiddenRenderers, Does.Contain(drawn));
            SceneVisibilitySync.SwitchBackOn();
            Assert.That(drawn.forceRenderingOff, Is.False, "on again for every other camera");
            Assert.That(SceneVisibilitySync.SwitchOffFor(game), Is.Zero, "the Game view's camera draws it");

            drawn.forceRenderingOff = true; // off by its owner: left as it is
            SceneVisibilitySync.SwitchOffFor(scene);
            SceneVisibilitySync.SwitchBackOn();
            Assert.That(drawn.forceRenderingOff, Is.True);
            drawn.forceRenderingOff = false;

            Say(Nothing, Nothing);
            SceneVisibilitySync.SwitchOffFor(scene);
            Assert.That(drawn.forceRenderingOff, Is.False, "shown again: not left out");
        }

        [Test]
        public void TheRenderersToLeaveOutAreFoundAgainOnlyWhenSomethingChanged()
        {
            GameObject owner = Made("visibility test owner", null), mesh = Made("mesh", owner.transform, true);
            MeshRenderer drawn = mesh.AddComponent<MeshRenderer>();
            Camera scene = Eye(CameraType.SceneView);

            Say(new[] { owner }, Nothing);
            SceneVisibilitySync.SwitchOffFor(scene); // found afresh
            int walks = SceneVisibilitySync.Walks, times = SceneVisibilitySync.SwitchedOffTimes;
            Assert.That(SceneVisibilitySync.SwitchOffFor(scene, afresh: false), Is.GreaterThanOrEqualTo(1));
            Assert.That(SceneVisibilitySync.Walks, Is.EqualTo(walks), "nothing changed: the scenes are not walked again for the next frame");
            Assert.That(SceneVisibilitySync.SwitchedOffTimes, Is.EqualTo(times + 1));
            Assert.That(drawn.forceRenderingOff, Is.True);

            // made after the renderers were found, under what is hidden (a layer drawn when an event is shown): a count
            // changed, so they are found again before this very camera draws
            GameObject later = Made("made later", owner.transform, true);
            MeshRenderer drawnLater = later.AddComponent<MeshRenderer>();
            SceneVisibilitySync.SwitchOffFor(scene, afresh: false);
            Assert.That(SceneVisibilitySync.Walks, Is.EqualTo(walks + 1));
            Assert.That(drawnLater.forceRenderingOff, Is.True, "a renderer made later is left out at once");

            // made again one for one (a field drawn anew): the counts as they were, the one gone is seen
            Object.DestroyImmediate(later);
            GameObject again = Made("made later", owner.transform, true);
            MeshRenderer drawnAgain = again.AddComponent<MeshRenderer>();
            SceneVisibilitySync.SwitchOffFor(scene, afresh: false);
            Assert.That(SceneVisibilitySync.Walks, Is.EqualTo(walks + 2));
            Assert.That(drawnAgain.forceRenderingOff, Is.True, "its new one left out by the same camera, not only the next");
            SceneVisibilitySync.SwitchBackOn();
            Assert.That(drawnAgain.forceRenderingOff, Is.False);
        }

        [Test]
        public void ClicksPassThroughWhatIsHiddenOrUnpickableToWhatIsBehind()
        {
            DetectorRenderer detector = Detector(out int tracker, out int calo);
            GameObject host = detector.gameObject;
            Camera scene = Eye(CameraType.SceneView), game = Eye(CameraType.Game);

            Say(Nothing, Nothing);
            Assert.That(Met(scene, detector, false), Is.EqualTo(tracker), "the tracker in front");
            Assert.That(Met(scene, detector, true), Is.EqualTo(tracker));

            Say(new[] { detector.ObjectOf(tracker) }, Nothing);
            Assert.That(Met(scene, detector, false), Is.EqualTo(calo), "the tracker hidden: what is behind it");
            Assert.That(Met(scene, detector, true), Is.EqualTo(calo));
            Assert.That(Met(game, detector, false), Is.EqualTo(tracker), "the Game view's camera sees it");

            Say(Everything(host).ToArray(), Nothing);
            Assert.That(Met(scene, detector, false), Is.EqualTo(-1), "the whole detector hidden: nothing of it");
            Assert.That(Met(scene, detector, true), Is.EqualTo(-1));

            Say(Nothing, new[] { detector.ObjectOf(tracker) });
            Assert.That(Met(scene, detector, false), Is.EqualTo(tracker), "unpickable: still what the pointer is on for the zoom");
            Assert.That(Met(scene, detector, true), Is.EqualTo(calo), "but a click goes through it");
        }

        [Test]
        public void APartShownInsideAHiddenDetectorIsDrawnAndPickedAndEachPartStaysAsItWasThroughARebuild()
        {
            DetectorRenderer detector = Detector(out int tracker, out int calo);
            GameObject host = detector.gameObject;
            Camera scene = Eye(CameraType.SceneView);
            Say(Nothing, Nothing);

            // the Detector's eye clicked (hiding everything under it), then the tracker's opened again
            Say(Everything(host).ToArray(), Nothing);
            Assert.That(Met(scene, detector, true), Is.EqualTo(-1));
            Say(Without(Everything(host), detector.ObjectOf(tracker)), Nothing);
            Assert.That(SceneViewVisibility.HiddenFrom(scene, detector.ObjectOf(tracker)), Is.False, "the part shown is drawn");
            Assert.That(SceneViewVisibility.HiddenFrom(scene, detector.ObjectOf(calo)), Is.True);
            Assert.That(Met(scene, detector, true), Is.EqualTo(tracker), "and picked, inside the hidden detector");
            SceneVisibilitySync.SwitchOffFor(scene);
            Assert.That(SwitchedOff(detector, tracker, out int all), Is.Zero, "none of the tracker's renderers left out");
            Assert.That(all, Is.GreaterThan(0));
            Assert.That(SwitchedOff(detector, calo, out all), Is.EqualTo(all), "every one of the calorimeter's");
            SceneVisibilitySync.SwitchBackOn();

            // rebuilt (a level changed, a script saved): every object made again, which Unity shows; each part as its place was
            int walks = SceneVisibilitySync.Walks;
            detector.Rebuild();
            Assert.That(SceneViewVisibility.HiddenFrom(scene, detector.ObjectOf(calo)), Is.True, "the hidden part made again stays hidden");
            Assert.That(SceneViewVisibility.HiddenFrom(scene, detector.ObjectOf(tracker)), Is.False, "the part shown stays shown");
            SceneVisibilitySync.SwitchOffFor(scene, afresh: false);
            Assert.That(SceneVisibilitySync.Walks, Is.EqualTo(walks + 1), "the rebuild has the renderers found again");
            Assert.That(SwitchedOff(detector, calo, out all), Is.EqualTo(all), "the new ones of the hidden part left out");
            Assert.That(all, Is.GreaterThan(0));
            Assert.That(SwitchedOff(detector, tracker, out _), Is.Zero);
            SceneVisibilitySync.SwitchBackOn();

            // isolated (Shift+H on the calorimeter): everything hidden, then the calorimeter shown with what hangs under it
            Say(Without(Everything(host), detector.ObjectOf(calo)), Nothing, isolated: true);
            Assert.That(SceneViewVisibility.HiddenFrom(scene, detector.ObjectOf(calo)), Is.False, "the part isolated is drawn");
            Assert.That(SceneViewVisibility.HiddenFrom(scene, detector.ObjectOf(tracker)), Is.True);
            Assert.That(Met(scene, detector, true), Is.EqualTo(calo), "and picked, through the hidden tracker");

            // everything shown again
            Say(Nothing, Nothing);
            Assert.That(SceneViewVisibility.HiddenFrom(scene, detector.ObjectOf(calo)), Is.False);
            Assert.That(Met(scene, detector, true), Is.EqualTo(tracker), "the tracker in front again");

            // the hand: picking off for the Detector and everything under it, then on again for the tracker
            Say(Nothing, Everything(host).ToArray());
            Assert.That(Met(scene, detector, true), Is.EqualTo(-1));
            Say(Nothing, Without(Everything(host), detector.ObjectOf(tracker)));
            Assert.That(Met(scene, detector, true), Is.EqualTo(tracker), "the part made pickable again is picked inside the unpickable detector");
            Assert.That(SceneViewVisibility.PickableFrom(scene, detector.ObjectOf(calo)), Is.False);
        }
    }
}
