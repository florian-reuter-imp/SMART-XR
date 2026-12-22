#!/usr/bin/env python3
"""Compares two snapshots of a robot library, robot by robot.

A snapshot is what `SmartXR.RobotImport.RobotLibraryBatch.Snapshot` writes:
bodies, joints with type and axis, link names, size, missing meshes and
materials, articulation roots and the geometric axis check per prefab.

    python bibliothek-vergleichen.py old.json new.json [--report import.json] [--out cmp.json]

Prints a readable summary and writes the full table as JSON. Each robot
gets one class:

  same            nothing that matters differs
  only-old        no longer in the library (see the import report for why)
  only-new        new in the library
  fixed           the new one repairs something the old one had (meshes,
                  materials, roots, axis check)
  axis-changed    the meshes stand differently (axis check or "up" changed)
  structure       bodies, joints, joint types or links differ
  axes-differ     same joints, but at least one joint axis points elsewhere
  worse           the new one has a problem the old one did not
"""

import argparse
import json
import math


def load(path):
    with open(path, encoding="utf-8") as f:
        return {r["name"]: r for r in json.load(f)["robots"]}


def vec(v):
    return (v["x"], v["y"], v["z"])


def angle(a, b):
    la = math.sqrt(sum(x * x for x in a)) or 1.0
    lb = math.sqrt(sum(x * x for x in b)) or 1.0
    c = sum(x * y for x, y in zip(a, b)) / (la * lb)
    return math.degrees(math.acos(max(-1.0, min(1.0, c))))


def problems(r):
    p = []
    if r.get("missingMeshes"):
        p.append(f"{r['missingMeshes']} missing meshes")
    if r.get("emptyMaterialSlots"):
        p.append(f"{r['emptyMaterialSlots']} empty material slots")
    if r.get("legacyMaterials"):
        p.append(f"{r['legacyMaterials']} legacy materials")
    if r.get("roots", 1) != 1 or r.get("immovableRoots", 1) != 1:
        p.append(f"{r.get('roots')} roots/{r.get('immovableRoots')} immovable")
    if r.get("axisTested") and r.get("axisScore", 1) < 0.9:
        p.append(f"axis check {r['axisScore']:.2f}")
    if r.get("error"):
        p.append("error: " + r["error"])
    return p


def compare(o, n):
    notes = []
    po, pn = problems(o), problems(n)
    fixed = [x for x in po if x not in pn]
    worse = [x for x in pn if x not in po]

    if o["bodies"] != n["bodies"] or o["movableJoints"] != n["movableJoints"]:
        notes.append(f"bodies {o['bodies']}->{n['bodies']}, joints {o['movableJoints']}->{n['movableJoints']}")
    if sorted(o["links"]) != sorted(n["links"]):
        notes.append("link names differ")
    jo = {j["name"]: j for j in o["joints"]}
    jn = {j["name"]: j for j in n["joints"]}
    types = [k for k in jo if k in jn and jo[k]["type"] != jn[k]["type"]]
    if types:
        notes.append("joint types differ: " + ", ".join(types[:5]))
    axes = [(k, angle(vec(jo[k]["axis"]), vec(jn[k]["axis"]))) for k in jo if k in jn]
    turned = [(k, a) for k, a in axes if a > 5.0]
    up_changed = o.get("up") != n.get("up") and o.get("up") and n.get("up")
    axis_changed = (o.get("axisScore", 1) < 0.9) != (n.get("axisScore", 1) < 0.9)

    if worse:
        cls = "worse"
    elif fixed:
        cls = "fixed"
    elif notes:
        cls = "structure"
    elif up_changed or axis_changed:
        cls = "axis-changed"
    elif turned:
        cls = "axes-differ"
    else:
        cls = "same"

    if turned:
        notes.append("joint axes turned: " + ", ".join(f"{k} {a:.0f} deg" for k, a in turned[:4]))
    if up_changed:
        notes.append(f"up {o.get('up')} -> {n.get('up')}")
    so, sn = vec(o.get("size") or {"x": 0, "y": 0, "z": 0}), vec(n.get("size") or {"x": 0, "y": 0, "z": 0})
    if any(abs(a - b) > 0.05 for a, b in zip(so, sn)):
        notes.append("size {:.2f}x{:.2f}x{:.2f} -> {:.2f}x{:.2f}x{:.2f} m".format(*so, *sn))
    return cls, fixed, worse, notes


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("old")
    ap.add_argument("new")
    ap.add_argument("--report", help="import report, to say why a robot is missing")
    ap.add_argument("--out", default="library-compare.json")
    a = ap.parse_args()

    old, new = load(a.old), load(a.new)
    why = {}
    if a.report:
        with open(a.report, encoding="utf-8") as f:
            rep = json.load(f)
        for r in rep["robots"]:
            why[r["name"]] = r
            if r.get("renamedFrom"):
                why.setdefault(r["renamedFrom"], r)

    rows = []
    for name in sorted(set(old) | set(new), key=str.lower):
        if name in old and name not in new:
            r = why.get(name)
            reason = ""
            if r:
                reason = (f"now '{r['name']}'" if r.get("renamedFrom") == name else
                          (r.get("status", "") + ": " + (r.get("reason") or ""))[:160])
            rows.append({"name": name, "class": "only-old", "notes": [reason] if reason else [],
                         "oldProblems": problems(old[name])})
            continue
        if name in new and name not in old:
            rows.append({"name": name, "class": "only-new", "notes": [], "newProblems": problems(new[name])})
            continue
        cls, fixed, worse, notes = compare(old[name], new[name])
        rows.append({"name": name, "class": cls, "fixed": fixed, "worse": worse, "notes": notes,
                     "oldAxisScore": old[name].get("axisScore"), "newAxisScore": new[name].get("axisScore")})

    with open(a.out, "w", encoding="utf-8") as f:
        json.dump(rows, f, indent=2)

    counts = {}
    for r in rows:
        counts[r["class"]] = counts.get(r["class"], 0) + 1
    print(f"old {len(old)} prefabs, new {len(new)} prefabs, {len(rows)} names")
    for k in ["same", "fixed", "axis-changed", "axes-differ", "structure", "worse", "only-old", "only-new"]:
        print(f"  {k:13s} {counts.get(k, 0)}")
    for k in ["worse", "structure", "axis-changed", "axes-differ", "fixed", "only-old", "only-new"]:
        sel = [r for r in rows if r["class"] == k]
        if not sel:
            continue
        print(f"\n{k}:")
        for r in sel:
            extra = "; ".join((r.get("fixed") and ["fixed: " + ", ".join(r["fixed"])] or [])
                              + (r.get("worse") and ["worse: " + ", ".join(r["worse"])] or [])
                              + r.get("notes", [])
                              + ([", ".join(r["oldProblems"])] if r.get("oldProblems") else [])
                              + ([", ".join(r["newProblems"])] if r.get("newProblems") else []))
            print(f"  {r['name']}: {extra}"[:300])
    print(f"\ntable: {a.out}")


if __name__ == "__main__":
    main()
