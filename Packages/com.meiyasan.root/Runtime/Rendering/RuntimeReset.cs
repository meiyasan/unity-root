using RootView.Physics;
using UnityEngine;

namespace RootView.Rendering
{
    /// <summary>
    /// What is static put back where a fresh start has it, before anything of a play session begins:
    /// with "Enter Play Mode" set to keep the scripts loaded, statics are not reset by Unity, and a
    /// camera or a shader setting left from the editor's own session came into play with them.
    /// Here too, in a built player, what a failing drawing of an event says is written to the log:
    /// in the editor a class of its own does it; in a build nothing did, and the failure was silent. So is
    /// a file whose numbers in the order of the hits do not add up (<see cref="Verdict.Mismatched"/>), once for the file.
    /// And in the editor, before the scripts are loaded again, what the statics hold that Unity does not
    /// collect (textures and a material nothing in a scene owns) is given back: each reload left one of each behind.
    /// </summary>
    internal static class RuntimeReset
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            DetectorGrid.NotFor = null;
            Shader.SetGlobalFloat(PictureScale, 0f); // a picture's own, left on if its taking was cut short
#if !UNITY_EDITOR
            EventQueue.SinkFailed -= Report;
            EventQueue.SinkFailed += Report;
            Verdict.Mismatched -= SayMismatch;
            Verdict.Mismatched += SayMismatch;
#endif
        }

        private static readonly int PictureScale = Shader.PropertyToID("_RVPictureScale");

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void ReleaseBeforeReload()
        {
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= Release;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Release;
        }

        private static void Release()
        {
            RootPalette.Release();
            ScoredMaps.Release();
            PlotPainter.Release();
            OutreachDisplay.Release();
            EdgeSmoothing.Release();
        }
#endif

#if !UNITY_EDITOR
        private static void Report(IEventSink sink, System.Exception failure)
        {
            Debug.LogWarning($"RootView: {sink?.GetType().Name ?? "a drawing"} failed while handling an event and was skipped.");
            Debug.LogException(failure);
        }

        private static void SayMismatch(string mismatch) => Debug.LogWarning("RootView: " + mismatch);
#endif
    }
}
