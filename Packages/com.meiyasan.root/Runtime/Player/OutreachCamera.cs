using RootView.Physics;
using RootView.Rendering;
using UnityEngine;

namespace RootView.Player
{
    /// <summary>
    /// The camera turned round the collision in play (<see cref="PlayControls.CameraMode.Orbit"/>): a drag
    /// in the picture turns it, the wheel brings it nearer or further toward what the pointer is on (the point under
    /// the pointer stays under it, and the camera then turns round it), and a click still picks a part. In
    /// attract mode (<see cref="PlayControls.CameraMode.Attract"/>) it turns by itself while the events
    /// follow one another; a drag, the wheel or a key of the walk ends attract mode. Walking the figure
    /// (<see cref="PlayControls.CameraMode.Walk"/>), it leaves the camera to the figure.
    ///
    /// Placed on the camera of an outreach scene (for a screen at an open day), it also shows the
    /// detector in the outreach look, and play begins in attract mode. Play adds it to the camera of any
    /// other scene, for its Orbit mode alone.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Camera))]
    [DisallowMultipleComponent]
    public sealed class OutreachCamera : MonoBehaviour
    {
        [Tooltip("Degrees a second the camera turns round the event in attract mode, about the vertical. 0: it stands still.")]
        public float DegreesPerSecond = 5f;
        [Tooltip("Degrees above the horizontal it looks down from, to begin with.")]
        public float Elevation = 18f;
        [Tooltip("Metres from the interaction point to begin with; 0: from the detector's size.")]
        public float Distance;
        [Tooltip("In play mode, begin in attract mode: the camera turning and the events played one after another.")]
        public bool PlayEvents = true;
        [Tooltip("Degrees of turn per pixel dragged.")]
        public float DragSpeed = 0.25f;

        /// <summary>Added by play to a camera of a scene that is not an outreach scene: the look is not switched, attract mode not begun.</summary>
        [System.NonSerialized] public bool AddedInPlay;

        private float azimuth = 40f, elevation = float.NaN, distance;
        // Where the camera turns round, from the collision: moved by the wheel toward the pointer; none at Home and in
        // attract mode, which turn round the collision.
        private Vector3 offset;
        private bool switched, started, dragging, pressedHere;

        /// <summary>The look was switched on by an outreach scene's camera (the editor keeps it, and puts its icons away, as for a switch by hand).</summary>
        public static event System.Action<OutreachDisplay> SwitchedLookOn;

        // Whether this scene's look was switched on already. In the editor, for as long as it is open: the
        // component is made anew at every script reload and at every start and end of play, and switched the
        // look back on each time — a look turned off by hand did not stay off. (A build switches it on as it loads.)
        private bool Switched
        {
            get
            {
#if UNITY_EDITOR
                if (!switched) switched = UnityEditor.SessionState.GetBool(SwitchedKey, false);
#endif
                return switched;
            }
            set
            {
                switched = value;
#if UNITY_EDITOR
                UnityEditor.SessionState.SetBool(SwitchedKey, value);
#endif
            }
        }

#if UNITY_EDITOR
        private string SwitchedKey => "RootView.OutreachCamera.LookSwitched:" + gameObject.scene.path + ":" + name;
#endif
        private Vector2 pressedAt;
        private PlayControls.CameraMode lastMode = PlayControls.CameraMode.Orbit; // (begun in Orbit: from the fitting distance, not the camera's place)

        /// <summary>Back to the view it began with: the collision from the fitting distance (the bar's view button, H).</summary>
        public void Home()
        {
            elevation = float.NaN;
            offset = Vector3.zero;
        }

        private static DetectorRenderer Detector
        {
            get
            {
                foreach (DetectorRenderer one in DetectorRenderer.All)
                    if (one != null && one.LastReport != null && one.LastReport.Loaded && one.LastReport.SolidsDrawn > 0) return one;
                return null;
            }
        }

        // The central detector, not its 100 m of beamline: from twice its width across the beam.
        private float Fitting(DetectorRenderer detector)
        {
            if (Distance > 0) return Distance;
            DetectorRenderer.Report report = detector.LastReport;
            double across = System.Math.Max(report.DetectorMax.X - report.DetectorMin.X, report.DetectorMax.Y - report.DetectorMin.Y);
            return Mathf.Clamp((float)(across * DetectorFrame.MetresPerCentimetre) * 2.1f, 2f, 200f);
        }

        private static Vector3 Centre(DetectorRenderer detector)
        {
            DetectorView view = detector.GetComponent<DetectorView>();
            return view != null && InteractionPoint.TryFind(EventQueue.Current, out Vec3 point) ? view.DetectorToWorld(point) : detector.transform.position;
        }

