using System.Collections.Generic;
using RootView.Geometry;
using RootView.Physics;
using RootView.Plots;
using RootView.Rendering;
using UnityEngine;

namespace RootView.Player
{
    // What the editor alone did until now, in play: the part under the pointer named and a click picking
    // it out (with its volume, solid and material); the names of the parts; the event's particles listed
    // and picked; plots made; and the field chosen. Nothing here needs the editor.
    public sealed partial class PlayPanel
    {
        // ---- the part under the pointer, and the one picked out -----------------------------------
        private int hoverPart = -1, hoverSolid = -1, pickedPart = -1, pickedSolid = -1;
        private Vec3 pickedAt;
        private Vector2 pressedAt;
        private bool pressing;
        private float lookedAt;
        private bool openPicked = true, openParticles;
        private Vector2 particlesScroll;

        // Gone with play: nothing over the game for the caption to keep clear of, and nothing picked out.
        private void OnDisable()
        {
            OutreachDisplay.KeepClearOf = default;
            PlayDirector director = PlayDirector.Current;
            if (director != null && director.Detector != null && pickedPart >= 0) LetGo(director.Detector);
        }

        /// <summary>The part picked out (its index in the detector's subsystems) and its solid; -1 for none.</summary>
        public int PickedPart => pickedPart;
        public int PickedSolid => pickedSolid;
        /// <summary>The part under the pointer, as last looked at.</summary>
        public int HoveredPart => hoverPart;

        /// <summary>The nearest drawn solid along a ray of the game's camera through a screen point (pixels from the bottom left), through what the cuts removed.</summary>
        public static bool PickAt(PlayDirector director, Vector2 screen, out DetectorRenderer.Hit hit)
        {
            hit = default;
            DetectorRenderer detector = director != null ? director.Detector : null;
            Camera camera = director != null ? director.Camera : null;
            if (detector == null || camera == null || detector.Bundle == null) return false;
            Ray ray = camera.ScreenPointToRay(new Vector3(screen.x, screen.y, 0f));
            Transform host = detector.transform;
            Vec3 origin = DetectorFrame.ToDetector(host.InverseTransformPoint(ray.origin));
            Vector3 local = host.InverseTransformDirection(ray.direction);
            var direction = new Vec3(-local.x, local.y, local.z);
            DetectorView view = director.View;
            System.Func<Vec3, bool> hidden = null;
            if (view != null && view.AnyCut) hidden = point => view.IsCutAway(point, camera);
            return detector.Pick(origin, direction, out hit, hidden);
        }

        // Looked at ten times a second while the pointer is over the picture; a click — pressed and let go
        // in one place — picks the part there out, or lets go of it on nothing.
        private void Pointing(PlayDirector director, PlayInput input)
        {
            if (director == null || director.Detector == null || !Visible) { hoverPart = -1; return; }
            bool over = !Covers(input.Pointer);
            if (over && Time.unscaledTime - lookedAt > 0.1f)
            {
                lookedAt = Time.unscaledTime;
                if (PickAt(director, input.Pointer, out DetectorRenderer.Hit hit)) { hoverPart = hit.Subsystem; hoverSolid = hit.Solid; }
                else hoverPart = hoverSolid = -1;
            }
            if (!over) hoverPart = -1;
            if (input.LeftPressed && over) { pressing = true; pressedAt = input.Pointer; }
            else if (pressing && !input.LeftHeld)
            {
                pressing = false;
                if ((input.Pointer - pressedAt).magnitude <= 6f) Pick(director, input.Pointer);
            }
        }

        private void Pick(PlayDirector director, Vector2 screen)
        {
            DetectorRenderer detector = director.Detector;
            if (PickAt(director, screen, out DetectorRenderer.Hit hit))
            {
                pickedPart = hit.Subsystem;
                pickedSolid = hit.Solid;
                pickedAt = hit.Point;
                detector.Highlight(-1);
                detector.HighlightSolid(pickedSolid);
                openPicked = true;
            }
            else LetGo(detector);
        }

        /// <summary>Whether the parts' names are written over the view: the one under the pointer, the one picked out, the others faint (<see cref="PlayControls.ShowNames"/>); off, none is.</summary>
        public bool ShowNames { get => PlayControls.ShowNames; set => PlayControls.ShowNames = value; }

        /// <summary>The picked part lit whole, not its one solid.</summary>
        public void PickWholePart(DetectorRenderer detector)
        {
            if (detector == null || pickedPart < 0) return;
            detector.HighlightSolid(-1);
            detector.Highlight(pickedPart);
            pickedSolid = -1;
        }

        /// <summary>The picked part hidden, and let go of.</summary>
        public void HidePicked(DetectorRenderer detector)
        {
            if (detector == null || pickedPart < 0) return;
            detector.SetSubsystemVisible(pickedPart, false);
            LetGo(detector);
        }

