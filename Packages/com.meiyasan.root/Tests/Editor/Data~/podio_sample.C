// A small podio file of EDM4hep classes, written twice — as a TTree and as an RNTuple — the way podio
// lays them out, for RootView's tests (PodioTests, PodioValuesTests). The classes are declared here with
// EDM4hep's field names; the bridge that reads the files has no dictionary for any of them, as with a real file.
//
//   root -l -b -q 'podio_sample.C+("OUTPUT_DIRECTORY")'
//
// Entry 0: a mu+ (generator) and a photon it made (simulation); two tracker hits of the muon; one
// EDM4hep track with three states on an exact helix in Bz = 2 T (pT 1 GeV, tanLambda 0.5); a link
// from the track to the muon, weight 0.75. Entry 1: three particles of its own, then four of sources merged
// into it, marked by 1000 times the source on their generator status (an e- of status 1001 and a photon of
// 1000, source 1; a photon of 2001, source 2, and an e- of status 0 it made, which has no mark of its own);
// a calorimeter's two raw hits (cells 11 and 12), its two reconstructed hits, each with its raw hit as a
// one-to-one relation (as models built on EDM4hep relate them), one simulated hit in cell 11, and a link
// from raw hit 0 to that simulated hit. Entry 2: what a reconstruction that timed one track of two made of
// a pi+ (generator) whose hit in the vertex tracker is at 1 ns, in EDM4eic's classes (a model built on
// EDM4hep, known to the bridge's own types table): a track no detector timed (0 ± 2000 ns), a track timed
// at 4 ± 0.025 ns, a cluster timed at 250 ns (a calorimeter's time, long after the collision), and three
// reconstructed particles: one of the untimed track and the cluster, one of the timed track, one of the
// cluster alone ("Tracks", "Clusters", "ReconstructedParticles", "_ReconstructedParticles_tracks",
// "_ReconstructedParticles_clusters"). Entry 3: a time frame of two collisions as an event builder writes it, its raw
// hits and simulated hits left out of the file: three particles (statuses 10001 and 11001, two processes, and 2001, a
// band of background); six tracker hits ("TrackerHits", EDM4eic's), each related one-to-one to its raw hit
// ("_TrackerHits_rawHit"); the raw hits' links to the simulated hits that made them ("TrackerRawHitLinks", podio's
// LinkData), each weighing the candidate's collision k x 1 000 000 + the status of the particle that made the hit (k 0:
// no collision of the candidate): hits 0 and 1 the candidate's collision 1 (1010001), hit 2 its collision 2 (2011001),
// hit 3 both, hit 4 the background's status alone (2001), hit 5 no link; three measurements of one hit each ("TrackerMeasurements", "_TrackerMeasurements_hits"),
// a track of measurements 0 and 1 and one of measurement 2 ("_Tracks_measurements"), each drawn by a segment of
// three points that follows it ("TrackSegments", "_TrackSegments_points", "_TrackSegments_track"), and a third segment,
// of no point, that follows the first track; a projection of one point that follows the first track too, in a collection
// the file holds before the segments ("TrackProjections"); the first track's link to the first particle, weight 0.875
// ("TrackLinks", podio's LinkData); four reconstructed particles, of track 0, of track 1, of no track but linked to the
// second particle with the weight 2011001 ("ReconstructedParticleLinks"), and of nothing.
//
// Numbers a reconstruction keeps in vector members, each element's a range of the member (PodioValuesTests):
// in each entry a label, one event header whose weights are [class, probability, …] ("Labels",
// "_Labels_weights"); the track's hit numbers per subdetector (int, "_SiTracks_subdetectorHitNumbers"); and in
// entry 1 an event header per reconstructed calorimeter hit, related to its hit, its weights one number each
// ("HitLabels", "_HitLabels_hit", "_HitLabels_weights": 2 and -1).
#include <ROOT/RNTupleModel.hxx>
#include <ROOT/RNTupleWriter.hxx>
#include <TFile.h>
#include <TTree.h>

#include <cmath>
#include <cstdint>
#include <string>
#include <vector>

namespace podio {
struct ObjectID {
   int32_t index = -1;
   uint32_t collectionID = 0;
};
// A link's own data (its two ends are relations of its collection).
struct LinkData { float weight = 1; };
} // namespace podio

namespace edm4hep {
struct Vector3f { float x = 0, y = 0, z = 0; };
struct Vector3d { double x = 0, y = 0, z = 0; };
struct EventHeaderData { uint64_t eventNumber = 0; uint32_t runNumber = 0; uint64_t timeStamp = 0; double weight = 1; uint32_t weights_begin = 0, weights_end = 0; };
struct MCParticleData {
   int32_t PDG = 0, generatorStatus = 0, simulatorStatus = 0;
   float charge = 0, time = 0;
   double mass = 0;
   Vector3d vertex, endpoint, momentum, momentumAtEndpoint;
   uint32_t parents_begin = 0, parents_end = 0, daughters_begin = 0, daughters_end = 0;
};
struct SimTrackerHitData {
   uint64_t cellID = 0;
   float eDep = 0, time = 0, pathLength = 0;
   int32_t quality = 0;
   Vector3d position;
   Vector3f momentum;
};
struct TrackState {
   int32_t location = 0;
   float D0 = 0, phi = 0, omega = 0, Z0 = 0, tanLambda = 0, time = 0;
   Vector3f referencePoint;
};
struct TrackData {
   int32_t type = 0;
   float chi2 = 0;
   int32_t ndf = 0, Nholes = 0;
   uint32_t subdetectorHitNumbers_begin = 0, subdetectorHitNumbers_end = 0;
   uint32_t trackStates_begin = 0, trackStates_end = 0, trackerHits_begin = 0, trackerHits_end = 0;
};
struct TrackMCParticleLinkData { float weight = 1; };
struct RawCalorimeterHitData { uint64_t cellID = 0; int32_t amplitude = 0; int32_t timeStamp = 0; };
struct CalorimeterHitData {
   uint64_t cellID = 0;
   float energy = 0, energyError = 0, time = 0, timeError = 0;
   Vector3f position;
   int32_t type = 0;
};
struct SimCalorimeterHitData {
   uint64_t cellID = 0;
   float energy = 0;
   Vector3f position;
   uint32_t contributions_begin = 0, contributions_end = 0;
};
} // namespace edm4hep

