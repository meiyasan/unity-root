using System;
using System.Collections.Generic;
using NUnit.Framework;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;
using Event = RootView.Physics.Event;

namespace RootView.Tests
{
    /// <summary>
    /// The outreach look's towers in the colours of the legend, darker (<see cref="StageColours.TowerShade"/>): a
    /// reconstructed cell split by the judgement of its hits into pieces stood end to end, each as long as its share of
    /// the cell's energy, the whole clipped as one; the look's own colour with the stages not told apart; the simulation's
    /// towers in its colour, lit while it is highlighted, and what is grey drawn under the rest, a little wider where a lit
    /// tower of the other stage stands in it, and only there; the faint cones drawn first, under it. A piece appears with its
    /// own hits. A lit piece in a judgement's colour, or, with the stages told apart, standing in a reference, keeps some
    /// see-through over a solid detector (<see cref="OutreachLayer.SeeThroughOpacity"/>); the grey, the look's own colour and
    /// the reconstruction's plain colour stay solid. No tower of a step of the reconstruction or of a collection that repeats
    /// another, switched on or not, whose hits are drawn as hits instead; a simulated hit counted at its collection's
    /// sampling fraction, and, read out in a coarser cell, placed where the reconstruction placed that cell. And what the
    /// legend counts (<see cref="LegendCounts"/>): hits and tracks apart, of the collections drawn and within the filter's
    /// time window, a track where a line is drawn for it and once where several collections draw it; and what says whether
    /// anything is left out (<see cref="EventFilter.LeavesNothingOut"/>). The towers need the editor; the counts and the
    /// colours do not.
    /// </summary>
    public sealed class TowerColourTests
    {
        private const string SimHits = "EcalSimHits", RecHits = "EcalRecHits", StepHits = "EcalLightHits", RepeatHits = "EcalMergedHits",
            NoiseHits = "EcalNoiseHits", OtherHits = "HcalRecHits";

        private static Particle Pion(double charge) => new Particle
        {
            Stage = Stage.Simulation, Collection = "MCParticles", Pdg = charge > 0 ? 211 : -211, Charge = charge, Mass = 0.13957,
            Status = ParticleStatus.Primary, Momentum = new Vec3(1, 0, 0), Parent = -1,
        };

        // A pion the generator made, 3 GeV along x (a little to one side): two of them make a jet through the shower's cell.
        private static Particle Generated(double sideways) => new Particle
        {
            Stage = Stage.Generator, Collection = "MCParticles", Pdg = 211, Charge = 1, Mass = 0.13957,
            Status = ParticleStatus.Primary, Momentum = new Vec3(3, sideways, 0), Parent = -1,
        };

