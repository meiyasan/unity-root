using System.Collections.Generic;
using NUnit.Framework;
using RootView.Physics;
using RootView.Player;
using PlayerPrefs = UnityEngine.PlayerPrefs;

namespace RootView.Tests
{
    /// <summary>
    /// What the controls shown in play do, apart from how they are drawn: what happens at the end of
    /// an event, chosen and kept for next time, and the bar's words for the event and its clock.
    /// </summary>
    public sealed class PlayControlsTests
    {
        private const string EndKey = "RootView.Play.AtTheEnd";

        private static StepperOptions Short
        {
            get
            {
                StepperOptions options = StepperOptions.Default;
                options.MaxPathCm = 200;
                return options;
            }
        }

        [Test]
        public void StopAtTheEndHoldsTheEventWholeAndIsKeptForNextTime()
        {
            bool hadKey = PlayerPrefs.HasKey(EndKey);
            int keptBefore = PlayerPrefs.GetInt(EndKey, 0);
            using (new KeptSession())
            {
                EventPlayer.Listen();
                var gun = new ParticleGun();
                EventQueue.Attach(gun);
                try
                {
                    Event first = gun.Fire(new List<Shot> { new Shot { Pdg = 211, Charge = 1, Mass = 0.13957, Momentum = Shot.Direction(1, 1.2, 0) } }, new UniformField(new Vec3(0, 0, 1.7)), Short);
                    gun.Fire(new List<Shot> { new Shot { Pdg = 2212, Charge = 1, Mass = 0.938272, Momentum = Shot.Direction(0.4, 1.2, 0) } }, new UniformField(new Vec3(0, 0, 1.7)), Short);
                    EventPlayer.KeepTime = false;

                    PlayControls.EndChoice = EventPlayer.EndAction.Stop;
                    Assert.That(EventPlayer.AtTheEnd, Is.EqualTo(EventPlayer.EndAction.Stop));
                    Assert.That(PlayControls.KeptEndChoice, Is.EqualTo((int)EventPlayer.EndAction.Stop), "kept for next time");

                    EventPlayer.Show(0, false);
                    EventPlayer.Seek(first.TimeMax - 1e-6);
                    PlayControls.PlayOrPause();
                    Assert.That(EventPlayer.Playing);
                    EventPlayer.Advance(1.0);
                    Assert.That(EventPlayer.Playing, Is.False, "stopped at the end");
                    Assert.That(EventPlayer.Index, Is.EqualTo(0), "the same event, not the next");
                    Assert.That(EventQueue.Clock, Is.EqualTo(first.TimeMax).Within(1e-9), "the clock halted at the event's last time");
                    Assert.That(EventPlayer.Progress, Is.EqualTo(1).Within(1e-9), "the event whole");
                    // and it stays there: time passing moves nothing
                    for (int i = 0; i < 5; i++) EventPlayer.Advance(0.5);
                    Assert.That(EventQueue.Clock, Is.EqualTo(first.TimeMax).Within(1e-9), "still at its end");
                    Assert.That(EventPlayer.Index, Is.EqualTo(0));
                    Assert.That(PlayControls.TimeText, Is.EqualTo($"{first.TimeMax - first.TimeMin:F2} / {first.TimeMax - first.TimeMin:F2} ns"));
                    // both from a ParticleGun ("Particle gun"): the list of the fired, as the editor tells the lists apart
                    Assert.That(PlayControls.EventText, Is.EqualTo("1 of 2 fired"));

                    // Played again from there, it starts from the beginning.
                    PlayControls.PlayOrPause();
                    Assert.That(EventQueue.Clock, Is.EqualTo(first.TimeMin).Within(1e-9));
                    PlayControls.PlayOrPause();
                    Assert.That(EventPlayer.Playing, Is.False);

                    // Each choice is kept, however it was made.
                    PlayControls.EndChoice = EventPlayer.EndAction.Loop;
                    Assert.That(PlayControls.KeptEndChoice, Is.EqualTo((int)EventPlayer.EndAction.Loop));
                    EventPlayer.AtTheEnd = EventPlayer.EndAction.Next;
                    PlayControls.KeepEndChoice();
                    Assert.That(PlayControls.KeptEndChoice, Is.EqualTo((int)EventPlayer.EndAction.Next));
                    Assert.That(PlayControls.EndNames[(int)EventPlayer.EndAction.Stop], Is.EqualTo("Stop at the end"));
                }
                finally
                {
                    EventQueue.Detach(gun);
                    if (hadKey) PlayerPrefs.SetInt(EndKey, keptBefore);
                    else PlayerPrefs.DeleteKey(EndKey);
                }
            }
        }

        [Test]
        public void TheClockIsScrubbedPausedAndStepped()
        {
            using (new KeptSession())
            {
                EventPlayer.Listen();
                var gun = new ParticleGun();
                EventQueue.Attach(gun);
                try
                {
                    Event one = gun.Fire(new List<Shot> { new Shot { Pdg = 211, Charge = 1, Mass = 0.13957, Momentum = Shot.Direction(1, 1.2, 0) } }, new UniformField(new Vec3(0, 0, 1.7)), Short);
                    Assert.That(PlayControls.Playable);
                    EventPlayer.Play();
                    double middle = 0.5 * (one.TimeMin + one.TimeMax);
                    PlayControls.ScrubTo(middle);
                    Assert.That(EventPlayer.Playing, Is.False, "a scrub pauses");
                    Assert.That(EventQueue.Clock, Is.EqualTo(middle).Within(1e-9));
                    double before = EventPlayer.Progress;
                    PlayControls.StepClock(1);
                    Assert.That(EventPlayer.Progress, Is.GreaterThan(before), "a step on");
                    PlayControls.StepClock(-1);
                    Assert.That(EventPlayer.Progress, Is.EqualTo(before).Within(1e-6), "and back");
                    int slow = EventPlayer.SlowDownIndex;
                    PlayControls.SlowDown(slow < EventPlayer.SlowDownsPerNs.Length - 1 ? 1 : -1);
                    Assert.That(EventPlayer.SlowDownIndex, Is.Not.EqualTo(slow), "the slow-down a step of ten");
                }
                finally
                {
                    EventQueue.Detach(gun);
                }
            }
        }
    }
}
