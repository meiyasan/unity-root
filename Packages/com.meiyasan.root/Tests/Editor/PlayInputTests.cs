using NUnit.Framework;
using RootView.Player;
using UnityEngine;

namespace RootView.Tests
{
    /// <summary>
    /// Walking the figure in play mode: the mouse is the user's, and the view turns only for a drag
    /// that began in the game.
    /// </summary>
    public sealed class PlayInputTests
    {
        private static PlayInput Drag(bool held, float pixels) => new PlayInput { Available = true, LeftHeld = held, LeftPressed = held, PointerDelta = new Vector2(pixels, 0) };

        [Test]
        public void TheViewTurnsOnlyForADragBegunInTheGame()
        {
            var figure = new GameObject("test figure") { hideFlags = HideFlags.HideAndDontSave };
            CursorLockMode lockedBefore = Cursor.lockState;
            bool visibleBefore = Cursor.visible;
            try
            {
                var human = figure.AddComponent<PlayableHuman>();
                human.enabled = false; // stepped by hand here, not by the editor's updates
                human.Yaw = 0;

                // The pointer moving with no button held looks nowhere.
                human.AcceptsPointer = true;
                human.Step(new PlayInput { Available = true, PointerDelta = new Vector2(200, 0) }, 0.016f);
                Assert.AreEqual(0f, human.Yaw, "moving the mouse alone does not turn the view");

                // A drag begun over a panel is the panel's, even once it has strayed off it.
                human.AcceptsPointer = false;
                human.Step(Drag(true, 0), 0.016f);
                human.AcceptsPointer = true;
                human.Step(Drag(true, 100), 0.016f);
                Assert.IsFalse(human.Looking);
                Assert.AreEqual(0f, human.Yaw, "a drag begun on a panel does not turn the view");
                human.Step(Drag(false, 0), 0.016f);

                // A drag begun in the game turns it, and goes on doing so over a panel.
                human.Step(Drag(true, 0), 0.016f);
                Assert.IsTrue(human.Looking);
                human.Step(Drag(true, 100), 0.016f);
                Assert.AreEqual(100 * human.LookSpeed, human.Yaw, 1e-4f, "a drag begun in the game turns the view");
                human.AcceptsPointer = false;
                human.Step(Drag(true, 100), 0.016f);
                Assert.AreEqual(200 * human.LookSpeed, human.Yaw, 1e-4f, "and still does when it passes over a panel");

                // Let go: it stops.
                human.Step(Drag(false, 0), 0.016f);
                human.Step(new PlayInput { Available = true, PointerDelta = new Vector2(100, 0) }, 0.016f);
                Assert.IsFalse(human.Looking);
                Assert.AreEqual(200 * human.LookSpeed, human.Yaw, 1e-4f);

                Assert.AreEqual(CursorLockMode.None, Cursor.lockState, "the mouse is never held");
                Assert.IsTrue(Cursor.visible, "nor hidden");
            }
            finally
            {
                Object.DestroyImmediate(figure);
                Cursor.lockState = lockedBefore;
                Cursor.visible = visibleBefore;
            }
        }
        /// <summary>
        /// The Orbit camera's wheel brings it nearer toward what the pointer is on, not toward the collision: the point
        /// under the pointer stays under it, and the camera turns round it after. The pointer at the middle of the picture
        /// zooms as before; outside the picture, too.
        /// </summary>
        [Test]
        public void TheWheelZoomsTowardWhatThePointerIsOn()
        {
            var holder = new GameObject("test camera") { hideFlags = HideFlags.HideAndDontSave };
            var picture = new RenderTexture(400, 200, 16);
            try
            {
                Camera camera = holder.AddComponent<Camera>();
                camera.targetTexture = picture;
                camera.fieldOfView = 60f;
                Vector3 centre = new Vector3(1f, 2f, 3f);
                Quaternion look = Quaternion.Euler(18f, 40f, 0f);
                const float distance = 10f;
                holder.transform.SetPositionAndRotation(centre - look * Vector3.forward * distance, look);

                var pointer = new Vector2(320f, 60f);
                Ray ray = camera.ScreenPointToRay(pointer);
                Vector3 eye = holder.transform.position; // the ray's own origin is on the near plane
                Vector3 under = eye + ray.direction * (distance / Vector3.Dot(ray.direction, look * Vector3.forward));
                Vector3 offset = OutreachCamera.ZoomedOffset(centre, Vector3.zero, look, distance, 0.5f, camera, pointer);
                Assert.That(offset.magnitude, Is.GreaterThan(0.1f), "the pivot moved toward the pointer");
                holder.transform.SetPositionAndRotation(centre + offset - look * Vector3.forward * distance * 0.5f, look);
                Vector3 seen = camera.WorldToScreenPoint(under);
                Assert.That(Vector2.Distance(seen, pointer), Is.LessThan(0.01f), "what was under the pointer still is");
                Assert.That(Vector3.Distance(holder.transform.position, under), Is.EqualTo(Vector3.Distance(eye, under) * 0.5f).Within(1e-3f), "half as far from it");

                holder.transform.SetPositionAndRotation(centre - look * Vector3.forward * distance, look);
                Assert.That(OutreachCamera.ZoomedOffset(centre, Vector3.zero, look, distance, 0.5f, camera, new Vector2(200f, 100f)).magnitude, Is.LessThan(1e-3f), "the middle: toward the collision");
                Assert.That(OutreachCamera.ZoomedOffset(centre, Vector3.one, look, distance, 0.5f, camera, new Vector2(-5f, 50f)), Is.EqualTo(Vector3.one), "outside the picture: unchanged");
            }
            finally
            {
                Object.DestroyImmediate(holder);
                Object.DestroyImmediate(picture);
            }
        }
    }
}
