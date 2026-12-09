using RootView.Physics;
using RootView.Rendering;
using UnityEngine;

namespace RootView.Player
{
    /// <summary>
    /// Sets a detector up to be played: when play begins it finds the detector that is shown, makes
    /// its human figure walkable (<see cref="PlayableHuman"/>), puts a camera behind the figure, and
    /// shows the panel (<see cref="PlayPanel"/>) that sets the view as the Scene view's overlay does
    /// in the editor (or a project's own display in its place, through <see cref="Begun"/>). Nothing
    /// has to be placed in a scene for it; when play ends it takes it all away.
    /// </summary>
    public sealed class PlayDirector : MonoBehaviour
    {
        public static PlayDirector Current { get; private set; }

        public DetectorRenderer Detector { get; private set; }
        public DetectorView View { get; private set; }
        public TrackLayer Tracks { get; private set; }
        public PlayableHuman Human { get; private set; }
        public DetectorCut HumanCut { get; private set; }
        public Camera Camera { get; private set; }

        private bool madeCamera, madeFigure, madeRig, madeOrbit, ready;
        private OutreachCamera orbit;

        /// <summary>True in an outreach scene (its camera an <see cref="OutreachCamera"/>): play begins in attract mode rather than walking.</summary>
        public bool Kiosk { get; private set; }

        /// <summary>What turns the camera round the collision (Orbit, Attract).</summary>
        public OutreachCamera Orbit => orbit;

        /// <summary>Whether the detector, the figure and the cameras are set up for play.</summary>
        public bool Ready => ready;

        // Only in a scene that shows a detector or is an experiment's: a project that merely has the package
        // gets no panel and no keys of RootView's in its own scenes. Looked at again for every scene loaded.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Begin()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
            BeginIfMeant();
        }

