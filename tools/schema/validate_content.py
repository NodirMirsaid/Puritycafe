#!/usr/bin/env python3
"""Validates content YAML files against content/schema/*.schema.json (JSON Schema 2020-12).
Usage: python3 tools/schema/validate_content.py [pack ...]   (default: every pack directory in content/)
Requires: pip install jsonschema pyyaml. The C# loader remains the authoritative check; this script
helps historians and editors that work outside the game build.
"""
import glob
import json
import os
import sys

import yaml
from jsonschema import Draft202012Validator
from referencing import Registry, Resource

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "content")
TYPES = {
    "characters": "character", "dynasties": "dynasty", "houses": "house", "warbands": "warband", "titles": "title",
    "counties": "county", "places": "place", "assignments": "assignment", "pack": "pack",
    "births_arrivals": "birth_arrival", "name_pools": "name", "id_migrations": "id_migration",
    "adjacency": "adjacency", "events": "event", "episodes": "event", "personality": "personality", "chapters": "chapter",
}


def main(packs):
    registry = Registry()
    schemas = {}
    for path in glob.glob(os.path.join(ROOT, "schema", "*.schema.json")):
        with open(path, encoding="utf-8") as f:
            schema = json.load(f)
        schemas[os.path.basename(path)[: -len(".schema.json")]] = schema
        registry = registry.with_resource(schema["$id"], Resource.from_contents(schema))

    files = [(os.path.join(ROOT, "sources.yaml"), "source")]
    if not packs:
        packs = sorted(d for d in os.listdir(ROOT) if os.path.isfile(os.path.join(ROOT, d, "pack.yaml")))
    for pack in packs:
        for stem, kind in sorted(TYPES.items()):
            files += [(p, kind) for p in sorted(glob.glob(os.path.join(ROOT, pack, stem + ".yaml")))]
            files += [(p, kind) for p in sorted(glob.glob(os.path.join(ROOT, pack, stem, "*.yaml")))]

    failed = 0
    for path, kind in files:
        with open(path, encoding="utf-8") as f:
            data = yaml.safe_load(f)
        validator = Draft202012Validator(schemas[kind], registry=registry)
        for err in sorted(validator.iter_errors(data), key=lambda e: list(map(str, e.absolute_path))):
            failed += 1
            loc = "/".join(map(str, err.absolute_path))
            print(f"{os.path.relpath(path, ROOT)}: {loc}: {err.message}")
    print(f"{len(files)} files, {failed} errors")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
