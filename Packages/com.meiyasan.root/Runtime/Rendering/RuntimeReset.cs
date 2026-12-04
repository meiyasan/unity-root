using RootView.Physics;
using UnityEngine;

namespace RootView.Rendering
{
    /// <summary>
    /// What is static put back where a fresh start has it, before anything of a play session begins:
    /// with "Enter Play Mode" set to keep the scripts loaded, statics are not reset by Unity, and a
    /// camera or a shader setting left from the editor's own session came into play with them.
    /// Here too, in a built player, what a failing drawing of an event says is written to the log:
    /// in the editor a class of its own does it; in a build nothing did, and the failure was silent.
    /// </summary>
    internal static class RuntimeReset
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            DetectorGrid.NotFor = null;
#if !UNITY_EDITOR
            EventQueue.SinkFailed -= Report;
            EventQueue.SinkFailed += Report;
#endif
        }

#if !UNITY_EDITOR
        private static void Report(IEventSink sink, System.Exception failure)
        {
            Debug.LogWarning($"RootView: {sink?.GetType().Name ?? "a drawing"} failed while handling an event and was skipped.");
            Debug.LogException(failure);
        }
#endif
    }
}
