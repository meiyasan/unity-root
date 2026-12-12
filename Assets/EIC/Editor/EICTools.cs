using RootView.EditorTools;
using UnityEditor;

namespace EIC
{
    /// <summary>
    /// The EIC's programs, registered with RootView's toolchain as the editor loads: what the pipeline's steps run
    /// (npsim, timeframe_builder, eicrecon) and what npsim runs (ddsim). RootView looks for them as for its own tools, only
    /// to say whether they are found and where; they run through the pipeline's runner, inside eic-shell or through Run in.
    /// </summary>
    [InitializeOnLoad]
    internal static class EICTools
    {
        /// <summary>The programs registered, each under the key its step names (<see cref="RootView.Rendering.PipelineStep.Program"/>).</summary>
        internal static readonly ToolSpec[] Programs =
        {
            new ToolSpec { Key = "eicrecon", Executable = "eicrecon", VersionArgs = new[] { "--version" }, Owner = "EIC",
                           Purpose = "the EIC's reconstruction: the pipeline's Reconstruct (in eic-shell)" },
            new ToolSpec { Key = "npsim", Executable = "npsim", Owner = "EIC",
                           Purpose = "simulates generated events in ePIC: the pipeline's Simulate (in eic-shell)" },
            new ToolSpec { Key = "ddsim", Executable = "ddsim", Owner = "EIC",
                           Purpose = "DD4hep's simulation, which npsim runs (in eic-shell)" },
            new ToolSpec { Key = "timeframe_builder", Executable = "timeframe_builder", Owner = "EIC",
                           Purpose = "lays the noise over the simulation in frames of time: the pipeline's Merge (in eic-shell)" },
        };

        static EICTools()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            foreach (ToolSpec program in Programs) Toolchain.Register(program);
        }
    }
}
