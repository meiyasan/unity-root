"""A file write-podio wrote, read by podio and EDM4hep themselves (their Python bindings), where they are
installed (an experiment's software environment). Prints what they read as JSON: the categories, and for
each event its collections with their sizes and each MCParticle's PDG, generator status, momentum and
parents. Read without errors, and without "different checksum" warnings on stderr, the file is podio's.

    python3 podio_check.py FILE.edm4hep.root
"""
import json
import sys

import edm4hep  # noqa: F401  (loads EDM4hep's own dictionaries)
from podio.reading import get_reader


def main(path):
    reader = get_reader(path)
    out = {"categories": list(reader.categories), "events": []}
    for frame in reader.get("events"):
        particles = frame.get("MCParticles")
        out["events"].append({
            "collections": {name: len(frame.get(name)) for name in frame.getAvailableCollections()},
            "particles": [[p.getPDG(), p.getGeneratorStatus(),
                           [p.getMomentum().x, p.getMomentum().y, p.getMomentum().z],
                           [q.getObjectID().index for q in p.getParents()]] for p in particles],
        })
    print(json.dumps(out))


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    main(sys.argv[1])