// An experiment's own type on top of EDM4hep (the fields of a SimTrackerHit): read only when a types
// file says what it is.
namespace myexp {
struct WireHitData {
   uint64_t cellID = 0;
   float eDep = 0, time = 0;
   edm4hep::Vector3d position;
};
// A link from a raw hit (not drawn) to a simulated hit.
struct CaloRawHitSimHitLinkData { float weight = 1; };
} // namespace myexp

// A model built on EDM4hep, with the fields of its classes the bridge reads (and their relations' ranges).
namespace edm4eic {
struct TrackData {
   int32_t type = 0;
   edm4hep::Vector3f position, momentum;
   float time = 0, timeError = 0, charge = 0, chi2 = 0;
   uint32_t ndf = 0;
   int32_t pdg = 0;
   uint32_t measurements_begin = 0, measurements_end = 0;
};
struct ClusterData {
   int32_t type = 0;
   float energy = 0, energyError = 0, time = 0, timeError = 0;
   uint32_t nhits = 0;
   edm4hep::Vector3f position;
   uint32_t clusters_begin = 0, clusters_end = 0, hits_begin = 0, hits_end = 0;
};
struct ReconstructedParticleData {
   int32_t type = 0;
   float energy = 0;
   edm4hep::Vector3f momentum, referencePoint;
   float charge = 0, mass = 0, goodnessOfPID = 0;
   int32_t PDG = 0;
   uint32_t clusters_begin = 0, clusters_end = 0, tracks_begin = 0, tracks_end = 0, particles_begin = 0, particles_end = 0;
};
// A reconstructed tracker hit, related one-to-one to the raw hit it was made of ("_<collection>_rawHit").
struct TrackerHitData {
   uint64_t cellID = 0;
   edm4hep::Vector3f position;
   float time = 0, timeError = 0, edep = 0, edepError = 0;
};
// What a track was fitted to: a measurement on a surface, made of hits.
struct Measurement2DData {
   uint64_t surface = 0;
   float time = 0, timeError = 0;
   uint32_t hits_begin = 0, hits_end = 0;
};
// A point of a track where it crossed a surface, as the fit put it.
struct TrackPoint {
   uint64_t surface = 0;
   uint32_t system = 0;
   edm4hep::Vector3f position, momentum;
   float time = 0, timeError = 0, theta = 0, phi = 0, pathlength = 0, pathlengthError = 0;
};
// A track drawn by its points ("_<collection>_points"), related one-to-one to the track it follows ("_<collection>_track").
struct TrackSegmentData {
   float length = 0, lengthError = 0;
   uint32_t points_begin = 0, points_end = 0;
};
} // namespace edm4eic

#ifdef __ROOTCLING__
#pragma link C++ class podio::ObjectID+;
#pragma link C++ class std::vector<podio::ObjectID>+;
#pragma link C++ class podio::LinkData+;
#pragma link C++ class std::vector<podio::LinkData>+;
#pragma link C++ class edm4hep::Vector3f+;
#pragma link C++ class edm4hep::Vector3d+;
#pragma link C++ class edm4hep::EventHeaderData+;
#pragma link C++ class std::vector<edm4hep::EventHeaderData>+;
#pragma link C++ class edm4hep::MCParticleData+;
#pragma link C++ class std::vector<edm4hep::MCParticleData>+;
#pragma link C++ class edm4hep::SimTrackerHitData+;
#pragma link C++ class std::vector<edm4hep::SimTrackerHitData>+;
#pragma link C++ class edm4hep::TrackState+;
#pragma link C++ class std::vector<edm4hep::TrackState>+;
#pragma link C++ class edm4hep::TrackData+;
#pragma link C++ class std::vector<edm4hep::TrackData>+;
#pragma link C++ class edm4hep::TrackMCParticleLinkData+;
#pragma link C++ class std::vector<edm4hep::TrackMCParticleLinkData>+;
#pragma link C++ class edm4hep::RawCalorimeterHitData+;
#pragma link C++ class std::vector<edm4hep::RawCalorimeterHitData>+;
#pragma link C++ class edm4hep::CalorimeterHitData+;
#pragma link C++ class std::vector<edm4hep::CalorimeterHitData>+;
#pragma link C++ class edm4hep::SimCalorimeterHitData+;
#pragma link C++ class std::vector<edm4hep::SimCalorimeterHitData>+;
#pragma link C++ class myexp::CaloRawHitSimHitLinkData+;
#pragma link C++ class std::vector<myexp::CaloRawHitSimHitLinkData>+;
#pragma link C++ class myexp::WireHitData+;
#pragma link C++ class std::vector<myexp::WireHitData>+;
#pragma link C++ class edm4eic::TrackData+;
#pragma link C++ class std::vector<edm4eic::TrackData>+;
#pragma link C++ class edm4eic::ClusterData+;
#pragma link C++ class std::vector<edm4eic::ClusterData>+;
#pragma link C++ class edm4eic::ReconstructedParticleData+;
#pragma link C++ class std::vector<edm4eic::ReconstructedParticleData>+;
#pragma link C++ class edm4eic::TrackerHitData+;
#pragma link C++ class std::vector<edm4eic::TrackerHitData>+;
#pragma link C++ class edm4eic::Measurement2DData+;
#pragma link C++ class std::vector<edm4eic::Measurement2DData>+;
#pragma link C++ class edm4eic::TrackPoint+;
#pragma link C++ class std::vector<edm4eic::TrackPoint>+;
#pragma link C++ class edm4eic::TrackSegmentData+;
#pragma link C++ class std::vector<edm4eic::TrackSegmentData>+;
#endif

