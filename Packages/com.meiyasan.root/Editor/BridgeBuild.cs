using System;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;

namespace RootView.EditorTools
{
    /// <summary>
    /// A bridge being built, off the editor's own thread: the build script runs for a minute or several,
    /// and the editor stays usable meanwhile, with the build in its background tasks (the spinner at the
    /// bottom right). One build at a time. What it wrote and whether it worked come back on the editor's
    /// thread, to whoever asked.
    /// </summary>
    [InitializeOnLoad]
    internal static class BridgeBuild
    {
        private const int TimeoutMs = 15 * 60 * 1000;

        private static Task<(bool Ok, string Log)> task;
        private static Action<bool, string> done;
        private static Process running;
        private static int progress = -1;

        /// <summary>True while a bridge is being built.</summary>
        public static bool Running => task != null;

        /// <summary>What is being built ("the bridge to ROOT"), while one is.</summary>
        public static string What { get; private set; }

        /// <summary>How many builds in the background have ended (this session of scripts): what is drawn of the bridges then changes.</summary>
        public static int Ended { get; private set; }

        static BridgeBuild()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
            // a build does not outlive the scripts that wait for it: stopped, to be asked for again
            AssemblyReloadEvents.beforeAssemblyReload -= Stop;
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.quitting -= Stop;
            EditorApplication.quitting += Stop;
        }

        /// <summary>Starts the build; false if one is already going. <paramref name="then"/> is called on the editor's thread.</summary>
        public static bool Start(string what, ProcessStartInfo start, Action<bool, string> then)
        {
            if (Running || start == null) return false;
            What = what;
            done = then;
            progress = Progress.Start("Building " + what, "The build script is running.", Progress.Options.Indefinite);
            task = Task.Run(() => Run(start));
            return true;
        }

        /// <summary>The build script run to its end (blocking: off the editor's thread, or where waiting is meant).</summary>
        public static (bool Ok, string Log) Run(ProcessStartInfo start)
        {
            var log = new StringBuilder();
            try
            {
                using (var process = new Process { StartInfo = start })
                {
                    process.OutputDataReceived += (_, e) => { if (e.Data != null) lock (log) log.AppendLine(e.Data); };
                    process.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (log) log.AppendLine(e.Data); };
                    process.Start();
                    running = process;
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    if (!process.WaitForExit(TimeoutMs))
                    {
                        Kill(process);
                        lock (log) return (false, log + "\nThe build did not finish within 15 minutes and was stopped.");
                    }
                    process.WaitForExit();
                    lock (log) return (process.ExitCode == 0, log.ToString());
                }
            }
            catch (Exception failure) when (failure is System.ComponentModel.Win32Exception || failure is InvalidOperationException)
            {
                lock (log) return (false, log + "\nCould not run the build script: " + failure.Message);
            }
            finally
            {
                running = null;
            }
        }

        // The script and what it started (cmake, ninja, the compiler): killing the script alone left those running.
        private static void Kill(Process process)
        {
            try
            {
                if (process.HasExited) return;
                try
                {
                    using (Process kill = Process.Start(new ProcessStartInfo { FileName = "/usr/bin/pkill", Arguments = "-P " + process.Id, UseShellExecute = false, CreateNoWindow = true }))
                        kill?.WaitForExit(2000);
                }
                catch (Exception failure) when (failure is System.ComponentModel.Win32Exception || failure is InvalidOperationException) { }
                process.Kill();
            }
            catch (Exception failure) when (failure is System.ComponentModel.Win32Exception || failure is InvalidOperationException) { }
        }

        private static void Stop()
        {
            Process process = running;
            if (process != null) Kill(process);
            if (progress >= 0 && Progress.Exists(progress)) Progress.Remove(progress);
            progress = -1;
            task = null;
            done = null;
        }

        private static void Poll()
        {
            if (task == null || !task.IsCompleted) return;
            (bool ok, string log) = task.Status == TaskStatus.RanToCompletion ? task.Result : (false, task.Exception != null ? task.Exception.GetBaseException().Message : "the build was stopped");
            Action<bool, string> then = done;
            task = null;
            done = null;
            if (progress >= 0 && Progress.Exists(progress)) Progress.Finish(progress, ok ? Progress.Status.Succeeded : Progress.Status.Failed);
            progress = -1;
            Ended++;
            FileLooks.Forget(); // the bridge's file as the build left it, not as it was seen before
            then?.Invoke(ok, log);
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }
    }
}
