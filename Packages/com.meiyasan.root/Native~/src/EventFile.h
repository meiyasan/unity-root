// RootView's file of events ("RVEV", Runtime/Physics/EventIO.cs) read back, every layout it has had
// (1 to 4), field by field as EventIO writes them. What `write-podio` turns into a podio file.
#pragma once

#include <cstdint>
#include <string>
#include <vector>

namespace rb::rvev {

// RootView's enumerations, as numbers (Event.cs).
enum Stage : uint8_t { Generator = 0, Simulation = 1, Reconstruction = 2 };
enum Status : uint8_t { Unknown = 0, Primary = 1, Secondary = 2, Intermediate = 3 };
enum ItemKind : uint8_t { ParticleKind = 0, PointKind = 1, HitKind = 2, ClusterKind = 3, TrackKind = 4, LinkKind = 5 };

struct Ref {
   uint8_t kind = 0;
   int32_t index = -1;
};

struct Particle {
   uint8_t stage = 0, status = 0, source = 0;
   int32_t collection = 0, pdg = 0, parent = -1;
   int64_t id = 0;
   double charge = 0, mass = 0, time = 0, vertex[3]{}, momentum[3]{}, endpoint[3]{};
   bool hasEndpoint = false;
};

struct Point {
   uint8_t stage = 0;
   int32_t collection = 0;
   int64_t id = 0;
   double position[3]{}, momentum[3]{};
   bool hasMomentum = false;
   double time = 0, pathLength = 0;
   Ref owner;
};

struct Hit {
   uint8_t stage = 0;
   int32_t collection = 0, particle = -1;
   int64_t id = 0;
   double position[3]{}, energy = 0, time = 0;
   uint64_t cellId = 0;
};

struct Event {
   int64_t run = 0, number = 0, entry = 0, timestamp = 0;
   std::string source, process;
   double timeOrigin = 0;
   std::vector<std::string> collections;
   std::vector<Particle> particles;
   std::vector<Point> points;
   std::vector<Hit> hits;
   // what is read and not kept, counted
   long clusters = 0, tracks = 0, links = 0, values = 0;

   const std::string &CollectionName(int32_t index) const;
};

// The events of a file; false and why if it is not one of RootView's, or is damaged.
bool Load(const std::string &path, std::vector<Event> &events, std::string &problem);

} // namespace rb::rvev