namespace {

// podio's collection id: MurmurHash3_x86_32 of the name, seed 0.
uint32_t Id(const std::string &name)
{
   const auto *d = reinterpret_cast<const uint8_t *>(name.data());
   const int n = int(name.size()), blocks = n / 4;
   auto rotl = [](uint32_t x, int r) { return (x << r) | (x >> (32 - r)); };
   uint32_t h = 0;
   for (int i = 0; i < blocks; ++i) {
      uint32_t k = uint32_t(d[4 * i]) | uint32_t(d[4 * i + 1]) << 8 | uint32_t(d[4 * i + 2]) << 16 | uint32_t(d[4 * i + 3]) << 24;
      k *= 0xcc9e2d51; k = rotl(k, 15); k *= 0x1b873593;
      h ^= k; h = rotl(h, 13); h = h * 5 + 0xe6546b64;
   }
   uint32_t k = 0;
   switch (n & 3) {
   case 3: k ^= uint32_t(d[4 * blocks + 2]) << 16; [[fallthrough]];
   case 2: k ^= uint32_t(d[4 * blocks + 1]) << 8; [[fallthrough]];
   case 1: k ^= d[4 * blocks]; k *= 0xcc9e2d51; k = rotl(k, 15); k *= 0x1b873593; h ^= k;
   }
   h ^= uint32_t(n);
   h ^= h >> 16; h *= 0x85ebca6b; h ^= h >> 13; h *= 0xc2b2ae35; h ^= h >> 16;
   return h;
}

struct Event {
   std::vector<edm4hep::EventHeaderData> header;
   std::vector<edm4hep::MCParticleData> particles;
   std::vector<podio::ObjectID> parents, daughters;
   std::vector<edm4hep::SimTrackerHitData> hits;
   std::vector<podio::ObjectID> hitParticle;
   std::vector<edm4hep::TrackData> tracks;
   std::vector<int32_t> trackHitNumbers;
   std::vector<edm4hep::TrackState> states;
   std::vector<podio::ObjectID> trackHits;
   std::vector<edm4hep::TrackMCParticleLinkData> links;
   std::vector<podio::ObjectID> linkFrom, linkTo;
   std::vector<myexp::WireHitData> wireHits;
   std::vector<podio::ObjectID> wireHitParticle;
   std::vector<edm4hep::RawCalorimeterHitData> rawHits;
   std::vector<edm4hep::CalorimeterHitData> caloHits;
   std::vector<podio::ObjectID> caloRawHit;
   std::vector<edm4hep::SimCalorimeterHitData> simCaloHits;
   std::vector<myexp::CaloRawHitSimHitLinkData> caloLinks;
   std::vector<podio::ObjectID> caloLinkFrom, caloLinkTo;
   std::vector<edm4hep::EventHeaderData> labels, hitLabels;
   std::vector<double> labelWeights, hitLabelWeights;
   std::vector<podio::ObjectID> hitLabelHit;
   std::vector<edm4eic::TrackData> recoTracks;
   std::vector<edm4eic::ClusterData> recoClusters;
   std::vector<edm4eic::ReconstructedParticleData> recoParticles;
   std::vector<podio::ObjectID> recoParticleTracks, recoParticleClusters;
   std::vector<edm4eic::TrackerHitData> trackerHits;
   std::vector<podio::ObjectID> trackerRawHit;
   std::vector<podio::LinkData> rawHitLinks, recoParticleLinks;
   std::vector<podio::ObjectID> rawHitLinkFrom, rawHitLinkTo, recoParticleLinkFrom, recoParticleLinkTo;
   std::vector<edm4eic::Measurement2DData> measurements;
   std::vector<podio::ObjectID> measurementHits, trackMeasurements;
   std::vector<edm4eic::TrackSegmentData> segments, projections;
   std::vector<edm4eic::TrackPoint> segmentPoints, projectionPoints;
   std::vector<podio::ObjectID> segmentTrack, projectionTrack;
   std::vector<podio::LinkData> trackLinks;
   std::vector<podio::ObjectID> trackLinkFrom, trackLinkTo;
};

// An element of numbers kept in a vector member: its range there.
void Keep(edm4hep::EventHeaderData &element, std::vector<double> &member, std::initializer_list<double> weights)
{
   element.weights_begin = uint32_t(member.size());
   member.insert(member.end(), weights);
   element.weights_end = uint32_t(member.size());
}

// The helix the track's states lie on (mm, GeV, T): EDM4hep's convention, omega > 0 turning clockwise seen from +z.
const double kBz = 2.0, kPt = 1.0, kPhi = 0.3, kTanL = 0.5, kD0 = 0.2, kZ0 = 1.0;
const double kOmega = 0.299792458e-3 * kBz / kPt; // a positive particle in +z field
void Along(double s, double &x, double &y, double &z, double &phi)
{
   const double x0 = -kD0 * std::sin(kPhi), y0 = kD0 * std::cos(kPhi);
   phi = kPhi - kOmega * s;
   x = x0 + (std::sin(kPhi) - std::sin(phi)) / kOmega;
   y = y0 + (std::cos(phi) - std::cos(kPhi)) / kOmega;
   z = kZ0 + s * kTanL;
}

std::vector<Event> Make()
{
   std::vector<Event> events(4);
   const uint32_t mc = Id("MCParticles"), siHits = Id("VXDCollection"), siTracks = Id("SiTracks");
   {
      Event &e = events[0];
      e.header.push_back({7, 42, 1700000000, 1.0});
      double x, y, z, phi;
      Along(800, x, y, z, phi);
      edm4hep::MCParticleData mu;
      mu.PDG = -13; mu.generatorStatus = 1; mu.charge = 1; mu.mass = 0.1056583755;
      mu.momentum = {kPt * std::cos(kPhi), kPt * std::sin(kPhi), kPt * kTanL};
      mu.endpoint = {x, y, z};
      mu.daughters_begin = 0; mu.daughters_end = 1;
      edm4hep::MCParticleData gamma;
      gamma.PDG = 22; gamma.generatorStatus = 0; gamma.time = 1.5;
      gamma.vertex = {x, y, z}; gamma.momentum = {0, 0.01, 0.02}; gamma.endpoint = {x, y + 100, z + 200};
      gamma.parents_begin = 0; gamma.parents_end = 1;
      e.particles = {mu, gamma};
      e.daughters.push_back({1, mc});
      e.parents.push_back({0, mc});
      for (double s : {300.0, 800.0}) {
         Along(s, x, y, z, phi);
         edm4hep::SimTrackerHitData h;
         h.cellID = uint64_t(s); h.eDep = 1e-4f; h.time = float(s / 299.792458); h.position = {x, y, z};
         e.hits.push_back(h);
         e.hitParticle.push_back({0, mc});
      }
      edm4hep::TrackData t;
      t.chi2 = 3.5f; t.ndf = 4; t.trackStates_begin = 0; t.trackStates_end = 3; t.trackerHits_begin = 0; t.trackerHits_end = 2;
      t.subdetectorHitNumbers_begin = 0; t.subdetectorHitNumbers_end = 3;
      e.tracks.push_back(t);
      e.trackHitNumbers = {2, 0, 1};
      e.labels.emplace_back();
      Keep(e.labels.back(), e.labelWeights, {3, 0.75, 0.125, 1, 1});
      // At the IP (location 1) with the impact parameters; at the first (2) and last (3) hit, each about itself.
      edm4hep::TrackState ip;
      ip.location = 1; ip.D0 = float(kD0); ip.phi = float(kPhi); ip.omega = float(kOmega); ip.Z0 = float(kZ0); ip.tanLambda = float(kTanL);
      e.states.push_back(ip);
      int location = 2;
      for (double s : {300.0, 800.0}) {
         Along(s, x, y, z, phi);
         edm4hep::TrackState st;
         st.location = location++; st.phi = float(phi); st.omega = float(kOmega); st.tanLambda = float(kTanL);
         st.referencePoint = {float(x), float(y), float(z)};
         e.states.push_back(st);
      }
      e.trackHits = {{0, siHits}, {1, siHits}};
      // The experiment's own hit, by the photon.
      myexp::WireHitData wire;
      wire.cellID = 99; wire.eDep = 2e-4f; wire.time = 4.5f; wire.position = {x, y + 50, z + 100};
      e.wireHits.push_back(wire);
      e.wireHitParticle.push_back({1, mc});
      e.links.push_back({0.75f});
      e.linkFrom.push_back({0, siTracks});
      e.linkTo.push_back({0, mc});
   }
   {
      Event &e = events[1];
      e.header.push_back({8, 42, 1700000001, 1.0});
      for (int pdg : {211, -211, 2212}) {
         edm4hep::MCParticleData p;
         p.PDG = pdg; p.generatorStatus = 1; p.charge = pdg == -211 ? -1 : 1; p.momentum = {0.5, 0.0, 1.0};
         e.particles.push_back(p);
      }
      // what was merged into it: source k's particles carry 1000 k on their generator status
      for (int status : {1001, 1000, 2001}) {
         edm4hep::MCParticleData p;
         p.PDG = status == 1001 ? 11 : 22; p.generatorStatus = status; p.charge = status == 1001 ? -1 : 0; p.momentum = {0.0, 0.1, 0.2};
         e.particles.push_back(p);
      }
      edm4hep::MCParticleData made;
      made.PDG = 11; made.generatorStatus = 0; made.charge = -1; made.momentum = {0.0, 0.05, 0.1};
      made.parents_begin = 0; made.parents_end = 1;
      e.particles.push_back(made);
      e.parents.push_back({5, mc});
      const uint32_t raw = Id("CaloRawHits"), sim = Id("CaloSimHits"), calo = Id("CaloHits");
      for (uint64_t cell : {11u, 12u}) {
         e.rawHits.push_back({cell, 100, 0});
         edm4hep::CalorimeterHitData h;
         h.cellID = cell; h.energy = 0.5f; h.position = {0, 1000, float(10 * cell)};
         e.caloHits.push_back(h);
         e.caloRawHit.push_back({int32_t(e.rawHits.size() - 1), raw});
         // what a reconstruction made of the hit: a plain field, and one weight in the member
         e.hitLabels.emplace_back();
         e.hitLabels.back().weight = cell == 11 ? 0.9 : 0.2;
         Keep(e.hitLabels.back(), e.hitLabelWeights, {cell == 11 ? 2.0 : -1.0});
         e.hitLabelHit.push_back({int32_t(e.caloHits.size() - 1), calo});
      }
      e.labels.emplace_back();
      Keep(e.labels.back(), e.labelWeights, {7, 0.5, 0.25, 2, 1});
      edm4hep::SimCalorimeterHitData s;
      s.cellID = 11; s.energy = 0.4f; s.position = {0, 1000, 110};
      e.simCaloHits.push_back(s);
      e.caloLinks.push_back({1.0f});
      e.caloLinkFrom.push_back({0, raw});
      e.caloLinkTo.push_back({0, sim});
   }
   {
      Event &e = events[2];
      e.header.push_back({9, 42, 1700000002, 1.0});
      edm4hep::MCParticleData pion;
      pion.PDG = 211; pion.generatorStatus = 1; pion.charge = 1; pion.mass = 0.13957039; pion.momentum = {1.0, 0.0, 0.5};
      e.particles.push_back(pion);
      edm4hep::SimTrackerHitData h;
      h.cellID = 7; h.eDep = 1e-4f; h.time = 1.0f; h.position = {30, 0, 15};
      e.hits.push_back(h);
      e.hitParticle.push_back({0, mc});
      // a track no detector timed (a reconstruction gives it 0 ± 2000 ns), and one timed
      edm4eic::TrackData untimed;
      untimed.type = 1; untimed.momentum = {1.0f, 0.0f, 0.5f}; untimed.charge = 1; untimed.chi2 = 2; untimed.ndf = 3; untimed.pdg = 211;
      untimed.time = 0; untimed.timeError = 2000;
      edm4eic::TrackData timed = untimed;
      timed.momentum = {0.0f, 1.0f, -0.5f}; timed.time = 4; timed.timeError = 0.025f;
      e.recoTracks = {untimed, timed};
      // a cluster whose time is a calorimeter's, long after the collision
      edm4eic::ClusterData late;
      late.energy = 0.8f; late.time = 250; late.timeError = 1; late.nhits = 5; late.position = {1500, 0, 750};
      e.recoClusters.push_back(late);
      const uint32_t tracks = Id("Tracks"), clusters = Id("Clusters");
      auto particle = [&](int pdg, edm4hep::Vector3f momentum, std::vector<int> ofTracks, std::vector<int> ofClusters) {
         edm4eic::ReconstructedParticleData p;
         p.PDG = pdg; p.charge = 1; p.mass = 0.13957039f; p.momentum = momentum;
         p.tracks_begin = uint32_t(e.recoParticleTracks.size());
         for (int t : ofTracks) e.recoParticleTracks.push_back({t, tracks});
         p.tracks_end = uint32_t(e.recoParticleTracks.size());
         p.clusters_begin = uint32_t(e.recoParticleClusters.size());
         for (int c : ofClusters) e.recoParticleClusters.push_back({c, clusters});
         p.clusters_end = uint32_t(e.recoParticleClusters.size());
         e.recoParticles.push_back(p);
      };
      particle(211, {1.0f, 0.0f, 0.5f}, {0}, {0}); // the untimed track and the late cluster
      particle(211, {0.0f, 1.0f, -0.5f}, {1}, {}); // the timed track
      particle(211, {1.0f, 0.0f, 0.5f}, {}, {0});  // the cluster alone
   }
   {
      // A time frame of two collisions: what made each hit is named by its raw hit's links alone.
      Event &e = events[3];
      e.header.push_back({10, 42, 1700000003, 1.0});
      for (int status : {10001, 11001, 2001}) {
         edm4hep::MCParticleData p;
         p.PDG = status == 2001 ? 22 : 211; p.generatorStatus = status; p.charge = status == 2001 ? 0 : 1;
         p.mass = status == 2001 ? 0 : 0.13957039; p.time = status == 10001 ? 100 : status == 11001 ? 120 : 90; p.momentum = {0.5, 0.0, 1.0};
         e.particles.push_back(p);
      }
      const uint32_t raw = Id("TrackerRawHits"), sim = Id("TrackerSimHits"), trackerHits = Id("TrackerHits"), measurements = Id("TrackerMeasurements");
      const float first = 1000000 + 10001, second = 2000000 + 11001, background = 2001; // exact in a float, as below 2^24
      const std::vector<std::vector<float>> linksOfHit = {{first}, {first}, {second}, {first, second}, {background}, {}};
      int32_t simulated = 0;
      for (size_t i = 0; i < linksOfHit.size(); ++i) {
         edm4eic::TrackerHitData h;
         h.cellID = 100 + i; h.position = {float(50 + 10 * i), 0, 0}; h.time = float(100 + i); h.timeError = 1; h.edep = 1e-4f;
         e.trackerHits.push_back(h);
         e.trackerRawHit.push_back({int32_t(i), raw});
         for (float weight : linksOfHit[i]) {
            e.rawHitLinks.push_back({weight});
            e.rawHitLinkFrom.push_back({int32_t(i), raw});
            e.rawHitLinkTo.push_back({simulated++, sim});
         }
      }
      // a measurement of each of the first three hits; a track of measurements 0 and 1, one of measurement 2
      for (int32_t i = 0; i < 3; ++i) {
         edm4eic::Measurement2DData m;
         m.surface = uint64_t(i); m.time = float(100 + i); m.timeError = 1;
         m.hits_begin = uint32_t(e.measurementHits.size());
         e.measurementHits.push_back({i, trackerHits});
         m.hits_end = uint32_t(e.measurementHits.size());
         e.measurements.push_back(m);
      }
      for (const std::vector<int32_t> &of : {std::vector<int32_t>{0, 1}, std::vector<int32_t>{2}}) {
         edm4eic::TrackData t;
         t.type = 1; t.momentum = {1.0f, 0.0f, 0.5f}; t.charge = 1; t.chi2 = 2; t.ndf = 3; t.pdg = 211; t.time = 0; t.timeError = 2000;
         t.measurements_begin = uint32_t(e.trackMeasurements.size());
         for (int32_t m : of) e.trackMeasurements.push_back({m, measurements});
         t.measurements_end = uint32_t(e.trackMeasurements.size());
         e.recoTracks.push_back(t);
      }
      // reconstructed particles of track 0, of track 1, of no track (linked to the second particle), of nothing
      const uint32_t tracks = Id("Tracks"), recoParticles = Id("ReconstructedParticles");
      // each track drawn by a segment that follows it, of three points on its way (no detector timed them)
      for (int32_t k = 0; k < 2; ++k) {
         edm4eic::TrackSegmentData segment;
         segment.points_begin = uint32_t(e.segmentPoints.size());
         for (int j = 0; j < 3; ++j) {
            edm4eic::TrackPoint point;
            point.surface = uint64_t(j); point.position = {float(20 * j), float(5 * k), float(10 * j)}; point.momentum = {1.0f, 0.0f, 0.5f};
            point.time = 0; point.timeError = 2000; point.pathlength = float(std::sqrt(500.0) * j);
            e.segmentPoints.push_back(point);
         }
         segment.points_end = uint32_t(e.segmentPoints.size());
         segment.length = float(std::sqrt(500.0) * 2);
         e.segments.push_back(segment);
         e.segmentTrack.push_back({k, tracks});
      }
      // a segment of no point that follows the first track (it draws nothing)
      edm4eic::TrackSegmentData nothing;
      nothing.points_begin = nothing.points_end = uint32_t(e.segmentPoints.size());
      e.segments.push_back(nothing);
      e.segmentTrack.push_back({0, tracks});
      // a projection of the first track, of one point, in a collection before the segments
      {
         edm4eic::TrackSegmentData projection;
         projection.points_begin = uint32_t(e.projectionPoints.size());
         edm4eic::TrackPoint point;
         point.surface = 7; point.position = {40.0f, 0.0f, 20.0f}; point.momentum = {1.0f, 0.0f, 0.5f};
         point.time = 0; point.timeError = 2000; point.pathlength = float(std::sqrt(2000.0));
         e.projectionPoints.push_back(point);
         projection.points_end = uint32_t(e.projectionPoints.size());
         e.projections.push_back(projection);
         e.projectionTrack.push_back({0, tracks});
      }
      // the first track's truth: the first particle
      e.trackLinks.push_back({0.875f});
      e.trackLinkFrom.push_back({0, tracks});
      e.trackLinkTo.push_back({0, mc});
      for (int32_t k = 0; k < 4; ++k) {
         edm4eic::ReconstructedParticleData p;
         p.PDG = 211; p.charge = 1; p.mass = 0.13957039f; p.momentum = {1.0f, 0.0f, 0.5f};
         p.tracks_begin = uint32_t(e.recoParticleTracks.size());
         if (k < 2) e.recoParticleTracks.push_back({k, tracks});
         p.tracks_end = uint32_t(e.recoParticleTracks.size());
         p.clusters_begin = p.clusters_end = uint32_t(e.recoParticleClusters.size());
         e.recoParticles.push_back(p);
      }
      e.recoParticleLinks.push_back({second});
      e.recoParticleLinkFrom.push_back({2, recoParticles});
      e.recoParticleLinkTo.push_back({1, mc});
   }
   return events;
}

} // namespace