        /// <summary>Nothing picked out any more.</summary>
        public void LetGo(DetectorRenderer detector)
        {
            pickedPart = pickedSolid = -1;
            if (detector == null) return;
            detector.Highlight(-1);
            detector.HighlightSolid(-1);
        }

        // What is picked out: the part, the solid, its volume and material, where it is.
        private void PickedSection(PlayDirector director)
        {
            DetectorRenderer detector = director.Detector;
            if (pickedPart < 0 || pickedPart >= detector.Subsystems.Count)
            {
                GUILayout.Label("Click a part to pick it out; click nothing to let go." + (hoverPart >= 0 && hoverPart < detector.Subsystems.Count ? "   Under the pointer: " + detector.Subsystems[hoverPart].Name : ""), small);
                using (new GUILayout.HorizontalScope())
                {
                    bool names = GUILayout.Toggle(ShowNames, " the parts' names over the view");
                    if (names != ShowNames) ShowNames = names;
                }
                return;
            }
            if (!Header(ref openPicked, "Picked", detector.Subsystems[pickedPart].Name)) return;
            string[] lines = PickedLines(detector);
            for (int i = 0; i < lines.Length; i++) GUILayout.Label(lines[i], i == 0 ? label : small);
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button("The whole part", GUILayout.Width(120))) PickWholePart(detector);
                if (GUILayout.Button("Hide it", GUILayout.Width(70))) HidePicked(detector);
                if (GUILayout.Button("Let go", GUILayout.Width(70))) LetGo(detector);
            }
            bool showAll = GUILayout.Toggle(ShowNames, " the parts' names over the view");
            if (showAll != ShowNames) ShowNames = showAll;
        }

        /// <summary>
        /// What is picked out, in lines: its volume, its material, its size and where it was picked
        /// (none when the whole part is picked, or nothing).
        /// </summary>
        public string[] PickedLines(DetectorRenderer detector)
        {
            var lines = new List<string>();
            if (detector == null || pickedPart < 0 || pickedSolid < 0 || pickedSolid >= detector.SolidCount) return lines.ToArray();
            DetectorBundle bundle = detector.Bundle;
            DetectorRenderer.Solid solid = detector.SolidAt(pickedSolid);
            BundleVolume volume = bundle.Volumes[solid.Volume];
            lines.Add("volume  " + bundle.Name(volume.Name));
            if (volume.Material >= 0 && volume.Material < bundle.Materials.Length)
            {
                BundleMaterial m = bundle.Materials[volume.Material];
                lines.Add($"material  {bundle.Name(m.Name)}   {m.Density:G3} g/cm³   X₀ {m.RadiationLength:G3} cm   λ {m.InteractionLength:G3} cm");
            }
            Vec3 size = solid.Max - solid.Min;
            lines.Add($"size {size.X:G4} × {size.Y:G4} × {size.Z:G4} cm   ·   picked at ({pickedAt.X:0.#}, {pickedAt.Y:0.#}, {pickedAt.Z:0.#}) cm");
            return lines.ToArray();
        }

        // When asked for (PlayControls.ShowNames): the name under the pointer, the picked part's, and every
        // part's at its middle, faint, one that would cover another left out. Otherwise none.
        private void Names(PlayDirector director, float scale)
        {
            DetectorRenderer detector = director.Detector;
            Camera camera = director.Camera;
            if (detector == null || camera == null || !PlayControls.ShowNames || UnityEngine.Event.current.type != EventType.Repaint) return;
            var taken = new List<Rect>();
            var style = new GUIStyle(small) { wordWrap = false, alignment = TextAnchor.MiddleCenter, fontSize = 11 };
            void Write(int part, float alpha, bool strong)
            {
                if (part < 0 || part >= detector.Subsystems.Count) return;
                Vector3 centre = detector.WorldBoundsOf(part).center;
                Vector3 screen = camera.WorldToScreenPoint(centre);
                if (screen.z <= 0f) return;
                var at = new Vector2(screen.x / scale, (Screen.height - screen.y) / scale);
                var text = new GUIContent(detector.Subsystems[part].Name);
                Vector2 size = style.CalcSize(text);
                var box = new Rect(at.x - size.x / 2 - 3, at.y - size.y / 2, size.x + 6, size.y);
                foreach (Rect other in taken) if (other.Overlaps(box)) return;
                taken.Add(box);
                GUI.color = new Color(0f, 0f, 0f, 0.55f * alpha);
                GUI.DrawTexture(box, Texture2D.whiteTexture);
                GUI.color = new Color(1f, strong ? 0.86f : 1f, strong ? 0.4f : 1f, alpha);
                GUI.Label(box, text, style);
                GUI.color = Color.white;
            }
            Write(pickedPart, 1f, true);
            if (hoverPart != pickedPart) Write(hoverPart, 1f, false);
            for (int i = 0; i < detector.Subsystems.Count; i++)
                if (i != pickedPart && i != hoverPart && detector.Subsystems[i].Solids > 0 && !detector.Subsystems[i].Hidden) Write(i, 0.55f, false);
        }

        // ---- the event's particles, the most energetic first; a click picks one out ----------------
        private void ParticlesSection()
        {
            Physics.Event current = EventQueue.Current;
            if (current.IsEmpty || current.Particles.Count == 0) return;
            ParticleTable particles = current.Particles;
            if (!Header(ref openParticles, "Particles", $"{particles.Count:N0}" + (EventSelection.Particle >= 0 ? ", one picked" : ""))) return;
            // the 60 with the largest momentum among those the filter lets through
            List<int> order = PlayControls.ParticlesByMomentum(60);
            GUILayout.Label($"The {order.Count} with the largest momentum of those shown; a click picks one out (its track heavier, the rest fainter).", small);
            particlesScroll = GUILayout.BeginScrollView(particlesScroll, GUILayout.Height(180));
            foreach (int i in order)
            {
                string line = PlayControls.ParticleLine(i);
                bool picked = EventSelection.Particle == i;
                if (GUILayout.Toggle(picked, " " + line, GUILayout.ExpandWidth(true)) != picked) EventSelection.Particle = picked ? -1 : i;
            }
            GUILayout.EndScrollView();
            if (EventSelection.Particle >= 0 && GUILayout.Button("Let go of it", GUILayout.Width(110))) EventSelection.Particle = -1;
        }

        // ---- a plot made here ----------------------------------------------------------------------
        private static readonly ItemKind[] MakerKinds = PlayControls.PlotKinds;
        private int makeKind, makeQuantity, makeStage;
        private static readonly string[] MakerStages = PlayControls.PlotStages;

        private void PlotMaker()
        {
            ItemKind kind = MakerKinds[Mathf.Clamp(makeKind, 0, MakerKinds.Length - 1)];
            List<string> names = PlayControls.PlotQuantities(kind);
            if (names.Count == 0) return;
            makeQuantity = Mathf.Clamp(makeQuantity, 0, names.Count - 1);
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("new", small, GUILayout.Width(30));
                if (GUILayout.Button(kind == ItemKind.Particle ? "particles" : "hits", GUILayout.Width(80))) { makeKind = (makeKind + 1) % MakerKinds.Length; makeQuantity = 0; }
                if (GUILayout.Button("◀", GUILayout.Width(24))) makeQuantity = (makeQuantity + names.Count - 1) % names.Count;
                GUILayout.Label(names[makeQuantity], label, GUILayout.Width(60));
                if (GUILayout.Button("▶", GUILayout.Width(24))) makeQuantity = (makeQuantity + 1) % names.Count;
                if (GUILayout.Button(MakerStages[makeStage], GUILayout.Width(96))) makeStage = (makeStage + 1) % MakerStages.Length;
            }
            if (GUILayout.Button(PlayControls.PlotTitle(kind, names[makeQuantity], makeStage), GUILayout.Width(300)))
            {
                PlayControls.MakePlot(kind, names[makeQuantity], makeStage);
                ShowPlots = true;
            }
        }

        // ---- the field shown: as chosen in the editor, scaled, or a uniform one instead --------------
        private readonly PlayFieldChoice fieldChoice = new PlayFieldChoice();

        private void FieldChoice(PlayDirector director, FieldVolume field)
        {
            PlayFieldChoice choice = fieldChoice;
            choice.ChosenInEditor(field); // noted before anything else is shown in its place
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Space(24);
                bool uniform = GUILayout.Toggle(choice.UniformInstead, " uniform instead", GUILayout.Width(130));
                GUI.enabled = uniform;
                float tesla = GUILayout.HorizontalSlider(choice.UniformTesla, -4f, 4f, GUILayout.Width(110));
                GUILayout.Label(tesla.ToString("0.00") + " T", small, GUILayout.Width(50));
                GUI.enabled = true;
                if (uniform != choice.UniformInstead || !Mathf.Approximately(tesla, choice.UniformTesla))
                {
                    choice.UniformInstead = uniform;
                    choice.UniformTesla = tesla;
                    choice.Show(director, field);
                }
            }
            if (!choice.UniformInstead && choice.IsMap(field))
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Space(24);
                    GUILayout.Label("map ×", small, GUILayout.Width(50));
                    float scale = GUILayout.HorizontalSlider(choice.MapScale, 0f, 2f, GUILayout.Width(150));
                    GUILayout.Label(scale.ToString("0.00"), small, GUILayout.Width(40));
                    if (!Mathf.Approximately(scale, choice.MapScale)) choice.SetMapScale(director, field, scale);
                }
            GUILayout.Label("What is drawn; the tracks of an event were followed through the field it was made in.", small);
        }
    }
}
