using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using RootView.Bridge;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>A particle as the installed ROOT's TDatabasePDG describes it.</summary>
    public sealed class ParticleInfo
    {
        public int Pdg;
        public string Name;
        public double Charge, Mass;
        public string Class;
    }

    /// <summary>
    /// What the editor needs to make and play events: the particle table and the line styles, both
    /// asked of the installed ROOT through the bridge; the particle gun; and the clock that moves
    /// animation time in edit mode.
    /// </summary>
    [InitializeOnLoad]
    public static class EventTools
    {
        private static List<ParticleInfo> particles;
        // what the bridge was when the table was asked of it; how many times it was asked
        private static int particlesAt, particlesRead;
        private static string particlesFailure;

        /// <summary>
        /// Why the bridge gave no particle table when asked for one (this ROOT has none, or the bridge did not answer
        /// in time); null if it gave one, or was not asked (not built, or built before it could give one).
        /// </summary>
        public static string ParticlesFailure
        {
            get
            {
                _ = Particles; // asked again first if the bridge changed
                return particlesFailure;
            }
        }

        /// <summary>Changes whenever the particle table is asked of the bridge again: names made from it are made again.</summary>
        public static int ParticlesRead
        {
            get
            {
                _ = Particles; // asked again first if the bridge changed
                return particlesRead;
            }
        }
        private static readonly ParticleGun gun = new ParticleGun();

        static EventTools()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return; // an asset import worker: nothing of RootView runs there (see ToolchainSettings.Save)
            EventQueue.Attach(gun);
            EventPlayer.Listen();
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            AssemblyReloadEvents.beforeAssemblyReload -= SaveSession;
            AssemblyReloadEvents.beforeAssemblyReload += SaveSession;
            EditorApplication.quitting -= SaveSession;
            EditorApplication.quitting += SaveSession;
            RestoreSession();
        }

        public static ParticleGun Gun => gun;

        /// <summary>
        /// How the gun is aimed and what a Fire makes, as the Physics page sets them: kept with the session,
        /// so they are the same after the scripts are reloaded and after the editor is opened again.
        /// </summary>
        [Serializable]
        public sealed class FireSetup
        {
            public int Pdg = 211;
            public float Momentum = 1f, Theta = 90f, Phi;
            public Vector3 VertexCm;
            public int Count = 1;
            public float Spread = 20f;
            public int Seed = 1;
            public int Events = 1; // how many events one Fire of the gun makes
            public int ReadEvents = 1; // how many entries one Read of the event file takes
            public bool ReadReplace; // the entries read take the place of those read before
            public int GenerateFrom; // 0: the particle gun; 1: the generator particles of the event file
            public long GenerationEntry;
            public bool Replace; // a Fire's events take the place of those kept
            public int Simulate = 2; // the simulation of what Fire generates — 0: none; 1: the event file's own; 2: run here
            public bool ScoreSurfaces = true; // with no simulation, the gun's scoring surfaces make its hits (on: as before the choice was given)
        }

        /// <summary>The gun's aim and Fire's settings in use.</summary>
        public static FireSetup FireSettings { get; private set; } = new FireSetup();

        // ---- what ROOT knows -----------------------------------------------------------------

        /// <summary>
        /// The particle table, from the bridge; empty if the bridge is not built (or did not answer). Asked again once
        /// the bridge may have changed (see <see cref="Toolchain.BridgeChanges"/>).
        /// </summary>
        public static IReadOnlyList<ParticleInfo> Particles
        {
            get
            {
                if (particles != null && particlesAt == Toolchain.BridgeChanges) return particles;
                particles = new List<ParticleInfo>();
                particlesAt = Toolchain.BridgeChanges;
                particlesRead++;
                particlesFailure = null;
                if (!Toolchain.BridgeSupports("pdg")) return particles;
                BridgeResult result = Toolchain.RunBridge("pdg");
                if (!result.Ok) particlesFailure = string.IsNullOrEmpty(result.Error) ? "it did not answer" : result.Error;
                if (result.Ok && result.Json["particles"] is JArray rows)
                    foreach (JToken row in rows)
                        particles.Add(new ParticleInfo
                        {
                            Pdg = row.Value<int>("pdg"), Name = row.Value<string>("name"), Charge = row.Value<double>("charge"),
                            Mass = row.Value<double>("mass"), Class = row.Value<string>("class"),
                        });
                return particles;
            }
        }

        public static ParticleInfo Particle(int pdg)
        {
            foreach (ParticleInfo info in Particles)
                if (info.Pdg == pdg) return info;
            if (pdg == OpticalPhoton.Pdg) return OpticalPhoton;
            // Nuclei are not in ROOT's table; their code says what they are (NuclearCode).
            if (!NuclearCode.IsNucleus(pdg)) return null;
            if (!nuclei.TryGetValue(pdg, out ParticleInfo nucleus))
            {
                string name = NuclearCode.Name(pdg);
                nucleus = name == null ? null : new ParticleInfo { Pdg = pdg, Name = name, Charge = NuclearCode.Charge(pdg), Mass = NuclearCode.MassGeV(pdg), Class = "Nucleus" };
                nuclei[pdg] = nucleus;
            }
            return nucleus;
        }

        private static readonly Dictionary<int, ParticleInfo> nuclei = new Dictionary<int, ParticleInfo>();

        // Geant4's optical photon, which its simulations write with the code -22: in none of ROOT's tables,
        // and hundreds of it in an event that follows Cherenkov or scintillation light.
        private static readonly ParticleInfo OpticalPhoton = new ParticleInfo { Pdg = -22, Name = "opticalphoton", Charge = 0, Mass = 0, Class = "Optical photon" };

        /// <summary>Loads ROOT's line-style dash patterns into the shaders, once. Says where they came from.</summary>
        public static string EnsureLineStyles()
        {
            if (RootLineStyles.Known) return RootLineStyles.Source;
            // Asked of ROOT once per session of the editor, not after every script reload.
            string kept = SessionState.GetString(LineStylesKey, string.Empty);
            if (kept.Length > 0)
            {
                string[] lines = kept.Split('\n');
                for (int i = 1; i < lines.Length; i++)
                {
                    int colon = lines[i].IndexOf(':');
                    if (colon > 0 && int.TryParse(lines[i].Substring(0, colon), out int style)) RootLineStyles.Set(style, lines[i].Substring(colon + 1));
                }
                RootLineStyles.Publish(lines[0]);
                return RootLineStyles.Source;
            }
            if (!Toolchain.BridgeSupports("style")) // not built, or it will not run
            {
                RootLineStyles.Publish(null);
                return RootLineStyles.Source;
            }
            BridgeResult result = Toolchain.RunBridge("style");
            if (result.Ok && result.Json["lineStyles"] is JArray styles)
            {
                string source = "ROOT " + result.Json.Value<string>("rootVersion");
                var keep = new System.Text.StringBuilder(source);
                foreach (JToken style in styles)
                {
                    RootLineStyles.Set(style.Value<int>("style"), style.Value<string>("dash"));
                    keep.Append('\n').Append(style.Value<int>("style")).Append(':').Append(style.Value<string>("dash"));
                }
                RootLineStyles.Publish(source);
                SessionState.SetString(LineStylesKey, keep.ToString());
            }
            else RootLineStyles.Publish(null);
            return RootLineStyles.Source;
        }

        private const string LineStylesKey = "RootView.LineStyles";

        // ---- firing --------------------------------------------------------------------------

        /// <summary>The detector a fired event is drawn on, with its track layer; null if none is shown.</summary>
        public static TrackLayer LayerOnDetector()
        {
            foreach (DetectorRenderer renderer in DetectorRenderer.All)
            {
                if (renderer == null) continue;
                TrackLayer layer = renderer.GetComponent<TrackLayer>();
                if (layer == null)
                {
                    layer = renderer.gameObject.AddComponent<TrackLayer>();
                    layer.hideFlags = renderer.gameObject.hideFlags & HideFlags.DontSave;
                    if (restored != null && restored.HasLayer)
                    {
                        layer.WholeTracks = false; // the player draws the event; its end is a press of End away (EventPlayer.End)
                        layer.HiddenOpacity = restored.HiddenOpacity;
                    }
                }
                return layer;
            }
            return null;
        }

        /// <summary>The layer that draws hits, on the detector that is shown; null if none is.</summary>
        public static HitLayer HitsOnDetector()
        {
            foreach (DetectorRenderer renderer in DetectorRenderer.All)
            {
                if (renderer == null) continue;
                HitLayer layer = renderer.GetComponent<HitLayer>();
                if (layer == null)
                {
                    layer = renderer.gameObject.AddComponent<HitLayer>();
                    layer.hideFlags = renderer.gameObject.hideFlags & HideFlags.DontSave;
                    if (restored != null && restored.HasHitLayer)
                    {
                        layer.Size = restored.HitSize;
                        layer.WorldSize = restored.HitWorldSize;
                        layer.ScaleWithZoom = restored.HitScaleWithZoom;
                        layer.LeastPixels = restored.HitLeastPixels;
                        layer.MostPixels = restored.HitMostPixels;
                        layer.ColourBy = (HitColour)restored.HitColourBy;
                        layer.AllHits = false; // as tracks: the player shows the hits; the whole event is its end (EventPlayer.End)
                    }
                }
                return layer;
            }
            return null;
        }

        /// <summary>How far particles are followed: to the edge of the detector that is shown, with some room.</summary>
        public static StepperOptions OptionsForShownDetector()
        {
            StepperOptions options = StepperOptions.Default;
            foreach (DetectorRenderer renderer in DetectorRenderer.All)
            {
                if (renderer == null || renderer.LastReport == null || renderer.LastReport.SolidsDrawn == 0) continue;
                Vec3 min = renderer.LastReport.DetectorMin, max = renderer.LastReport.DetectorMax;
                Vec3 room = (max - min) * 0.02;
                return options.Within(min - room, max + room);
            }
            options.MaxPathCm = 2000;
            return options;
        }

        /// <summary>Fires shots through a field and shows them. The clock is left at the event's start, running if asked.</summary>
        public static Physics.Event Fire(IReadOnlyList<Shot> shots, IField field, bool play = true)
        {
            EnsureLineStyles();
            LayerOnDetector();
            HitsOnDetector();
            Physics.Event made = gun.Fire(shots, field, OptionsForShownDetector());
            // Played, or left at its beginning — where nothing has happened yet and the player reveals it.
            if (play) Play();
            SceneView.RepaintAll();
            return made;
        }

        /// <summary>A shot of a particle known to ROOT's table, by PDG code. Angles in degrees.</summary>
        public static Shot ShotOf(int pdg, double momentum, double thetaDegrees, double phiDegrees, Vec3 vertex = default)
        {
            ParticleInfo info = Particle(pdg);
            if (info == null) throw new ArgumentException($"ROOT's particle table has no PDG code {pdg}.");
            return new Shot
            {
                Pdg = pdg, Charge = info.Charge, Mass = info.Mass, Vertex = vertex,
                Momentum = Shot.Direction(momentum, thetaDegrees * Math.PI / 180, phiDegrees * Math.PI / 180),
            };
        }

        // ---- the clock, in edit mode -----------------------------------------------------------

        // The player moves the clock; here it is only told how much time has passed. In play mode
        // the game's own update tells it (PlayDirector), so that a built player needs no editor.
        public static bool Playing => EventPlayer.Playing;
        public static bool Loop { get => EventPlayer.Loop; set => EventPlayer.Loop = value; }
        /// <summary>Seconds a whole event takes to play at speed 1.</summary>
        public static float Duration { get => (float)EventPlayer.Duration; set => EventPlayer.Duration = value; }
        public static float Speed { get => (float)EventPlayer.Speed; set => EventPlayer.Speed = value; }

        private static double lastTick, lastLook;

        public static void Play()
        {
            EventPlayer.Play();
            lastTick = EditorApplication.timeSinceStartup;
        }

        public static void Pause() => EventPlayer.Pause();

        // Moves animation time while playing, and asks the Scene view to redraw — only then. Nothing
        // is forced: this is the editor's own update, and it idles when the clock does.
        private static void Tick()
        {
            double now = EditorApplication.timeSinceStartup, elapsed = now - lastTick;
            lastTick = now;
            // An event with no layer to draw it (the detector was opened after the event was made,
            // or the editor was restarted): looked for now and then, not every tick.
            if (now - lastLook > 0.5)
            {
                lastLook = now;
                if (!EventQueue.Current.IsEmpty)
                {
                    LayerOnDetector();
                    if (EventQueue.Current.Hits.Count > 0) HitsOnDetector();
                }
            }
            if (EditorApplication.isPlaying || !EventPlayer.Playing) return;
            // A stall (a compile, a dialog) is not time the event should jump over.
            if (EventPlayer.Advance(Math.Min(elapsed, 0.25))) SceneView.RepaintAll();
        }

        // ---- what is being looked at, kept --------------------------------------------------------

        // The events, how they are drawn and what is filtered, written out before the scripts are
        // reloaded (which is also how play mode begins and ends) and when the editor closes, and
        // taken up again afterwards. In the Library: it is this machine's working state, rebuilt
        // by firing again, and not something to commit.
        [Serializable]
        private sealed class Session
        {
            public ParticleStyleTable Style;
            public EventFilter Filter;
            public int Index = -1;
            public double Clock;
            public bool Playing, Loop = true, Continuous, KeepTime = true, SkipQuiet = true;
            public bool PlayedThrough; // the event shown stood at its end, played through: the next gone to starts at its beginning
            public double Duration = 4, Speed = 1, Pace = 1, SecondsPerMicrosecond;
            public double HoldSeconds = EventPlayer.DefaultHoldSeconds; // the grace time at an event's end (a session kept before it: the default)
            public bool WholeTracks, OutsideDetector, HideTracks, HideHits, HidePassive;
            public bool HideBackground; // what was merged into the events from other sources, left out (the Background row, the legend's background)
            public float HiddenOpacity = 0.35f;
            public bool HasLayer;
            public List<ScoringSurface> Surfaces = new List<ScoringSurface>();
            public BeamSetup Beams = new BeamSetup();
            public FireSetup Fire = new FireSetup();
            public bool HasHitLayer, AllHits;
            public float HitSize = 7f;
            // the marks' size in the detector as the view is zoomed (a session kept before it: the defaults)
            public float HitWorldSize = HitLayer.DefaultWorldSize;
            public bool HitScaleWithZoom = true;
            public float HitLeastPixels = 2f, HitMostPixels = 24f;
            public int HitColourBy;
        }

        private static string SessionDirectory => System.IO.Path.Combine(Toolchain.ProjectDirectory, "Library", "RootView");
        public static string SessionEventsPath => System.IO.Path.Combine(SessionDirectory, "session-events.rve");
        private static string SessionPath => System.IO.Path.Combine(SessionDirectory, "session.json");
        private static long savedVersion = -1;
        private static Session restored;

        public static void SaveSession()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return; // see ToolchainSettings.Save
            // attract mode is a passing state: what it set is put back before the session is written
            if (AttractMode.On) AttractMode.Switch(false);
            try
            {
                System.IO.Directory.CreateDirectory(SessionDirectory);
                if (EventPlayer.Version != savedVersion)
                {
                    EventIO.Save(SessionEventsPath, EventPlayer.Events);
                    savedVersion = EventPlayer.Version;
                }
                var session = new Session
                {
                    Style = ParticleStyleTable.Current, Filter = EventFilter.Own, Index = EventPlayer.Index, Clock = EventQueue.Clock, PlayedThrough = EventPlayer.PlayedThrough,
                    Playing = EventPlayer.Playing, Loop = EventPlayer.Loop, Continuous = EventPlayer.Continuous, KeepTime = EventPlayer.KeepTime, SkipQuiet = EventPlayer.SkipQuiet,
                    Duration = EventPlayer.Duration, Speed = EventPlayer.Speed, Pace = EventPlayer.Pace, SecondsPerMicrosecond = EventPlayer.SecondsPerMicrosecond,
                    HoldSeconds = EventPlayer.HoldSeconds,
                    Surfaces = gun.Surfaces, Beams = gun.Beams, Fire = FireSettings, OutsideDetector = EventDrawing.OutsideDetector, HideTracks = !EventDrawing.ShowTracks, HideHits = !EventDrawing.ShowHits, HidePassive = !EventDrawing.PassiveMaterial,
                    HideBackground = !StageColours.ShowBackground,
                };
                foreach (HitLayer hits in HitLayer.All)
                {
                    if (hits == null) continue;
                    session.HasHitLayer = true;
                    session.HitSize = hits.Size;
                    session.HitWorldSize = hits.WorldSize;
                    session.HitScaleWithZoom = hits.ScaleWithZoom;
                    session.HitLeastPixels = hits.LeastPixels;
                    session.HitMostPixels = hits.MostPixels;
                    session.HitColourBy = (int)hits.ColourBy;
                    session.AllHits = hits.AllHits;
                    break;
                }
                foreach (TrackLayer layer in TrackLayer.All)
                {
                    if (layer == null) continue;
                    session.HasLayer = true;
                    session.WholeTracks = layer.WholeTracks;
                    session.HiddenOpacity = layer.HiddenOpacity;
                    break;
                }
                System.IO.File.WriteAllText(SessionPath, JsonUtility.ToJson(session));
            }
            catch (Exception failure)
            {
                Debug.LogWarning("RootView: the events being looked at could not be kept for next time. " + failure.Message);
            }
        }

        private static void RestoreSession()
        {
            try
            {
                if (!System.IO.File.Exists(SessionPath)) return;
                Session session = JsonUtility.FromJson<Session>(System.IO.File.ReadAllText(SessionPath));
                if (session == null) return;
                if (session.Style != null && session.Style.Rules != null && session.Style.Default != null) ParticleStyleTable.Current = session.Style;
                if (session.Filter != null) EventFilter.Own = session.Filter; // the user's own, under whatever stands in for it
                EventPlayer.Loop = session.Loop;
                EventPlayer.SkipQuiet = session.SkipQuiet;
                EventPlayer.Continuous = session.Continuous;
                EventPlayer.KeepTime = session.KeepTime;
                EventPlayer.HoldSeconds = session.HoldSeconds >= 0 ? session.HoldSeconds : EventPlayer.DefaultHoldSeconds;
                StageColours.ShowBackground = !session.HideBackground;
                EventPlayer.Duration = session.Duration > 0 ? session.Duration : 4;
                EventPlayer.SecondsPerMicrosecond = Math.Max(0, session.SecondsPerMicrosecond);
                EventPlayer.Speed = 1; // the slow-down is the one control; a speed is no longer offered
                EventDrawing.OutsideDetector = session.OutsideDetector;
                EventDrawing.ShowTracks = !session.HideTracks;
                EventDrawing.ShowHits = !session.HideHits;
                EventDrawing.PassiveMaterial = !session.HidePassive;
                EventPlayer.Pace = 0; // the pacing by activity is no longer offered: time it is
                EventPlayer.SecondsPerMicrosecond = session.SecondsPerMicrosecond > 0 ? session.SecondsPerMicrosecond : EventPlayer.DefaultSecondsPerMicrosecond;
                if (session.Surfaces != null) gun.Surfaces = session.Surfaces;
                if (session.Beams != null) gun.Beams = session.Beams;
                if (session.Fire != null && session.Fire.Count > 0 && session.Fire.Events > 0) FireSettings = session.Fire;
                restored = session;
                if (EventPlayer.Events.Count == 0 && System.IO.File.Exists(SessionEventsPath))
                {
                    List<Physics.Event> kept;
                    try
                    {
                        kept = EventIO.Load(SessionEventsPath);
                    }
                    catch (Exception unread)
                    {
                        // Said once in an editor's session while the file stays as it is: left as it was (for a newer
                        // RootView to read), it is read again at every script reload, and a warning at each would say
                        // nothing new. (session.json is written again at each reload: not part of what is compared.)
                        string said = unread.Message + "|" + WrittenAt(SessionEventsPath);
                        if (SessionState.GetString(UnreadKey, string.Empty) != said)
                        {
                            SessionState.SetString(UnreadKey, said);
                            Debug.LogWarning("RootView: the events kept from last time could not be read and were left out. " + unread.Message);
                        }
                        return;
                    }
                    SessionState.EraseString(UnreadKey); // read: a failure that comes back later is said again
                    if (kept.Count > 0)
                    {
                        // the dashes the events are drawn with; without them, drawn plain, and the events kept all the same
                        try
                        {
                            EnsureLineStyles();
                        }
                        catch (Exception failure)
                        {
                            Debug.LogWarning("RootView: ROOT's line styles could not be read; lines are drawn plain. " + failure.Message);
                        }
                        EventPlayer.Restore(kept, session.Index);
                        if (session.Index >= 0)
                        {
                            EventPlayer.Seek(session.Clock);
                            EventPlayer.RestorePlayedThrough(session.PlayedThrough); // not a time sought by hand
                            if (session.Playing) Play();
                        }
                        else EventQueue.Clear(); // they were kept, but none was being shown
                    }
                }
            }
            catch (Exception failure)
            {
                Debug.LogWarning("RootView: the events kept from last time could not be read and were left out. " + failure.Message);
            }
            finally
            {
                // The file holds what is kept now — or, unread, is left as it was: written again only once the events change.
                savedVersion = EventPlayer.Version;
            }
        }

        private const string UnreadKey = "RootView.Session.Unread";

        private static long WrittenAt(string path)
        {
            try
            {
                return System.IO.File.Exists(path) ? System.IO.File.GetLastWriteTimeUtc(path).Ticks : 0;
            }
            catch (Exception)
            {
                return 0;
            }
        }
    }
}
