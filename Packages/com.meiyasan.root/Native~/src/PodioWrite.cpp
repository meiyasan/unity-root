// root-bridge write-podio FILE.rve --out FILE.edm4hep.root [--beams NAME,...]
//
// RootView's events written as an EDM4hep file, in podio's TTree layout, as ddsim and the simulations
// built on it write theirs: what an experiment's reconstruction, k4run, podio's and EDM4hep's own
// readers, and this bridge's `podio`, read.
// Generic: any file of RootView's events (EventIO.cs) is written the same way, whatever made it.
//
// ROOT writes a vector of a class only through that class's dictionary. The dictionary of the classes
// podio stores (dict/EDM4hepData.h, the same names and members as podio's) is a library of its own,
// libRootViewEDM4hep, beside the bridge's lib/ folder, without a rootmap: this command loads it by its
// path, and nothing else ever does, so the reader goes on reading every EDM4hep version without them.
//
//   MCParticles        the event's own particles of the generator and of the simulation (a particle
//                      of a source merged into the event, the background, is not the event's: left
//                      out, with its hits). Generator: status 1 (2 for one that is not final state, 4
//                      for one of the collections --beams names); simulation: status 0, created in
//                      the simulation. Parents and daughters from each particle's parent.
//   <name>Hits         the simulated hits of each collection, under a name podio takes (letters,
//                      digits and _). A collection with energy deposited: SimCalorimeterHits, each
//                      with one CaloHitContribution (<name>HitsContributions) of its particle; one
//                      without (a surface that scores what crosses it): SimTrackerHits.
//   EventHeader        the event's number, run and timestamp.
//
// Every event holds every collection, empty where it has none of it, as podio wants. Not written,
// and counted in the answer: track points (RootView traces paths again on reading), reconstructed
// items, clusters, tracks and links.
//
// Units: RootView's cm, GeV, ns in; EDM4hep's mm, GeV, ns out.
#include "Commands.h"
#include "EventFile.h"
#include "Output.h"
#include "PodioIds.h"

#include "EDM4hepData.h"

#include <TClass.h>
#include <TFile.h>
#include <TSystem.h>
#include <TTree.h>

#include <algorithm>
#include <cctype>
#include <cstdio>
#include <deque>
#include <functional>
#include <map>
#include <memory>
#include <set>
#include <sstream>
#include <string>
#include <vector>

#ifndef RB_EDM4HEP_LIBRARY
#define RB_EDM4HEP_LIBRARY "libRootViewEDM4hep.so"
#endif