        private void Update()
        {
            DetectorRenderer detector = Detector;
            if (detector == null) return;
            // The look is switched on once for an outreach scene; turned off by hand, it stays off.
            if (!AddedInPlay && !Switched)
            {
                OutreachDisplay display = detector.GetComponent<OutreachDisplay>();
                if (display == null) return; // the editor adds it, with the user's look, in a moment
                Switched = true;
                if (!display.Look.On)
                {
                    display.Look.On = true;
                    display.Apply();
                    SwitchedLookOn?.Invoke(display);
                }
            }
            if (!Application.isPlaying) return;
            if (!started)
            {
                // once play has set the cameras up and chosen how the camera begins
                if (PlayDirector.Current == null || !PlayDirector.Current.Ready) return;
                started = true;
                if (!AddedInPlay && PlayEvents && EventPlayer.Events.Count > 0) PlayControls.Camera = PlayControls.CameraMode.Attract;
            }
            PlayControls.CameraMode mode = PlayControls.Camera;
            Vector3 centre = Centre(detector);
            if (mode != lastMode)
            {
                // into Orbit or Attract from walking: on from where the camera is, looking at the collision
                if (lastMode == PlayControls.CameraMode.Walk && mode != PlayControls.CameraMode.Walk) TakeOver(centre, detector);
                lastMode = mode;
                dragging = pressedHere = false;
            }
            if (mode == PlayControls.CameraMode.Walk) return;
            PlayInput input = PlayInput.Read();
            if (input.Home) Home();
            if (float.IsNaN(elevation)) { azimuth = 40f; elevation = Elevation; distance = Fitting(detector); }

            bool overDisplay = PlayDirector.Current != null && PlayDirector.Current.Panel != null && PlayDirector.Current.Panel.Covers(input.Pointer);
            bool held = input.LeftHeld || input.RightHeld;
            if (held && !pressedHere && !dragging && (input.LeftPressed || input.RightHeld) && !overDisplay) { pressedHere = true; pressedAt = input.Pointer; }
            if (!held) { pressedHere = false; dragging = false; }
            // a drag (past a few pixels, so that a click still picks a part) turns the camera
            if (pressedHere && !dragging && (input.Pointer - pressedAt).magnitude > 6f) dragging = true;
            bool zoom = !overDisplay && Mathf.Abs(input.Zoom) > 0.01f;
            bool walkKeys = input.Move.sqrMagnitude > 0.01f || Mathf.Abs(input.Rise) > 0.01f;
            if (mode == PlayControls.CameraMode.Attract && (dragging || zoom || walkKeys))
            {
                PlayControls.Camera = PlayControls.CameraMode.Orbit; // the user's hand ends attract mode
                lastMode = PlayControls.CameraMode.Orbit;
            }
            if (dragging)
            {
                azimuth = Mathf.Repeat(azimuth + input.PointerDelta.x * DragSpeed, 360f);
                elevation = Mathf.Clamp(elevation - input.PointerDelta.y * DragSpeed, -85f, 85f);
            }
            Quaternion look = Quaternion.Euler(elevation, azimuth, 0f);
            if (zoom)
            {
                float zoomed = input.Zoomed(distance, 0.3f, 400f);
                offset = ZoomedOffset(centre, offset, look, distance, zoomed / distance, GetComponent<Camera>(), input.Pointer);
                distance = zoomed;
            }
            if (PlayControls.Camera == PlayControls.CameraMode.Attract)
            {
                azimuth = Mathf.Repeat(azimuth + DegreesPerSecond * Time.unscaledDeltaTime, 360f);
                offset = Vector3.zero; // attract mode turns round the collision
                look = Quaternion.Euler(elevation, azimuth, 0f);
            }
            transform.SetPositionAndRotation(centre + offset - look * Vector3.forward * distance, look);
        }

        /// <summary>
        /// Where the camera turns round, from <paramref name="centre"/>, after the wheel brings it <paramref name="factor"/>
        /// times as far (below 1: nearer) toward what is under <paramref name="pointer"/> (screen pixels): the point the
        /// pointer's ray reaches at the depth of where it turned round, which stays under the pointer as the camera moves
        /// along that ray. The pointer outside the picture, or no camera: toward where it turned round, as before.
        /// </summary>
        public static Vector3 ZoomedOffset(Vector3 centre, Vector3 offset, Quaternion look, float distance, float factor, Camera camera, Vector2 pointer)
        {
            if (camera == null || factor <= 0f || Mathf.Approximately(factor, 1f)) return offset;
            Rect picture = camera.pixelRect;
            if (!picture.Contains(pointer)) return offset;
            Vector3 forward = look * Vector3.forward;
            Vector3 pivot = centre + offset;
            Vector3 eye = pivot - forward * distance;
            // the camera is where it is drawn from this frame: its ray, from the place it is about to be set to
            Ray ray = camera.ScreenPointToRay(pointer);
            Vector3 direction = Quaternion.Inverse(camera.transform.rotation) * ray.direction;
            direction = look * direction;
            float along = Vector3.Dot(direction, forward);
            if (along < 1e-3f) return offset;
            Vector3 aimed = eye + direction * (distance / along); // on the plane through the pivot, facing the camera
            return aimed + (pivot - aimed) * factor - centre;
        }

        // Turning round the collision from where the camera stands now.
        private void TakeOver(Vector3 centre, DetectorRenderer detector)
        {
            offset = Vector3.zero;
            Vector3 from = transform.position - centre;
            float d = from.magnitude;
            if (d < 0.05f) { elevation = Elevation; distance = Fitting(detector); return; }
            distance = d;
            Vector3 towards = -from / d;
            azimuth = Mathf.Atan2(towards.x, towards.z) * Mathf.Rad2Deg;
            elevation = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(towards.y, -1f, 1f)) * Mathf.Rad2Deg, -85f, 85f);
        }
    }
}
