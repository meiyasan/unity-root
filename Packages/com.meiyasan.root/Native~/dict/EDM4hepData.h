// The classes podio and EDM4hep store in a file, mirrored: the same names, with the same members in
// the same order and of the same types, so that ROOT writes them as podio itself would and podio,
// EDM4hep and RootView's own reader read them back. Only `write-podio` uses them, through a library
// of its own (libRootViewEDM4hep) that it loads when it runs; the reader stays without dictionaries.
//
// Pinned on a file npsim wrote (podio 1.9.0, EDM4hep 1.1.1): each class's version and checksum there
// is in tests/podio_layout.cpp, which fails when this mirror and such a file disagree. podio's uint64_t
// is written `unsigned long`, as on the Linux machines that write these files (ULong_t), where macOS
// would make it `unsigned long long` and another checksum.
#pragma once

#include <string>
#include <vector>

namespace podio {

struct ObjectID {
   int index{};
   unsigned int collectionID{};
};

namespace root_utils {
struct CollectionWriteInfo {
   unsigned int collectionID{};
   std::string dataType;
   bool isSubset{};
   unsigned int schemaVersion{};
   std::string name;
   std::string storageType;
};
} // namespace root_utils

namespace version {
struct Version {
   unsigned short major{};
   unsigned short minor{};
   unsigned short patch{};
};
} // namespace version

} // namespace podio

namespace edm4hep {

struct Vector3f {
   float x{}, y{}, z{};
};

struct Vector3d {
   double x{}, y{}, z{};
};

struct MCParticleData {
   int PDG{};
   int generatorStatus{};
   int simulatorStatus{};
   float charge{};
   float time{};
   double mass{};
   Vector3d vertex{};
   Vector3d endpoint{};
   Vector3d momentum{};
   Vector3d momentumAtEndpoint{};
   int helicity{};
   unsigned int parents_begin{};
   unsigned int parents_end{};
   unsigned int daughters_begin{};
   unsigned int daughters_end{};
};

struct SimTrackerHitData {
   unsigned long cellID{};
   float eDep{};
   float time{};
   float pathLength{};
   int quality{};
   Vector3d position{};
   Vector3f momentum{};
};

struct CaloHitContributionData {
   int PDG{};
   float energy{};
   float time{};
   Vector3f stepPosition{};
   float stepLength{};
};

struct SimCalorimeterHitData {
   unsigned long cellID{};
   float energy{};
   Vector3f position{};
   unsigned int contributions_begin{};
   unsigned int contributions_end{};
};

struct EventHeaderData {
   unsigned long eventNumber{};
   unsigned int runNumber{};
   unsigned long timeStamp{};
   double weight{};
   unsigned int weights_begin{};
   unsigned int weights_end{};
};

} // namespace edm4hep
