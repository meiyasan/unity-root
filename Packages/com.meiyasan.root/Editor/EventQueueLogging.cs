using RootView.Physics;
using UnityEditor;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// Reports sinks that throw. The physics assembly has no engine reference and cannot log, so it
    /// raises <see cref="EventQueue.SinkFailed"/> and carries on with the other sinks; this is
    /// where the failure becomes visible. So is a file whose numbers in the order of the hits do not
    /// add up (<see cref="Verdict.Mismatched"/>): a warning, once for the file.
    /// </summary>
    [InitializeOnLoad]
    internal static class EventQueueLogging
    {
        static EventQueueLogging()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return; // an asset import worker: nothing of RootView runs there (see ToolchainSettings.Save)
            EventQueue.SinkFailed -= Report;
            EventQueue.SinkFailed += Report;
            Verdict.Mismatched -= SayMismatch;
            Verdict.Mismatched += SayMismatch;
        }

        private static void SayMismatch(string mismatch) => Debug.LogWarning("RootView: " + mismatch);

        private static void Report(IEventSink sink, System.Exception failure)
        {
            Debug.LogError($"RootView: {sink.GetType().Name} failed while handling an event and was skipped.\n{failure}",
                sink as Object);
        }
    }
}