namespace rb {

namespace {

constexpr double kMm = 10.0; // cm to mm
// What these files say of the podio and EDM4hep that wrote them, and each collection's schema version:
// as a simulation built on ddsim writes them (podio 1.9.0, EDM4hep 1.1.1), which tests/podio_layout.cpp
// holds the mirror to.
constexpr unsigned short kPodio[3] = {1, 9, 0}, kEDM4hep[3] = {1, 1, 1};
constexpr unsigned int kSchemaVersion = 6;
// EDM4hep's MCParticle: helicity unset; simulatorStatus bit "created in the simulation".
constexpr int kHelicityUnset = 9, kCreatedInSimulation = 1 << 30;
// HepMC's status of a beam particle, and of a particle that is not final state.
constexpr int kStatusBeam = 4, kStatusDecayed = 2;
const podio::ObjectID kNoObject{-2, 0};

const char *const kParticles = "MCParticles";
const char *const kHeader = "EventHeader";

// A collection name podio takes: letters, digits and _; "-" or "−" before a digit is "m" (a disk −1).
std::string Identifier(const std::string &name)
{
   std::string out;
   bool gap = false;
   for (size_t i = 0; i < name.size();) {
      const unsigned char c = static_cast<unsigned char>(name[i]);
      // U+2212 MINUS SIGN, three bytes in UTF-8
      const bool minus = c == '-' || (c == 0xE2 && i + 2 < name.size() && static_cast<unsigned char>(name[i + 1]) == 0x88 &&
                                      static_cast<unsigned char>(name[i + 2]) == 0x92);
      const size_t width = c == '-' ? 1 : minus ? 3 : 1;
      if (minus && i + width < name.size() && std::isdigit(static_cast<unsigned char>(name[i + width]))) {
         if (gap && !out.empty()) out += '_';
         gap = false;
         out += 'm';
      } else if (std::isalnum(c) || c == '_') {
         if (gap && !out.empty()) out += '_';
         gap = false;
         out += char(c);
      } else {
         gap = true;
      }
      i += width;
   }
   if (out.empty()) out = "Unnamed";
   if (std::isdigit(static_cast<unsigned char>(out[0]))) out = "C" + out;
   return out;
}

bool EndsWith(const std::string &s, const std::string &end)
{
   return s.size() >= end.size() && s.compare(s.size() - end.size(), end.size(), end) == 0;
}

std::string Version(const unsigned short (&v)[3])
{
   return std::to_string(v[0]) + "." + std::to_string(v[1]) + "." + std::to_string(v[2]);
}

std::string Lower(std::string s)
{
   for (char &c : s) c = char(std::tolower(static_cast<unsigned char>(c)));
   return s;
}

// One collection of hits as it is written.
struct HitCollection {
   std::string from;     // the name RootView gave it
   std::string name;     // the name it is written under
   bool calorimeter = false;
   uint32_t id = 0, contributionsId = 0;
   long count = 0;
   // the buffers of one event
   std::vector<edm4hep::SimCalorimeterHitData> calo;
   std::vector<edm4hep::CaloHitContributionData> contributions;
   std::vector<podio::ObjectID> caloLinks, contributionParticles;
   std::vector<edm4hep::SimTrackerHitData> tracker;
   std::vector<podio::ObjectID> trackerParticles;
   void Clear()
   {
      calo.clear();
      contributions.clear();
      caloLinks.clear();
      contributionParticles.clear();
      tracker.clear();
      trackerParticles.clear();
   }
};

// podio's generic parameters, kept empty: each tree has them.
struct Parameters {
   std::vector<std::string> intKeys, floatKeys, doubleKeys, stringKeys;
   std::vector<std::vector<int>> intValues;
   std::vector<std::vector<float>> floatValues;
   std::vector<std::vector<double>> doubleValues;
   std::vector<std::vector<std::string>> stringValues;
   void *p[8] = {&intKeys, &intValues, &floatKeys, &floatValues, &doubleKeys, &doubleValues, &stringKeys, &stringValues};
   void Branches(TTree &tree)
   {
      static const char *const names[8] = {"GPIntKeys", "GPIntValues", "GPFloatKeys", "GPFloatValues", "GPDoubleKeys", "GPDoubleValues", "GPStringKeys", "GPStringValues"};
      static const char *const types[8] = {"vector<string>", "vector<vector<int> >", "vector<string>", "vector<vector<float> >",
                                           "vector<string>", "vector<vector<double> >", "vector<string>", "vector<vector<string> >"};
      for (int i = 0; i < 8; ++i) tree.Branch(names[i], types[i], &p[i]);
   }
};

void Branch(TTree &tree, const std::string &name, const char *type, void *&address)
{
   if (!tree.Branch(name.c_str(), type, &address, 32000, 99)) Fail("ROOT could not make the branch " + name + " (" + type + ").");
}

} // namespace

int CmdWritePodio(const Args &args)
{
   const std::string in = Positional(args, 0), out = OptionValue(args, "--out");
   if (in.empty() || out.empty()) Fail("usage: root-bridge write-podio FILE.rve --out FILE.edm4hep.root [--beams NAME,...]", 2);
   std::set<std::string> beams;
   {
      std::stringstream list(OptionValue(args, "--beams"));
      for (std::string one; std::getline(list, one, ',');)
         if (!one.empty()) beams.insert(one);
   }

   // ---- the dictionary, by its own path ----
   // installed: lib/ beside bin/; in the build's own folder (its tests): beside the executable
   const std::string installed = ExecutableDirectory() + "/../lib/" + RB_EDM4HEP_LIBRARY, built = ExecutableDirectory() + "/" + RB_EDM4HEP_LIBRARY;
   const std::string library = gSystem->AccessPathName(installed.c_str()) && !gSystem->AccessPathName(built.c_str()) ? built : installed;
   if (gSystem->AccessPathName(library.c_str())) Fail("The library that writes EDM4hep is not installed beside the bridge (" + library + "): build the bridge again.");
   if (gSystem->Load(library.c_str()) < 0) Fail("ROOT could not load " + library + ".");
   for (const char *name : {"edm4hep::MCParticleData", "edm4hep::SimCalorimeterHitData", "edm4hep::SimTrackerHitData", "podio::ObjectID",
                            "podio::root_utils::CollectionWriteInfo"}) {
      TClass *c = TClass::GetClass(name);
      if (!c || !c->HasDictionary()) Fail(std::string("ROOT has no dictionary of ") + name + " after loading " + library + ".");
   }

   std::vector<rvev::Event> events;
   std::string problem;
   if (!rvev::Load(in, events, problem)) Fail(problem);
   if (events.empty()) Fail("There are no events to write.");

   // ---- what is written, over every event: which particles, which collections of hits ----
   long notPoints = 0, notTracks = 0, notClusters = 0, notLinks = 0, notReconstructed = 0, background = 0, backgroundHits = 0;
   std::vector<std::vector<int>> particleAt(events.size()); // each particle's place in MCParticles, -1 when left out
   std::map<std::string, HitCollection> byFrom;
   for (size_t e = 0; e < events.size(); ++e) {
      const rvev::Event &event = events[e];
      notPoints += long(event.points.size());
      notTracks += event.tracks;
      notClusters += event.clusters;
      notLinks += event.links;
      std::vector<int> &at = particleAt[e];
      at.assign(event.particles.size(), -1);
      int next = 0;
      for (size_t i = 0; i < event.particles.size(); ++i) {
         const rvev::Particle &p = event.particles[i];
         if (p.stage == rvev::Reconstruction) { ++notReconstructed; continue; }
         if (p.source > 0) { ++background; continue; }
         at[i] = next++;
      }
      for (const rvev::Hit &h : event.hits) {
         if (h.stage == rvev::Reconstruction) { ++notReconstructed; continue; }
         if (h.particle >= 0 && size_t(h.particle) < at.size() && at[size_t(h.particle)] < 0) { ++backgroundHits; continue; }
         HitCollection &c = byFrom[event.CollectionName(h.collection)];
         if (h.energy > 0) c.calorimeter = true;
      }
   }

   // names podio takes, each once, none of the others'
   std::set<std::string> taken{kParticles, kHeader};
   for (auto &[from, c] : byFrom) {
      std::string base = Identifier(from);
      if (!EndsWith(base, "Hits")) base += "Hits";
      std::string name = base;
      for (int n = 2; taken.count(name) || taken.count(name + "Contributions") || EndsWith(name, "Contributions"); ++n)
         name = base + "_" + std::to_string(n);
      c.from = from;
      c.name = name;
      taken.insert(name);
      if (c.calorimeter) taken.insert(name + "Contributions");
      c.id = CollectionId(name);
      c.contributionsId = CollectionId(name + "Contributions");
   }
   // in the order podio's files list them: by name, case aside
   std::vector<HitCollection *> collections;
   for (auto &entry : byFrom) collections.push_back(&entry.second);
   std::sort(collections.begin(), collections.end(), [](const HitCollection *a, const HitCollection *b) { return Lower(a->name) < Lower(b->name); });
   const uint32_t particlesId = CollectionId(kParticles), headerId = CollectionId(kHeader);

   // ---- the file: written beside, moved into place when whole ----
   const std::string partial = out + ".partial";
   std::unique_ptr<TFile> file(TFile::Open(partial.c_str(), "RECREATE"));
   if (!file || file->IsZombie()) Fail("Cannot write " + partial + ".");

   auto *tree = new TTree("events", "events data tree");
   std::vector<edm4hep::MCParticleData> particles;
   std::vector<podio::ObjectID> parents, daughters;
   std::vector<edm4hep::EventHeaderData> header;
   std::vector<double> weights;
   void *pParticles = &particles, *pParents = &parents, *pDaughters = &daughters, *pHeader = &header, *pWeights = &weights;

   // what podio_metadata lists of the events' collections
   std::vector<podio::root_utils::CollectionWriteInfo> infos;
   auto Info = [&](const std::string &name, const std::string &type, uint32_t id) {
      infos.push_back({id, "edm4hep::" + type + "Collection", false, kSchemaVersion, name, "std::vector<edm4hep::" + type + "Data>"});
   };

   // every collection with its relations right after it, by name (as podio does)
   std::vector<std::pair<std::string, std::function<void()>>> order;
   std::deque<void *> addresses; // what each branch reads its vector through: in place until the file is written
   auto Keep = [&](void *p) -> void *& { addresses.push_back(p); return addresses.back(); };
   order.emplace_back(kHeader, [&] {
      Branch(*tree, kHeader, "vector<edm4hep::EventHeaderData>", pHeader);
      Branch(*tree, std::string("_") + kHeader + "_weights", "vector<double>", pWeights);
      Info(kHeader, "EventHeader", headerId);
   });
   order.emplace_back(kParticles, [&] {
      Branch(*tree, kParticles, "vector<edm4hep::MCParticleData>", pParticles);
      Branch(*tree, std::string("_") + kParticles + "_parents", "vector<podio::ObjectID>", pParents);
      Branch(*tree, std::string("_") + kParticles + "_daughters", "vector<podio::ObjectID>", pDaughters);
      Info(kParticles, "MCParticle", particlesId);
   });
   for (HitCollection *c : collections)
      order.emplace_back(c->name, [&, c] {
         if (c->calorimeter) {
            Branch(*tree, c->name, "vector<edm4hep::SimCalorimeterHitData>", Keep(&c->calo));
            Branch(*tree, "_" + c->name + "_contributions", "vector<podio::ObjectID>", Keep(&c->caloLinks));
            Branch(*tree, c->name + "Contributions", "vector<edm4hep::CaloHitContributionData>", Keep(&c->contributions));
            Branch(*tree, "_" + c->name + "Contributions_particle", "vector<podio::ObjectID>", Keep(&c->contributionParticles));
            Info(c->name, "SimCalorimeterHit", c->id);
            Info(c->name + "Contributions", "CaloHitContribution", c->contributionsId);
         } else {
            Branch(*tree, c->name, "vector<edm4hep::SimTrackerHitData>", Keep(&c->tracker));
            Branch(*tree, "_" + c->name + "_particle", "vector<podio::ObjectID>", Keep(&c->trackerParticles));
            Info(c->name, "SimTrackerHit", c->id);
         }
      });
   std::stable_sort(order.begin(), order.end(), [](const auto &a, const auto &b) { return Lower(a.first) < Lower(b.first); });
   for (auto &one : order) one.second();
   Parameters eventParameters;
   eventParameters.Branches(*tree);

   long totalParticles = 0, totalHits = 0;
   for (size_t e = 0; e < events.size(); ++e) {
      const rvev::Event &event = events[e];
      const std::vector<int> &at = particleAt[e];
      particles.clear();
      parents.clear();
      daughters.clear();
      header.clear();
      weights.clear();
      for (HitCollection *c : collections) c->Clear();

      // each particle's daughters, and its momentum where it ends: its last point that has one
      std::vector<std::vector<int>> children(event.particles.size());
      for (size_t i = 0; i < event.particles.size(); ++i) {
         const int parent = event.particles[i].parent;
         if (at[i] >= 0 && parent >= 0 && size_t(parent) < event.particles.size() && at[size_t(parent)] >= 0) children[size_t(parent)].push_back(int(i));
      }
      std::vector<const rvev::Point *> last(event.particles.size(), nullptr);
      for (const rvev::Point &point : event.points)
         if (point.owner.kind == rvev::ParticleKind && point.owner.index >= 0 && size_t(point.owner.index) < last.size() && point.hasMomentum)
            last[size_t(point.owner.index)] = &point;

      for (size_t i = 0; i < event.particles.size(); ++i) {
         if (at[i] < 0) continue;
         const rvev::Particle &p = event.particles[i];
         edm4hep::MCParticleData d;
         d.PDG = p.pdg;
         if (p.stage == rvev::Generator) {
            d.generatorStatus = p.status == rvev::Intermediate ? (beams.count(event.CollectionName(p.collection)) ? kStatusBeam : kStatusDecayed) : 1;
            d.simulatorStatus = 0;
         } else {
            d.generatorStatus = 0;
            d.simulatorStatus = p.status == rvev::Primary ? 0 : kCreatedInSimulation;
         }
         d.charge = float(p.charge);
         d.time = float(p.time);
         d.mass = p.mass;
         d.vertex = {p.vertex[0] * kMm, p.vertex[1] * kMm, p.vertex[2] * kMm};
         if (p.hasEndpoint) d.endpoint = {p.endpoint[0] * kMm, p.endpoint[1] * kMm, p.endpoint[2] * kMm};
         d.momentum = {p.momentum[0], p.momentum[1], p.momentum[2]};
         if (const rvev::Point *end = last[i]) d.momentumAtEndpoint = {end->momentum[0], end->momentum[1], end->momentum[2]};
         d.helicity = kHelicityUnset;
         d.parents_begin = unsigned(parents.size());
         if (p.parent >= 0 && size_t(p.parent) < at.size() && at[size_t(p.parent)] >= 0) parents.push_back({at[size_t(p.parent)], particlesId});
         d.parents_end = unsigned(parents.size());
         d.daughters_begin = unsigned(daughters.size());
         for (int child : children[i]) daughters.push_back({at[size_t(child)], particlesId});
         d.daughters_end = unsigned(daughters.size());
         particles.push_back(d);
      }

      for (const rvev::Hit &h : event.hits) {
         if (h.stage == rvev::Reconstruction) continue;
         int particle = -1;
         if (h.particle >= 0 && size_t(h.particle) < at.size()) {
            particle = at[size_t(h.particle)];
            if (particle < 0) continue; // the background's
         }
         HitCollection &c = byFrom[event.CollectionName(h.collection)];
         const podio::ObjectID of = particle >= 0 ? podio::ObjectID{particle, particlesId} : kNoObject;
         if (c.calorimeter) {
            edm4hep::SimCalorimeterHitData d;
            d.cellID = static_cast<unsigned long>(h.cellId);
            d.energy = float(h.energy);
            d.position = {float(h.position[0] * kMm), float(h.position[1] * kMm), float(h.position[2] * kMm)};
            d.contributions_begin = unsigned(c.caloLinks.size());
            c.caloLinks.push_back({int(c.contributions.size()), c.contributionsId});
            d.contributions_end = unsigned(c.caloLinks.size());
            edm4hep::CaloHitContributionData contribution;
            contribution.PDG = particle >= 0 ? event.particles[size_t(h.particle)].pdg : 0;
            contribution.energy = float(h.energy);
            contribution.time = float(h.time);
            contribution.stepPosition = d.position;
            c.contributions.push_back(contribution);
            c.contributionParticles.push_back(of);
            c.calo.push_back(d);
         } else {
            edm4hep::SimTrackerHitData d;
            d.cellID = static_cast<unsigned long>(h.cellId);
            d.eDep = float(h.energy);
            d.time = float(h.time);
            d.position = {h.position[0] * kMm, h.position[1] * kMm, h.position[2] * kMm};
            c.tracker.push_back(d);
            c.trackerParticles.push_back(of);
         }
         ++c.count;
         ++totalHits;
      }

      edm4hep::EventHeaderData h;
      h.eventNumber = static_cast<unsigned long>(event.number);
      h.runNumber = static_cast<unsigned int>(event.run);
      h.timeStamp = static_cast<unsigned long>(event.timestamp);
      h.weight = 1.0;
      header.push_back(h);
      totalParticles += long(particles.size());
      if (tree->Fill() < 0) Fail("ROOT could not write event " + std::to_string(e) + ".");
   }

   // runs and metadata: their parameters alone, one entry each, as ddsim writes them
   Parameters runParameters, metaParameters;
   auto *runs = new TTree("runs", "runs data tree");
   runParameters.Branches(*runs);
   runs->Fill();
   auto *meta = new TTree("metadata", "metadata data tree");
   metaParameters.Branches(*meta);
   meta->Fill();

   // podio's own: which collection is which, in every category, and the versions
   std::vector<podio::root_utils::CollectionWriteInfo> noInfos, noInfosToo;
   podio::version::Version podioVersion{kPodio[0], kPodio[1], kPodio[2]}, edmVersion{kEDM4hep[0], kEDM4hep[1], kEDM4hep[2]};
   void *pMetaInfos = &noInfos, *pRunInfos = &noInfosToo, *pInfos = &infos, *pPodio = &podioVersion, *pEdm = &edmVersion;
   auto *podioMeta = new TTree("podio_metadata", "metadata tree for podio I/O functionality");
   Branch(*podioMeta, "metadata___CollectionTypeInfo", "vector<podio::root_utils::CollectionWriteInfo>", pMetaInfos);
   Branch(*podioMeta, "runs___CollectionTypeInfo", "vector<podio::root_utils::CollectionWriteInfo>", pRunInfos);
   Branch(*podioMeta, "events___CollectionTypeInfo", "vector<podio::root_utils::CollectionWriteInfo>", pInfos);
   Branch(*podioMeta, "PodioBuildVersion", "podio::version::Version", pPodio);
   Branch(*podioMeta, "edm4hep___Version", "podio::version::Version", pEdm);
   podioMeta->Fill();

   file->Write();
   file->Close();
   file.reset();
   std::remove(out.c_str());
   if (std::rename(partial.c_str(), out.c_str()) != 0) Fail("Cannot move " + partial + " to " + out + ".");

   Json list = Json::array();
   for (const auto &info : infos) {
      long count = 0;
      if (info.name == kHeader) count = long(events.size());
      else if (info.name == kParticles) count = totalParticles;
      else
         for (const HitCollection *c : collections)
            if (info.name == c->name || info.name == c->name + "Contributions") count = c->count;
      list.push_back({{"name", info.name}, {"type", info.dataType}, {"count", count}});
   }
   Json renamed = Json::object();
   for (const HitCollection *c : collections) renamed[c->from] = c->name;
   Json reply = {{"ok", true},
                 {"in", in},
                 {"out", out},
                 {"events", long(events.size())},
                 {"particles", totalParticles},
                 {"hits", totalHits},
                 {"collections", list},
                 {"names", renamed},
                 {"notWritten",
                  {{"trackPoints", notPoints}, {"tracks", notTracks}, {"clusters", notClusters}, {"links", notLinks}, {"reconstructed", notReconstructed},
                   {"backgroundParticles", background}, {"backgroundHits", backgroundHits}}},
                 {"versions", {{"podio", Version(kPodio)}, {"edm4hep", Version(kEDM4hep)}}}};
   Emit(reply);
   return 0;
}

} // namespace rb
