cmake_minimum_required(VERSION 3.20)
project(root-bridge VERSION 0.1.0 LANGUAGES CXX)

# ROOT is discovered, never assumed. ROOTConfig.cmake is found through CMAKE_PREFIX_PATH, which the
# build script sets from `root-config --prefix` (or ROOTSYS). Every ROOT-dependent feature below is
# a probe, so a ROOT built without a component degrades to a bridge that reports it missing in
# `capabilities` instead of failing to build.
# A ROOT built against an nlohmann_json of its own (conda-forge's) names its target in ROOT::ROOTEve's
# link interface without finding it: found first, when there is one.
find_package(nlohmann_json CONFIG QUIET)
find_package(ROOT CONFIG REQUIRED COMPONENTS Core RIO Geom Hist Tree)

# Match ROOT's C++ standard exactly: Cling-generated dictionaries and ROOT's headers are compiled
# for it, and mixing standards across the libc++ ABI is a known source of silent corruption.
set(CMAKE_CXX_STANDARD ${ROOT_CXX_STANDARD})
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)
if(NOT CMAKE_BUILD_TYPE)
  set(CMAKE_BUILD_TYPE Release)
endif()

# Optional components. Each one becomes a compile definition and a `capabilities` entry.
set(RB_OPTIONAL_TARGETS "")
function(rb_probe_component name define)
  if(TARGET ROOT::${name})
    list(APPEND RB_OPTIONAL_TARGETS ROOT::${name})
    set(RB_OPTIONAL_TARGETS "${RB_OPTIONAL_TARGETS}" PARENT_SCOPE)
    set(${define} 1 PARENT_SCOPE)
    message(STATUS "root-bridge: ${name} found")
  else()
    set(${define} 0 PARENT_SCOPE)
    message(STATUS "root-bridge: ${name} NOT found - feature disabled")
  endif()
endfunction()

rb_probe_component(Gdml           RB_HAS_GDML)
rb_probe_component(RCsg           RB_HAS_CSG)
rb_probe_component(ROOTDataFrame  RB_HAS_DATAFRAME)
rb_probe_component(ROOTNTuple     RB_HAS_RNTUPLE)
rb_probe_component(EG             RB_HAS_PDG)   # TDatabasePDG
rb_probe_component(ROOTEve        RB_HAS_EVE)   # REveTrackPropagator: the reference for the track stepper

# CsgOps.h is the public boolean-mesh API. It is installed by ROOT builds with the RCsg component,
# but the header, not the target, is what the code includes, so probe the header too.
include(CheckIncludeFileCXX)
get_target_property(_root_inc ROOT::Core INTERFACE_INCLUDE_DIRECTORIES)
set(CMAKE_REQUIRED_INCLUDES "${_root_inc}")
check_include_file_cxx("CsgOps.h" RB_HAS_CSGOPS_HEADER)
check_include_file_cxx("nlohmann/json.hpp" RB_HAS_ROOT_NLOHMANN)
unset(CMAKE_REQUIRED_INCLUDES)
if(NOT RB_HAS_ROOT_NLOHMANN)
  find_package(nlohmann_json REQUIRED)   # system fallback when ROOT was built without builtin_nlohmannjson
endif()
if(NOT (RB_HAS_CSG AND RB_HAS_CSGOPS_HEADER))
  set(RB_HAS_CSG 0)
endif()

add_executable(root-bridge
  src/main.cpp
  src/Output.cpp
  src/Capabilities.cpp
  src/Style.cpp
  src/Pdg.cpp
  src/GeoLoad.cpp
  src/Mesh.cpp
  src/Inspect.cpp
  src/Convert.cpp
  src/Raycast.cpp
  src/Propagate.cpp
  src/Hist.cpp
  src/Export.cpp
  src/Podio.cpp
  src/PodioWrite.cpp
  src/EventFile.cpp
  src/Flat.cpp
  src/Scored.cpp
)
# dict/: the plain structs of the EDM4hep mirror, which write-podio fills (their dictionary is not linked).
target_include_directories(root-bridge PRIVATE src dict)
target_link_libraries(root-bridge PRIVATE
  ROOT::Core ROOT::RIO ROOT::Geom ROOT::Hist ROOT::Tree
  ${RB_OPTIONAL_TARGETS}
)
if(NOT RB_HAS_ROOT_NLOHMANN)
  target_link_libraries(root-bridge PRIVATE nlohmann_json::nlohmann_json)