        // A shower in one cell of a calorimeter, 150 cm out along x (η 0, φ just above 0): the simulation's hits of two
        // particles (A twice, B once; 0.05 GeV deposited) and the reconstruction's two hits, the first where A's first lies
        // alone (good, 1.2 GeV), the second where A's second and B's lie within a centimetre of it (ambiguous, 0.4 GeV).
        // steps: a step of the reconstruction and a repeat of it, a hit of each where the reconstruction's are. early: a
        // reconstructed hit in the same cell, 8.5 cm from anything simulated, 500 ns before the rest. noise: two hits of
        // another collection of the reconstruction in the same cell, 8.5 and 10.5 cm from anything simulated. apart: a hit of
        // another collection of the reconstruction in the next cell but one in φ, nothing simulated near it. jet: two pions of
        // the generator, a jet along x through the cell.
        private static Event Shower(bool steps = false, bool early = false, bool noise = false, bool apart = false, bool jet = false)
        {
            var b = new EventBuilder();
            int a = b.Add(Pion(1)), c = b.Add(Pion(-1));
            if (jet)
            {
                b.Add(Generated(0.05));
                b.Add(Generated(-0.05));
            }
            b.Add(new Hit { Stage = Stage.Simulation, Collection = SimHits, Id = 0, Position = new Vec3(150, 1, 0), Energy = 0.02, Time = 5.0, Particle = a });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = SimHits, Id = 1, Position = new Vec3(150, 3, 0), Energy = 0.02, Time = 5.2, Particle = a });
            b.Add(new Hit { Stage = Stage.Simulation, Collection = SimHits, Id = 2, Position = new Vec3(150, 3.5, 0), Energy = 0.01, Time = 5.1, Particle = c });
            b.Add(new Hit { Stage = Stage.Reconstruction, Collection = RecHits, Id = 0, Position = new Vec3(150, 1, 0), Energy = 1.2, Time = 6, Particle = -1 });
            b.Add(new Hit { Stage = Stage.Reconstruction, Collection = RecHits, Id = 1, Position = new Vec3(150, 3, 0), Energy = 0.4, Time = 6, Particle = -1 });
            if (early) b.Add(new Hit { Stage = Stage.Reconstruction, Collection = RecHits, Id = 2, Position = new Vec3(150, 12, 0), Energy = 0.4, Time = -500, Particle = -1 });
            if (noise)
                for (int k = 0; k < 2; k++)
                    b.Add(new Hit { Stage = Stage.Reconstruction, Collection = NoiseHits, Id = k, Position = new Vec3(150, 12 + 2 * k, 0), Energy = 0.3, Time = 6, Particle = -1 });
            if (apart) b.Add(new Hit { Stage = Stage.Reconstruction, Collection = OtherHits, Id = 0, Position = new Vec3(150, 40, 0), Energy = 0.3, Time = 6, Particle = -1 });
            if (steps)
                foreach (string collection in new[] { StepHits, RepeatHits })
                {
                    b.Add(new Hit { Stage = Stage.Reconstruction, Collection = collection, Id = 0, Position = new Vec3(150, 1, 0), Energy = 1.0, Time = 6, Particle = -1 });
                    b.Add(new Hit { Stage = Stage.Reconstruction, Collection = collection, Id = 1, Position = new Vec3(150, 3, 0), Energy = 1.0, Time = 6, Particle = -1 });
                }
            b.Header.Source = "tower colour test";
            return b.Build();
        }

        // The outreach layer's towers alone, on a host of their own, the session kept and given back: the look's defaults
        // (1.5 m a GeV, 0.02 GeV at least, its own colour), the stages told apart, every colour of the legend on, no
        // detector to say where its calorimeters are (a collection is a calorimeter's by its name).
        private sealed class Towers : IDisposable
        {
            private readonly KeptSession session = new KeptSession();
            private readonly Func<Vec3, int> calorimeterAt = OutreachLayer.CalorimeterAt, partAt = OutreachLayer.PartAt;
            private readonly Func<string, bool> noise = RecoQuality.NoiseIn;
            private readonly bool stages = StageColours.On, missed = StageColours.ShowMissed;
            private readonly bool[] shownQualities = new bool[6], shownJudgements = new bool[4];
            private readonly GameObject host = new GameObject("RootView test tower colours") { hideFlags = HideFlags.HideAndDontSave };
            public readonly OutreachLayer Layer;

            public Towers()
            {
                for (int q = 0; q < shownQualities.Length; q++) shownQualities[q] = StageColours.Shows((Reconstructed)q);
                for (int j = 0; j < shownJudgements.Length; j++) shownJudgements[j] = StageColours.Shows((Segmented)j);
                StageColours.On = true;
                StageColours.ShowAll();
                RecoQuality.NoiseIn = null;
                OutreachLayer.CalorimeterAt = null;
                OutreachLayer.PartAt = null;
                Layer = host.AddComponent<OutreachLayer>();
                Layer.Light = 0f; // the towers alone
            }

            // The towers of a collection as drawn, the layer built again first.
            public List<OutreachLayer.TowerRecord> Of(string collection)
            {
                Layer.Rebuild();
                int c = new List<string>(Layer.Shown.Collections).IndexOf(collection);
                return Layer.TowerRecords.FindAll(t => t.Collection == c);
            }

            // Where a collection's first tower stands among those drawn, in the order they are drawn (the layer as last built).
            public int FirstOf(string collection)
            {
                int c = new List<string>(Layer.Shown.Collections).IndexOf(collection);
                return Layer.TowerRecords.FindIndex(t => t.Collection == c);
            }

            // The one tower of a collection, of one piece.
            public OutreachLayer.TowerRecord One(string collection)
            {
                List<OutreachLayer.TowerRecord> of = Of(collection);
                Assert.AreEqual(1, of.Count, collection + ": one tower of one colour");
                Assert.AreEqual(1, of[0].Pieces, collection);
                return of[0];
            }

            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(host);
                OutreachLayer.PartAt = partAt;
                OutreachLayer.CalorimeterAt = calorimeterAt;
                RecoQuality.NoiseIn = noise;
                for (int q = 0; q < shownQualities.Length; q++) StageColours.Show((Reconstructed)q, shownQualities[q]);
                for (int j = 0; j < shownJudgements.Length; j++) StageColours.Show((Segmented)j, shownJudgements[j]);
                StageColours.ShowMissed = missed;
                StageColours.On = stages;
                session.Dispose();
            }
        }

        // What a layer drew under a name: its mesh (a child of the host, made by the layer).
        private static Mesh MeshNamed(GameObject host, string name)
        {
            foreach (MeshFilter f in host.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh != null && f.sharedMesh.name == name) return f.sharedMesh;
            Assert.Fail("nothing drawn as " + name);
            return null;
        }

        // A colour as expected, its opacity too.
        private static void Painted(Color expected, Color drawn, string said)
        {
            Assert.That(Mathf.Abs(drawn.r - expected.r) < 1e-3f && Mathf.Abs(drawn.g - expected.g) < 1e-3f && Mathf.Abs(drawn.b - expected.b) < 1e-3f,
                said + ": " + drawn + ", not " + expected);
            Assert.AreEqual(expected.a, drawn.a, 1e-3f, said + ": its opacity");
        }

        // A colour of the legend as a tower is drawn in it: darker, at the towers' opacity.
        private static Color OnATower(Color legend, Color towerColour) => StageColours.Shaded(new Color(legend.r, legend.g, legend.b, towerColour.a));

        [Test]
        public void ACellOfGoodAndAmbiguousHitsIsOneTowerOfTwoPiecesEndToEndClippedAsAWhole()
        {
            using (var towers = new Towers())
            {
                StageColours.Highlight = Stage.Reconstruction;
                EventQueue.Push(Shower());
                Color own = towers.Layer.TowerColour;
                List<OutreachLayer.TowerRecord> reconstructed = towers.Of(RecHits);
                Assert.AreEqual(2, reconstructed.Count, "a piece for each judgement of the cell");
                OutreachLayer.TowerRecord good = reconstructed.Find(t => t.Says == "good"), ambiguous = reconstructed.Find(t => t.Says == "ambiguous");
                Assert.IsNotNull(good, "the good hit's piece");
                Assert.IsNotNull(ambiguous, "the ambiguous hit's piece");
                Assert.AreEqual(2, towers.Layer.Towers, "the reconstruction's tower and the simulation's (a tower of each cell, of however many colours)");
                foreach (OutreachLayer.TowerRecord piece in reconstructed)
                {
                    Assert.AreEqual(2, piece.Pieces);
                    Assert.AreEqual(1.6, piece.TowerEnergy, 1e-9, "the whole tower: the cell's energy");
                    Assert.IsFalse(piece.Faint);
                    Assert.AreEqual(1, piece.SamplingFraction, "the reconstruction's hits are taken as they are");
                }
                Assert.AreEqual(1.2, good.Energy, 1e-9);
                Assert.AreEqual(0.4, ambiguous.Energy, 1e-9);

                // in the legend's colours, darker, at the towers' opacity: green, then orange
                Painted(OnATower(StageColours.Good, own), good.Colour, "good");
                Painted(OnATower(StageColours.Ambiguous, own), ambiguous.Colour, "ambiguous");
                Assert.Less(good.Colour.g, StageColours.Good.g, "darker than a good hit");

                // end to end along one axis, from the tower's foot in the legend's order, each as long as its share
                void EndToEnd(float whole, string said)
                {
                    Assert.AreEqual(whole, good.Length + ambiguous.Length, 1e-3f, said + ": the whole tower");
                    Assert.AreEqual(3f, good.Length / ambiguous.Length, 1e-3f, said + ": 1.2 GeV and 0.4 GeV");
                    Assert.Less(Vector3.Distance(good.Start + good.Axis * good.Length, ambiguous.Start), 1e-4f, said + ": the ambiguous piece from where the good one ends");
                    Assert.Greater(Vector3.Dot(ambiguous.Start - good.Start, good.Axis), 0f, said + ": the good piece at the foot");
                    Assert.Less(Vector3.Distance(good.Axis, ambiguous.Axis), 1e-5f, said);
                    Assert.AreEqual(good.Width, ambiguous.Width, 1e-6f, said);
                }
                EndToEnd(1.6f * towers.Layer.TowerMetresPerGeV, "as long as the cell's energy says");

                // a calorimeter up to 200 cm from the vertex: the whole tower ends where it does, its pieces scaled with it
                OutreachLayer.CalorimeterAt = p => p.Magnitude < 200 ? 0 : -1;
                reconstructed = towers.Of(RecHits);
                good = reconstructed.Find(t => t.Says == "good");
                ambiguous = reconstructed.Find(t => t.Says == "ambiguous");
                Assert.IsNotNull(good);
                Assert.IsNotNull(ambiguous);
                float clipped = good.Length + ambiguous.Length;
                Assert.AreEqual(0.48f, clipped, 0.021f, "from 150 cm out to the calorimeter's end, in steps of 2 cm");
                EndToEnd(clipped, "clipped");
            }
        }

        [Test]
        public void WithTheStagesNotToldApartByColourTheTowersAreInTheLooksOwnColour()
        {
            using (var towers = new Towers())
            {
                StageColours.Highlight = null;
                EventQueue.Push(Shower());
                Color own = towers.Layer.TowerColour;
                StageColours.On = false;
                OutreachLayer.TowerRecord reconstructed = towers.One(RecHits);
                Assert.AreEqual(1.6, reconstructed.Energy, 1e-9, "the cell whole: its hits are not told apart");
                Painted(own, reconstructed.Colour, "the reconstruction's tower");
                Painted(own, towers.One(SimHits).Colour, "the simulation's tower");

                // told apart again: the judgement's colours, and the simulation's, darker
                StageColours.On = true;
                Assert.AreEqual(2, towers.Of(RecHits).Count);
                OutreachLayer.TowerRecord simulated = towers.One(SimHits);
                // (the reconstruction held against the simulation: what was simulated in the quiet grey of its hits and its chip)
                Painted(OnATower(StageColours.SimulatedJudged, own), simulated.Colour, "the simulation's colour, darker: its grey beside the judgement");
                Assert.AreEqual("simulated", simulated.Says);
            }
        }

        [Test]
        public void TheSimulationHighlightedLightsItsTowersAndTheReconstructionsAreGreyAndWiderUnderThem()
        {
            using (var towers = new Towers())
            {
                EventQueue.Push(Shower());
                Color own = towers.Layer.TowerColour;
                Color grey = StageColours.Faded(own);

                StageColours.Highlight = Stage.Simulation;
                OutreachLayer.TowerRecord simulated = towers.One(SimHits);
                Assert.IsFalse(simulated.Faint);
                Painted(OnATower(StageColours.SimulatedJudged, own), simulated.Colour, "the simulation highlighted: in its colour, darker (its grey beside the judgement)");
                OutreachLayer.TowerRecord reconstructed = towers.One(RecHits);
                Assert.IsTrue(reconstructed.Faint, "the reconstruction under the simulation highlighted");
                Painted(grey, reconstructed.Colour, "grey and faint");
                Assert.AreEqual(own.a * StageColours.FaintOpacity, reconstructed.Colour.a, 1e-3f);
                Assert.AreEqual(simulated.Width * OutreachLayer.UnderWidth, reconstructed.Width, 0.01f * reconstructed.Width, "the grey tower a little wider, so that both are seen");

                // the other way round: the reconstruction lit, the simulation's tower grey, wider, under it
                StageColours.Highlight = Stage.Reconstruction;
                simulated = towers.One(SimHits);
                Assert.IsTrue(simulated.Faint);
                Painted(grey, simulated.Colour, "the simulation under the reconstruction highlighted");
                List<OutreachLayer.TowerRecord> lit = towers.Of(RecHits);
                Assert.AreEqual(2, lit.Count);
                foreach (OutreachLayer.TowerRecord piece in lit)
                {
                    Assert.IsFalse(piece.Faint);
                    Assert.AreEqual(piece.Width * OutreachLayer.UnderWidth, simulated.Width, 0.01f * simulated.Width);
                }
                // the grey drawn first, under the rest
                Assert.That(towers.FirstOf(SimHits), Is.GreaterThanOrEqualTo(0).And.LessThan(towers.FirstOf(RecHits)));
            }
        }

        [Test]
        public void AStepOfTheReconstructionAndARepeatOfItMakeNoTowerEvenSwitchedOn()
        {
            using (var towers = new Towers())
            {
                StageColours.Highlight = Stage.Reconstruction;
                EventQueue.Push(Shower(steps: true));
                // declared nothing, they are collections like any: a tower each
                Assert.IsNotEmpty(towers.Of(StepHits), "a calorimeter's collection, by its name");
                Assert.IsNotEmpty(towers.Of(RepeatHits));

                CollectionRoles.RoleOf = name => name == StepHits ? CollectionRole.Step : name == RepeatHits ? CollectionRole.Repeat : CollectionRole.Own;
                Assert.IsEmpty(towers.Of(StepHits), "off at first");
                Assert.IsEmpty(towers.Of(RepeatHits), "off at first");
                EventCollections.Set(EventFilter.Current, StepHits, true);
                EventCollections.Set(EventFilter.Current, RepeatHits, true);
                Assert.IsTrue(EventFilter.Current.ShowsCollection(StepHits) && EventFilter.Current.ShowsCollection(RepeatHits), "switched on: their hits drawn");
                Assert.IsEmpty(towers.Of(StepHits), "a step of the reconstruction: no tower (photo-electrons counted are no energy)");
                Assert.IsEmpty(towers.Of(RepeatHits), "a repeat of the reconstruction: no tower (nothing twice)");
                Assert.AreEqual(2, towers.Of(RecHits).Count, "the reconstruction's own, as before");
                Assert.AreEqual(1.6, towers.Of(RecHits)[0].TowerEnergy, 1e-9, "nothing of the step or the repeat in it");
            }
        }

        [Test]
        public void ASimulatedHitCountsAsItsEnergyOverItsCollectionsSamplingFraction()
        {
            using (var towers = new Towers())
            {
                StageColours.Highlight = Stage.Simulation;
                EventQueue.Push(Shower());
                OutreachLayer.TowerRecord simulated = towers.One(SimHits);
                Assert.AreEqual(0.05, simulated.Energy, 1e-9, "no fraction declared: as deposited");
                Assert.AreEqual(1, simulated.SamplingFraction);
                float asDeposited = simulated.Length;

                // a quarter of the shower's energy deposited in the sensitive layers (declared of the reconstruction's
                // collection too: its hits are calibrated already, and taken as they are)
                CollectionRoles.SamplingFractionOf = name => name == SimHits || name == RecHits ? 0.25 : 1;
                simulated = towers.One(SimHits);
                Assert.AreEqual(0.2, simulated.Energy, 1e-9, "0.05 GeV deposited at the sampling fraction 0.25");
                Assert.AreEqual(0.05, simulated.Deposited, 1e-9);
                Assert.AreEqual(0.25, simulated.SamplingFraction, 1e-12);
                Assert.AreEqual(0.2, simulated.TowerEnergy, 1e-9);
                Assert.AreEqual(4f * asDeposited, simulated.Length, 1e-3f, "its length from the energy over the fraction");
                foreach (OutreachLayer.TowerRecord piece in towers.Of(RecHits))
                {
                    Assert.AreEqual(1, piece.SamplingFraction);
                    Assert.AreEqual(piece.Deposited, piece.Energy, 1e-12);
                }
                Assert.AreEqual(1.8, towers.Layer.TowerGeV, 1e-9, "0.2 GeV simulated and 1.6 GeV reconstructed");

                // the threshold asks the energy over the fraction too: 0.2 GeV is drawn, 0.05 GeV would not be
                towers.Layer.TowerMinimumGeV = 0.1f;
                Assert.AreEqual(0.2, towers.One(SimHits).Energy, 1e-9);
                CollectionRoles.SamplingFractionOf = null;
                Assert.IsEmpty(towers.Of(SimHits), "0.05 GeV under the threshold of 0.1");
            }
        }

        [Test]
        public void APieceAppearsWithItsOwnHitsNotWithTheFirstOfItsCell()
        {
            using (var towers = new Towers())
            {
                StageColours.Highlight = Stage.Reconstruction;
                EventQueue.Push(Shower(early: true));
                // the early hit in a collection of the detector's own noise: grey and faint under the highlight
                RecoQuality.NoiseIn = name => name == RecHits;
                List<OutreachLayer.TowerRecord> pieces = towers.Of(RecHits);
                OutreachLayer.TowerRecord good = pieces.Find(t => t.Says == "good"), ambiguous = pieces.Find(t => t.Says == "ambiguous"), grey = pieces.Find(t => t.Faint);
                Assert.IsNotNull(good);
                Assert.IsNotNull(ambiguous);
                Assert.IsNotNull(grey, "the noise, grey under the highlight");
                Assert.AreEqual(3, good.Pieces, "one tower of three pieces");
                Assert.AreEqual(6.0, good.Time, 1e-9, "the good piece appears with its hit, not with the noise 500 ns before it");
                Assert.AreEqual(6.0, ambiguous.Time, 1e-9);
                Assert.AreEqual(-500.0, grey.Time, 1e-9, "the noise with its own hit");

                // nothing says it is noise: wrong, lit in red, with its own time still
                RecoQuality.NoiseIn = null;
                pieces = towers.Of(RecHits);
                OutreachLayer.TowerRecord wrong = pieces.Find(t => t.Says == "wrong");
                Assert.IsNotNull(wrong);
                Assert.AreEqual(-500.0, wrong.Time, 1e-9);
                Assert.AreEqual(6.0, pieces.Find(t => t.Says == "good").Time, 1e-9);
            }
        }

        [Test]
        public void AReferenceIsWiderOnlyWhereALitTowerStandsInIt()
        {
            using (var towers = new Towers())
            {
                EventQueue.Push(Shower());
                // the stages not told apart: both towers in the look's own colour, neither drawn under, neither wider
                StageColours.Highlight = null;
                StageColours.On = false;
                float simulatedWidth = towers.One(SimHits).Width, reconstructedWidth = towers.One(RecHits).Width;
                Assert.AreEqual(simulatedWidth, reconstructedWidth, 0.01f * reconstructedWidth, "as wide as their cell, both");

                // told apart, nothing highlighted: the simulation's tower in its colour under the reconstruction's, which
                // stands in it: a little wider
                StageColours.On = true;
                Assert.AreEqual(simulatedWidth * OutreachLayer.UnderWidth, towers.One(SimHits).Width, 0.01f * simulatedWidth);
                foreach (OutreachLayer.TowerRecord piece in towers.Of(RecHits)) Assert.AreEqual(reconstructedWidth, piece.Width, 0.01f * reconstructedWidth);

                // the reconstruction left out: nothing stands in the simulation's tower, as wide as its cell
                EventFilter.Current.Reconstruction = false;
                Assert.IsEmpty(towers.Of(RecHits));
                Assert.AreEqual(simulatedWidth, towers.One(SimHits).Width, 0.01f * simulatedWidth, "no wider where nothing stands in it");

                // the reconstruction highlighted with the simulation left out: no grey to widen
                EventFilter.Current.Reconstruction = true;
                EventFilter.Current.Simulation = false;
                StageColours.Highlight = Stage.Reconstruction;
                foreach (OutreachLayer.TowerRecord piece in towers.Of(RecHits)) Assert.AreEqual(reconstructedWidth, piece.Width, 0.01f * reconstructedWidth);
            }
        }

        [Test]
        public void AJudgedPieceAndALitOneStandingInAReferenceKeepSomeSeeThroughTheGreyStaysSolid()
        {
            using (var towers = new Towers())
            {
                Assert.That(towers.Layer.SeeThroughOpacity, Is.InRange(0.65f, 0.75f), "about the opacity a tower facing the viewer has with the detector see-through");
                EventQueue.Push(Shower());

                // the reconstruction highlighted: its green and orange see-through, the simulation's grey under them solid
                StageColours.Highlight = Stage.Reconstruction;
                List<OutreachLayer.TowerRecord> reconstructed = towers.Of(RecHits);
                Assert.AreEqual(2, reconstructed.Count);
                foreach (OutreachLayer.TowerRecord piece in reconstructed) Assert.IsTrue(piece.SeeThrough, piece.Says + ": in a judgement's colour");
                OutreachLayer.TowerRecord grey = towers.One(SimHits);
                Assert.IsTrue(grey.Faint);
                Assert.IsFalse(grey.SeeThrough, "the grey reference as solid as the detector");

                // the simulation highlighted: its tower lit in its colour, standing in the reconstruction's grey: see-through
                StageColours.Highlight = Stage.Simulation;
                Assert.IsTrue(towers.One(SimHits).SeeThrough, "a lit piece standing in a reference");
                Assert.IsFalse(towers.One(RecHits).SeeThrough, "grey");
                // ... standing in nothing (the reconstruction left out): as solid as the detector
                EventFilter.Current.Reconstruction = false;
                Assert.IsFalse(towers.One(SimHits).SeeThrough, "of no judgement, in no reference");
                EventFilter.Current.Reconstruction = true;

                // nothing highlighted: the simulation's in its colour under the rest, solid; the judgement's see-through
                StageColours.Highlight = null;
                Assert.IsFalse(towers.One(SimHits).SeeThrough, "the reference itself");
                foreach (OutreachLayer.TowerRecord piece in towers.Of(RecHits)) Assert.IsTrue(piece.SeeThrough, piece.Says);

                // the stages not told apart: the look's own colour, solid
                StageColours.On = false;
                Assert.IsFalse(towers.One(RecHits).SeeThrough);
                Assert.IsFalse(towers.One(SimHits).SeeThrough);

                // ... under the highlight too, standing in the grey of the other stage, which is still wider so that both are seen
                foreach (Stage lit in new[] { Stage.Reconstruction, Stage.Simulation })
                {
                    StageColours.Highlight = lit;
                    OutreachLayer.TowerRecord standing = towers.One(lit == Stage.Reconstruction ? RecHits : SimHits), reference = towers.One(lit == Stage.Reconstruction ? SimHits : RecHits);
                    Assert.AreEqual("the towers' colour", standing.Says, lit + " highlighted");
                    Assert.IsFalse(standing.SeeThrough, "the look's own colour, solid, " + lit + " highlighted");
                    Assert.IsTrue(reference.Faint);
                    Assert.AreEqual(standing.Width * OutreachLayer.UnderWidth, reference.Width, 0.01f * reference.Width, "the grey still wider, " + lit + " highlighted");
                }
            }
        }

        [Test]
        public void TheReconstructionsPlainColourStaysSolidWhereNothingJudgesItWhatIsNotJudgedKeepsSomeSeeThrough()
        {
            using (var towers = new Towers())
            {
                // a reconstruction with no simulation to hold it against: its towers in its plain colour, no judgement's, solid
                var b = new EventBuilder();
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = RecHits, Id = 0, Position = new Vec3(150, 1, 0), Energy = 1.2, Time = 6, Particle = -1 });
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = RecHits, Id = 1, Position = new Vec3(150, 3, 0), Energy = 0.4, Time = 6, Particle = -1 });
                b.Header.Source = "tower colour test, a reconstruction alone";
                Event alone = b.Build();
                Assert.IsFalse(RecoQuality.Of(alone).HitsCompared);
                EventQueue.Push(alone);
                foreach (Stage? lit in new Stage?[] { null, Stage.Reconstruction })
                {
                    StageColours.Highlight = lit;
                    OutreachLayer.TowerRecord plain = towers.One(RecHits);
                    Assert.AreEqual("reconstructed", plain.Says, "highlight " + lit);
                    Assert.IsFalse(plain.Faint);
                    Assert.IsFalse(plain.SeeThrough, "nothing behind it, no judgement: as solid as the detector, highlight " + lit);
                }

                // held against the simulation, what is not judged (a collection with nothing simulated about its hits) is a
                // judgement's colour: lit with nothing highlighted, standing in no reference, some see-through still
                EventQueue.Push(Shower(apart: true));
                StageColours.Highlight = null;
                OutreachLayer.TowerRecord notJudged = towers.One(OtherHits);
                Assert.AreEqual("not judged", notJudged.Says);
                Assert.IsFalse(notJudged.Faint);
                Assert.IsTrue(notJudged.SeeThrough, "a judgement's colour");
            }
        }

        [Test]
        public void AGreyTowerOfTheLitOnesOwnStageIsNoReference()
        {
            using (var towers = new Towers())
            {
                // the reconstruction highlighted: another of its collections, the detector's noise in the same cell, grey under
                // the lit tower; the simulation's grey is its reference, not the noise
                RecoQuality.NoiseIn = name => name == NoiseHits;
                StageColours.Highlight = Stage.Reconstruction;
                EventQueue.Push(Shower(noise: true));
                OutreachLayer.TowerRecord noise = towers.One(NoiseHits), reference = towers.One(SimHits);
                List<OutreachLayer.TowerRecord> lit = towers.Of(RecHits);
                Assert.AreEqual(2, lit.Count);
                Assert.IsTrue(noise.Faint && reference.Faint);
                Assert.AreEqual(lit[0].Width, noise.Width, 0.01f * noise.Width, "the noise as wide as any tower: it stands for something else");
                Assert.AreEqual(lit[0].Width * OutreachLayer.UnderWidth, reference.Width, 0.01f * reference.Width, "the simulation's grey wider");
                Assert.IsFalse(noise.SeeThrough);

                // the simulation highlighted: the lit tower is the simulation's, the reconstruction's grey towers its references
                StageColours.Highlight = Stage.Simulation;
                OutreachLayer.TowerRecord simulated = towers.One(SimHits);
                Assert.IsFalse(simulated.Faint);
                Assert.IsTrue(simulated.SeeThrough, "standing in a reference");
                foreach (OutreachLayer.TowerRecord grey in towers.Of(RecHits)) Assert.AreEqual(simulated.Width * OutreachLayer.UnderWidth, grey.Width, 0.01f * grey.Width);
            }
        }

        [Test]
        public void FaintConesAreDrawnFirstUnderTheReferencesAndTheLitTowers()
        {
            using (var towers = new Towers())
            {
                // the reconstruction highlighted: the generator's jet grey and faint, the simulation's tower the grey reference
                StageColours.Highlight = Stage.Reconstruction;
                towers.Layer.ShowJets = true;
                EventQueue.Push(Shower(jet: true));
                towers.Layer.Rebuild();
                Assert.AreEqual(1, towers.Layer.ConeRecords.Count, "the generator's jet");
                Assert.IsTrue(towers.Layer.ConeRecords[0].Faint);
                // drawn in this order, as the shader writes no depth: the faint cone, the grey reference, the lit tower over both;
                // over a solid detector the faint cone is as solid as the rest, and laid over the reference it would hide its end
                Color[] corners = MeshNamed(towers.Layer.gameObject, "Outreach").colors;
                bool Alike(Color a, Color b) => Mathf.Abs(a.r - b.r) < 1e-3f && Mathf.Abs(a.g - b.g) < 1e-3f && Mathf.Abs(a.b - b.b) < 1e-3f && Mathf.Abs(a.a - b.a) < 1e-3f;
                Color cone = StageColours.Faded(towers.Layer.JetColour), grey = StageColours.Faded(towers.Layer.TowerColour);
                int lastCone = Array.FindLastIndex(corners, c => Alike(c, cone)), firstGrey = Array.FindIndex(corners, c => Alike(c, grey));
                int firstLit = Array.FindIndex(corners, c => Mathf.Abs(c.a - towers.Layer.TowerColour.a) < 1e-3f);
                Assert.That(lastCone, Is.GreaterThanOrEqualTo(0), "the cone drawn");
                Assert.That(firstGrey, Is.GreaterThan(lastCone), "the grey reference after the faint cone, over it");
                Assert.That(firstLit, Is.GreaterThan(firstGrey), "the lit tower after the reference, over it");
            }
        }

        [Test]
        public void ASimulatedHitReadOutInACoarserCellStandsWhereTheReconstructionPlacedThatCell()
        {
            using (var towers = new Towers())
            {
                // a fibre read out at its ends: the simulation's hits name the fibre and the place along it (bits 34 and up), the
                // reconstruction's the cell alone, placed along the fibres where it works the light out to have been made
                const ulong cell = 0x1234, fibre = 7UL << 34;
                var b = new EventBuilder();
                int a = b.Add(Pion(1));
                b.Add(new Hit { Stage = Stage.Simulation, Collection = SimHits, Id = 0, CellId = cell | fibre, Position = new Vec3(150, 1, 25), Energy = 0.03, Time = 5, Particle = a });
                b.Add(new Hit { Stage = Stage.Simulation, Collection = SimHits, Id = 1, CellId = cell | (fibre << 1), Position = new Vec3(150, 1, 28), Energy = 0.02, Time = 5, Particle = a });
                // a hit of a cell the reconstruction read nothing in (under its threshold): where it was made
                b.Add(new Hit { Stage = Stage.Simulation, Collection = SimHits, Id = 2, CellId = 0x999 | fibre, Position = new Vec3(150, 40, 25), Energy = 0.03, Time = 5, Particle = a });
                b.Add(new Hit { Stage = Stage.Reconstruction, Collection = RecHits, Id = 0, CellId = cell, Position = new Vec3(150, 1, 0), Energy = 1.0, Time = 6, Particle = -1 });
                b.Header.Source = "tower colour test, a fibre";
                EventQueue.Push(b.Build());
                StageColours.Highlight = Stage.Reconstruction;

                // nothing declared: each hit where it was made, the simulation's towers in another cell of η (0.1 to 0.2, against 0)
                OutreachLayer.TowerRecord reconstructed = towers.One(RecHits);
                List<OutreachLayer.TowerRecord> simulated = towers.Of(SimHits);
                Assert.AreEqual(2, simulated.Count);
                Assert.IsFalse(simulated.Exists(t => Math.Abs(t.EtaLow - reconstructed.EtaLow) < 1e-9 && Math.Abs(t.PhiLow - reconstructed.PhiLow) < 1e-9), "not in the reconstruction's cell");
                Assert.IsTrue(simulated.TrueForAll(t => t.AtReadout == 0));

                // the readout cell declared: the two hits of the cell stand where the reconstruction placed it, the third as it was
                CollectionRoles.ReadoutMaskOf = name => name == SimHits ? (1UL << 34) - 1 : ulong.MaxValue;
                reconstructed = towers.One(RecHits);
                simulated = towers.Of(SimHits);
                Assert.AreEqual(2, simulated.Count);
                OutreachLayer.TowerRecord placed = simulated.Find(t => t.AtReadout > 0), own = simulated.Find(t => t.AtReadout == 0);
                Assert.IsNotNull(placed, "the cell's tower");
                Assert.IsNotNull(own, "the tower of the cell read out as nothing");
                Assert.AreEqual(2, placed.AtReadout, "both hits of the cell");
                Assert.AreEqual(0.05, placed.Energy, 1e-9);
                Assert.AreEqual(reconstructed.EtaLow, placed.EtaLow, 1e-9, "in the reconstruction's cell of η");
                Assert.AreEqual(reconstructed.PhiLow, placed.PhiLow, 1e-9, "and of φ");
                Assert.Less(Vector3.Distance(reconstructed.Start, placed.Start), 1e-4f, "standing where the reconstruction's tower does");
                Assert.AreEqual(reconstructed.Width * OutreachLayer.UnderWidth, placed.Width, 0.01f * placed.Width, "its reference, a little wider");
                Assert.AreEqual(1, own.Hits.Count);
                Assert.Greater(own.PhiLow, reconstructed.PhiLow, "where it was made");
            }
        }

        [Test]
        public void TheSeeThroughIsSaidByTheCornersOfItsPiecesAndHowMuchByTheMaterial()
        {
            using (var towers = new Towers())
            {
                StageColours.Highlight = Stage.Reconstruction;
                EventQueue.Push(Shower());
                towers.Layer.SeeThroughOpacity = 0.6f;
                towers.Layer.Rebuild();
                int seeThrough = towers.Layer.TowerRecords.FindAll(t => t.SeeThrough).Count;
                Assert.AreEqual(2, seeThrough, "green and orange");
                Mesh mesh = MeshNamed(towers.Layer.gameObject, "Outreach");
                var corners = new List<Vector2>();
                mesh.GetUVs(2, corners);
                Assert.AreEqual(mesh.vertexCount, corners.Count, "every corner says");
                Assert.AreEqual(24 * seeThrough, corners.FindAll(c => c.x == 1f).Count, "six faces of four corners for each piece that keeps some see-through");
                Assert.AreEqual(corners.Count - 24 * seeThrough, corners.FindAll(c => c.x == 0f).Count, "the rest as solid as the detector");
                foreach (MeshRenderer drawn in towers.Layer.GetComponentsInChildren<MeshRenderer>(true))
                    if (drawn.sharedMaterial != null && drawn.sharedMaterial.shader.name == "RootView/Outreach")
                        Assert.AreEqual(0.6f, drawn.sharedMaterial.GetFloat("_RVSeeThroughOpacity"), 1e-6f, "how opaque they stay over a solid detector");
            }
        }

        [Test]
        public void AStepOrARepeatOfACalorimeterSwitchedOnIsDrawnAsHitsWhereTowersStandForTheRest()
        {
            using (var towers = new Towers())
            {
                // the hits beside the towers, which stand for the calorimeters' collections (by name, as the outreach look says)
                HitLayer hitLayer = towers.Layer.gameObject.AddComponent<HitLayer>();
                HitLayer.SkipCollections = new[] { "cal" };
                StageColours.Highlight = Stage.Reconstruction;
                CollectionRoles.RoleOf = name => name == StepHits ? CollectionRole.Step : name == RepeatHits ? CollectionRole.Repeat : CollectionRole.Own;
                EventQueue.Push(Shower(steps: true));
                hitLayer.Rebuild();
                Assert.AreEqual(0, hitLayer.Hits, "the collections of their own left to the towers; the step and the repeat off at first");

                EventCollections.Set(EventFilter.Current, StepHits, true);
                EventCollections.Set(EventFilter.Current, RepeatHits, true);
                hitLayer.Rebuild();
                Assert.IsEmpty(towers.Of(StepHits), "no tower of the step");
                Assert.IsEmpty(towers.Of(RepeatHits), "nor of the repeat");
                Assert.AreEqual(4, hitLayer.Hits, "switched on, their hits drawn as hits: drawn somewhere");
                Color[] corners = MeshNamed(towers.Layer.gameObject, "Hits").colors;
                int faint = 0;
                for (int i = 0; i < corners.Length; i += 4)
                    if (Mathf.Abs(corners[i].r - StageColours.Faint.r) < 0.01f && Mathf.Abs(corners[i].g - StageColours.Faint.g) < 0.01f && corners[i].a <= StageColours.FaintOpacity + 1e-4f) faint++;
                Assert.AreEqual(2, faint, "the step's two hits grey and faint under the highlight, the repeat's in their judgement's colours");
            }
        }

        // ---- what the legend counts (no editor needed) ---------------------------------------------------

        // Three charged pions simulated (A, B, C), three hits each in a tracker, and what the reconstruction made of them:
        // hits of its own collection (two where A's first two are: good; one 2 cm from B's first: ambiguous; one where
        // nothing is: wrong), a step of it (two hits where A's first two are), another collection of its own (one where B's
        // last is: good); its tracks (one linked to A: good; one to A and B: ambiguous) and a repeat of them, seeded from the
        // truth (one linked to B: good), each drawn as a line of two points. Nothing stands for A's last hit, B's second or
        // C's three: five hits missed, and C, with no track, missed too. The particles are born at 0 ns, their hits made at 0,
        // 1 and 2 ns along them, the reconstruction's at 1 ns; late: another reconstructed hit where A's first is, at 50 ns.
        private static Event Tracked(bool late = false)
        {
            var b = new EventBuilder();
            int[] pions = { b.Add(Pion(1)), b.Add(Pion(-1)), b.Add(Pion(1)) };
            for (int p = 0; p < 3; p++)
                for (int k = 0; k < 3; k++)
                    b.Add(new Hit { Stage = Stage.Simulation, Collection = "TrackerSimHits", Id = 3 * p + k, Position = new Vec3(10 * (k + 1), 100 * (p + 1), 0), Energy = 1e-4, Time = k, Particle = pions[p] });
            void Rec(string collection, int id, Vec3 at) => b.Add(new Hit { Stage = Stage.Reconstruction, Collection = collection, Id = id, Position = at, Energy = 2e-4, Time = 1, Particle = -1 });
            Rec("TrackerRecHits", 0, new Vec3(10, 100, 0));
            Rec("TrackerRecHits", 1, new Vec3(20, 100, 0));
            Rec("TrackerRecHits", 2, new Vec3(12, 200, 0));
            Rec("TrackerRecHits", 3, new Vec3(60, 60, 60));
            Rec("TrackerStepHits", 0, new Vec3(10, 100, 0));
            Rec("TrackerStepHits", 1, new Vec3(20, 100, 0));
            Rec("OtherRecHits", 0, new Vec3(30, 200, 0));
            if (late) b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerRecHits", Id = 4, Position = new Vec3(10, 100, 0), Energy = 2e-4, Time = 50, Particle = -1 });
            int Track(string collection)
            {
                int t = b.Add(new Track { Stage = Stage.Reconstruction, Collection = collection, QOverP = 1, FirstPoint = -1 });
                for (int k = 0; k < 2; k++)
                    b.Add(new TrackPoint { Stage = Stage.Reconstruction, Collection = collection, Position = new Vec3(20 * k, 50 * (t + 1), 0), Time = k, PathLength = 20 * k, Owner = new ItemRef(ItemKind.Track, t) });
                return t;
            }
            void Link(int track, int particle) => b.Add(new Link { Stage = Stage.Reconstruction, Collection = "TrackAssociations", From = new ItemRef(ItemKind.Track, track), To = new ItemRef(ItemKind.Particle, particle), Weight = 1 });
            int good = Track("Tracks"), ambiguous = Track("Tracks"), seeded = Track("TruthSeededTracks");
            Link(good, pions[0]);
            Link(ambiguous, pions[0]);
            Link(ambiguous, pions[1]);
            Link(seeded, pions[1]);
            b.Header.Source = "legend count test";
            return b.Build();
        }

        // The experiment's word on the tracker's collections: a step of the reconstruction, and tracks that repeat it.
        private static CollectionRole Roles(string name) =>
            name == "TrackerStepHits" ? CollectionRole.Step : name == "TruthSeededTracks" ? CollectionRole.Repeat : CollectionRole.Own;

        [Test]
        public void TheLegendCountsHitsAndTracksApartOfTheCollectionsDrawn()
        {
            Func<string, CollectionRole> roles = CollectionRoles.RoleOf;
            try
            {
                CollectionRoles.RoleOf = null;
                Event e = Tracked();
                RecoQuality q = RecoQuality.Of(e);
                Assert.IsTrue(q.HitsCompared && q.TracksLinked);
                var filter = new EventFilter();

                // nothing declared, nothing off: all the judgement counts, hits and tracks apart
                LegendCounts all = LegendCounts.Of(e, filter);
                Assert.AreEqual(5, all.Hits(Reconstructed.Good));
                Assert.AreEqual(2, all.Tracks(Reconstructed.Good));
                Assert.AreEqual(1, all.Hits(Reconstructed.Ambiguous));
                Assert.AreEqual(1, all.Tracks(Reconstructed.Ambiguous));
                Assert.AreEqual(1, all.Hits(Reconstructed.Wrong));
                Assert.AreEqual(0, all.Tracks(Reconstructed.Wrong));
                Assert.AreEqual(5, all.MissedHits);
                Assert.AreEqual(1, all.MissedParticles);
                foreach (Reconstructed quality in new[] { Reconstructed.Good, Reconstructed.Ambiguous, Reconstructed.Wrong })
                    Assert.AreEqual(quality == Reconstructed.Good ? q.Good : quality == Reconstructed.Ambiguous ? q.Ambiguous : q.Wrong, all.Hits(quality) + all.Tracks(quality), "as the judgement counts them, " + quality);
                Assert.AreEqual(q.Missed, all.MissedHits + all.MissedParticles);
                Assert.AreSame(all, LegendCounts.Of(e, filter), "kept while nothing changes");

                // said short on the chips
                Assert.AreEqual("5 hits · 2 tracks", LegendCounts.Said(all.Hits(Reconstructed.Good), all.Tracks(Reconstructed.Good)));
                Assert.AreEqual("1 hit · 1 track", LegendCounts.Said(all.Hits(Reconstructed.Ambiguous), all.Tracks(Reconstructed.Ambiguous)));
                Assert.AreEqual("1 hit", LegendCounts.Said(all.Hits(Reconstructed.Wrong), all.Tracks(Reconstructed.Wrong)));
                Assert.AreEqual("5 hits · 1 particle", LegendCounts.Said(all.MissedHits, all.MissedParticles, "particles"));

                // the step and the repeat declared: off at first, not counted
                CollectionRoles.RoleOf = Roles;
                LegendCounts drawn = LegendCounts.Of(e, filter);
                Assert.AreNotSame(all, drawn);
                Assert.AreEqual(3, drawn.Hits(Reconstructed.Good), "the step's two hits left out");
                Assert.AreEqual(1, drawn.Tracks(Reconstructed.Good), "the seeded track left out");
                Assert.AreEqual(1, drawn.Hits(Reconstructed.Ambiguous));
                Assert.AreEqual(1, drawn.Tracks(Reconstructed.Ambiguous));
                Assert.AreEqual("3 hits · 1 track", LegendCounts.Said(drawn.Hits(Reconstructed.Good), drawn.Tracks(Reconstructed.Good)));

                // switched on, they count as the judgement has them
                var step = new List<int>();
                for (int i = 0; i < e.Hits.Count; i++)
                    if (e.CollectionName(ItemKind.Hit, i) == "TrackerStepHits") step.Add(i);
                Assert.AreEqual(2, step.Count);
                EventCollections.Set(filter, "TrackerStepHits", true);
                EventCollections.Set(filter, "TruthSeededTracks", true);
                drawn = LegendCounts.Of(e, filter);
                foreach (Reconstructed quality in (Reconstructed[])Enum.GetValues(typeof(Reconstructed)))
                    Assert.AreEqual(3 * (quality == Reconstructed.Good ? 1 : 0) + (quality == Reconstructed.Ambiguous || quality == Reconstructed.Wrong ? 1 : 0) + step.FindAll(i => q.OfHit(i) == quality).Count,
                        drawn.Hits(quality), "with the step's hits, " + quality);
                Assert.AreEqual(2, drawn.Tracks(Reconstructed.Good));

                // a collection switched off by its name: its hits left out, and what it missed
                EventCollections.Set(filter, "OtherRecHits", false);
                EventCollections.Set(filter, "TrackerSimHits", false);
                drawn = LegendCounts.Of(e, filter);
                Assert.AreEqual(2 + step.FindAll(i => q.OfHit(i) == Reconstructed.Good).Count, drawn.Hits(Reconstructed.Good));
                Assert.AreEqual(0, drawn.MissedHits, "the simulated hits switched off");
                Assert.AreEqual(1, drawn.MissedParticles, "the particles still on");
                Assert.AreEqual("1 particle", LegendCounts.Said(drawn.MissedHits, drawn.MissedParticles, "particles"));
            }
            finally
            {
                CollectionRoles.RoleOf = roles;
            }
        }

        // Tracks as a reconstruction keeps them beside its own: A's track, of one point (at its reference: no line), its
        // segments through the tracker and its projection to the calorimeters (lines), made of the same two hits and linked
        // to A as it is; B's track, of no point of its own, and its segments (a line, of a third hit); and a track of another
        // collection, a line linked to A, made of no hit the file names.
        private static Event Lines()
        {
            var b = new EventBuilder();
            int a = b.Add(Pion(1)), c = b.Add(Pion(-1));
            int[] hit = new int[3];
            for (int k = 0; k < 3; k++) hit[k] = b.Add(new Hit { Stage = Stage.Reconstruction, Collection = "TrackerRecHits", Id = k, Position = new Vec3(10 * (k + 1), 100, 0), Energy = 2e-4, Time = 1, Particle = -1 });
            int Track(string collection, int points, int particle, params int[] of)
            {
                int t = b.Add(new Track { Stage = Stage.Reconstruction, Collection = collection, QOverP = 1, FirstPoint = -1 });
                for (int k = 0; k < points; k++)
                    b.Add(new TrackPoint { Stage = Stage.Reconstruction, Collection = collection, Position = new Vec3(10 * k, 10 * t, 0), Time = k, PathLength = 10 * k, Owner = new ItemRef(ItemKind.Track, t) });
                b.Add(new Link { Stage = Stage.Reconstruction, Collection = "TrackAssociations", From = new ItemRef(ItemKind.Track, t), To = new ItemRef(ItemKind.Particle, particle), Weight = 1 });
                foreach (int h in of)
                    b.Add(new Link { Stage = Stage.Reconstruction, Collection = collection + ".measurements", From = new ItemRef(ItemKind.Track, t), To = new ItemRef(ItemKind.Hit, h), Weight = 1 });
                return t;
            }
            Track("Tracks", 1, a, hit[0], hit[1]);
            Track("TrackSegments", 3, a, hit[0], hit[1]);
            Track("TrackProjections", 2, a, hit[0], hit[1]);
            Track("Tracks", 0, c, hit[2]);
            Track("TrackSegments", 3, c, hit[2]);
            Track("OtherTracks", 2, a);
            b.Header.Source = "legend lines test";
            return b.Build();
        }

        [Test]
        public void ATrackIsCountedWhereALineIsDrawnForItAndOnceWhereSeveralCollectionsDrawIt()
        {
            Func<string, CollectionRole> roles = CollectionRoles.RoleOf;
            try
            {
                CollectionRoles.RoleOf = null;
                Event e = Lines();
                RecoQuality q = RecoQuality.Of(e);
                Assert.IsTrue(q.TracksLinked);
                Assert.AreEqual(6, q.Tracks(Reconstructed.Good), "the judgement has each track, one particle each");

                LegendCounts counted = LegendCounts.Count(e, new EventFilter(), q, null);
                Assert.AreEqual(3, counted.Tracks(Reconstructed.Good), "A's segments (its projection is the same track again), B's segments, the other collection's track");
                Assert.AreEqual(3, counted.TracksNotCounted(Reconstructed.Good), "A's track of one point and its projection, B's track of no point");
                Assert.AreEqual("3 tracks", LegendCounts.Said(counted.Hits(Reconstructed.Good), counted.Tracks(Reconstructed.Good)));

                // the segments switched off: A's projection draws its track then, counted; B's is drawn by nothing
                var filter = new EventFilter();
                EventCollections.Set(filter, "TrackSegments", false);
                counted = LegendCounts.Count(e, filter, q, null);
                Assert.AreEqual(2, counted.Tracks(Reconstructed.Good), "A's projection, the other collection's track");
                Assert.AreEqual(2, counted.TracksNotCounted(Reconstructed.Good), "A's track of one point, B's of none; the segments left out not at all");
            }
            finally
            {
                CollectionRoles.RoleOf = roles;
            }
        }

        [Test]
        public void TheLegendCountsWhatTheTimeWindowLeavesInAndWhatItLeavesOutApart()
        {
            Func<string, CollectionRole> roles = CollectionRoles.RoleOf;
            try
            {
                CollectionRoles.RoleOf = null;
                Event e = Tracked(late: true);
                RecoQuality q = RecoQuality.Of(e);
                var filter = new EventFilter();
                LegendCounts all = LegendCounts.Of(e, filter);
                Assert.AreEqual(6, all.Hits(Reconstructed.Good), "no window: the late hit too");
                Assert.AreEqual(0, all.LeftOut(Reconstructed.Good));
                Assert.AreEqual(0, all.MissedLeftOut);

                // a window from 0 to 1.5 ns: the late hit and the simulated hits made at 2 ns are not drawn, counted apart
                filter.TimeWindow = true;
                filter.TimeAtImpact = false;
                filter.TimeCentre = 0.75;
                filter.TimeHalfWidth = 0.75;
                Assert.IsTrue(filter.HasWindow(e));
                LegendCounts windowed = LegendCounts.Of(e, filter);
                Assert.AreNotSame(all, windowed, "counted again: the window is another");
                Assert.AreEqual(5, windowed.Hits(Reconstructed.Good));
                Assert.AreEqual(1, windowed.LeftOut(Reconstructed.Good), "the late hit");
                Assert.AreEqual(2, windowed.Tracks(Reconstructed.Good), "a track's line is drawn whatever the window: the clock runs along it");
                Assert.AreEqual(3, windowed.MissedHits, "B's second, C's first and second");
                Assert.AreEqual(1, windowed.MissedParticles, "C, born in the window");
                Assert.AreEqual(2, windowed.MissedLeftOut, "A's last and C's last, made at 2 ns");
                Assert.AreEqual(q.Missed, windowed.MissedHits + windowed.MissedParticles + windowed.MissedLeftOut, "all that was missed, drawn or left out");
                Assert.AreSame(windowed, LegendCounts.Of(e, filter), "kept while nothing changes");

                // the window moved past everything: no hit drawn, every one counted apart
                filter.TimeCentre = 100;
                LegendCounts past = LegendCounts.Of(e, filter);
                Assert.AreNotSame(windowed, past);
                Assert.AreEqual(0, past.Hits(Reconstructed.Good) + past.Hits(Reconstructed.Ambiguous) + past.Hits(Reconstructed.Wrong));
                Assert.AreEqual(6, past.LeftOut(Reconstructed.Good));
                Assert.AreEqual(1, past.LeftOut(Reconstructed.Ambiguous), "the ambiguous hit");
                Assert.AreEqual(1, past.Tracks(Reconstructed.Ambiguous), "its track still drawn");
                Assert.AreEqual(0, past.MissedHits + past.MissedParticles);
                Assert.AreEqual(q.Missed, past.MissedLeftOut);

                // a category switched off hides what it holds, and leaves the counts as they are: the same as with every one on
                filter.TimeWindow = false;
                foreach (Stage off in new[] { Stage.Simulation, Stage.Reconstruction, Stage.Generator })
                {
                    filter.Generator = off != Stage.Generator;
                    filter.Simulation = off != Stage.Simulation;
                    filter.Reconstruction = off != Stage.Reconstruction;
                    LegendCounts without = LegendCounts.Of(e, filter);
                    Assert.AreEqual(all.Hits(Reconstructed.Good), without.Hits(Reconstructed.Good), off + " off: the reconstruction's hits");
                    Assert.AreEqual(all.Tracks(Reconstructed.Ambiguous), without.Tracks(Reconstructed.Ambiguous), off + " off: its tracks");
                    Assert.AreEqual((all.MissedHits, all.MissedParticles, 0), (without.MissedHits, without.MissedParticles, without.MissedLeftOut), off + " off: what was missed");
                    Assert.AreEqual(0, without.LeftOut(Reconstructed.Good), off + " off: nothing counted as left out");
                }
            }
            finally
            {
                CollectionRoles.RoleOf = roles;
            }
        }

        [Test]
        public void AColourCountIsSaidShortHitsThenTracks()
        {
            Assert.AreEqual("44 hits", LegendCounts.Said(44, 0));
            Assert.AreEqual("382 hits · 44 tracks", LegendCounts.Said(382, 44));
            Assert.AreEqual("1 hit · 1 track", LegendCounts.Said(1, 1));
            Assert.AreEqual("3 tracks", LegendCounts.Said(0, 3));
            Assert.AreEqual("0", LegendCounts.Said(0, 0));
            Assert.AreEqual("2 hits · 1 particle", LegendCounts.Said(2, 1, "particles"));
        }

        [Test]
        public void AColourOfTheLegendIsDrawnDarkerOnATowerItsOpacityKept()
        {
            Color shaded = StageColours.Shaded(new Color(1f, 0.5f, 0.25f, 0.8f));
            Assert.AreEqual(StageColours.TowerShade, shaded.r, 1e-6f);
            Assert.AreEqual(0.5f * StageColours.TowerShade, shaded.g, 1e-6f);
            Assert.AreEqual(0.25f * StageColours.TowerShade, shaded.b, 1e-6f);
            Assert.AreEqual(0.8f, shaded.a, 1e-6f);
            Assert.That(StageColours.TowerShade, Is.GreaterThan(0.3f).And.LessThan(0.9f), "darker, and still its colour");
        }

        [Test]
        public void WhatTheExperimentLeavesOffAtFirstIsNotLeftOutUntilSwitchedOnAndOffAgain()
        {
            Func<string, CollectionRole> roles = CollectionRoles.RoleOf;
            try
            {
                CollectionRoles.RoleOf = null;
                Event e = Tracked();
                var filter = new EventFilter();
                Assert.IsTrue(filter.LeavesNothingOut && filter.IsOpenFor(e), "nothing declared, nothing off");

                CollectionRoles.RoleOf = Roles;
                Assert.IsFalse(filter.IsOpenFor(e), "the step and the repeat are not drawn");
                Assert.IsTrue(filter.LeavesNothingOut, "but the experiment leaves them off at first: nothing is said left out");
                EventCollections.Set(filter, "TrackerStepHits", true);
                Assert.IsTrue(filter.LeavesNothingOut, "switched on");
                EventCollections.Set(filter, "TrackerStepHits", false);
                Assert.IsFalse(filter.LeavesNothingOut, "switched on and off again: left out");
                EventCollections.AllOn(filter);
                Assert.IsTrue(filter.LeavesNothingOut && filter.IsOpenFor(e), "all on: every collection drawn");

                EventCollections.Set(filter, "Tracks", false);
                Assert.IsFalse(filter.LeavesNothingOut, "a collection of its own switched off");
                EventCollections.Set(filter, "Tracks", true);
                filter.Generator = false;
                Assert.IsFalse(filter.LeavesNothingOut, "a stage switched off");
            }
            finally
            {
                CollectionRoles.RoleOf = roles;
            }
        }
    }
}
