using System.Collections.Generic;
using NUnit.Framework;
using RootView.EditorTools;
using RootView.Physics;
using RootView.Rendering;
using UnityEngine;

namespace RootView.Tests
{
    /// <summary>
    /// What the orbit goes round: the tower piece or jet cone picked in the Scene view before the part picked out, and
    /// that before the interaction point; the piece's middle and the cone half way along its axis, put in the scene
    /// through the layer's place; the same piece or cone found again when they are drawn anew, and let go once another
    /// event is shown. Plain arithmetic and bookkeeping on the records (<see cref="OrbitCamera.Centres"/>, which
    /// <see cref="OrbitCamera.Centre"/> and <see cref="OrbitCamera.CentreName"/> go through): runs without the engine.
    /// </summary>
    public sealed class OrbitCentreTests
    {
        // A point the orbit may go round, there or not, and how many times it was asked for.
        private sealed class Candidate
        {
            private readonly bool there;
            private readonly Vector3 at;
            private readonly string called;
            public int Asked;

            public Candidate(bool there, Vector3 at, string called)
            {
                this.there = there;
                this.at = at;
                this.called = called;
            }

            public bool Ask(out Vector3 centre, out string name)
            {
                Asked++;
                centre = at;
                name = called;
                return there;
            }
        }

        // The layer turned a quarter turn about y and moved 10 along x: its x is the scene's -z, its z the scene's x.
        private static readonly Matrix4x4 LayerToScene = new Matrix4x4(new Vector4(0f, 0f, -1f, 0f), new Vector4(0f, 1f, 0f, 0f),
                                                                        new Vector4(1f, 0f, 0f, 0f), new Vector4(10f, 0f, 0f, 1f));

        [Test]
        public void APickOfTheEventComesFirstThenThePartThenTheInteractionPoint()
        {
            var pick = new Candidate(true, new Vector3(1f, 0f, 0f), "the tower piece");
            var part = new Candidate(true, new Vector3(2f, 0f, 0f), "calo_0");
            var point = new Candidate(true, new Vector3(3f, 0f, 0f), "the interaction point");
            var none = new Candidate(false, new Vector3(9f, 9f, 9f), "nothing");
            var origin = new Vector3(4f, 0f, 0f);

            Assert.That(OrbitCamera.Centres.Choose(pick.Ask, part.Ask, point.Ask, origin, out string name), Is.EqualTo(new Vector3(1f, 0f, 0f)));
            Assert.That(name, Is.EqualTo("the tower piece"), "a tower piece beats the part picked out");
            Assert.That(part.Asked + point.Asked, Is.Zero, "what comes after the first there is not asked");

            Assert.That(OrbitCamera.Centres.Choose(none.Ask, part.Ask, point.Ask, origin, out name), Is.EqualTo(new Vector3(2f, 0f, 0f)));
            Assert.That(name, Is.EqualTo("calo_0"), "nothing of the event picked: the part");
            Assert.That(OrbitCamera.Centres.Choose(none.Ask, none.Ask, point.Ask, origin, out name), Is.EqualTo(new Vector3(3f, 0f, 0f)));
            Assert.That(name, Is.EqualTo("the interaction point"));
            Assert.That(OrbitCamera.Centres.Choose(none.Ask, none.Ask, none.Ask, origin, out name), Is.EqualTo(origin));
            Assert.That(name, Is.EqualTo("the origin"), "no event: the detector's origin");
            Assert.That(OrbitCamera.Centres.Choose(none.Ask, null, null, Vector3.zero, out name), Is.EqualTo(Vector3.zero), "no detector: the scene's origin");
        }

