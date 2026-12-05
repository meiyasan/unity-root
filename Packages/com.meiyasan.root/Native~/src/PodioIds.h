// What the podio reader and writer share: a collection's id, and where the bridge is installed.
#pragma once

#include <cstdint>
#include <string>
#include <vector>

#ifdef __APPLE__
#include <mach-o/dyld.h>
#else
#include <unistd.h>
#endif

namespace rb {

// Where this executable is, so that what is installed beside it can be found.
inline std::string ExecutableDirectory()
{
   std::string path;
#ifdef __APPLE__
   uint32_t size = 0;
   _NSGetExecutablePath(nullptr, &size);
   std::vector<char> buffer(size + 1, 0);
   if (_NSGetExecutablePath(buffer.data(), &size) == 0) path = buffer.data();
#else
   std::vector<char> buffer(4096, 0);
   ssize_t n = readlink("/proc/self/exe", buffer.data(), buffer.size() - 1);
   if (n > 0) path.assign(buffer.data(), size_t(n));
#endif
   const size_t slash = path.find_last_of('/');
   return slash == std::string::npos ? "." : path.substr(0, slash);
}

// podio's collection id: MurmurHash3_x86_32 of the collection's name, seed 0.
inline uint32_t CollectionId(const std::string &name)
{
   const auto *data = reinterpret_cast<const uint8_t *>(name.data());
   const int length = int(name.size()), blocks = length / 4;
   const uint32_t c1 = 0xcc9e2d51, c2 = 0x1b873593;
   auto rotl = [](uint32_t x, int r) { return (x << r) | (x >> (32 - r)); };
   uint32_t h = 0;
   for (int i = 0; i < blocks; ++i) {
      uint32_t k = uint32_t(data[4 * i]) | uint32_t(data[4 * i + 1]) << 8 | uint32_t(data[4 * i + 2]) << 16 | uint32_t(data[4 * i + 3]) << 24;
      k *= c1; k = rotl(k, 15); k *= c2;
      h ^= k; h = rotl(h, 13); h = h * 5 + 0xe6546b64;
   }
   const uint8_t *tail = data + 4 * blocks;
   uint32_t k = 0;
   switch (length & 3) {
   case 3: k ^= uint32_t(tail[2]) << 16; [[fallthrough]];
   case 2: k ^= uint32_t(tail[1]) << 8; [[fallthrough]];
   case 1: k ^= tail[0]; k *= c1; k = rotl(k, 15); k *= c2; h ^= k;
   }
   h ^= uint32_t(length);
   h ^= h >> 16; h *= 0x85ebca6b; h ^= h >> 13; h *= 0xc2b2ae35; h ^= h >> 16;
   return h;
}

} // namespace rb
