using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RootView.Rendering
{
    /// <summary>
    /// What the Hierarchy's eye and hand say of an object, for what RootView draws and picks for it in the Scene view.
    ///
    /// The eye hides an object in the Scene view, and only there (the Game view and Play mode see it as ever): nothing
    /// RootView draws for it is drawn there, its own drawing before a camera renders included. The hand turns its picking
    /// off: RootView's clicks pass through it to what is behind, as Unity's do. Unity keeps both for each object the
    /// Hierarchy lists, and a click sets them for the object and, unless Alt is held, for everything under it. RootView
    /// answers alike:
    /// - an object saved with the scene, as the Hierarchy says of it;
    /// - an object the Hierarchy does not list (what RootView generates to draw with, which Unity's eye passes over), as
    ///   what it hangs under;
    /// - an object RootView generates that the Hierarchy lists (a detector's parts, made again at every rebuild and
    ///   reload, which Unity then shows and lets be picked whatever was said of the ones before): as the Hierarchy says
    ///   of it once its eye has been set — hidden, or shown again with what it hangs under; until then as the object
    ///   that stood in its place was answered (<see cref="ByPlace{T}"/>), else as what it hangs under.
    /// So a part shown inside a hidden detector (an isolation) is drawn, a part hidden stays hidden through a rebuild, and
    /// a detector hidden whole stays hidden whole.
    ///
    /// Runtime code cannot ask the editor: the editor puts its tests here (<see cref="OwnHidden"/>,
    /// <see cref="OwnPickingOff"/>, <see cref="Applied"/>), says when the eye or the hand changes (<see cref="Take"/>,
    /// <see cref="Changed"/>), and keeps what is remembered through reloads (<see cref="Remembered"/>); in a player
    /// nothing is hidden. Answers are kept until then: asking is a look-up, not a walk up the hierarchy, and with nothing
    /// hidden anywhere it is not even that.
    /// </summary>
    public static class SceneViewVisibility
    {
        /// <summary>The editor's test of an object's own eye: hidden in the Scene view. Null (a player): nothing is.</summary>
        public static Func<GameObject, bool> OwnHidden;

        /// <summary>The editor's test of an object's own hand: picking off in the Scene view. Null: nothing has it off.</summary>
        public static Func<GameObject, bool> OwnPickingOff;

        /// <summary>
        /// Whether the Scene view being drawn, or handling the pointer, applies the eye at all (its own switch for it, on
        /// unless switched off: then it draws hidden objects too). Null: it does.
        /// </summary>
        public static Func<bool> Applied;

        private static bool anyHidden, anyPickingOff;
        private static readonly ByPlace<GameObject> eye = new ByPlace<GameObject>(), hand = new ByPlace<GameObject>();
        private static readonly Followed<GameObject> hidden = new Followed<GameObject>(o => Says(o, OwnHidden, eye), Above);
        private static readonly Followed<GameObject> pickingOff = new Followed<GameObject>(o => Says(o, OwnPickingOff, hand), Above);

        /// <summary>True while anything at all is hidden in the scenes: until then nothing else is asked.</summary>
        public static bool AnyHidden => anyHidden;

        /// <summary>True while anything at all has its picking off.</summary>
        public static bool AnyPickingOff => anyPickingOff;

        /// <summary>
        /// The eye or the hand changed somewhere, or the hierarchy did: every answer kept is forgotten. Whether the
        /// Hierarchy hides anything at all, and whether it turns any picking off, let the common case (nothing) answer at
        /// once.
        /// </summary>
        public static void Changed(bool anythingHidden, bool anythingPickingOff)
        {
            anyHidden = anythingHidden || eye.AnyYes;
            anyPickingOff = anythingPickingOff || hand.AnyYes;
            hidden.Forget();
            pickingOff.Forget();
        }

        /// <summary>True if the eye hides an object in the Scene view: as the Hierarchy says, or as what it hangs under (see the class).</summary>
        public static bool Hidden(GameObject target) => anyHidden && target != null && hidden.Of(target);

        /// <summary>True if the hand turns an object's picking off: as the Hierarchy says, or as what it hangs under (see the class).</summary>
        public static bool PickingOff(GameObject target) => anyPickingOff && target != null && pickingOff.Of(target);

        private static bool AppliedNow => Applied == null || Applied();

        /// <summary>
        /// True if a camera is to draw nothing of an object: a Scene view's camera, while the eye hides the object there.
        /// Any other camera (the Game view's, a player's, a capture's, a preview's) draws it.
        /// </summary>
        public static bool HiddenFrom(Camera camera, GameObject target) =>
            anyHidden && camera != null && camera.cameraType == CameraType.SceneView && target != null && AppliedNow && hidden.Of(target);

        /// <summary>
        /// True if a click in what a camera shows may pick an object: in a Scene view, one the eye shows there and whose
        /// picking the hand leaves on; in any other view (where the eye and the hand say nothing), anything.
        /// </summary>
        public static bool PickableFrom(Camera camera, GameObject target) =>
            !(camera != null && camera.cameraType == CameraType.SceneView && (HiddenFrom(camera, target) || PickingOff(target)));

        // ---- the objects generated and listed ----------------------------------------------------------------------

        private static readonly Dictionary<GameObject, bool> eyeNow = new Dictionary<GameObject, bool>(), handNow = new Dictionary<GameObject, bool>();
        private static Dictionary<GameObject, bool> eyeSeen = new Dictionary<GameObject, bool>(), handSeen = new Dictionary<GameObject, bool>();
        private static Dictionary<GameObject, bool> eyeSeenNow = new Dictionary<GameObject, bool>(), handSeenNow = new Dictionary<GameObject, bool>();

        /// <summary>
        /// The eye or the hand changed (a click, an isolation, an undo), or the objects were made again (a rebuild): what
        /// the Hierarchy says now of each object RootView generated that it lists — <paramref name="listed"/>, everything
        /// above an object coming before it — taken for that object's place. Taken at its word when the Hierarchy is sure
        /// of it: hidden (a new object never is), shown again with what it hangs under (something above it that was
        /// hidden at the last take is not now: a show reaches everything under it; or <paramref name="isolated"/>, an
        /// isolation just begun, which sets every object's eye), or so taken before. Otherwise its place answers as it
        /// did. <paramref name="whole"/>: these are all of them, and a place none of them stands in is forgotten. Every
        /// answer kept is forgotten.
        /// </summary>
        public static void Take(IReadOnlyList<GameObject> listed, bool isolated, bool whole)
        {
            eye.Begin(whole);
            hand.Begin(whole);
            eyeNow.Clear();
            handNow.Clear();
            eyeSeenNow.Clear();
            handSeenNow.Clear();
            if (listed != null)
                foreach (GameObject target in listed)
                {
                    if (target == null || !GeneratedAndListed(target) || target.transform.parent == null) continue;
                    string place = PlaceOf(target);
                    GameObject parent = target.transform.parent.gameObject;
                    bool ownHidden = Own(target, OwnHidden, eyeSeenNow), ownPickingOff = Own(target, OwnPickingOff, handSeenNow);
                    bool shownAgain = isolated | Again(parent, OwnHidden, eyeSeen, eyeSeenNow), pickableAgain = Again(parent, OwnPickingOff, handSeen, handSeenNow);
                    eyeNow[target] = eye.Take(target, place, ownHidden, Now(parent, eyeNow, OwnHidden, eye), shownAgain);
                    handNow[target] = hand.Take(target, place, ownPickingOff, Now(parent, handNow, OwnPickingOff, hand), pickableAgain);
                }
            eye.End();
            hand.End();
            eyeSeen = Seen(eyeSeen, eyeSeenNow, whole, out eyeSeenNow);
            handSeen = Seen(handSeen, handSeenNow, whole, out handSeenNow);
            eyeNow.Clear();
            handNow.Clear();
            anyHidden |= eye.AnyYes;
            anyPickingOff |= hand.AnyYes;
            hidden.Forget();
            pickingOff.Forget();
        }

        /// <summary>
        /// What is remembered of the places of the objects generated and listed (see <see cref="ByPlace{T}"/>), as text:
        /// for the editor to keep through a reload, which makes every one of them again.
        /// </summary>
        public static string Remembered => "eye\n" + eye.Text + "hand\n" + hand.Text;

        /// <summary>What was remembered (<see cref="Remembered"/>) taken back, for the objects made after a reload.</summary>
        public static void Remember(string text)
        {
            string eyeText = "", handText = "";
            if (!string.IsNullOrEmpty(text) && text.StartsWith("eye\n", StringComparison.Ordinal))
            {
                int split = text.IndexOf("\nhand\n", StringComparison.Ordinal);
                if (split >= 0)
                {
                    eyeText = text.Substring(4, split + 1 - 4);
                    handText = text.Substring(split + 6);
                }
            }
            else if (!string.IsNullOrEmpty(text) && text.StartsWith("hand\n", StringComparison.Ordinal)) handText = text.Substring(5);
            eye.Load(eyeText);
            hand.Load(handText);
            anyHidden |= eye.AnyYes;
            anyPickingOff |= hand.AnyYes;
            hidden.Forget();
            pickingOff.Forget();
        }

        // What an object says for itself, of the eye or the hand; null if it answers as what it hangs under.
        private static bool? Says(GameObject target, Func<GameObject, bool> own, ByPlace<GameObject> remembered)
        {
            HideFlags flags = target.hideFlags;
            if ((flags & HideFlags.HideInHierarchy) != 0) return null; // not listed: the eye passes it over
            if ((flags & HideFlags.DontSaveInEditor) == 0 || target.transform.parent == null) return own != null && own(target); // saved, or with nothing above
            return remembered.Of(target, PlaceOf(target), o => own != null && own(o));
        }

        // What an object hangs under, if anything.
        private static GameObject Above(GameObject child)
        {
            Transform parent = child.transform.parent;
            return parent != null ? parent.gameObject : null;
        }

        private static bool GeneratedAndListed(GameObject target) =>
            (target.hideFlags & HideFlags.DontSaveInEditor) != 0 && (target.hideFlags & HideFlags.HideInHierarchy) == 0;

        // What the Hierarchy says of an object's own eye (or hand) now, noted for the next take.
        private static bool Own(GameObject target, Func<GameObject, bool> own, Dictionary<GameObject, bool> seenNow)
        {
            bool now = own != null && own(target);
            seenNow[target] = now;
            return now;
        }

        // Whether something above an object, up to the first saved with the scene, was hidden at the last take and is
        // not now: shown again, and everything under it with it.
        private static bool Again(GameObject from, Func<GameObject, bool> own, Dictionary<GameObject, bool> seen, Dictionary<GameObject, bool> seenNow)
        {
            bool again = false;
            for (GameObject at = from; at != null; at = Above(at))
            {
                if ((at.hideFlags & HideFlags.HideInHierarchy) == 0)
                {
                    bool now = seenNow.TryGetValue(at, out bool noted) ? noted : Own(at, own, seenNow);
                    if (!now && seen.TryGetValue(at, out bool was) && was) again = true;
                }
                if ((at.hideFlags & HideFlags.DontSaveInEditor) == 0) break; // the owner: the click went no higher for this
            }
            return again;
        }

        // What an object answers as of this take: taken already, or as it says for itself, or as what it hangs under.
        private static bool Now(GameObject at, Dictionary<GameObject, bool> taken, Func<GameObject, bool> own, ByPlace<GameObject> remembered)
        {
            for (int guard = 0; at != null && guard < 64; guard++, at = Above(at))
            {
                if (taken.TryGetValue(at, out bool answer)) return answer;
                bool? says = Says(at, own, remembered);
                if (says.HasValue) return says.Value;
            }
            return false;
        }

        // The own eyes (or hands) noted at this take kept for the next: alone if every object was taken, else over the rest.
        private static Dictionary<GameObject, bool> Seen(Dictionary<GameObject, bool> before, Dictionary<GameObject, bool> now, bool whole, out Dictionary<GameObject, bool> spare)
        {
            if (!whole)
                foreach (KeyValuePair<GameObject, bool> kept in before)
                    if (kept.Key != null && !now.ContainsKey(kept.Key)) now[kept.Key] = kept.Value;
            before.Clear();
            spare = before;
            return now;
        }

        private static readonly List<string> names = new List<string>();
        private static readonly StringBuilder placeText = new StringBuilder();

        // Where an object stands: its scene, and the names on the way down to it from the top of that scene. The same for
        // the object made next in its place, and after the scene is loaded again (entering or leaving Play mode), when
        // every object of it is a new one. (Two objects of the same names side by side share their places.)
        private static string PlaceOf(GameObject target)
        {
            names.Clear();
            for (Transform at = target.transform; at != null && names.Count < 64; at = at.parent) names.Add(at.name);
            Scene scene = target.scene;
            placeText.Clear();
            placeText.Append(string.IsNullOrEmpty(scene.path) ? scene.name : scene.path);
            for (int i = names.Count - 1; i >= 0; i--) placeText.Append('/').Append(names[i]);
            names.Clear();
            return placeText.ToString();
        }
    }

    /// <summary>
    /// A yes or no for things that may follow one another up a chain: a thing that says it for itself is taken at its
    /// word; one that does not (null) answers as the thing above it, and one with nothing above that says it, no. Kept
    /// once asked, until <see cref="Forget"/>: asking again is a look-up. (How <see cref="SceneViewVisibility"/> keeps
    /// the eye and the hand of objects and of what they generated.)
    /// </summary>
    public sealed class Followed<T> where T : class
    {
        private const int Deepest = 64; // no chain is so long: a guard, not a limit
        private readonly Func<T, bool?> says;
        private readonly Func<T, T> above;
        private readonly Dictionary<T, bool> known = new Dictionary<T, bool>();
        private readonly List<T> chain = new List<T>();

        /// <param name="says">What a thing says for itself; null if it answers as what is above it.</param>
        /// <param name="above">What a thing follows; null for nothing.</param>
        public Followed(Func<T, bool?> says, Func<T, T> above)
        {
            this.says = says ?? throw new ArgumentNullException(nameof(says));
            this.above = above ?? (_ => null);
        }

        /// <summary>How many times a thing has been looked at itself rather than looked up: for checking that answers are kept.</summary>
        public int LookedAt { get; private set; }

        /// <summary>How many answers are kept.</summary>
        public int Known => known.Count;

        /// <summary>Whether it is so of a thing: as it says for itself, else as the first thing above it that says.</summary>
        public bool Of(T thing)
        {
            if (thing == null) return false;
            if (known.TryGetValue(thing, out bool answer)) return answer;
            // up the chain to something already known, something that says for itself, or the top; all of the way up
            // holds the answer
            answer = false;
            chain.Clear();
            for (T at = thing; at != null && chain.Count < Deepest; at = above(at))
            {
                if (known.TryGetValue(at, out bool kept))
                {
                    answer = kept;
                    break;
                }
                LookedAt++;
                chain.Add(at);
                bool? own = says(at);
                if (own.HasValue)
                {
                    answer = own.Value;
                    break;
                }
            }
            foreach (T each in chain) known[each] = answer;
            chain.Clear();
            return answer;
        }

        /// <summary>Every answer forgotten: the next question looks again.</summary>
        public void Forget() => known.Clear();
    }

    /// <summary>
    /// A yes or no for things made again and again in the same places — a detector's parts, made anew at every rebuild
    /// and reload — kept by place: the thing made next in a place answers as the last one there did, until it is sure of
    /// its own; and once sure (taken at its word), it says for itself from then on. Plain bookkeeping, tested outside
    /// Unity: how <see cref="SceneViewVisibility"/> keeps the eye and the hand of what the Hierarchy lists but cannot
    /// keep itself (to Unity a new object is shown and pickable, whatever was said of the one it replaced).
    /// </summary>
    public sealed class ByPlace<T> where T : class
    {
        private sealed class Entry
        {
            public T Holder;   // what stood in the place when it was taken (none: taken back after a reload)
            public bool Sure;  // taken at its word: it says for itself while it stands there
            public bool Answer;
        }

        private Dictionary<string, Entry> entries = new Dictionary<string, Entry>(), taking;
        private bool whole, anyYes;

        /// <summary>
        /// What a thing in a place says: its own word (<paramref name="own"/>, asked only then) if it was taken at it;
        /// else what its place answered; null if the place answered nothing (the thing answers as what is above it).
        /// </summary>
        public bool? Of(T thing, string place, Func<T, bool> own)
        {
            if (place == null || !entries.TryGetValue(place, out Entry entry)) return null;
            return entry.Sure && ReferenceEquals(entry.Holder, thing) ? own(thing) : entry.Answer;
        }

        /// <summary>A take begins (see <see cref="Take"/>). <paramref name="all"/>: every thing will be taken, and a place none stands in is forgotten.</summary>
        public void Begin(bool all)
        {
            taking = new Dictionary<string, Entry>();
            whole = all;
        }

        /// <summary>
        /// A thing taken for its place, and its answer. Its own word (<paramref name="own"/>) is taken when it is sure: yes
        /// (a new thing is never yes before something said so), <paramref name="setAgain"/> (said again just now for
        /// everything under something above it), or taken at its word before, in the same place. Otherwise the place
        /// answers as it did, or, never having answered, as what is above the thing (<paramref name="above"/>).
        /// </summary>
        public bool Take(T thing, string place, bool own, bool above, bool setAgain)
        {
            if (taking == null) Begin(false);
            entries.TryGetValue(place, out Entry was);
            bool sure = own || setAgain || (was != null && was.Sure && ReferenceEquals(was.Holder, thing));
            bool answer = sure ? own : was != null ? was.Answer : above;
            taking[place] = new Entry { Holder = thing, Sure = sure, Answer = answer };
            return answer;
        }

        /// <summary>The take ends: what was taken is kept, and, unless every thing was taken, what was kept for the other places too.</summary>
        public void End()
        {
            if (taking == null) return;
            if (!whole)
                foreach (KeyValuePair<string, Entry> kept in entries)
                    if (!taking.ContainsKey(kept.Key)) taking[kept.Key] = kept.Value;
            entries = taking;
            taking = null;
            Count();
        }

        /// <summary>True if any place answers yes.</summary>
        public bool AnyYes => anyYes;

        /// <summary>How many places are kept.</summary>
        public int Places => entries.Count;

        /// <summary>What each place answers, as text, one place a line: to be kept through a reload (the things are not kept, only the answers).</summary>
        public string Text
        {
            get
            {
                var text = new StringBuilder();
                foreach (KeyValuePair<string, Entry> kept in entries)
                    if (kept.Key.IndexOf('\n') < 0) text.Append(kept.Value.Answer ? '1' : '0').Append(' ').Append(kept.Key).Append('\n');
                return text.ToString();
            }
        }

        /// <summary>The answers of <see cref="Text"/> taken back, in place of what was kept: for things not met yet.</summary>
        public void Load(string text)
        {
            entries = new Dictionary<string, Entry>();
            taking = null;
            if (!string.IsNullOrEmpty(text))
                foreach (string line in text.Split('\n'))
                    if (line.Length > 2 && (line[0] == '0' || line[0] == '1') && line[1] == ' ')
                        entries[line.Substring(2)] = new Entry { Answer = line[0] == '1' };
            Count();
        }

        private void Count()
        {
            anyYes = false;
            foreach (Entry entry in entries.Values)
                if (entry.Answer)
                {
                    anyYes = true;
                    return;
                }
        }
    }
}