        [Test]
        public void APickIsGoneRoundInTheSceneWhileItsEventIsShown()
        {
            OutreachLayer.TowerRecord piece = Piece(2, 1.0, 30, "good", 1, pieces: 2); // its middle (1, 2, 5) in the layer
            var towers = new List<OutreachLayer.TowerRecord> { Piece(3, 1.0, 30, "good", 1), piece };
            var cones = new List<OutreachLayer.ConeRecord>();
            object shown = new object(), next = new object();
            var seen = new OrbitCamera.Centres.Seen();
            var part = new Candidate(true, new Vector3(2f, 0f, 0f), "calo_0");
            var point = new Candidate(true, new Vector3(3f, 0f, 0f), "the interaction point");

            Assert.That(OrbitCamera.Centres.OfPick(piece, null, towers, cones, shown, LayerToScene, seen, out Vector3 centre, out string name), Is.True);
            Assert.That((centre - new Vector3(15f, 2f, -1f)).magnitude, Is.LessThan(1e-5f), "the piece's middle, put in the scene through the layer's place");
            Assert.That(name, Is.EqualTo("the tower piece"));

            // drawn anew in the same event (a style changed, or the filter): the same cell's piece, where it is now
            OutreachLayer.TowerRecord redrawn = Piece(2, 1.0, 30, "good", 1, pieces: 2);
            redrawn.Start = new Vector3(1f, 2f, 4f);
            var towersAgain = new List<OutreachLayer.TowerRecord> { redrawn };
            bool InThisEvent(out Vector3 c, out string n) => OrbitCamera.Centres.OfPick(piece, null, towersAgain, cones, shown, LayerToScene, seen, out c, out n);
            centre = OrbitCamera.Centres.Choose(InThisEvent, part.Ask, point.Ask, Vector3.zero, out name);
            Assert.That((centre - new Vector3(16f, 2f, -1f)).magnitude, Is.LessThan(1e-5f), "kept through the redraw, before the part");
            Assert.That(name, Is.EqualTo("the tower piece"));

            // another event shown: let go, though a piece of the same cell is drawn there
            bool InTheNext(out Vector3 c, out string n) => OrbitCamera.Centres.OfPick(piece, null, towersAgain, cones, next, LayerToScene, seen, out c, out n);
            Assert.That(OrbitCamera.Centres.Choose(InTheNext, part.Ask, point.Ask, Vector3.zero, out name), Is.EqualTo(new Vector3(2f, 0f, 0f)));
            Assert.That(name, Is.EqualTo("calo_0"), "picked in an event no longer shown: the part picked out");
            Assert.That(OrbitCamera.Centres.Choose(InTheNext, null, point.Ask, Vector3.zero, out name), Is.EqualTo(new Vector3(3f, 0f, 0f)));
            Assert.That(name, Is.EqualTo("the interaction point"), "or the interaction point");

            // first met where it is not drawn: picked in an event since replaced, never gone round
            var late = new OrbitCamera.Centres.Seen();
            Assert.That(OrbitCamera.Centres.OfPick(piece, null, towersAgain, cones, next, LayerToScene, late, out _, out _), Is.False);
            // nothing picked, or its cell drawn no more
            Assert.That(OrbitCamera.Centres.OfPick(null, null, towers, cones, shown, LayerToScene, new OrbitCamera.Centres.Seen(), out _, out _), Is.False);
            var gone = new OrbitCamera.Centres.Seen();
            Assert.That(OrbitCamera.Centres.OfPick(piece, null, towers, cones, shown, LayerToScene, gone, out _, out _), Is.True);
            Assert.That(OrbitCamera.Centres.OfPick(piece, null, new List<OutreachLayer.TowerRecord> { Piece(2, 1.2, 30, "good", 1) }, cones, shown, LayerToScene, gone, out _, out _),
                        Is.False, "its cell gone in the redraw");
        }

        [Test]
        public void AConePickedIsGoneRoundHalfWayAlongItInTheScene()
        {
            var cone = new OutreachLayer.ConeRecord { Apex = Vector3.zero, Axis = new Vector3(1f, 0f, 0f), Length = 2f, HalfAngle = 0.2f, Jet = new Jet { Members = new[] { 4, 1 } } };
            var cones = new List<OutreachLayer.ConeRecord> { cone };
            var towers = new List<OutreachLayer.TowerRecord>();
            object shown = new object();
            var seen = new OrbitCamera.Centres.Seen();
            Assert.That(OrbitCamera.Centres.OfPick(null, cone, towers, cones, shown, LayerToScene, seen, out Vector3 centre, out string name), Is.True);
            Assert.That((centre - new Vector3(10f, 0f, -1f)).magnitude, Is.LessThan(1e-5f), "half way along it, in the scene");
            Assert.That(name, Is.EqualTo("the jet cone"));

            // drawn anew: the cone led by the same particle
            var again = new OutreachLayer.ConeRecord { Apex = Vector3.zero, Axis = new Vector3(0f, 0f, 1f), Length = 4f, Jet = new Jet { Members = new[] { 4 } } };
            Assert.That(OrbitCamera.Centres.OfPick(null, cone, towers, new List<OutreachLayer.ConeRecord> { again }, shown, Matrix4x4.identity, seen, out centre, out _), Is.True);
            Assert.That((centre - new Vector3(0f, 0f, 2f)).magnitude, Is.LessThan(1e-5f));
        }

        private static OutreachLayer.TowerRecord Piece(int collection, double eta, double phi, string says, int slot, int pieces = 1) =>
            new OutreachLayer.TowerRecord
            {
                Start = new Vector3(1f, 2f, 3f), Axis = new Vector3(0f, 0f, 1f), Width = 0.1f, Length = 4f,
                Collection = collection, EtaLow = eta, EtaHigh = eta + 0.1, PhiLow = phi, PhiHigh = phi + 5, Says = says, Slot = slot, Pieces = pieces,
            };

        private static OutreachLayer.ConeRecord Cone(params int[] members) => new OutreachLayer.ConeRecord { Jet = new Jet { Members = members } };

