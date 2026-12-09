using NUnit.Framework;
using RootView.Rendering;
using UnityEngine;

namespace RootView.Tests
{
    /// <summary>
    /// After the whole run, the scene the tests ran in is drawn with its own again. A test's detector, outreach
    /// display or event display, set up and taken down, leaves the shaders' numbers, the look's stand-ins and the
    /// experiment's settings as its own were — the glass off, the plain colours, no verdict — while the scene's are
    /// still on: the scene's say theirs once more, and the event on view is drawn with them.
    /// </summary>
    [SetUpFixture]
    public sealed class SceneAsItWas
    {
        [OneTimeTearDown]
        public void PutBack() => Reapply();

        /// <summary>
        /// The experiments' event displays, the scene's detectors and its outreach display say theirs again, and the
        /// event on view is drawn again with them — also after a cancelled run of the tests, whose leftovers are given
        /// back once the user's scenes are open again, with what was kept in the test runner's own scene (see
        /// KeptSessionsGivenBack). After a cancelled run, with two experiments' scenes open, the active scene's
        /// experiment is the one in use, even if the other scene was opened after it.
        /// </summary>
        internal static void Reapply()
        {
            // The noise, the verdict's layout, the status codes and the classes of each experiment, as it says them
            // when switched on: every open scene's (one loaded beside the active scene too), the active scene's last,
            // so that its experiment's are the ones in use.
            EventDisplay own = EventDisplay.OfActiveScene();
            foreach (EventDisplay one in Object.FindObjectsByType<EventDisplay>(FindObjectsSortMode.None))
                if (one != null && one != own) SwitchOffAndOn(one);
            SwitchOffAndOn(own);
            foreach (DetectorRenderer one in DetectorRenderer.All)
                if (one != null) one.ApplyOpacity();
            foreach (OutreachDisplay display in Object.FindObjectsByType<OutreachDisplay>(FindObjectsSortMode.None))
                if (display != null && display.On) display.Apply();
            // The event on view was drawn again as the user's events came back, before all this: its hits and tracks
            // are built once more, judged with the noise, coloured by the verdict and the truth.
            ParticleStyleTable.NotifyChanged();
        }

        private static void SwitchOffAndOn(EventDisplay display)
        {
            if (display == null || !display.isActiveAndEnabled) return;
            display.enabled = false;
            display.enabled = true;
        }
    }
}
