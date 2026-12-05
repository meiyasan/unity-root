// The dictionary of libRootViewEDM4hep: the mirrored classes at the versions podio gives them (its
// schema versions), the vectors podio stores them in, and the containers of its metadata ROOT has no
// dictionary of its own for.
#ifdef __ROOTCLING__
#pragma link off all globals;
#pragma link off all classes;
#pragma link off all functions;

#pragma link C++ options=version(1) class podio::ObjectID+;
#pragma link C++ options=version(1) class podio::root_utils::CollectionWriteInfo+;
#pragma link C++ options=version(1) class podio::version::Version+;
#pragma link C++ options=version(6) class edm4hep::Vector3f+;
#pragma link C++ options=version(6) class edm4hep::Vector3d+;
#pragma link C++ options=version(6) class edm4hep::MCParticleData+;
#pragma link C++ options=version(6) class edm4hep::SimTrackerHitData+;
#pragma link C++ options=version(6) class edm4hep::CaloHitContributionData+;
#pragma link C++ options=version(6) class edm4hep::SimCalorimeterHitData+;
#pragma link C++ options=version(6) class edm4hep::EventHeaderData+;

#pragma link C++ class std::vector<podio::ObjectID>+;
#pragma link C++ class std::vector<podio::root_utils::CollectionWriteInfo>+;
#pragma link C++ class std::vector<edm4hep::MCParticleData>+;
#pragma link C++ class std::vector<edm4hep::SimTrackerHitData>+;
#pragma link C++ class std::vector<edm4hep::CaloHitContributionData>+;
#pragma link C++ class std::vector<edm4hep::SimCalorimeterHitData>+;
#pragma link C++ class std::vector<edm4hep::EventHeaderData>+;
#pragma link C++ class std::vector<std::vector<int>>+;
#pragma link C++ class std::vector<std::vector<std::string>>+;
#endif
