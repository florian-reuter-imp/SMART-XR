#!/usr/bin/env python3
"""Prueft das Repo auf die Fehler, die man einem oeffentlichen Unity-Projekt
am haeufigsten ansieht. Laeuft ohne Unity und ohne Lizenz.

1. Fehlende und verwaiste .meta-Dateien. Unity speichert die GUID eines
   Assets in seiner .meta-Datei. Fehlt sie im Repo, verliert jede Szene den
   Verweis darauf — der klassische "Missing Script" nach dem Klonen.
2. Grosse Dateien. Alles ueber 50 MB gehoert nicht in ein Git-Repo, und
   GitHub lehnt ab 100 MB ab.
3. Lizenzpflichtiges Material. realvirtual Professional, .unitypackage-
   Archive und der Roboterdatensatz duerfen nicht mitgeliefert werden.
4. Die Dateien, die ein oeffentliches Repo braucht.

Rueckgabe: 0 wenn alles sauber ist, sonst 1 mit Bericht.
"""

import os
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

# Nur hier verlangt Unity .meta-Dateien.
META_ROOTS = ("SMARTXR-Unity/Assets", "SMARTXR-Unity/Packages")

# Was Unity nicht mit .meta begleitet: versteckte Dateien, alles in Ordnern,
# die auf ~ enden oder mit einem Punkt beginnen (Unity blendet beides aus),
# und die Paketverwaltung selbst.
META_EXEMPT_NAMES = {".gitignore", ".gitattributes", ".DS_Store"}
META_EXEMPT_EXACT = {
    "SMARTXR-Unity/Packages/manifest.json",
    "SMARTXR-Unity/Packages/packages-lock.json",
}

# Der Datensatz wird geklont, seine Ordner-.meta bleibt aber im Repo, damit
# die GUID nach dem Klonen dieselbe ist.
FORBIDDEN_EXCEPT = {"SMARTXR-Unity/Assets/Robots/repo.meta"}


def hidden_from_unity(rel):
    return any(part.startswith(".") or part.endswith("~") for part in rel.split("/"))

MAX_MB = 50

FORBIDDEN_PARTS = [
    ("realvirtual/Professional", "realvirtual Professional ist lizenzpflichtig"),
    ("io.realvirtual.professional", "realvirtual Professional ist lizenzpflichtig"),
    ("Assets/Robots/repo", "Der Roboterdatensatz wird vom Setup-Skript geklont"),
]

FORBIDDEN_SUFFIX = [
    (".unitypackage", "Asset-Store-Archive gehoeren nicht ins Repo"),
]

REQUIRED_FILES = ["README.md", ".gitignore", ".gitattributes", "setup.ps1"]


def tracked_files():
    """Die Dateien, die Git wirklich mitnimmt — genau das, was veroeffentlicht
    wird. Ein Durchlauf des Arbeitsverzeichnisses wuerde auch Ignoriertes
    melden (Docker-Arbeitsbereich, geklonter Datensatz, Library)."""
    out = subprocess.run(["git", "-c", "core.quotepath=off", "-C", ROOT, "ls-files"],
                         capture_output=True, text=True, check=True)
    for rel in out.stdout.splitlines():
        if not rel:
            continue
        full = os.path.join(ROOT, rel.replace("/", os.sep))
        yield full, rel


def main():
    problems = []
    paths = {}

    for full, rel in tracked_files():
        paths[rel] = full

        try:
            mb = os.path.getsize(full) / (1024 * 1024)
        except OSError:
            mb = 0.0
        if mb > MAX_MB:
            problems.append(f"zu gross ({mb:.0f} MB): {rel}")

        for part, why in FORBIDDEN_PARTS:
            if part in rel and rel not in FORBIDDEN_EXCEPT:
                problems.append(f"{why}: {rel}")
        for suffix, why in FORBIDDEN_SUFFIX:
            if rel.endswith(suffix):
                problems.append(f"{why}: {rel}")

    # .meta-Dateien
    for rel in sorted(paths):
        if not rel.startswith(META_ROOTS) or hidden_from_unity(rel):
            continue
        if rel in META_EXEMPT_EXACT:
            continue

        name = os.path.basename(rel)
        if rel.endswith(".meta"):
            target = rel[:-5]
            if target not in paths and not os.path.isdir(os.path.join(ROOT, target)):
                problems.append(f"verwaiste .meta ohne Asset: {rel}")
        elif name not in META_EXEMPT_NAMES:
            if rel + ".meta" not in paths:
                problems.append(f".meta fehlt: {rel}")

    # Ordner brauchen ebenfalls eine .meta. Git kennt keine Ordner, also aus
    # den Dateipfaden ableiten.
    folders = set()
    for rel in paths:
        if not rel.startswith(META_ROOTS):
            continue
        parts = rel.split("/")
        for depth in range(3, len(parts)):
            folders.add("/".join(parts[:depth]))

    for rel in sorted(folders):
        if hidden_from_unity(rel):
            continue
        # Pakete unter Packages/ sind eigene Wurzeln ohne .meta.
        if rel.count("/") == 2 and rel.startswith("SMARTXR-Unity/Packages"):
            continue
        if rel + ".meta" not in paths:
            problems.append(f".meta fehlt (Ordner): {rel}")

    for required in REQUIRED_FILES:
        if required not in paths:
            problems.append(f"fehlt im Repo: {required}")

    if problems:
        print(f"{len(problems)} Befund(e):\n")
        for p in sorted(problems)[:200]:
            print("  " + p)
        if len(problems) > 200:
            print(f"  ... und {len(problems) - 200} weitere")
        return 1

    print(f"Sauber: {len(paths)} Dateien geprueft.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