        [Test]
        public void APieceIsGoneRoundItsMiddle()
        {
            var piece = new OutreachLayer.TowerRecord { Start = new Vector3(1f, 2f, 3f), Axis = new Vector3(0f, 0.6f, 0.8f), Width = 0.2f, Length = 5f };
            Vector3 middle = OrbitCamera.Centres.OfTower(piece);
            Assert.That((middle - new Vector3(1f, 3.5f, 5f)).magnitude, Is.LessThan(1e-5f), "half way along its axis from where it starts");
        }

        [Test]
        public void AConeIsGoneRoundHalfWayAlongItNotItsApex()
        {
            var cone = new OutreachLayer.ConeRecord { Apex = new Vector3(0f, 0f, 0.1f), Axis = new Vector3(1f, 0f, 0f), Length = 2f, HalfAngle = 0.2f };
            Vector3 centre = OrbitCamera.Centres.OfCone(cone);
            Assert.That((centre - new Vector3(1f, 0f, 0.1f)).magnitude, Is.LessThan(1e-5f), "half way from the apex to the open end");
            Assert.That((centre - cone.Apex).magnitude, Is.EqualTo(1f).Within(1e-5f), "not the apex: the interaction point, gone round with nothing picked");
        }

        [Test]
        public void APieceIsNamedForWhatItIs()
        {
            Assert.That(OrbitCamera.Centres.NameOf(new OutreachLayer.TowerRecord { Pieces = 1 }), Is.EqualTo("the tower"), "a tower of one colour");
            Assert.That(OrbitCamera.Centres.NameOf(new OutreachLayer.TowerRecord { Pieces = 3 }), Is.EqualTo("the tower piece"), "one of several");
        }

        [Test]
        public void ThePiecePickedIsFoundAgainWhenDrawnAnew()
        {
            OutreachLayer.TowerRecord was = Piece(2, 1.0, 30, "good", 1, pieces: 2);
            OutreachLayer.TowerRecord sameCellOtherColour = Piece(2, 1.0, 30, "ambiguous", 1, pieces: 2);
            OutreachLayer.TowerRecord same = Piece(2, 1.0, 30, "good", 1, pieces: 2);
            OutreachLayer.TowerRecord otherCell = Piece(2, 1.2, 30, "good", 1);
            OutreachLayer.TowerRecord otherCollection = Piece(3, 1.0, 30, "good", 1);
            Assert.That(OrbitCamera.Centres.Again(new List<OutreachLayer.TowerRecord> { otherCollection, otherCell, sameCellOtherColour, same }, was), Is.SameAs(same),
                        "the same cell, colour and collision");
            Assert.That(OrbitCamera.Centres.Again(new List<OutreachLayer.TowerRecord> { otherCollection, sameCellOtherColour }, was), Is.SameAs(sameCellOtherColour),
                        "its colour gone: the cell's first piece");
            Assert.That(OrbitCamera.Centres.Again(new List<OutreachLayer.TowerRecord> { otherCollection, otherCell }, was), Is.Null, "the cell gone");
        }

        [Test]
        public void TheConePickedIsFoundAgainByItsLeadingParticle()
        {
            OutreachLayer.ConeRecord was = Cone(7, 3), same = Cone(7, 9), other = Cone(3, 7);
            Assert.That(OrbitCamera.Centres.Again(new List<OutreachLayer.ConeRecord> { other, same }, was), Is.SameAs(same));
            Assert.That(OrbitCamera.Centres.Again(new List<OutreachLayer.ConeRecord> { other }, was), Is.Null, "its leading particle in no cone");
            Assert.That(OrbitCamera.Centres.Again(new List<OutreachLayer.ConeRecord> { Cone() }, Cone()), Is.Null, "a cone of no particle is not found again");
        }

        [Test]
        public void APieceIsGoneRoundItsOwnMiddleNotItsPartsMiddle()
        {
            // A part along the beam, two metres long, and a piece of it at its far end.
            var part = new GameObject("part");
            try
            {
                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
                body.transform.SetParent(part.transform, false);
                body.transform.localScale = new Vector3(0.5f, 0.5f, 2f);
                GameObject piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                piece.transform.SetParent(part.transform, false);
                piece.transform.localPosition = new Vector3(0f, 0f, 1.5f);
                piece.transform.localScale = new Vector3(0.2f, 0.2f, 0.2f);

                Assert.That(OrbitCamera.PieceCentre(piece, out Vector3 centre), Is.True);
                Assert.That(centre.z, Is.EqualTo(1.5f).Within(1e-4f), "the piece's middle");
                Assert.That(OrbitCamera.PieceCentre(part, out Vector3 whole), Is.True);
                Assert.That(whole.z, Is.EqualTo(0.3f).Within(1e-4f), "the part's: the box round its pieces, from -1 to 1.6");
                piece.GetComponent<Renderer>().enabled = false;
                Assert.That(OrbitCamera.PieceCentre(piece, out _), Is.False, "a piece that draws nothing gives no middle");
            }
            finally { Object.DestroyImmediate(part); }
        }
    }
}
