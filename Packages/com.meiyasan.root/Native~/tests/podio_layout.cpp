// The EDM4hep mirror (dict/EDM4hepData.h) against what podio writes: each class at the version and
// with the checksum a file ddsim wrote holds (podio 1.9.0, EDM4hep 1.1.1). A mirror that drifts from
// them would write files podio reads only with warnings, or misreads. With ROOTVIEW_PODIO_REFERENCE
// set to such a file, its own streamer infos are compared too.
#include <TClass.h>
#include <TFile.h>
#include <TList.h>
#include <TROOT.h>
#include <TStreamerInfo.h>
#include <TSystem.h>

#include <cstdio>
#include <cstdlib>
#include <memory>
#include <string>

namespace {

struct Pinned {
   const char *name;
   int version;
   unsigned checksum;
};

const Pinned kPinned[] = {
   {"podio::ObjectID", 1, 3249584655u},
   {"podio::root_utils::CollectionWriteInfo", 1, 1681193667u},
   {"podio::version::Version", 1, 103366166u},
   {"edm4hep::Vector3f", 6, 2919613684u},
   {"edm4hep::Vector3d", 6, 1546247065u},
   {"edm4hep::MCParticleData", 6, 2530628165u},
   {"edm4hep::SimTrackerHitData", 6, 583879448u},
   {"edm4hep::CaloHitContributionData", 6, 1229432166u},
   {"edm4hep::SimCalorimeterHitData", 6, 594089340u},
   {"edm4hep::EventHeaderData", 6, 1804335160u},
};

} // namespace

int main(int argc, char **argv)
{
   gROOT->SetBatch(true);
   if (argc < 2) {
      std::fprintf(stderr, "usage: podio_layout LIBRARY\n");
      return 2;
   }
   if (gSystem->Load(argv[1]) < 0) {
      std::fprintf(stderr, "cannot load %s\n", argv[1]);
      return 1;
   }
   int failures = 0;
   for (const Pinned &p : kPinned) {
      TClass *c = TClass::GetClass(p.name);
      if (!c || !c->HasDictionary()) {
         std::fprintf(stderr, "%s: no dictionary\n", p.name);
         ++failures;
         continue;
      }
      // a class without ClassDef says -1 here; ROOT writes it as version 1
      const int version = c->GetClassVersion() < 1 ? 1 : c->GetClassVersion();
      if (version != p.version || c->GetCheckSum() != p.checksum) {
         std::fprintf(stderr, "%s: version %d checksum %u, podio writes version %d checksum %u\n", p.name, version, c->GetCheckSum(), p.version, p.checksum);
         ++failures;
      }
   }
   if (const char *reference = std::getenv("ROOTVIEW_PODIO_REFERENCE")) {
      std::unique_ptr<TFile> file(TFile::Open(reference));
      if (!file || file->IsZombie()) {
         std::fprintf(stderr, "cannot open %s\n", reference);
         return 1;
      }
      for (TObject *o : *file->GetStreamerInfoList()) {
         auto *info = dynamic_cast<TStreamerInfo *>(o);
         if (!info) continue;
         for (const Pinned &p : kPinned)
            if (std::string(info->GetName()) == p.name && (info->GetClassVersion() != p.version || info->GetCheckSum() != p.checksum)) {
               std::fprintf(stderr, "%s in %s: version %d checksum %u, pinned version %d checksum %u\n", p.name, reference, info->GetClassVersion(),
                            info->GetCheckSum(), p.version, p.checksum);
               ++failures;
            }
      }
   }
   std::printf("%s\n", failures == 0 ? "the mirror matches podio's layout" : "the mirror differs from podio's layout");
   return failures == 0 ? 0 : 1;
}
