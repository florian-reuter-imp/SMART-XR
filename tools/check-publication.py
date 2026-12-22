#!/usr/bin/env python3
"""Prueft, ob das Repo veroeffentlicht werden kann.

Anders als check-repo.py geht es hier nicht um technische Sauberkeit,
sondern um die Fragen, die vor dem ersten oeffentlichen Push zu klaeren
sind: Gibt es eine Lizenz? Liegen interne Notizen im Repo? Sind
Fremdinhalte dabei, die wir nicht weitergeben duerfen?

Der Befund steht ausfuehrlich in docs/Licensing.md; dieses Skript
haelt ihn nach, damit er nicht veraltet.

Rueckgabe: 0 wenn nichts mehr im Weg steht, sonst 1.
"""

import os
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

# Optional ein anderes Repo pruefen, etwa die Schau oder einen Testklon:
#   python tools/check-publication.py C:\pfad\zum\repo
if len(sys.argv) > 1:
    ROOT = os.path.abspath(sys.argv[1])

PLACEHOLDER = "noch zu entscheiden"

# Pfade, die nicht in ein oeffentliches Repo gehoeren.
PRIVATE = [
    ("SMART-XR-Vault/", "interne Notizen und Besprechungsprotokolle"),
]

# Robotergeometrie und alles, was daraus erzeugt wird. Gehoert den Urhebern
# des Datensatzes (docs/Licensing.md): Datensatz, Prefabs, Vorschaubilder,
# Bundles, Importberichte. Gesucht wird nach dem Pfadteil und nicht nach dem
# Anfang, damit dieselbe Regel im Hauptrepo (SMARTXR-Unity/Assets/...) und in
# einem Repo greift, dessen Wurzel das Unity-Projekt ist (Assets/...).
# Die .meta-Datei des Ordners selbst ist harmlos und deshalb erlaubt.
ROBOT_DATA = [
    ("Assets/Robots/", "Roboterdatensatz und daraus erzeugte Prefabs/Bilder"),
    ("Assets/SmartXR.Showcase.Robots/", "selbst geholte Robotermodelle"),
    ("Assets/StreamingAssets/roboter/", "Roboterbundle"),
    ("RobotLibraryBundles/", "Roboterbundle ausserhalb des Projekts"),
    ("RobotImportLogs/", "Importberichte mit Datensatzpfaden"),
]


def robot_data_hits(files, part):
    """Getrackte Dateien, deren Pfad den Teil enthaelt, am Anfang oder nach '/'."""
    return [f for f in files if f.startswith(part) or ("/" + part) in f]

# Fremdinhalte, deren Weitergabe heikel ist.
RISKY = [
    ("DemoRealvirtual", "abgeleitet von der realvirtual-Demoszene"),
    ("ProjectSettings/Packages/com.viroo", "Reste der Viroo-Pakete"),
]

# Woran wir die Herkunft erkennen wollen: Diese Quellen gehoeren genannt.
ATTRIBUTION = [
    ("Daniella", "Roboterdatensatz (MIT)"),
    ("Apache", "ROS-TCP-Endpunkt (Apache-2.0)"),
]


def tracked():
    out = subprocess.run(["git", "-c", "core.quotepath=off", "-C", ROOT, "ls-files"],
                         capture_output=True, text=True, check=True)
    return out.stdout.splitlines()


def main():
    files = tracked()
    blockers = []
    notes = []

    # 1. Lizenz vorhanden?
    if not any(f in ("LICENSE", "LICENSE.md", "LICENSE.txt") for f in files):
        blockers.append("Es gibt keine LICENSE-Datei im Wurzelverzeichnis. "
                        "Ohne Lizenz darf niemand den Code nutzen.")

    # 2. Platzhalter in Lizenzdateien?
    for rel in files:
        if "LICENSE" not in rel.upper():
            continue
        try:
            with open(os.path.join(ROOT, rel.replace("/", os.sep)), encoding="utf-8") as handle:
                if PLACEHOLDER in handle.read():
                    blockers.append(f"Platzhalter statt Lizenz: {rel}")
        except (OSError, UnicodeDecodeError):
            pass

    # 3. Nichtoeffentliches
    for prefix, why in PRIVATE:
        hits = [f for f in files if f.startswith(prefix)]
        if hits:
            blockers.append(f"{len(hits)} Dateien unter {prefix} — {why}")

    # 3b. Robotergeometrie
    for part, why in ROBOT_DATA:
        hits = robot_data_hits(files, part)
        if hits:
            blockers.append(f"{len(hits)} Dateien unter .../{part}: {why} "
                            f"(z. B. {hits[0]})")

    # 4. Heikle Fremdinhalte
    for needle, why in RISKY:
        hits = [f for f in files if needle in f]
        if hits:
            notes.append(f"{len(hits)} Dateien mit '{needle}' — {why}")

    # 5. Herkunftsangaben im README
    readme = os.path.join(ROOT, "README.md")
    text = ""
    if os.path.exists(readme):
        with open(readme, encoding="utf-8") as handle:
            text = handle.read()
    for needle, what in ATTRIBUTION:
        if needle.lower() not in text.lower():
            notes.append(f"README nennt die Herkunft nicht: {what}")

    if blockers:
        print(f"{len(blockers)} Punkt(e) stehen einer Veroeffentlichung im Weg:\n")
        for b in blockers:
            print("  [blockiert] " + b)
    if notes:
        print()
        for n in notes:
            print("  [pruefen]   " + n)

    if not blockers and not notes:
        print("Nichts gefunden. Aus Sicht dieses Skripts kann veroeffentlicht werden.")
        return 0

    print("\nEinzelheiten und Entscheidungen: docs/Licensing.md")
    return 1 if blockers else 0


if __name__ == "__main__":
    sys.exit(main())
