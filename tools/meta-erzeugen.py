#!/usr/bin/env python3
"""Erzeugt fehlende .meta-Dateien in einem Modulordner.

WARUM
-----
Unity erzeugt sie beim Import selbst. Beim Schreiben von Dateien ausserhalb
von Unity -- so entstehen unsere Module -- fehlen sie, und dann vergibt jeder
Empfaenger beim ersten Import eigene GUIDs. Verweise zwischen den Dateien des
Moduls zeigen danach ins Leere, und zwar unterschiedlich bei jedem Empfaenger.
Das ist der Grund, warum `modul-pruefen.py` fehlende .meta-Dateien als Befund
meldet.

Dieses Werkzeug schliesst die Luecke, ohne Unity zu starten. Vorhandene
.meta-Dateien werden nie angefasst: Eine bestehende GUID zu aendern wuerde
genau den Schaden anrichten, den das Werkzeug verhindern soll.

AUFRUF
------
    python tools/meta-erzeugen.py <ordner>
    python tools/meta-erzeugen.py <ordner> --probe     nur anzeigen

GRENZEN
-------
Erzeugt wird der minimale Importeintrag je Dateiart. Fuer Dateien mit
Importeinstellungen -- Texturen, Modelle, Audio -- stimmt der Eintrag formal,
aber Unity ergaenzt beim ersten Import seine Vorgaben. Das ist bei Code, JSON,
Prefabs und Szenen unproblematisch und bei Texturen ein Grund, sie doch einmal
durch Unity laufen zu lassen.
"""

import argparse
import os
import sys
import uuid

# Dateiendung -> Name des Importeurs in der .meta-Datei. Die Namen sind nicht
# frei waehlbar; Unity ordnet die Datei darueber einem Importeur zu und
# beschwert sich bei einem falschen.
IMPORTEURE = {
    ".cs": "MonoImporter",
    ".asmdef": "AssemblyDefinitionImporter",
    ".asmref": "AssemblyDefinitionReferenceImporter",
    ".prefab": "PrefabImporter",
    ".unity": "DefaultImporter",
    ".asset": "NativeFormatImporter",
    ".mat": "NativeFormatImporter",
    ".preset": "NativeFormatImporter",
    ".controller": "NativeFormatImporter",
    ".physicsmaterial": "NativeFormatImporter",
    ".inputactions": "ScriptedImporter",
    ".json": "TextScriptImporter",
    ".md": "TextScriptImporter",
    ".txt": "TextScriptImporter",
    ".xml": "TextScriptImporter",
    ".csv": "TextScriptImporter",
    ".yaml": "TextScriptImporter",
    ".yml": "TextScriptImporter",
    ".shader": "ShaderImporter",
    ".hlsl": "ShaderIncludeImporter",
    ".compute": "ComputeShaderImporter",
}

# MonoImporter braucht mehr Felder als die anderen; fehlen sie, meldet Unity
# beim Import eine Warnung und schreibt sie nachtraeglich hinein.
ZUSATZ = {
    "MonoImporter": ("  serializedVersion: 2\n"
                     "  defaultReferences: []\n"
                     "  executionOrder: 0\n"
                     "  icon: {instanceID: 0}\n"),
    "ShaderImporter": "  defaultTextures: []\n  nonModifiableTextures: []\n",
}

SCHWANZ = "  userData: \n  assetBundleName: \n  assetBundleVariant: \n"

# Nicht mitnehmen: Ordner mit ~ sind fuer Unity unsichtbar und brauchen keine
# .meta-Datei; die uebrigen sind Arbeitsspuren.
UEBERGEHEN = {".git", "Library", "Temp", "obj", "bin", "Logs", "UserSettings"}


def guid():
    """GUID im Unity-Format: 32 Hexzeichen ohne Trennstriche."""
    return uuid.uuid4().hex


def inhalt(pfad, ist_ordner):
    if ist_ordner:
        return (f"fileFormatVersion: 2\nguid: {guid()}\nfolderAsset: yes\n"
                f"DefaultImporter:\n  externalObjects: {{}}\n{SCHWANZ}")

    endung = os.path.splitext(pfad)[1].lower()
    importeur = IMPORTEURE.get(endung, "DefaultImporter")
    return (f"fileFormatVersion: 2\nguid: {guid()}\n"
            f"{importeur}:\n  externalObjects: {{}}\n"
            f"{ZUSATZ.get(importeur, '')}{SCHWANZ}")


def ueberspringen(name):
    return (name in UEBERGEHEN or name.endswith("~")
            or name.startswith(".") or name.endswith(".meta")
            or name.endswith(".csproj") or name.endswith(".sln"))


def unter_assets(pfad):
    """Liegt der Ordner innerhalb eines Assets-Baums?

    Entscheidet, ob der Wurzelordner selbst eine .meta-Datei braucht. Unter
    Assets/ braucht jeder Ordner eine, auch der oberste des Moduls. Ein Paket
    unter Packages/ braucht fuer seinen Wurzelordner keine.
    """
    teile = os.path.normpath(pfad).split(os.sep)
    return "Assets" in teile[:-1]


def lauf(wurzel, nur_zeigen):
    erzeugt, vorhanden = [], 0

    def bearbeite(pfad, ist_ordner):
        nonlocal vorhanden
        meta = pfad + ".meta"
        if os.path.isfile(meta):
            vorhanden += 1
            return
        erzeugt.append(os.path.relpath(pfad, wurzel) if pfad != wurzel
                       else os.path.basename(pfad) + "  (Wurzelordner)")
        if not nur_zeigen:
            with open(meta, "w", encoding="utf-8", newline="\n") as fh:
                fh.write(inhalt(pfad, ist_ordner))

    if unter_assets(wurzel):
        bearbeite(wurzel, True)

    for dp, dns, fns in os.walk(wurzel):
        dns[:] = [d for d in dns if not ueberspringen(d)]
        for d in dns:
            bearbeite(os.path.join(dp, d), True)
        for f in fns:
            if ueberspringen(f):
                continue
            bearbeite(os.path.join(dp, f), False)

    wort = "waeren zu erzeugen" if nur_zeigen else "erzeugt"
    print(f"{vorhanden} vorhanden, {len(erzeugt)} {wort}")
    for e in erzeugt:
        print("   " + e)
    return 0


def main():
    p = argparse.ArgumentParser()
    p.add_argument("ordner")
    p.add_argument("--probe", action="store_true", help="nur anzeigen, nichts schreiben")
    a = p.parse_args()
    if not os.path.isdir(a.ordner):
        print("Kein Ordner: " + a.ordner)
        return 1
    return lauf(os.path.abspath(a.ordner), a.probe)


if __name__ == "__main__":
    sys.exit(main())