        private static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode) => BeginIfMeant();

        private static void BeginIfMeant()
        {
            if (Current != null) return;
#if !UNITY_EDITOR
            // (In the editor it always begins: the detector its windows show is put into play a moment later.)
            if (DetectorRenderer.All.Count == 0
                && Object.FindFirstObjectByType<DetectorRenderer>(FindObjectsInactive.Include) == null
                && Object.FindFirstObjectByType<ExperimentScene>(FindObjectsInactive.Include) == null) return;
#endif
            var host = new GameObject("RootView play");
            Current = host.AddComponent<PlayDirector>();
            host.AddComponent<PlayPanel>();
            PlayControls.RecallEndChoice();
            Begun?.Invoke(Current);
        }

        /// <summary>
        /// Told when play has been set up, the panel made: a project's own display (a HUD) takes the
        /// panel's place here (<see cref="PlayPanel.DrawnBy"/>) and adds what it needs to the host.
        /// </summary>
        public static event System.Action<PlayDirector> Begun;

        /// <summary>The panel drawn over the game (its drawing given over to another display, or not).</summary>
        public PlayPanel Panel => GetComponent<PlayPanel>();

        private void Update()
        {
            // The detector may be shown a moment after play begins: looked for until it is there.
            if (!ready) SetUp();

            // The event player's clock: in play it is the game's time that passes.
            EventPlayer.Listen();
            PlayInput input = PlayInput.Read();
            if (input.PlayPause)
            {
                if (EventPlayer.Playing) EventPlayer.Pause();
                else EventPlayer.Play();
            }
            if (input.NextEvent) EventPlayer.Next();
            if (input.NextCamera) PlayControls.Camera = (PlayControls.CameraMode)(((int)PlayControls.Camera + 1) % PlayControls.CameraNames.Length);
            if (input.ToggleNames) PlayControls.ShowNames = !PlayControls.ShowNames;
            if (input.ToggleField) PlayControls.FieldShown = !PlayControls.FieldShown;
            if (input.PreviousEvent) EventPlayer.Previous();
            EventPlayer.Advance(Mathf.Min(Time.unscaledDeltaTime, 0.25f));
        }

        private void SetUp()
        {
            DetectorRenderer shown = null;
            foreach (DetectorRenderer candidate in DetectorRenderer.All)
                if (candidate != null && candidate.LastReport != null && candidate.LastReport.Loaded && candidate.LastReport.SolidsDrawn > 0) shown = candidate;
            if (shown == null) return;
            Detector = shown;
            View = shown.GetComponent<DetectorView>();
            if (View == null) View = shown.gameObject.AddComponent<DetectorView>();
            // What draws the events' tracks, on the detector so that they land where it is.
            Tracks = shown.GetComponent<TrackLayer>();
            if (Tracks == null) Tracks = shown.gameObject.AddComponent<TrackLayer>();
            if (shown.GetComponent<HitLayer>() == null) shown.gameObject.AddComponent<HitLayer>();

            ScaleFigure figure = shown.GetComponentInChildren<ScaleFigure>(true);
            if (figure == null)
            {
                // In the editor the figure is stood beside the detector when a geometry is opened; a
                // detector that comes without one gets one here, on its floor beside it.
                var body = new GameObject("Human figure");
                body.transform.SetParent(shown.transform, false);
                figure = body.AddComponent<ScaleFigure>();
                Bounds bounds = shown.LastReport.WorldBounds;
                body.transform.position = new Vector3(bounds.center.x + 0.3f * bounds.size.x + 1f, bounds.min.y, bounds.center.z);
                madeFigure = true;
            }
            ready = true;
            Camera = Camera.main;
            // An outreach scene's camera turns round the collision; play there begins in attract mode,
            // and the figure is walked only when asked for (PlayControls.Camera).
            Kiosk = Camera != null && Camera.GetComponent<OutreachCamera>() != null;
            HumanCut = figure.GetComponent<DetectorCut>();
            if (HumanCut == null)
            {
                HumanCut = figure.gameObject.AddComponent<DetectorCut>();
                HumanCut.enabled = false;
                HumanCut.Radius = 1.5f;
                HumanCut.Centre = new Vector3(0f, 0.5f * figure.Height, 0f);
            }

            Camera = Camera.main;
            if (Camera == null)
            {
                var eye = new GameObject("RootView play camera");
                Camera = eye.AddComponent<Camera>();
                eye.tag = "MainCamera";
                madeCamera = true;
            }
            Camera.nearClipPlane = 0.05f;
            Camera.farClipPlane = Mathf.Max(Camera.farClipPlane, 4f * shown.LastReport.WorldBounds.size.magnitude + 100f);
            // Turned round the collision (Orbit, Attract): the outreach scene's own camera, or one added for play.
            orbit = Camera.GetComponent<OutreachCamera>();
            if (orbit == null)
            {
                orbit = Camera.gameObject.AddComponent<OutreachCamera>();
                orbit.AddedInPlay = true;
                madeOrbit = true;
            }
            PlayControls.Camera = Kiosk ? PlayControls.CameraMode.Orbit : PlayControls.CameraMode.Walk;
            // Smoothed edges in the game, as in the Scene view: URP's own SMAA, which needs the camera's
            // post-processing; switched on for that alone, the volumes placed in the scene are kept out of it.
            // (The project's own default profile still applies with it — its tonemapping, bloom, vignette —
            // as it does in the Scene view while its effects are on: the same colours come out a little
            // greyer there than in a view without post-processing.)
            var cameraData = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(Camera);
            if (cameraData != null && EdgeSmoothing.On && !Kiosk)
            {
                if (!cameraData.renderPostProcessing)
                {
                    cameraData.renderPostProcessing = true;
                    cameraData.volumeLayerMask = 0;
                }
                cameraData.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                cameraData.antialiasingQuality = UnityEngine.Rendering.Universal.AntialiasingQuality.High;
            }

            Human = figure.GetComponent<PlayableHuman>();
            if (Human == null) Human = figure.gameObject.AddComponent<PlayableHuman>();
            Human.Follower = Camera;
            // The camera's own component places it: seen on the camera, set there, kept if it was put there in the editor.
            PlayerCamera rig = Camera.GetComponent<PlayerCamera>();
            if (rig == null)
            {
                rig = Camera.gameObject.AddComponent<PlayerCamera>();
                madeRig = true;
            }
            rig.Player = Human;
            bool chosenInEditor = !madeRig;
            // Looking past the figure at the middle of the detector, from far enough to see both.
            Vector3 toDetector = View.transform.position - Human.Focus;
            Human.LookAlong(new Vector3(toDetector.x, -0.25f * toDetector.magnitude, toDetector.z));
            if (!chosenInEditor) Human.Distance = Mathf.Clamp(0.9f * toDetector.magnitude, 4f, 12f);
            Human.PlaceCamera();
        }

        private void OnDestroy()
        {
            // The figure outlives play (it belongs to the detector): what was added to it does not.
            if (Human != null)
            {
                if (madeFigure) Destroy(Human.gameObject);
                else DestroyImmediate(Human);
            }
            if (madeOrbit && orbit != null) Destroy(orbit);
            if (madeCamera && Camera != null) Destroy(Camera.gameObject);
            if (Current == this) PlayControls.Camera = PlayControls.CameraMode.Orbit; // attract mode's event settings put back
            if (Current == this) Current = null;
        }
    }
}
