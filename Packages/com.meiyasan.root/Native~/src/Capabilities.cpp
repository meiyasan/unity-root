// What this bridge can do, so Unity enables features from facts rather than assumptions.
//
// Compile-time facts come from CMake probes (which ROOT components existed when the bridge was
// built). Run-time facts come from the ROOT actually loaded (its version may differ from the one
// linked if someone swaps the install under the rpath — the mismatch is reported, not hidden).
#include "Commands.h"
#include "Output.h"

#include <RVersion.h>
#include <TROOT.h>
#include <TSystem.h>

namespace rb {

int CmdCapabilities(const Args &)
{
   Json features = Json::object();
   features["gdml"] = bool(RB_HAS_GDML);
   features["csg"] = bool(RB_HAS_CSG);
   features["dataframe"] = bool(RB_HAS_DATAFRAME);
   features["rntuple"] = bool(RB_HAS_RNTUPLE);
   features["pdg"] = bool(RB_HAS_PDG);
   features["propagateEve"] = bool(RB_HAS_EVE); // propagate: ROOT's own track propagator, the stepper's reference
   features["raycastSection"] = true; // raycast --section: the reference for the sectional view
   features["geometryExport"] = bool(RB_HAS_GDML); // export: the geometry written out again, to GDML among others
   features["geometryEdits"] = true;               // --edits on export, convert and materials: parts left out, materials changed, parts moved and turned
   features["partTurns"] = true;                   // "turn" in the edits: a part turned about the origin
   features["materialList"] = true;                // materials: every material with its composition
   features["scoredHist"] = true; // scored FILE [--object PATH]: a file's TH2/TH3 maps, listed or dumped bin by bin
   features["histFit"] = true;   // hist --fit FORMULA: ROOT's fit of the histogram, parameters and the curve
   features["statedUnit"] = true; // --unit mm|cm|m: the geometry file's real length unit, when it has it wrong
   features["histCheck"] = true; // hist: a histogram booked and filled by ROOT, to compare a live one with
   features["raycastSlab"] = true; // raycast --slab: the reference for a section that is a plane across an axis
   features["raycastSpheres"] = true; // raycast --spheres: the reference for cut objects
   features["raycastCutDepth"] = true; // raycast --cut-depth: the reference for the camera's cut
   features["podioSources"] = true; // podio --source-step N: the particles of sources merged into an event told apart
   features["podioStatuses"] = true; // podio --statuses: each particle's generator status as the file has it, as numbers
   features["podioValueMembers"] = true; // podio --values: a collection's vector members of numbers ("_<name>_weights") as numbers too
   features["podioUnmeasuredTimes"] = true; // podio: a time the file does not measure (a track no detector timed; a reconstructed particle's, but for a timed track's) given as not known (NaN)
   features["podioOneEndedLinks"] = true; // podio: an association whose other end the file does not hold kept as a link of the item it names, to none, with its weight
   features["podioRelationLinks"] = true; // podio: a reconstructed particle's tracks and clusters, a track's or a cluster's hits (through its measurements too) as links
   features["podioSegmentLinks"] = true; // podio: a track drawn by its segments (TrackSegments) has its links carried by them, the links of what it stands for

   Json commands = Json::array();
   for (const Command &command : Commands())
      commands.push_back(command.name);

   Json root;
   root["linkedVersion"] = RB_ROOT_VERSION;          // what CMake found at build time
   root["runtimeVersion"] = gROOT->GetVersion();     // what is loaded now
   root["versionCode"] = ROOT_VERSION_CODE;
   root["prefix"] = gSystem->Getenv("ROOTSYS") ? gSystem->Getenv("ROOTSYS") : "";
   root["libraryDir"] = TROOT::GetLibDir().Data();
   root["includeDir"] = TROOT::GetIncludeDir().Data();

   Json out;
   out["ok"] = true;
   out["bridge"] = RB_VERSION;
   out["protocol"] = RB_PROTOCOL_VERSION;
   out["bundleSchema"] = RB_BUNDLE_SCHEMA;
   out["root"] = root;
   out["features"] = features;
   out["commands"] = commands;
   out["units"] = Json{{"length", "cm"}, {"energy", "GeV"}, {"field", "T"}, {"time", "ns"}};
   Emit(out);
   return 0;
}

} // namespace rb
