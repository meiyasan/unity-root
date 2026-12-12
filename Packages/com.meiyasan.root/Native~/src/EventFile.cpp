#include "EventFile.h"

#include <cstdio>
#include <cstring>
#include <stdexcept>

namespace rb::rvev {

namespace {

constexpr uint32_t kMagic = 0x56455652; // "RVEV"
constexpr int kNewest = 5, kOldest = 1;

struct Reader {
   std::FILE *file = nullptr;
   void Bytes(void *data, size_t size)
   {
      if (std::fread(data, 1, size, file) != size) throw std::runtime_error("The file of events ends too soon: it is damaged.");
   }
   uint8_t U8() { uint8_t v; Bytes(&v, 1); return v; }
   bool Bool() { return U8() != 0; }
   int32_t I32() { int32_t v; Bytes(&v, 4); return v; }
   uint32_t U32() { uint32_t v; Bytes(&v, 4); return v; }
   int64_t I64() { int64_t v; Bytes(&v, 8); return v; }
   uint64_t U64() { uint64_t v; Bytes(&v, 8); return v; }
   double F64() { double v; Bytes(&v, 8); return v; }
   void V(double *v) { v[0] = F64(); v[1] = F64(); v[2] = F64(); }
   int32_t Count()
   {
      const int32_t n = I32();
      if (n < 0) throw std::runtime_error("The file of events is damaged.");
      return n;
   }
   // .NET's BinaryReader.ReadString: its UTF-8 length as a 7-bit varint, then the bytes.
   std::string S()
   {
      uint32_t n = 0;
      for (int shift = 0;; shift += 7) {
         if (shift > 28) throw std::runtime_error("The file of events is damaged.");
         const uint8_t b = U8();
         n |= uint32_t(b & 0x7f) << shift;
         if (!(b & 0x80)) break;
      }
      std::string s(n, '\0');
      if (n) Bytes(s.data(), n);
      return s;
   }
   Ref R()
   {
      Ref r;
      r.kind = U8();
      r.index = I32();
      return r;
   }
};

Event ReadEvent(Reader &r, int version)
{
   Event e;
   e.run = r.I64();
   e.number = r.I64();
   e.source = r.S();
   e.entry = r.I64();
   e.timeOrigin = r.F64();
   if (version >= 2) {
      e.process = r.S();
      e.timestamp = r.I64();
   }
   e.collections.resize(size_t(r.Count()));
   for (std::string &name : e.collections) name = r.S();
   if (version >= 5) {
      // which times were placed at the impact rather than read, and that impact: read past
      r.F64();
      for (int k = 0; k < 2; ++k)
         for (int32_t i = 0, n = r.Count(); i < n; ++i) r.I32();
   }

   e.particles.resize(size_t(r.Count()));
   for (Particle &p : e.particles) {
      p.stage = r.U8();
      p.collection = r.I32();
      p.id = r.I64();
      p.pdg = r.I32();
      p.charge = r.F64();
      p.mass = r.F64();
      p.status = r.U8();
      r.V(p.vertex);
      r.V(p.momentum);
      p.time = r.F64();
      r.V(p.endpoint);
      p.hasEndpoint = r.Bool();
      p.parent = r.I32();
      if (version >= 4) p.source = r.U8();
   }
   e.points.resize(size_t(r.Count()));
   for (Point &p : e.points) {
      p.stage = r.U8();
      p.collection = r.I32();
      p.id = r.I64();
      r.V(p.position);
      r.V(p.momentum);
      p.hasMomentum = r.Bool();
      p.time = r.F64();
      p.pathLength = r.F64();
      p.owner = r.R();
   }
   e.hits.resize(size_t(r.Count()));
   for (Hit &h : e.hits) {
      h.stage = r.U8();
      h.collection = r.I32();
      h.id = r.I64();
      r.V(h.position);
      h.energy = r.F64();
      h.time = r.F64();
      h.cellId = r.U64();
      h.particle = r.I32();
   }
   // clusters, tracks and links: read past, counted
   e.clusters = r.Count();
   for (long i = 0; i < e.clusters; ++i) {
      r.U8(); r.I32(); r.I64();
      double v[3];
      r.V(v);
      r.F64(); r.F64(); r.I32();
   }
   e.tracks = r.Count();
   for (long i = 0; i < e.tracks; ++i) {
      r.U8(); r.I32(); r.I64();
      for (int k = 0; k < 6; ++k) r.F64();
      r.I32(); r.I32(); r.I32();
   }
   e.links = r.Count();
   for (long i = 0; i < e.links; ++i) {
      r.U8(); r.I32(); r.I64();
      r.R(); r.R();
      r.F64();
   }
   if (version >= 3) {
      e.values = r.Count();
      for (long c = 0; c < e.values; ++c) {
         r.S(); r.S();
         for (int32_t i = 0, n = r.Count(); i < n; ++i) r.F64();
         for (int32_t i = 0, n = r.Count(); i < n; ++i) { r.U8(); r.S(); r.I64(); }
      }
   }
   return e;
}

} // namespace

const std::string &Event::CollectionName(int32_t index) const
{
   static const std::string none;
   return index >= 0 && size_t(index) < collections.size() ? collections[size_t(index)] : none;
}

bool Load(const std::string &path, std::vector<Event> &events, std::string &problem)
{
   Reader r;
   r.file = std::fopen(path.c_str(), "rb");
   if (!r.file) {
      problem = "No such file: " + path;
      return false;
   }
   try {
      if (r.U32() != kMagic) throw std::runtime_error("This is not a file of RootView events.");
      const int version = r.I32();
      if (version < kOldest || version > kNewest)
         throw std::runtime_error("These events were written in layout " + std::to_string(version) + "; this bridge reads layouts " +
                                  std::to_string(kOldest) + " to " + std::to_string(kNewest) + ".");
      const int32_t count = r.Count();
      events.clear();
      events.reserve(size_t(count));
      for (int32_t i = 0; i < count; ++i) events.push_back(ReadEvent(r, version));
   } catch (const std::exception &e) {
      std::fclose(r.file);
      problem = e.what();
      return false;
   }
   std::fclose(r.file);
   return true;
}

} // namespace rb::rvev