endif()
target_compile_definitions(root-bridge PRIVATE
  RB_VERSION="${PROJECT_VERSION}"
  RB_PROTOCOL_VERSION=1
  RB_BUNDLE_SCHEMA=1
  RB_ROOT_VERSION="${ROOT_VERSION}"
  RB_HAS_GDML=${RB_HAS_GDML}
  RB_HAS_CSG=${RB_HAS_CSG}
  RB_HAS_DATAFRAME=${RB_HAS_DATAFRAME}
  RB_HAS_RNTUPLE=${RB_HAS_RNTUPLE}
  RB_HAS_PDG=${RB_HAS_PDG}
  RB_HAS_EVE=${RB_HAS_EVE}
)

# The executable must find ROOT's libraries when launched from a Unity Editor that inherited no
# ROOTSYS or DYLD_LIBRARY_PATH (a Hub-launched editor has an empty environment). Bake the absolute
# library directory of the ROOT we linked against into the rpath.
get_target_property(_root_core_lib ROOT::Core IMPORTED_LOCATION_RELEASE)
if(NOT _root_core_lib)
  get_target_property(_root_core_lib ROOT::Core IMPORTED_LOCATION)
endif()
get_filename_component(_root_libdir "${_root_core_lib}" DIRECTORY)
set_target_properties(root-bridge PROPERTIES
  BUILD_RPATH   "${_root_libdir}"
  INSTALL_RPATH "${_root_libdir}"
  BUILD_WITH_INSTALL_RPATH ON
)

install(TARGETS root-bridge RUNTIME DESTINATION bin)

# libRootViewEDM4hep: the dictionary of the classes podio stores (dict/EDM4hepData.h), which ROOT
# needs to write them. A library apart, never linked into root-bridge and without a rootmap, so ROOT
# never loads it by itself: `write-podio` alone loads it, by its path (lib/ beside bin/). Linked into
# the reader, it would take over the classes of every EDM4hep file read, of other versions too.
set(RB_DICT_DIR ${CMAKE_CURRENT_SOURCE_DIR}/dict)
set(RB_DICT_SOURCE ${CMAKE_CURRENT_BINARY_DIR}/G__RootViewEDM4hep.cxx)
set(RB_DICT_LIBRARY_NAME ${CMAKE_SHARED_LIBRARY_PREFIX}RootViewEDM4hep${CMAKE_SHARED_LIBRARY_SUFFIX})
set(RB_DICT_PCM ${CMAKE_CURRENT_BINARY_DIR}/${CMAKE_SHARED_LIBRARY_PREFIX}RootViewEDM4hep_rdict.pcm)
add_custom_command(
  OUTPUT ${RB_DICT_SOURCE} ${RB_DICT_PCM}
  COMMAND ROOT::rootcling -f ${RB_DICT_SOURCE} -s ${RB_DICT_LIBRARY_NAME} -I${RB_DICT_DIR} EDM4hepData.h ${RB_DICT_DIR}/LinkDef.h
  DEPENDS ${RB_DICT_DIR}/EDM4hepData.h ${RB_DICT_DIR}/LinkDef.h
  WORKING_DIRECTORY ${CMAKE_CURRENT_BINARY_DIR}
  COMMENT "rootcling: the dictionary of the EDM4hep mirror"
  VERBATIM)
add_library(RootViewEDM4hep SHARED ${RB_DICT_SOURCE})
target_include_directories(RootViewEDM4hep PRIVATE ${RB_DICT_DIR})
target_link_libraries(RootViewEDM4hep PRIVATE ROOT::Core ROOT::RIO)
set_target_properties(RootViewEDM4hep PROPERTIES
  BUILD_RPATH   "${_root_libdir}"
  INSTALL_RPATH "${_root_libdir}"
)
add_dependencies(root-bridge RootViewEDM4hep)
target_compile_definitions(root-bridge PRIVATE RB_EDM4HEP_LIBRARY="${RB_DICT_LIBRARY_NAME}")
install(TARGETS RootViewEDM4hep LIBRARY DESTINATION lib)
install(FILES ${RB_DICT_PCM} DESTINATION lib)
# How podio collections of types beyond EDM4hep's are read (podio: found beside the executable).
install(FILES share/podio-types.json DESTINATION share/rootview)
install(DIRECTORY share/maps/ DESTINATION share/rootview/maps FILES_MATCHING PATTERN "*.json")

enable_testing()
add_subdirectory(tests)
