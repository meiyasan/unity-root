using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;

namespace RootView.Bridge
{
    /// <summary>
    /// The variables a bridge runs with, over the editor's own, by the bridge's path: set by the editor for the bridge to the
    /// ROOT it found (that ROOT's environment: a conda environment's, with its compiler on PATH), read by
    /// <see cref="BridgeClient"/> and <see cref="BridgeSession"/> as they start it. A bridge with none runs in the editor's.
    /// </summary>
    public static class BridgeEnvironment
    {
        private static readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, string>> byBridge =
            new ConcurrentDictionary<string, IReadOnlyDictionary<string, string>>();

        /// <summary>The variables the bridge at <paramref name="bridgePath"/> runs with; null or empty: the editor's alone.</summary>
        public static void Set(string bridgePath, IReadOnlyDictionary<string, string> variables)
        {
            if (string.IsNullOrEmpty(bridgePath)) return;
            if (variables == null || variables.Count == 0) byBridge.TryRemove(bridgePath, out _);
            else byBridge[bridgePath] = variables;
        }

        /// <summary>What the bridge at <paramref name="bridgePath"/> runs with, over the editor's; null: nothing.</summary>
        public static IReadOnlyDictionary<string, string> Of(string bridgePath) =>
            !string.IsNullOrEmpty(bridgePath) && byBridge.TryGetValue(bridgePath, out IReadOnlyDictionary<string, string> variables) ? variables : null;

        internal static void Apply(string bridgePath, ProcessStartInfo start)
        {
            IReadOnlyDictionary<string, string> variables = Of(bridgePath);
            if (variables == null) return;
            foreach (KeyValuePair<string, string> pair in variables) start.Environment[pair.Key] = pair.Value;
        }
    }
}
