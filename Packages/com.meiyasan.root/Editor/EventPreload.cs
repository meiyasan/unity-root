using RootView.Physics;
using RootView.Rendering;
using UnityEditor;

namespace RootView.EditorTools
{
    /// <summary>
    /// The events before and after the one shown are made ready while the editor has nothing else to
    /// do — what of the detector each hit lies in (and each track point, while the detector is
    /// exploded), with the outreach look's towers which collections are a calorimeter's, and, while
    /// the stages are told apart by colour, how each one's reconstruction stands against its
    /// simulation (<see cref="RecoQuality"/>, kept for each event): the costly parts of showing an
    /// event — a few milliseconds at a time, so that going to the next or the previous does not wait,
    /// and playing events in turn does not stop at each. It runs in Play mode as well, where the
    /// events are presented.
    /// </summary>
    [InitializeOnLoad]
    public static class EventPreload
    {
        /// <summary>Milliseconds of each editor tick given to it.</summary>
        public const double SliceMs = 6;

        /// <summary>How many events were made ready ahead of time (for checking).</summary>
        public static int Prepared { get; private set; }

        /// <summary>How many events' reconstructions were held against their simulations ahead of time (for checking).</summary>
        public static int Judged { get; private set; }

        static EventPreload()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            // in Play mode too (where events are presented), but not while compiling or going in or out of it
            if (EditorApplication.isCompiling || (EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isPlaying)) return;
            var events = EventPlayer.Events;
            int at = EventPlayer.Index;
            if (at < 0 || events.Count < 2) return;
            DetectorRenderer detector = null;
            foreach (DetectorRenderer renderer in DetectorRenderer.All)
                if (renderer != null && renderer.Bundle != null) { detector = renderer; break; }
            if (detector == null) return;
            // with the outreach look's towers shown, which collections are a calorimeter's as well (the
            // detector's own display: none is added here, in Play mode least of all)
            OutreachDisplay display = detector.GetComponent<OutreachDisplay>();
            OutreachLayer towers = display != null && display.On && display.Look.Towers ? display.GetComponent<OutreachLayer>() : null;
            // the next first (where playing in turn goes), then the one before; one slice a tick
            for (int side = 0; side < 2; side++)
            {
                int k = side == 0 ? (at + 1) % events.Count : (at - 1 + events.Count) % events.Count;
                Event e = events[k];
                if (k == at) continue;
                if (!ExplodedPlaces.IsPlaced(e, detector))
                {
                    if (ExplodedPlaces.PlaceAhead(e, detector, SliceMs)) Prepared++;
                    return;
                }
                if (towers != null && !towers.IsPrepared(e))
                {
                    // a slice of it too: deciding a large event's calorimeters at once held the editor up some 90 ms
                    towers.Prepare(e, SliceMs);
                    return;
                }
                // what every layer asks first of an event while the stages are told apart: a few milliseconds of a large
                // reconstructed one, a tick of its own (once for an event, kept as long as it is)
                if (StageColours.On && !RecoQuality.IsWorkedOut(e))
                {
                    RecoQuality.Of(e);
                    Judged++;
                    return;
                }
            }
        }
    }
}
