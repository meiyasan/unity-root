using System;
using System.Reflection;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// Tells <see cref="ViewScale"/> how far the Game view shrinks what its camera draws: a 4K
    /// resolution shown at 0.47× is 2.1 drawn pixels to one of the screen's. Unity says it nowhere
    /// in public, so it is read from the Game view's own fields (the size it draws at, the zoom it
    /// shows it with); if they are not found, nothing is changed.
    /// </summary>
    [InitializeOnLoad]
    internal static class GameViewScale
    {
        private const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly Type GameViewType = Type.GetType("UnityEditor.GameView,UnityEditor");
        private static readonly PropertyInfo RenderSize = GameViewType?.GetProperty("targetRenderSize", Own);
        private static readonly PropertyInfo ShownSize = GameViewType?.GetProperty("targetSize", Own);
        private static readonly FieldInfo ZoomArea = GameViewType?.GetField("m_ZoomArea", Own);
        private static PropertyInfo zoomScale;

        // the Game views, looked for again now and then rather than at every camera of every frame
        private static UnityEngine.Object[] views = new UnityEngine.Object[0];
        private static double lookedAt = -1;

        static GameViewScale()
        {
            if (RenderSize == null || ShownSize == null || ZoomArea == null) return;
            ViewScale.GameView = Of;
        }

        /// <summary>Drawn pixels to one of the screen's in the Game view the camera draws into; 1 if none is found.</summary>
        private static float Of(Camera camera)
        {
            if (EditorApplication.timeSinceStartup - lookedAt > 1.0 || views.Length == 0)
            {
                views = Resources.FindObjectsOfTypeAll(GameViewType);
                lookedAt = EditorApplication.timeSinceStartup;
            }
            foreach (UnityEngine.Object view in views)
            {
                if (view == null) continue;
                try
                {
                    var drawn = (Vector2)RenderSize.GetValue(view);
                    // the view this camera draws into: the one drawing at its size
                    if (Mathf.Abs(drawn.x - camera.pixelWidth) > 1f || Mathf.Abs(drawn.y - camera.pixelHeight) > 1f) continue;
                    var shown = (Vector2)ShownSize.GetValue(view);
                    object area = ZoomArea.GetValue(view);
                    if (area == null) continue;
                    zoomScale ??= area.GetType().GetProperty("scale", Own);
                    var zoom = (Vector2)zoomScale.GetValue(area);
                    // the image as it shows, in the screen's pixels: the Game view's scale counts them, not
                    // points (4K at 0.47× is 1805 pixels across, 902 points on a Retina screen)
                    float onScreen = shown.y * zoom.y;
                    return onScreen > 1f ? drawn.y / onScreen : 1f;
                }
                catch (Exception)
                {
                    return 1f; // another version of the editor: leave the marks as they are
                }
            }
            return 1f;
        }
    }
}
