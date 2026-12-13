using System.Collections.Generic;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The Scene view's camera held to orbiting the detector while something of the detector or its
    /// event is selected.
    ///
    /// The orbit belongs to the selection: with a part of the detector selected the view goes round
    /// that part, with one of its solids picked out or a piece under it selected round that solid or
    /// that piece — a double click on a part also flies the
    /// view to it; with the Detector itself selected it goes round the interaction point; with a
    /// calorimeter tower piece or a jet cone of the event picked in the Scene view, round that piece's
    /// middle or half way along that cone (<see cref="Centres"/>). With nothing of the detector or its
    /// event selected the camera is Unity's own. The lock (<see cref="Locked"/>, on unless switched off)
    /// says whether selecting orbits at all.
    ///
    /// While it orbits, the camera is the reverse of Unity's: a drag turns the view round the
    /// detector — the left button with any tool, unless the drag begins on a handle (a selected
    /// part's move, turn or scale gizmo, the section's ring), and the right button — and Alt
    /// (Option) with the left button slides it. With a tool other than the hand, a left drag turns
    /// the view once it has gone a few points, so that a click still selects. (Unity's own camera slides on a plain drag and turns
    /// on an Alt drag.) <see cref="CentreOnInteractionPoint"/> brings the view back round the point
    /// it orbits. What it goes round is <see cref="Centre"/>: the tower piece or jet cone picked,
    /// else the part picked out, else the interaction point of the event shown — where its
    /// primaries leave from — or, with no event, the detector's origin. With one of X, Y, Z chosen it turns
    /// about that axis of the detector and no other — about the beam, say — the axis being the
    /// line through that point; with none chosen it orbits freely about the point itself. Panning
    /// (middle button) and zooming are as ever: the view may look anywhere, and still goes round
    /// the same point.
    ///
    /// The choice is the user's and is kept with the editor's preferences.
    /// </summary>
    [InitializeOnLoad]
    public static class OrbitCamera
    {
        // A key of its own: the old "RootView.Orbit.Locked" meant orbiting with nothing selected, and was left off.
        private const string LockedKey = "RootView.Orbit.OnSelection", AxisKey = "RootView.Orbit.Axis";
        private const float DegreesPerPixel = 0.25f;
        private static readonly int ControlHash = "RootView.OrbitCamera".GetHashCode();

        static OrbitCamera()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return; // an asset import worker: nothing of RootView runs there (see ToolchainSettings.Save)
            // Before the Scene view's own handling of the mouse: this is what that event is for.
            SceneView.beforeSceneGui -= OnGui;
            SceneView.beforeSceneGui += OnGui;
            SceneView.duringSceneGui -= Notice;
            SceneView.duringSceneGui += Notice;
        }

        // Handles of RootView's own drawn this frame (the section's ring): where, and how big, in the world.
        internal static readonly List<KeyValuePair<Vector3, float>> OwnHandles = new List<KeyValuePair<Vector3, float>>();

        // Whether the pointer was on a handle when the view was last laid out — just before a press.
        // Judged in the Scene view's own pass, where handles' places on screen are known; the press
        // itself is taken before that pass.
        private static bool onHandle;

        /// <summary>True if the pointer was on a handle at the last layout: a drag begun there is the handle's.</summary>
        public static bool OnHandle => onHandle;

        private static void Notice(SceneView sceneView)
        {
            if (UnityEngine.Event.current.type != EventType.Layout) return;
            SectionFollowsPicked(); // whether or not the orbit is on: what is picked is what is looked at
            NoHandleOnTheWhole();
            onHandle = NearAHandle(sceneView, UnityEngine.Event.current.mousePosition);
        }

        // Unity's tool hidden while the whole detector is selected and orbited. Its move gizmo sits on
        // the Detector's origin, which is the interaction point: in the middle of the view once it is
        // centred, so a drag there took the handle and moved the detector (0.68 m, measured) instead
        // of turning the view. A part keeps its gizmo: it is moved on purpose.
        private const string HidToolsKey = "RootView.Orbit.HidTools";

        private static void NoHandleOnTheWhole()
        {
            bool hide = Orbiting && IsWholeDetector(Selection.activeGameObject);
            bool hid = SessionState.GetBool(HidToolsKey, false); // kept over a script reload, so the tool is given back
            if (hide && !Tools.hidden)
            {
                Tools.hidden = true;
                SessionState.SetBool(HidToolsKey, true);
            }
            else if (!hide && hid)
            {
                Tools.hidden = false;
                SessionState.SetBool(HidToolsKey, false);
            }
        }

        /// <summary>True for the Detector's own object and the "Detector (generated)" that holds its parts: the whole, not a part.</summary>
        public static bool IsWholeDetector(GameObject candidate)
        {
            if (candidate == null) return false;
            foreach (DetectorRenderer renderer in DetectorRenderer.All)
                if (renderer != null && (candidate == renderer.gameObject || (renderer.IsGenerated(candidate) && PartOf(renderer, candidate) < 0))) return true;
            return false;
        }

        private static bool NearAHandle(SceneView sceneView, Vector2 mouse)
        {
            Vector3 right = sceneView.camera.transform.right;
            float Reach(Vector3 at, float size) => (HandleUtility.WorldToGUIPoint(at + right * size) - HandleUtility.WorldToGUIPoint(at)).magnitude;
            foreach (KeyValuePair<Vector3, float> handle in OwnHandles)
                if ((mouse - HandleUtility.WorldToGUIPoint(handle.Key)).magnitude <= Mathf.Max(10f, 1.5f * Reach(handle.Key, handle.Value))) return true;
            // Unity's gizmo on what is selected, for the tools that draw one: within its reach of its centre.
            UnityEditor.Tool tool = Tools.current;
            if (Selection.activeTransform == null || Tools.hidden || tool == UnityEditor.Tool.View || tool == UnityEditor.Tool.None) return false;
            Vector3 centre = Tools.handlePosition;
            return (mouse - HandleUtility.WorldToGUIPoint(centre)).magnitude <= 1.25f * Reach(centre, HandleUtility.GetHandleSize(centre));
        }

        // A left press with a tool other than the hand, not on a handle: a drag from it turns the view.
        private static bool pending;
        private static Vector2 pressedAt;
        private const float DragSlop = 8f; // a hand wobbles a few points during a click: measured, a 6 pt wobble was taken for an orbit and picked nothing

        /// <summary>Whether selecting the detector, a part of it, or a tower piece or a jet cone of its event holds the Scene view's camera to orbiting it.</summary>
        public static bool Locked
        {
            get => EditorPrefs.GetBool(LockedKey, true);
            set => EditorPrefs.SetBool(LockedKey, value);
        }

        /// <summary>True while the camera orbits: the lock is on and the detector, a part of it, or a tower piece or a jet cone of its event is selected.</summary>
        public static bool Orbiting => Locked && DetectorSelected;

        /// <summary>
        /// True if what is selected is of the detector: the Detector itself, one of its parts or a solid picked out; or of
        /// the event drawn on it: a calorimeter tower piece or a jet cone picked in the Scene view.
        /// </summary>
        public static bool DetectorSelected
        {
            get
            {
                if (Selection.activeObject is DetectorPartPanel) return true;
                if (OfDetector(Selection.activeGameObject)) return true;
                if (EventPickCentre(out _, out _)) return true;
                return PickedCentre(out _, out _);
            }
        }

        /// <summary>
        /// The part an object of the Hierarchy belongs to: the part's own object, or anything under it
        /// (its meshes); -1 for anything else. So that a part chosen at any depth is the part.
        /// </summary>
        public static int PartOf(DetectorRenderer renderer, GameObject candidate)
        {
            if (renderer == null || candidate == null || !renderer.IsGenerated(candidate)) return -1;
            for (Transform up = candidate.transform; up != null; up = up.parent)
            {
                int part = renderer.SubsystemOf(up.gameObject);
                if (part >= 0) return part;
            }
            return -1;
        }

        /// <summary>True for the Detector's own object and what it draws with (its parts); false for anything else, the figure beside it included.</summary>
        public static bool OfDetector(GameObject candidate)
        {
            if (candidate == null) return false;
            foreach (DetectorRenderer renderer in DetectorRenderer.All)
                if (renderer != null && (candidate == renderer.gameObject || renderer.IsGenerated(candidate))) return true;
            return false;
        }

        /// <summary>The axis of the detector's frame the orbit is about: 0 x, 1 y, 2 z; -1 for none (a free orbit).</summary>
        public static int Axis
        {
            get => EditorPrefs.GetInt(AxisKey, -1);
            set => EditorPrefs.SetInt(AxisKey, Mathf.Clamp(value, -1, 2));
        }

        /// <summary>How many drags have been turned into orbits: for checking over MCP.</summary>
        public static int DragsTaken { get; private set; }

        private static DetectorView Detector
        {
            get
            {
                foreach (DetectorRenderer renderer in DetectorRenderer.All)
                    if (renderer != null && renderer.LastReport != null && renderer.LastReport.Loaded) return renderer.GetComponent<DetectorView>();
                return null;
            }
        }

        private static bool panning;
        private static int heldControl; // the control a drag was taken with, so that its release is seen to the end

        private static void OnGui(SceneView sceneView)
        {
            // a drag already taken is finished, even if the selection went meanwhile: its release frees the mouse
            bool holding = GUIUtility.hotControl != 0 && GUIUtility.hotControl == heldControl;
            if (!holding && (!Orbiting || sceneView.in2DMode))
            {
                pending = false;
                return;
            }
            UnityEngine.Event e = UnityEngine.Event.current;
            int id = GUIUtility.GetControlID(ControlHash, FocusType.Passive);
            // A drag from a press left to another tool: taken from whatever had the press (the
            // selection rectangle, a pick waiting for its release) once it has gone a few points.
            // Looked at before the switch, which hides mouse events from all but the control holding them.
            if (pending && e.type == EventType.MouseDrag && (e.mousePosition - pressedAt).magnitude > DragSlop)
            {
                pending = false;
                panning = false;
                GUIUtility.hotControl = heldControl = id;
                EditorGUIUtility.SetWantsMouseJumping(1);
                Turn(sceneView, e.mousePosition - pressedAt);
                DragsTaken++;
                e.Use();
                return;
            }
            if (e.type == EventType.MouseUp) pending = false;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    // Orbit: the right button, or the left with the hand tool. Slide: Alt + left, Unity's own orbit.
                    pending = false;
                    bool slide = e.button == 0 && e.alt;
                    bool orbit = e.button == 1 || (e.button == 0 && !e.alt && Tools.current == UnityEditor.Tool.View);
                    if ((slide || orbit) && !(e.button == 0 && onHandle))
                    {
                        // a press this takes that never becomes a drag is a click: handed on at its release
                        tookAt = e.mousePosition;
                        tookClicks = e.clickCount;
                        tookButton = e.button;
                        tookMoved = 0f;
                        panning = slide;
                        GUIUtility.hotControl = heldControl = id;
                        EditorGUIUtility.SetWantsMouseJumping(1);
                        e.Use();
                    }
                    else if (e.button == 0 && !e.alt && !onHandle)
                    {
                        // Another tool: the press is left to it (a click selects); a drag from here turns the view.
                        pending = true;
                        pressedAt = e.mousePosition;
                    }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != id) break;
                    tookMoved = Mathf.Max(tookMoved, (e.mousePosition - tookAt).magnitude);
                    if (panning) Pan(sceneView, e.delta);
                    else Turn(sceneView, e.delta);
                    DragsTaken++;
                    e.Use();
                    break;
                case EventType.MouseUp:
                    pending = false;
                    if (GUIUtility.hotControl != id) break;
                    GUIUtility.hotControl = 0;
                    EditorGUIUtility.SetWantsMouseJumping(0);
                    // The left button pressed and released in one place: a click, which this took for an
                    // orbit that never came. It is the detector's to answer — on a part it picks that
                    // part, on nothing it lets go of what is picked (with the hand tool nothing else
                    // would: the click never reached anyone).
                    if (tookButton == 0 && !panning && tookMoved <= DragSlop && (e.mousePosition - tookAt).magnitude <= DragSlop)
                        DetectorLabels.ClickAt(sceneView, e.mousePosition, tookClicks >= 2);
                    e.Use();
                    break;
            }
        }

        private static Vector2 tookAt;
        private static int tookClicks, tookButton;
        private static float tookMoved;

        /// <summary>True if what the orbit goes round is an event's interaction point, not the detector's origin.</summary>
        public static bool AboutAnEvent => Detector != null && InteractionPoint.TryFind(EventQueue.Current, out _);

        /// <summary>
        /// What the orbit goes round, in the scene: the tower piece or the jet cone picked in the Scene
        /// view, if one is (<see cref="EventPickCentre"/>); else the part of the detector that is picked
        /// out, if one is — a detector forty metres down the beamline is not looked at by turning about the
        /// interaction point, which swings it out of sight — else the interaction point of the event
        /// shown, or the detector's origin if no event is; the scene's origin if there is no detector
        /// (in that order: <see cref="Centres.Choose"/>).
        /// </summary>
        public static Vector3 Centre => Chosen(out _);

        // What the orbit goes round and its name, the first there is in the order of Centres.Choose. (Asked at every drag
        // and repaint while orbiting: the candidates made once.)
        private static readonly Centres.Candidate eventPick = EventPickCentre, partPick = PickedCentre, interactionPoint = AtInteractionPoint;

        private static Vector3 Chosen(out string name)
        {
            DetectorView detector = Detector;
            return detector == null
                ? Centres.Choose(eventPick, null, null, Vector3.zero, out name)
                : Centres.Choose(eventPick, partPick, interactionPoint, detector.transform.position, out name);
        }

        // The interaction point of the event shown, in the scene; false with no event shown, or none found in it.
        private static bool AtInteractionPoint(out Vector3 centre, out string name)
        {
            centre = Vector3.zero;
            name = "the interaction point";
            DetectorView detector = Detector;
            if (detector == null || !InteractionPoint.TryFind(EventQueue.Current, out Vec3 point)) return false;
            centre = detector.DetectorToWorld(point);
            return true;
        }

        /// <summary>The middle of what is picked out — one solid, a volume within a part, or a whole part — and the part's name; false if nothing is.</summary>
        public static bool PickedCentre(out Vector3 centre, out string name)
        {
            centre = Vector3.zero;
            name = null;
            DetectorView detector = Detector;
            DetectorRenderer renderer = detector != null ? detector.GetComponent<DetectorRenderer>() : null;
            if (renderer == null) return false;
            // The selection says which part: the part selected in the Hierarchy (its own object or
            // anything under it), else the part picked out in the Scene view. A solid picked out
            // within that part narrows it to the solid; a highlight left from before does not count.
            int selected = PartOf(renderer, Selection.activeGameObject);
            int highlightedPart = renderer.HighlightedSolid >= 0 && renderer.HighlightedSolid < renderer.SolidCount ? renderer.SolidAt(renderer.HighlightedSolid).Subsystem
                                : renderer.Highlighted >= 0 ? renderer.Highlighted : renderer.SubsystemOfPlace(renderer.HighlightedPlace);
            int whole = selected >= 0 ? selected : highlightedPart;
            if (whole < 0 || whole >= renderer.Subsystems.Count || renderer.Subsystems[whole].Hidden) return false;
            name = renderer.Subsystems[whole].Name;
            // A piece of the part selected below its own object (in the Hierarchy, or clicked in the Scene view, which
            // selects one level down at each click): the middle of what it draws, where its gizmo stands. The whole
            // part's middle was gone round instead, metres off along a long magnet.
            GameObject chosen = Selection.activeGameObject;
            if (selected >= 0 && renderer.SubsystemOf(chosen) < 0 && PieceCentre(chosen, out centre)) return true;
            if (renderer.HighlightedSolid >= 0 && renderer.HighlightedSolid < renderer.SolidCount && renderer.SolidAt(renderer.HighlightedSolid).Subsystem == whole)
            {
                centre = renderer.WorldBoundsOfSolid(renderer.HighlightedSolid).center;
                return true;
            }
            // a volume picked within the part (a level between the part and its solids): its middle
            int level = renderer.HighlightedPlace;
            if (level >= 0 && level != renderer.Subsystems[whole].Place && renderer.SubsystemOfPlace(level) == whole)
            {
                centre = renderer.WorldBoundsOfPlace(level).center;
                return true;
            }
            Bounds bounds = renderer.WorldBoundsOf(whole);
            if (bounds.size.sqrMagnitude <= 0f) return false; // nothing of it is drawn
            centre = bounds.center;
            return true;
        }

        /// <summary>
        /// The middle of what an object and those under it draw (renderers on and shown); false if it draws nothing.
        /// </summary>
        public static bool PieceCentre(GameObject piece, out Vector3 centre)
        {
            centre = Vector3.zero;
            if (piece == null) return false;
            bool any = false;
            Bounds box = default;
            foreach (Renderer drawn in piece.GetComponentsInChildren<Renderer>())
            {
                if (!drawn.enabled || drawn.forceRenderingOff || !drawn.gameObject.activeInHierarchy) continue;
                if (!any) box = drawn.bounds; else box.Encapsulate(drawn.bounds);
                any = true;
            }
            if (!any || box.size.sqrMagnitude <= 0f) return false;
            centre = box.center;
            return true;
        }

        /// <summary>
        /// The section's wedge is cut about the part picked out too: its axis passes through that
        /// part's middle (the whole part's, also when one of its solids is picked — the wedge does
        /// not jump from solid to solid), and through the detector's origin when nothing is picked.
        /// </summary>
        public static void SectionFollowsPicked()
        {
            DetectorView detector = Detector;
            if (detector == null) return;
            DetectorRenderer renderer = detector.GetComponent<DetectorRenderer>();
            int part = renderer == null ? -1
                : renderer.HighlightedSolid >= 0 && renderer.HighlightedSolid < renderer.SolidCount ? renderer.SolidAt(renderer.HighlightedSolid).Subsystem
                : renderer.Highlighted >= 0 ? renderer.Highlighted
                : renderer.SubsystemOfPlace(renderer.HighlightedPlace); // a volume within a part: the part's
            Vec3 origin = default;
            if (part >= 0 && part < renderer.Subsystems.Count && !renderer.Subsystems[part].Hidden)
            {
                Bounds bounds = renderer.WorldBoundsOf(part);
                if (bounds.size.sqrMagnitude > 0f)
                {
                    Vector3 p = detector.WorldToDetector.MultiplyPoint3x4(bounds.center);
                    origin = new Vec3(p.x, p.y, p.z);
                }
            }
            Vec3 was = detector.SectionOrigin;
            if (was.X == origin.X && was.Y == origin.Y && was.Z == origin.Z) return;
            detector.SectionOrigin = origin;
            SceneView.RepaintAll();
        }

        /// <summary>What the orbit goes round, in words: "the tower piece", "the jet cone", a part's name, "the interaction point"…</summary>
        public static string CentreName
        {
            get
            {
                Chosen(out string name);
                return name;
            }
        }

        // The tower piece or cone picked, as last seen here, and the event it was picked in: one picked in an event that
        // is no longer shown is not gone round (OutreachPick no longer outlines it either).
        private static readonly Centres.Seen pickSeen = new Centres.Seen();

        /// <summary>
        /// Where the calorimeter tower piece or the jet cone picked in the Scene view (<see cref="OutreachPick"/>) is gone
        /// round, in the scene, and what it is in words; false if none is picked, the outreach look is off, or the event it
        /// was picked in is no longer shown. A piece is gone round its middle, a cone the point half way along its axis
        /// (<see cref="Centres.OfPick"/>).
        /// </summary>
        public static bool EventPickCentre(out Vector3 centre, out string name)
        {
            centre = Vector3.zero;
            name = null;
            OutreachLayer.TowerRecord tower = OutreachPick.Tower;
            OutreachLayer.ConeRecord cone = tower == null ? OutreachPick.Cone : null;
            if (tower == null && cone == null)
            {
                pickSeen.Forget();
                return false;
            }
            OutreachDisplay display = OutreachTools.Current;
            OutreachLayer layer = display != null && display.On ? display.GetComponent<OutreachLayer>() : null;
            return layer != null &&
                   Centres.OfPick(tower, cone, layer.TowerRecords, layer.ConeRecords, layer.Shown, layer.transform.localToWorldMatrix, pickSeen, out centre, out name);
        }

        /// <summary>
        /// The orbit's choice of what it goes round, and the points of an event's tower pieces and jet cones it goes round:
        /// plain arithmetic on their records and plain bookkeeping (no engine needed, so tested outside Unity).
        /// </summary>
        public static class Centres
        {
            /// <summary>A point the orbit may go round, and its name in words; false if there is none.</summary>
            public delegate bool Candidate(out Vector3 centre, out string name);

            /// <summary>
            /// What the orbit goes round, and its name: the first there is of the tower piece or jet cone picked
            /// (<paramref name="eventPick"/>), the part of the detector picked out (<paramref name="partPick"/>) and the
            /// interaction point of the event shown (<paramref name="interactionPoint"/>), those after it not asked; else
            /// <paramref name="origin"/>, "the origin" (the detector's; the scene's with no detector). Null: none of that kind.
            /// </summary>
            public static Vector3 Choose(Candidate eventPick, Candidate partPick, Candidate interactionPoint, Vector3 origin, out string name)
            {
                if (eventPick != null && eventPick(out Vector3 centre, out name)) return centre;
                if (partPick != null && partPick(out centre, out name)) return centre;
                if (interactionPoint != null && interactionPoint(out centre, out name)) return centre;
                name = "the origin";
                return origin;
            }

            /// <summary>
            /// The event a tower piece or a jet cone was picked in, as first seen: it is gone round only while that event is
            /// shown (OutreachPick no longer outlines it either). Plain bookkeeping, for <see cref="OfPick"/>.
            /// </summary>
            public sealed class Seen
            {
                private object pick, pickedIn;

                /// <summary>
                /// Whether <paramref name="picked"/> counts with <paramref name="shown"/> the event shown. Met for the first
                /// time, it counts for that event if it is among what is drawn now (<paramref name="drawnNow"/>): one that is
                /// not was picked in an event since replaced. From then on, only while that event is shown.
                /// </summary>
                public bool Counts(object picked, object shown, bool drawnNow)
                {
                    if (picked == null)
                    {
                        Forget();
                        return false;
                    }
                    if (!ReferenceEquals(picked, pick))
                    {
                        pick = picked;
                        pickedIn = drawnNow ? shown : null;
                    }
                    return pickedIn != null && ReferenceEquals(pickedIn, shown);
                }

                /// <summary>Nothing picked: what was seen is forgotten.</summary>
                public void Forget()
                {
                    pick = null;
                    pickedIn = null;
                }
            }

            /// <summary>
            /// Where a tower piece or a jet cone picked (<paramref name="tower"/>, else <paramref name="cone"/>) is gone round,
            /// in the scene, and what it is in words. What the outreach layer draws now is <paramref name="towers"/> and
            /// <paramref name="cones"/>, for the event <paramref name="shown"/>, and <paramref name="layerToScene"/> places
            /// the layer in the scene. False if nothing is picked, it was picked in an event no longer shown
            /// (<paramref name="seen"/>), or it is drawn no more; one drawn anew since (a style or the filter changed) is
            /// found again, as OutreachPick finds it (<see cref="Again(IReadOnlyList{OutreachLayer.TowerRecord}, OutreachLayer.TowerRecord)"/>).
            /// </summary>
            public static bool OfPick(OutreachLayer.TowerRecord tower, OutreachLayer.ConeRecord cone, IReadOnlyList<OutreachLayer.TowerRecord> towers,
                                      IReadOnlyList<OutreachLayer.ConeRecord> cones, object shown, Matrix4x4 layerToScene, Seen seen,
                                      out Vector3 centre, out string name)
            {
                centre = Vector3.zero;
                name = null;
                if (tower != null) cone = null;
                bool drawnNow = tower != null ? Holds(towers, tower) : cone != null && Holds(cones, cone);
                if (seen == null || !seen.Counts(tower != null ? (object)tower : cone, shown, drawnNow)) return false;
                if (!drawnNow)
                {
                    // drawn anew since: the same piece or cone, found again
                    if (tower != null) tower = Again(towers, tower);
                    else cone = Again(cones, cone);
                    if (tower == null && cone == null) return false;
                }
                centre = layerToScene.MultiplyPoint3x4(tower != null ? OfTower(tower) : OfCone(cone));
                name = tower != null ? NameOf(tower) : "the jet cone";
                return true;
            }

            // Whether a list holds this very record.
            private static bool Holds<T>(IReadOnlyList<T> records, T record) where T : class
            {
                if (records == null) return false;
                for (int i = 0; i < records.Count; i++)
                    if (ReferenceEquals(records[i], record)) return true;
                return false;
            }

            /// <summary>A tower piece's middle: half way along its axis from where it starts.</summary>
            public static Vector3 OfTower(OutreachLayer.TowerRecord tower) => tower.Start + tower.Axis * (0.5f * tower.Length);

            /// <summary>
            /// A jet cone's: half way along its axis, from the apex to the open end. Not the apex: that is the interaction
            /// point, gone round with nothing picked, and turning about it swings the cone's open end across the view; half
            /// way, the whole cone stays in the middle of the view as it turns.
            /// </summary>
            public static Vector3 OfCone(OutreachLayer.ConeRecord cone) => cone.Apex + cone.Axis * (0.5f * cone.Length);

            /// <summary>A tower piece in words: "the tower" for a tower of one piece, "the tower piece" for one of several.</summary>
            public static string NameOf(OutreachLayer.TowerRecord tower) => tower.Pieces > 1 ? "the tower piece" : "the tower";

            /// <summary>
            /// The same tower piece among pieces made anew, as OutreachPick finds it again: the same collection and cell, of
            /// the same colour and collision if it is still there, else the cell's first; null if the cell is gone.
            /// </summary>
            public static OutreachLayer.TowerRecord Again(IReadOnlyList<OutreachLayer.TowerRecord> towers, OutreachLayer.TowerRecord was)
            {
                OutreachLayer.TowerRecord sameCell = null;
                if (towers == null || was == null) return null;
                foreach (OutreachLayer.TowerRecord t in towers)
                {
                    if (t.Collection != was.Collection || System.Math.Abs(t.EtaLow - was.EtaLow) >= 1e-9 || System.Math.Abs(t.PhiLow - was.PhiLow) >= 1e-9) continue;
                    if (t.Says == was.Says && t.Slot == was.Slot) return t;
                    if (sameCell == null) sameCell = t;
                }
                return sameCell;
            }

            /// <summary>The same jet cone among cones made anew: the one led by the same particle; null if none is.</summary>
            public static OutreachLayer.ConeRecord Again(IReadOnlyList<OutreachLayer.ConeRecord> cones, OutreachLayer.ConeRecord was)
            {
                int lead = was != null ? Lead(was) : -1;
                if (lead < 0 || cones == null) return null;
                foreach (OutreachLayer.ConeRecord c in cones)
                    if (Lead(c) == lead) return c;
                return null;
            }

            private static int Lead(OutreachLayer.ConeRecord cone) => cone.Jet.Members != null && cone.Jet.Members.Length > 0 ? cone.Jet.Members[0] : -1;
        }

        /// <summary>The direction in the scene of the axis the orbit is held to; null for a free orbit.</summary>
        public static Vector3? AxisInScene
        {
            get
            {
                int axis = Axis;
                DetectorView detector = Detector;
                if (axis < 0 || detector == null) return null;
                return detector.transform.TransformDirection(DetectorFrame.Direction(axis == 0 ? 1 : 0, axis == 1 ? 1 : 0, axis == 2 ? 1 : 0)).normalized;
            }
        }

        /// <summary>Slides a Scene view as a drag of so many points does: what is under the pointer stays under it.</summary>
        public static void Pan(SceneView sceneView, Vector2 delta)
        {
            Camera camera = sceneView.camera;
            float pixels = Mathf.Max(1, camera.pixelHeight);
            float perPixel = camera.orthographic
                ? 2f * camera.orthographicSize / pixels
                : 2f * sceneView.cameraDistance * Mathf.Tan(0.5f * camera.fieldOfView * Mathf.Deg2Rad) / pixels;
            Vector2 moved = delta * EditorGUIUtility.pixelsPerPoint * perPixel;
            Quaternion rotation = sceneView.rotation;
            sceneView.LookAtDirect(sceneView.pivot - rotation * Vector3.right * moved.x + rotation * Vector3.up * moved.y, rotation);
        }

        /// <summary>Brings the view back to look at the point it orbits (<see cref="Centre"/>: what is picked, else the interaction point or the origin), as it is turned now.</summary>
        public static void CentreOnInteractionPoint(SceneView sceneView)
        {
            if (sceneView == null) return;
            sceneView.LookAt(Centre, sceneView.rotation, sceneView.size);
        }

        /// <summary>Turns a Scene view as a drag of so many pixels does under the lock.</summary>
        public static void Turn(SceneView sceneView, Vector2 delta)
        {
            Orbit(sceneView.pivot, sceneView.rotation, delta, Centre, AxisInScene, out Vector3 pivot, out Quaternion rotation);
            sceneView.LookAtDirect(pivot, rotation);
        }

        /// <summary>
        /// A view — the point it looks at and how it is turned — after a drag of so many pixels.
        /// The whole view goes round the centre as one piece, so the centre stays where it is on
        /// screen and as far from the eye, wherever the view happens to look.
        /// </summary>
        public static void Orbit(Vector3 pivot, Quaternion rotation, Vector2 delta, Vector3 centre, Vector3? about, out Vector3 newPivot, out Quaternion newRotation)
        {
            Quaternion turn;
            if (about == null)
            {
                // Free: up and down about the view's own level, round about the vertical.
                turn = Quaternion.AngleAxis(delta.x * DegreesPerPixel, Vector3.up) * Quaternion.AngleAxis(delta.y * DegreesPerPixel, rotation * Vector3.right);
            }
            else
            {
                Vector3 axis = about.Value;
                // The drag counts by how far it goes ACROSS the axis as the axis lies on screen: along it, nothing turns.
                var onScreen = new Vector2(Vector3.Dot(axis, rotation * Vector3.right), Vector3.Dot(axis, rotation * Vector3.up));
                Vector2 across = onScreen.sqrMagnitude > 1e-4f ? new Vector2(-onScreen.y, onScreen.x).normalized : Vector2.right; // seen end-on: left and right turn it
                turn = Quaternion.AngleAxis(-Vector2.Dot(new Vector2(delta.x, -delta.y), across) * DegreesPerPixel, axis);
            }
            newPivot = centre + turn * (pivot - centre);
            newRotation = turn * rotation;
        }
    }
}
