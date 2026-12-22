#!/usr/bin/env python3
"""Sucht Verweise in Szenen und Prefabs, die ins Leere zeigen.

Unity merkt sich Verweise als GUID. Wird ein Paket entfernt oder eine Datei
geloescht, bleibt die GUID stehen und Unity meldet beim Oeffnen "missing
script" oder zeigt magenta. Fuer ein oeffentliches Repo ist das doppelt
unschoen: es sieht nach Schlamperei aus, und es verraet, welche fremden
Komponenten einmal benutzt wurden.

Wichtig: Dieses Skript laeuft nur dort sinnvoll, wo die Pakete aufgeloest
sind, also lokal nach einem Unity-Start (Library/PackageCache muss da
sein). In der CI fehlt das, deshalb steht die Pruefung bewusst nicht im
Workflow — sonst wuerde jeder Paketverweis als tot gemeldet.

  python tools/check-verweise.py
  python tools/check-verweise.py --alle     (auch die geduldeten Faelle)

Rueckgabe: 0 wenn nichts Neues auftaucht, sonst 1.
"""

import argparse
import collections
import os
import re
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
UNITY = os.path.join(ROOT, "SMARTXR-Unity")

GUID = re.compile(rb"guid: ([0-9a-f]{32})")

# Diese GUIDs gehoeren Unity selbst (eingebaute Meshes, Shader, Materialien).
EINGEBAUT = {
    "0000000000000000f000000000000000",
    "0000000000000000e000000000000000",
    "0000000000000000d000000000000000",
    "00000000000000000000000000000000",
}

PRUEFBAR = ("unity", "prefab", "asset", "mat", "controller", "inputactions")

# Bekannte, geduldete Faelle. Beide kommen von Versionsunterschieden in
# Unity-eigenen Inhalten, nicht von uns:
#   Samples/          die mitgelieferten XRI-Beispiele
#   Settings/PC_Renderer.asset  Debug-Shader der Probe Volumes in URP
GEDULDET = ("SMARTXR-Unity/Assets/Samples/",
            "SMARTXR-Unity/Assets/Settings/PC_Renderer.asset")


def bekannte_guids():
    """Jede GUID, die irgendeine .meta-Datei im Projekt vergibt."""
    gefunden = set()
    for unter in ("Assets", "Packages", os.path.join("Library", "PackageCache")):
        wurzel = os.path.join(UNITY, unter)
        if not os.path.isdir(wurzel):
            continue
        for dp, dns, fns in os.walk(wurzel):
            dns[:] = [d for d in dns if d not in (".git", "Temp", "obj")]
            for fn in fns:
                if not fn.endswith(".meta"):
                    continue
                try:
                    with open(os.path.join(dp, fn), "rb") as handle:
                        m = GUID.search(handle.read(4096))
                except OSError:
                    continue
                if m:
                    gefunden.add(m.group(1).decode())
    return gefunden


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--alle", action="store_true",
                   help="auch die geduldeten Faelle auflisten")
    args = p.parse_args()

    if not os.path.isdir(os.path.join(UNITY, "Library", "PackageCache")):
        print("Library/PackageCache fehlt — bitte das Projekt einmal in Unity "
              "oeffnen, sonst gelten alle Paketverweise als tot.")
        return 0

    bekannt = bekannte_guids()
    out = subprocess.run(["git", "-c", "core.quotepath=off", "-C", ROOT, "ls-files"],
                         capture_output=True, text=True, check=True)

    befund = collections.Counter()
    for rel in out.stdout.splitlines():
        if not rel.startswith("SMARTXR-Unity/Assets/"):
            continue
        if rel.rsplit(".", 1)[-1] not in PRUEFBAR:
            continue
        pfad = os.path.join(ROOT, rel.replace("/", os.sep))
        if not os.path.exists(pfad):
            continue
        with open(pfad, "rb") as handle:
            tot = {g.decode() for g in GUID.findall(handle.read())}
        tot -= bekannt
        tot -= EINGEBAUT
        if tot:
            befund[rel] = len(tot)

    eigen = {k: v for k, v in befund.items() if not k.startswith(GEDULDET)}
    gezeigt = befund if args.alle else eigen

    if not gezeigt:
        print(f"Keine toten Verweise ({len(befund)} geduldete Faelle).")
        return 0

    print(f"{len(gezeigt)} Datei(en) mit toten Verweisen:\n")
    for rel, anzahl in sorted(gezeigt.items(), key=lambda kv: -kv[1]):
        print(f"  {anzahl:3d}  {rel.replace('SMARTXR-Unity/Assets/', '')}")
    print("\nEntfernen lassen sie sich mit tools/szenenobjekt-entfernen.py")
    return 1 if eigen else 0


if __name__ == "__main__":
    sys.exit(main())
