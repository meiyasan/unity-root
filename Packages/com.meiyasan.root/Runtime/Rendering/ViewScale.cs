using UnityEngine;
using UnityEngine.Rendering;

namespace RootView.Rendering
{
    /// <summary>
    /// How many pixels of what a camera draws make one pixel of the screen it is seen on, for the
    /// marks sized in pixels (hits, tracks, the vertex): they are drawn that much larger, so they look
    /// the same size, and as bright, whatever the camera draws at.
    ///
    /// Two cases: a picture saved larger than the view it is of (<see cref="Picture"/>), and the
    /// editor's Game view showing a large resolution shrunk into its window (4K at 0.47×: a 7-pixel
    /// hit there was 3 pixels on the screen, half averaged away into the black, where the Scene view
    /// drew it at 7). A built player draws at the screen's own size: nothing to make up for.
    /// </summary>
    public static class ViewScale
    {
        private static readonly int PictureScaleId = Shader.PropertyToID("_RVPictureScale");

        /// <summary>The picture being saved: how many of its pixels make one of the view's; 0 while none is.</summary>
        public static float Picture;

        /// <summary>
        /// The editor's say on a camera drawing into its Game view: how many drawn pixels make one of
        /// the screen's there (above 1 when the view is shrunk). Null in a built player.
        /// </summary>
        public static System.Func<Camera, float> GameView;

        /// <summary>The scale a camera's marks are drawn with: the picture's while one is taken, else the Game view's for its camera, else none (0).</summary>
        public static float Of(Camera camera)
        {
            if (Picture > 0f) return Picture;
            if (camera == null || camera.cameraType != CameraType.Game || camera.targetTexture != null || GameView == null) return 0f;
            float shrink = GameView(camera);
            return shrink > 1.01f ? shrink : 0f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Listen()
        {
            Picture = 0f; // a picture's own, left on if its taking was cut short
            Shader.SetGlobalFloat(PictureScaleId, 0f);
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void ListenInEditor()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }
#endif

        // Each camera its own: the Scene view and the Game view draw in the same frame.
        private static void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera) =>
            Shader.SetGlobalFloat(PictureScaleId, Of(camera));
    }
}