void podio_sample(const char *directory)
{
   const std::vector<Event> events = Make();
   const std::string dir = directory;
   {
      TFile file((dir + "/podio_sample.ttree.root").c_str(), "RECREATE");
      TTree tree("events", "events");
      Event e;
      tree.Branch("EventHeader", &e.header, 32000, 99);
      tree.Branch("MCParticles", &e.particles, 32000, 99);
      tree.Branch("_MCParticles_parents", &e.parents, 32000, 99);
      tree.Branch("_MCParticles_daughters", &e.daughters, 32000, 99);
      tree.Branch("VXDCollection", &e.hits, 32000, 99);
      tree.Branch("_VXDCollection_particle", &e.hitParticle, 32000, 99);
      tree.Branch("SiTracks", &e.tracks, 32000, 99);
      tree.Branch("_SiTracks_subdetectorHitNumbers", &e.trackHitNumbers, 32000, 99);
      tree.Branch("_SiTracks_trackStates", &e.states, 32000, 99);
      tree.Branch("_SiTracks_trackerHits", &e.trackHits, 32000, 99);
      tree.Branch("SiTracksMCTruthLink", &e.links, 32000, 99);
      tree.Branch("_SiTracksMCTruthLink_from", &e.linkFrom, 32000, 99);
      tree.Branch("_SiTracksMCTruthLink_to", &e.linkTo, 32000, 99);
      tree.Branch("WireHits", &e.wireHits, 32000, 99);
      tree.Branch("_WireHits_particle", &e.wireHitParticle, 32000, 99);
      tree.Branch("CaloRawHits", &e.rawHits, 32000, 99);
      tree.Branch("CaloHits", &e.caloHits, 32000, 99);
      tree.Branch("_CaloHits_rawHit", &e.caloRawHit, 32000, 99);
      tree.Branch("CaloSimHits", &e.simCaloHits, 32000, 99);
      tree.Branch("CaloRawHitLinks", &e.caloLinks, 32000, 99);
      tree.Branch("_CaloRawHitLinks_from", &e.caloLinkFrom, 32000, 99);
      tree.Branch("_CaloRawHitLinks_to", &e.caloLinkTo, 32000, 99);
      tree.Branch("Labels", &e.labels, 32000, 99);
      tree.Branch("_Labels_weights", &e.labelWeights, 32000, 99);
      tree.Branch("HitLabels", &e.hitLabels, 32000, 99);
      tree.Branch("_HitLabels_hit", &e.hitLabelHit, 32000, 99);
      tree.Branch("_HitLabels_weights", &e.hitLabelWeights, 32000, 99);
      tree.Branch("Tracks", &e.recoTracks, 32000, 99);
      tree.Branch("Clusters", &e.recoClusters, 32000, 99);
      tree.Branch("ReconstructedParticles", &e.recoParticles, 32000, 99);
      tree.Branch("_ReconstructedParticles_tracks", &e.recoParticleTracks, 32000, 99);
      tree.Branch("_ReconstructedParticles_clusters", &e.recoParticleClusters, 32000, 99);
      tree.Branch("TrackerHits", &e.trackerHits, 32000, 99);
      tree.Branch("_TrackerHits_rawHit", &e.trackerRawHit, 32000, 99);
      tree.Branch("TrackerRawHitLinks", &e.rawHitLinks, 32000, 99);
      tree.Branch("_TrackerRawHitLinks_from", &e.rawHitLinkFrom, 32000, 99);
      tree.Branch("_TrackerRawHitLinks_to", &e.rawHitLinkTo, 32000, 99);
      tree.Branch("TrackerMeasurements", &e.measurements, 32000, 99);
      tree.Branch("_TrackerMeasurements_hits", &e.measurementHits, 32000, 99);
      tree.Branch("_Tracks_measurements", &e.trackMeasurements, 32000, 99);
      tree.Branch("ReconstructedParticleLinks", &e.recoParticleLinks, 32000, 99);
      tree.Branch("_ReconstructedParticleLinks_from", &e.recoParticleLinkFrom, 32000, 99);
      tree.Branch("_ReconstructedParticleLinks_to", &e.recoParticleLinkTo, 32000, 99);
      tree.Branch("TrackProjections", &e.projections, 32000, 99);
      tree.Branch("_TrackProjections_points", &e.projectionPoints, 32000, 99);
      tree.Branch("_TrackProjections_track", &e.projectionTrack, 32000, 99);
      tree.Branch("TrackSegments", &e.segments, 32000, 99);
      tree.Branch("_TrackSegments_points", &e.segmentPoints, 32000, 99);
      tree.Branch("_TrackSegments_track", &e.segmentTrack, 32000, 99);
      tree.Branch("TrackLinks", &e.trackLinks, 32000, 99);
      tree.Branch("_TrackLinks_from", &e.trackLinkFrom, 32000, 99);
      tree.Branch("_TrackLinks_to", &e.trackLinkTo, 32000, 99);
      for (const Event &one : events) {
         e = one;
         tree.Fill();
      }
      tree.Write();
   }
   {
      auto model = ROOT::RNTupleModel::Create();
      auto header = model->MakeField<std::vector<edm4hep::EventHeaderData>>("EventHeader");
      auto particles = model->MakeField<std::vector<edm4hep::MCParticleData>>("MCParticles");
      auto parents = model->MakeField<std::vector<podio::ObjectID>>("_MCParticles_parents");
      auto daughters = model->MakeField<std::vector<podio::ObjectID>>("_MCParticles_daughters");
      auto hits = model->MakeField<std::vector<edm4hep::SimTrackerHitData>>("VXDCollection");
      auto hitParticle = model->MakeField<std::vector<podio::ObjectID>>("_VXDCollection_particle");
      auto tracks = model->MakeField<std::vector<edm4hep::TrackData>>("SiTracks");
      auto trackHitNumbers = model->MakeField<std::vector<int32_t>>("_SiTracks_subdetectorHitNumbers");
      auto states = model->MakeField<std::vector<edm4hep::TrackState>>("_SiTracks_trackStates");
      auto trackHits = model->MakeField<std::vector<podio::ObjectID>>("_SiTracks_trackerHits");
      auto links = model->MakeField<std::vector<edm4hep::TrackMCParticleLinkData>>("SiTracksMCTruthLink");
      auto linkFrom = model->MakeField<std::vector<podio::ObjectID>>("_SiTracksMCTruthLink_from");
      auto linkTo = model->MakeField<std::vector<podio::ObjectID>>("_SiTracksMCTruthLink_to");
      auto wireHits = model->MakeField<std::vector<myexp::WireHitData>>("WireHits");
      auto wireHitParticle = model->MakeField<std::vector<podio::ObjectID>>("_WireHits_particle");
      auto rawHits = model->MakeField<std::vector<edm4hep::RawCalorimeterHitData>>("CaloRawHits");
      auto caloHits = model->MakeField<std::vector<edm4hep::CalorimeterHitData>>("CaloHits");
      auto caloRawHit = model->MakeField<std::vector<podio::ObjectID>>("_CaloHits_rawHit");
      auto simCaloHits = model->MakeField<std::vector<edm4hep::SimCalorimeterHitData>>("CaloSimHits");
      auto caloLinks = model->MakeField<std::vector<myexp::CaloRawHitSimHitLinkData>>("CaloRawHitLinks");
      auto caloLinkFrom = model->MakeField<std::vector<podio::ObjectID>>("_CaloRawHitLinks_from");
      auto caloLinkTo = model->MakeField<std::vector<podio::ObjectID>>("_CaloRawHitLinks_to");
      auto labels = model->MakeField<std::vector<edm4hep::EventHeaderData>>("Labels");
      auto labelWeights = model->MakeField<std::vector<double>>("_Labels_weights");
      auto hitLabels = model->MakeField<std::vector<edm4hep::EventHeaderData>>("HitLabels");
      auto hitLabelHit = model->MakeField<std::vector<podio::ObjectID>>("_HitLabels_hit");
      auto hitLabelWeights = model->MakeField<std::vector<double>>("_HitLabels_weights");
      auto recoTracks = model->MakeField<std::vector<edm4eic::TrackData>>("Tracks");
      auto recoClusters = model->MakeField<std::vector<edm4eic::ClusterData>>("Clusters");
      auto recoParticles = model->MakeField<std::vector<edm4eic::ReconstructedParticleData>>("ReconstructedParticles");
      auto recoParticleTracks = model->MakeField<std::vector<podio::ObjectID>>("_ReconstructedParticles_tracks");
      auto recoParticleClusters = model->MakeField<std::vector<podio::ObjectID>>("_ReconstructedParticles_clusters");
      auto trackerHits = model->MakeField<std::vector<edm4eic::TrackerHitData>>("TrackerHits");
      auto trackerRawHit = model->MakeField<std::vector<podio::ObjectID>>("_TrackerHits_rawHit");
      auto rawHitLinks = model->MakeField<std::vector<podio::LinkData>>("TrackerRawHitLinks");
      auto rawHitLinkFrom = model->MakeField<std::vector<podio::ObjectID>>("_TrackerRawHitLinks_from");
      auto rawHitLinkTo = model->MakeField<std::vector<podio::ObjectID>>("_TrackerRawHitLinks_to");
      auto measurements = model->MakeField<std::vector<edm4eic::Measurement2DData>>("TrackerMeasurements");
      auto measurementHits = model->MakeField<std::vector<podio::ObjectID>>("_TrackerMeasurements_hits");
      auto trackMeasurements = model->MakeField<std::vector<podio::ObjectID>>("_Tracks_measurements");
      auto recoParticleLinks = model->MakeField<std::vector<podio::LinkData>>("ReconstructedParticleLinks");
      auto recoParticleLinkFrom = model->MakeField<std::vector<podio::ObjectID>>("_ReconstructedParticleLinks_from");
      auto recoParticleLinkTo = model->MakeField<std::vector<podio::ObjectID>>("_ReconstructedParticleLinks_to");
      auto projections = model->MakeField<std::vector<edm4eic::TrackSegmentData>>("TrackProjections");
      auto projectionPoints = model->MakeField<std::vector<edm4eic::TrackPoint>>("_TrackProjections_points");
      auto projectionTrack = model->MakeField<std::vector<podio::ObjectID>>("_TrackProjections_track");
      auto segments = model->MakeField<std::vector<edm4eic::TrackSegmentData>>("TrackSegments");
      auto segmentPoints = model->MakeField<std::vector<edm4eic::TrackPoint>>("_TrackSegments_points");
      auto segmentTrack = model->MakeField<std::vector<podio::ObjectID>>("_TrackSegments_track");
      auto trackLinks = model->MakeField<std::vector<podio::LinkData>>("TrackLinks");
      auto trackLinkFrom = model->MakeField<std::vector<podio::ObjectID>>("_TrackLinks_from");
      auto trackLinkTo = model->MakeField<std::vector<podio::ObjectID>>("_TrackLinks_to");
      auto writer = ROOT::RNTupleWriter::Recreate(std::move(model), "events", dir + "/podio_sample.rntuple.root");
      for (const Event &one : events) {
         *header = one.header; *particles = one.particles; *parents = one.parents; *daughters = one.daughters;
         *hits = one.hits; *hitParticle = one.hitParticle; *tracks = one.tracks; *trackHitNumbers = one.trackHitNumbers; *states = one.states;
         *trackHits = one.trackHits; *links = one.links; *linkFrom = one.linkFrom; *linkTo = one.linkTo; *wireHits = one.wireHits;
         *wireHitParticle = one.wireHitParticle; *rawHits = one.rawHits; *caloHits = one.caloHits; *caloRawHit = one.caloRawHit;
         *simCaloHits = one.simCaloHits; *caloLinks = one.caloLinks; *caloLinkFrom = one.caloLinkFrom; *caloLinkTo = one.caloLinkTo;
         *labels = one.labels; *labelWeights = one.labelWeights; *hitLabels = one.hitLabels; *hitLabelHit = one.hitLabelHit;
         *hitLabelWeights = one.hitLabelWeights; *recoTracks = one.recoTracks; *recoClusters = one.recoClusters;
         *recoParticles = one.recoParticles; *recoParticleTracks = one.recoParticleTracks; *recoParticleClusters = one.recoParticleClusters;
         *trackerHits = one.trackerHits; *trackerRawHit = one.trackerRawHit; *rawHitLinks = one.rawHitLinks; *rawHitLinkFrom = one.rawHitLinkFrom;
         *rawHitLinkTo = one.rawHitLinkTo; *measurements = one.measurements; *measurementHits = one.measurementHits;
         *trackMeasurements = one.trackMeasurements; *recoParticleLinks = one.recoParticleLinks; *recoParticleLinkFrom = one.recoParticleLinkFrom;
         *recoParticleLinkTo = one.recoParticleLinkTo; *projections = one.projections; *projectionPoints = one.projectionPoints;
         *projectionTrack = one.projectionTrack; *segments = one.segments; *segmentPoints = one.segmentPoints;
         *segmentTrack = one.segmentTrack; *trackLinks = one.trackLinks; *trackLinkFrom = one.trackLinkFrom; *trackLinkTo = one.trackLinkTo;
         writer->Fill();
      }
   }
}
