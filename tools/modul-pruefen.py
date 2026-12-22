#!/usr/bin/env python3
"""Prueft, ob ein Modul wirklich fuer sich steht.

DAS PROBLEM
-----------
Ein Modul, das stillschweigend etwas aus dem uebrigen Projekt mitbenutzt,
laeuft beim Empfaenger nicht -- und er sieht nicht, warum. In Unity ist das
besonders leicht: Ein Verweis auf ein Material, ein Prefab oder eine Schrift
ist nur eine GUID, und solange die Datei im eigenen Projekt liegt, faellt
nichts auf.

Deshalb zwei Pruefungen, und sie beantworten verschiedene Fragen:

1. **Dichtheit** (ohne Unity, Sekunden). Jede GUID, die das Modul
   referenziert, wird ihrem Lieferanten zugeordnet. Kommt sie nicht aus dem
   Modul selbst, nicht von Unity und nicht aus einer angemeldeten
   Abhaengigkeit, ist sie ein Leck. Dasselbe fuer Assembly-Verweise.

2. **Einbau** (mit Unity, Minuten, --probe). Ein frisches, leeres
   Unity-Projekt wird angelegt, die angemeldeten Abhaengigkeiten eingetragen,
   das Modul hineingelegt und uebersetzt; Tests laufen mit. Das ist die
   einzige Pruefung, die wirklich beweist, dass es anderswo geht -- alles
   andere prueft den Export gegen sich selbst.

Was keine von beiden prueft: ob das Modul *benutzbar* ist. Dass ein Prefab
fehlt, eine Anleitung unverstaendlich oder eine Verdrahtung nicht offensichtlich
ist, merkt nur ein Mensch, der es zum ersten Mal einbaut.

AUFRUF
------
    python tools/modul-pruefen.py <ordner>
    python tools/modul-pruefen.py <ordner> --probe
    python tools/modul-pruefen.py --alle

Der Ordner darf ein Paket (mit package.json) oder ein Modul (mit modul.json)
sein. Ohne beides wird gesagt, was fehlt.
"""

import argparse
import json
import os
import re
import shutil
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
UNITY_PROJEKT = os.path.join(ROOT, "SMARTXR-Unity")
PAKETE = os.path.join(UNITY_PROJEKT, "Packages")
ASSETS = os.path.join(UNITY_PROJEKT, "Assets")
CACHE = os.path.join(UNITY_PROJEKT, "Library", "PackageCache")

GUID = re.compile(rb"guid: ([0-9a-f]{32})")

EINGEBAUT = {
    "0000000000000000f000000000000000",
    "0000000000000000e000000000000000",
    "0000000000000000d000000000000000",
    "00000000000000000000000000000000",
}

LESBAR = ("unity", "prefab", "asset", "mat", "controller", "inputactions",
          "asmdef", "shadergraph", "shader", "physicsmaterial", "preset")


# ---------------------------------------------------------------------------
# Lieferanten bestimmen
# ---------------------------------------------------------------------------

def paketname(ordner):
    """Name aus package.json, sonst Ordnername ohne Hash."""
    p = os.path.join(ordner, "package.json")
    if os.path.isfile(p):
        try:
            with open(p, encoding="utf-8") as fh:
                return json.load(fh).get("name") or os.path.basename(ordner)
        except (OSError, ValueError):
            pass
    return os.path.basename(ordner).split("@")[0]


def guid_index():
    """GUID -> Lieferant. Lieferant ist ein Paketname oder 'Projekt'."""
    index = {}

    def sammle(wurzel, lieferant):
        for dp, dns, fns in os.walk(wurzel):
            dns[:] = [d for d in dns if d not in (".git", "Temp", "obj", "Library")]
            for fn in fns:
                if not fn.endswith(".meta"):
                    continue
                try:
                    with open(os.path.join(dp, fn), "rb") as fh:
                        m = GUID.search(fh.read(4096))
                except OSError:
                    continue
                if m:
                    index[m.group(1).decode()] = (lieferant, os.path.join(dp, fn)[:-5])

    for basis in (PAKETE, CACHE):
        if not os.path.isdir(basis):
            continue
        for eintrag in os.listdir(basis):
            ordner = os.path.join(basis, eintrag)
            if os.path.isdir(ordner):
                sammle(ordner, paketname(ordner))

    if os.path.isdir(ASSETS):
        sammle(ASSETS, "Projekt")
        # Die TMP Essential Resources liegen zwar unter Assets, kommen aber
        # aus dem Paket (Window > TextMeshPro > Import TMP Essential
        # Resources) und tragen dort feste GUIDs. Wer TextMeshPro benutzt,
        # hat sie; ein Verweis darauf ist also keiner ins Projekt, sondern
        # einer in com.unity.ugui (seit Unity 6 die Heimat von TMP).
        tmp = os.path.join(ASSETS, "TextMesh Pro")
        if os.path.isdir(tmp):
            sammle(tmp, "com.unity.ugui")
    return index


def assembly_index():
    """Assemblyname -> (Lieferant, Pfad). Lieferant ist ein Paketname oder 'Projekt'.

    WARUM DAS NOETIG IST
    --------------------
    Ein Assembly-Verweis in einer asmdef steht entweder als GUID oder als
    **Name**. Die GUID liess sich ueber den GUID-Index einem Lieferanten
    zuordnen, der Name nicht: Er wurde deshalb immer als "nicht angemeldet"
    gemeldet, auch wenn die Assembly aus einem ordentlich angemeldeten Paket
    kommt. Das traf jedes Modul, das Namen benutzt, und liess echte Befunde
    in falschen untergehen.

    Nebenbei faellt hier auf, was sonst erst der Uebersetzer meldet: zwei
    Assemblies mit demselben Namen. Das entsteht beim Kopieren eines Pakets
    nach Assets und bricht die Uebersetzung, ohne den Grund zu nennen.
    """
    index, doppelt = {}, {}

    def sammle(wurzel, lieferant):
        for dp, dns, fns in os.walk(wurzel):
            dns[:] = [d for d in dns
                      if d not in (".git", "Temp", "obj", "Library")
                      and not d.endswith("~")]
            for fn in fns:
                if not fn.endswith(".asmdef"):
                    continue
                pfad = os.path.join(dp, fn)
                try:
                    with open(pfad, encoding="utf-8") as fh:
                        name = json.load(fh).get("name")
                except (OSError, ValueError):
                    continue
                if not name:
                    continue
                if name in index and index[name][1] != pfad:
                    doppelt.setdefault(name, [index[name][1]]).append(pfad)
                index[name] = (lieferant, pfad)

    for basis in (PAKETE, CACHE):
        if not os.path.isdir(basis):
            continue
        for eintrag in sorted(os.listdir(basis)):
            ordner = os.path.join(basis, eintrag)
            if os.path.isdir(ordner):
                sammle(ordner, paketname(ordner))
    if os.path.isdir(ASSETS):
        sammle(ASSETS, "Projekt")
    return index, doppelt


def modul_guids(ordner):
    """GUIDs, die das Modul selbst vergibt."""
    eigen = set()
    for dp, _, fns in os.walk(ordner):
        for fn in fns:
            if not fn.endswith(".meta"):
                continue
            try:
                with open(os.path.join(dp, fn), "rb") as fh:
                    m = GUID.search(fh.read(4096))
            except OSError:
                continue
            if m:
                eigen.add(m.group(1).decode())
    return eigen


# ---------------------------------------------------------------------------
# Stueckliste lesen
# ---------------------------------------------------------------------------

class Stueckliste:
    def __init__(self, ordner):
        self.ordner = ordner
        self.name = os.path.basename(ordner)
        self.pakete = set()
        self.assemblies = set()
        self.quelle = None
        self.prefab = None
        self.tcs = []
        self.optional = []          # Liste von dicts: paket, assembly, wofuer, ohne
        self.zusicherung = {}       # der Block "vertraeglichkeit", oder {}

        modul = os.path.join(ordner, "modul.json")
        paket = os.path.join(ordner, "package.json")
        if os.path.isfile(modul):
            self.quelle = "modul.json"
            with open(modul, encoding="utf-8") as fh:
                d = json.load(fh)
            self.name = d.get("name", self.name)
            braucht = d.get("braucht", {})
            self.pakete = set(braucht.get("pakete", []))
            self.assemblies = set(braucht.get("assemblies", []))
            self.prefab = d.get("prefab")
            self.tcs = d.get("tcs", [])
            self.optional = [o for o in braucht.get("optional", []) if isinstance(o, dict)]
            # Was eine optionale Abhaengigkeit an Assemblies bereitstellt, darf
            # verwiesen werden -- aber nur von der Assembly, die ohne sie
            # verschwindet. Dass sie das wirklich tut, prueft
            # pruefe_zusicherungen ueber defineConstraints.
            for o in self.optional:
                self.assemblies.update(o.get("stellt", []))
            self.zusicherung = d.get("vertraeglichkeit", {}) or {}
        elif os.path.isfile(paket):
            self.quelle = "package.json"
            with open(paket, encoding="utf-8") as fh:
                d = json.load(fh)
            self.name = d.get("name", self.name)
            self.pakete = set(d.get("dependencies", {}).keys())

        # Assemblies, die das Modul selbst mitbringt, zaehlen als vorhanden.
        for dp, _, fns in os.walk(ordner):
            for fn in fns:
                if fn.endswith(".asmdef"):
                    try:
                        with open(os.path.join(dp, fn), encoding="utf-8") as fh:
                            self.assemblies.add(json.load(fh).get("name", ""))
                    except (OSError, ValueError):
                        pass


# ---------------------------------------------------------------------------
# Pruefung 1: Dichtheit
# ---------------------------------------------------------------------------

def pruefe_dichtheit(ordner, index, asm_index=None):
    liste = Stueckliste(ordner)
    befunde = []

    if liste.quelle is None:
        befunde.append(("stueckliste", ordner,
                        "Weder modul.json noch package.json. Ohne Stueckliste "
                        "ist nicht pruefbar, was erlaubt ist."))

    eigen = modul_guids(ordner)

    # Unity-Pakete gelten als erlaubt, wenn sie in der Stueckliste stehen.
    # Die Unity-Module (com.unity.modules.*) kommen mit jedem Projekt und
    # werden deshalb nicht verlangt.
    optionale_pakete = {o.get("paket") for o in liste.optional if o.get("paket")}

    def erlaubt(lieferant):
        if lieferant in liste.pakete:
            return True
        # Optionale Abhaengigkeiten duerfen vorkommen; dass sie wirklich
        # abschaltbar sind, prueft pruefe_zusicherungen.
        if lieferant in optionale_pakete:
            return True
        if lieferant.startswith("com.unity.modules."):
            return True
        # Das Pruefwerk liefert Unity jedem Projekt mit, das Tests hat.
        # Es steht in keiner Stueckliste und gehoert in keine.
        if lieferant == "com.unity.test-framework":
            return True
        return False

    fehlende_meta = []
    for dp, dns, fns in os.walk(ordner):
        dns[:] = [d for d in dns if not d.endswith("~")]
        for fn in fns:
            pfad = os.path.join(dp, fn)
            if fn.endswith(".meta"):
                continue
            if not os.path.isfile(pfad + ".meta") and not fn.startswith("."):
                fehlende_meta.append(os.path.relpath(pfad, ordner))

            if fn.rsplit(".", 1)[-1].lower() not in LESBAR:
                continue
            try:
                with open(pfad, "rb") as fh:
                    daten = fh.read()
            except OSError:
                continue
            for g in {x.decode() for x in GUID.findall(daten)}:
                if g in eigen or g in EINGEBAUT:
                    continue
                lieferant, woher = index.get(g, ("unbekannt", "?"))
                if erlaubt(lieferant):
                    continue
                befunde.append((
                    "leck" if lieferant == "Projekt" else "nicht angemeldet",
                    os.path.relpath(pfad, ordner),
                    f"{lieferant}: {os.path.basename(woher)}"))

    # Assembly-Verweise
    for dp, _, fns in os.walk(ordner):
        for fn in fns:
            if not fn.endswith(".asmdef"):
                continue
            try:
                with open(os.path.join(dp, fn), encoding="utf-8") as fh:
                    d = json.load(fh)
            except (OSError, ValueError):
                continue
            # Welche Pakete dieser Assembly ihre Defines liefern.
            lieferanten_der_defines = set()
            schranken = set(d.get("defineConstraints", []) or [])
            for vd in d.get("versionDefines", []) or []:
                if vd.get("define") in schranken and vd.get("name"):
                    lieferanten_der_defines.add(vd["name"])

            for ref in d.get("references", []):
                if ref.startswith("GUID:"):
                    g = ref[5:]
                    lieferant, woher = index.get(g, ("unbekannt", "?"))
                    name = os.path.basename(woher)
                else:
                    name = ref
                    lieferant = (asm_index or {}).get(ref, (None,))[0]
                if name.replace(".asmdef", "") in liste.assemblies:
                    continue
                if lieferant and erlaubt(lieferant):
                    continue
                if lieferant is None and (name.startswith("Unity")
                                          or name.startswith("UnityE")
                                          or name.startswith("nunit")):
                    continue
                if lieferant == "Projekt":
                    befunde.append(("leck", fn, f"Assembly-Verweis auf {name}"))
                elif lieferant is None:
                    befunde.append(("nicht angemeldet", fn,
                                    f"Assembly-Verweis auf {name}, Lieferant unbekannt"))
                elif lieferant in lieferanten_der_defines:
                    # Abschaltbar: Ohne das Paket greift die Schranke,
                    # und die Assembly wird gar nicht uebersetzt.
                    befunde.append(("abschaltbar", fn,
                                    f"{name} aus {lieferant}, Schranke {sorted(schranken)}"))
                else:
                    # Aufgeloest, aber das Paket steht nicht in der
                    # Stueckliste und ist nicht abschaltbar.
                    befunde.append(("nicht angemeldet", fn,
                                    f"Assembly-Verweis auf {name} aus {lieferant}"))

    if fehlende_meta:
        for f in fehlende_meta[:10]:
            befunde.append(("meta fehlt", f, "Unity erzeugt sie, beim Kopieren fehlt sie dann"))

    # TCS-Kapitel
    for kapitel in liste.tcs:
        p = os.path.join(ordner, kapitel.replace("/", os.sep))
        if not os.path.isfile(p):
            befunde.append(("tcs fehlt", kapitel, "in modul.json genannt, nicht vorhanden"))
            continue
        try:
            with open(p, encoding="utf-8") as fh:
                json.load(fh)
        except ValueError as e:
            befunde.append(("tcs kaputt", kapitel, str(e)))

    if liste.prefab and not os.path.isfile(
            os.path.join(ordner, liste.prefab.replace("/", os.sep))):
        befunde.append(("prefab fehlt", liste.prefab, "in modul.json genannt"))

    return liste, befunde


# ---------------------------------------------------------------------------
# Pruefung 3: Zusicherungen gegen die Wirklichkeit
# ---------------------------------------------------------------------------
#
# Der Sinn: Eine Stueckliste, der man glauben muss, ist keine. Dieselbe Logik
# wie bei der Dichtheitspruefung -- nur dass hier nicht GUIDs, sondern die
# Angaben aus "vertraeglichkeit" gegen das gehalten werden, was im Modul
# wirklich steht.

# APIs mit bekanntem Unity-Boden. Steht in der Zusicherung eine niedrigere
# Mindestfassung, ist sie falsch.
BODEN = {
    "2023.1": ("FindObjectsByType", "FindFirstObjectByType", "FindAnyObjectByType",
               "FindObjectsSortMode", "Awaitable"),
    "2021.2": ("UIDocument",),
}

# Veraltet, irgendwann weg. Begrenzt die Fassung nach oben.
VERALTET = ("FindObjectOfType", "FindObjectsOfType")

# Assemblies, die XR oder Eingabe voraussetzen. Ein Modul der Stufe 0 oder 1
# darf sie nicht nennen, sonst ist die Stufe falsch angegeben.
XR_ASSEMBLIES = ("Unity.XR.", "UnityEngine.XR", "Unity.InputSystem")

AUSSEHEN = (".mat", ".shader", ".shadergraph", ".shadersubgraph")


def _fassung(text):
    """6000.3 -> (6000, 3). Zum Groessenvergleich zweier Unity-Angaben."""
    teile = []
    for stueck in str(text).replace("f", ".").replace("a", ".").replace("b", ".").split("."):
        if stueck.isdigit():
            teile.append(int(stueck))
    return tuple(teile) if teile else (0,)


def _quelltext(ordner):
    """Aller C#-Quelltext des Moduls, je Datei ein Paar (Pfad, Text)."""
    for dp, dns, fns in os.walk(ordner):
        dns[:] = [d for d in dns if not d.endswith("~")]
        for fn in fns:
            if not fn.endswith(".cs"):
                continue
            pfad = os.path.join(dp, fn)
            try:
                with open(pfad, encoding="utf-8") as fh:
                    yield os.path.relpath(pfad, ordner), fh.read()
            except OSError:
                continue


def _asmdefs(ordner):
    for dp, _, fns in os.walk(ordner):
        for fn in fns:
            if not fn.endswith(".asmdef"):
                continue
            pfad = os.path.join(dp, fn)
            try:
                with open(pfad, encoding="utf-8") as fh:
                    yield pfad, json.load(fh)
            except (OSError, ValueError):
                continue


def pruefe_zusicherungen(ordner, liste):
    z = liste.zusicherung
    if not z:
        return [("zusicherung fehlt", "modul.json",
                 "Kein Block vertraeglichkeit. Ohne ihn ist nicht pruefbar, "
                 "wo das Modul nachgibt und wo nicht.")]

    befunde = []
    quellen = list(_quelltext(ordner))

    # --- Stufe gegen XR-Verweise ---
    xr_refs = []
    for pfad, d in _asmdefs(ordner):
        for ref in d.get("references", []):
            if any(ref.startswith(x) for x in XR_ASSEMBLIES):
                xr_refs.append(os.path.basename(pfad) + " -> " + ref)

    stufe = z.get("stufe")
    if stufe in (0, 1) and xr_refs:
        befunde.append(("stufe falsch", "modul.json",
                        "Stufe %s sagt: kein XR, keine Eingabe. Verwiesen wird aber auf %s"
                        % (stufe, ", ".join(xr_refs))))
    if stufe == 2 and not xr_refs:
        befunde.append(("stufe falsch", "modul.json",
                        "Stufe 2 sagt: braucht XR. Es wird aber keine XR-Assembly verwiesen."))
    if z.get("xr", {}).get("braucht") is False and xr_refs:
        befunde.append(("xr falsch", "modul.json",
                        "xr.braucht ist false, verwiesen wird aber auf " + ", ".join(xr_refs)))

    # --- Pipeline ---
    pipeline = z.get("pipeline", {})
    aussehen = []
    for dp, dns, fns in os.walk(ordner):
        dns[:] = [d for d in dns if not d.endswith("~")]
        for fn in fns:
            if fn.lower().endswith(AUSSEHEN):
                aussehen.append(os.path.relpath(os.path.join(dp, fn), ordner))
    if pipeline.get("strategie") == "laufzeitsuche":
        if aussehen:
            befunde.append(("pipeline falsch", "modul.json",
                            "Strategie laufzeitsuche sagt: kein Material mitgeliefert. "
                            "Im Modul liegen aber " + ", ".join(aussehen)))
        if pipeline.get("materialien"):
            befunde.append(("pipeline falsch", "modul.json",
                            "Strategie laufzeitsuche, aber materialien ist nicht leer."))
    for m in pipeline.get("materialien", []):
        if not os.path.isfile(os.path.join(ordner, m.replace("/", os.sep))):
            befunde.append(("material fehlt", m, "in vertraeglichkeit.pipeline genannt"))

    # --- Unity-Boden und Veraltetes ---
    mindestens = z.get("unity", {}).get("mindestens")
    if mindestens:
        for grenze, apis in BODEN.items():
            if _fassung(mindestens) >= _fassung(grenze):
                continue
            for datei, text in quellen:
                treffer = [a for a in apis if a in text]
                if treffer:
                    befunde.append(("unity-boden falsch", datei,
                                    "mindestens %s, benutzt aber %s (erst ab %s)"
                                    % (mindestens, ", ".join(treffer), grenze)))
    for datei, text in quellen:
        treffer = [a for a in VERALTET if a in text]
        if treffer:
            befunde.append(("veraltete api", datei,
                            ", ".join(treffer) + " ist veraltet und begrenzt die "
                            "Fassung nach oben"))

    # --- Eingaben ---
    muster = re.compile(r'InputContext\.(?:Action|Pressed|Held|Axis2?)\(\s*'
                        r'(?:InputContext\.)?"?([A-Za-z]+)"?\s*,\s*"([^"]+)"')
    erklaert = {(e.get("map"), e.get("aktion")) for e in z.get("eingaben", [])
                if isinstance(e, dict)}
    for datei, text in quellen:
        for m in muster.finditer(text):
            paar = (m.group(1), m.group(2))
            if paar not in erklaert:
                befunde.append(("eingabe nicht erklaert", datei,
                                "benutzt %s/%s, steht nicht in vertraeglichkeit.eingaben"
                                % paar))

    # --- Inhalt: Blocktypen und Handlungen ---
    tcs = z.get("inhalt", {}).get("tcs", {})
    typen, handlungen_im_kapitel = set(), set()
    for kapitel in liste.tcs:
        pfad = os.path.join(ordner, kapitel.replace("/", os.sep))
        try:
            with open(pfad, encoding="utf-8") as fh:
                d = json.load(fh)
        except (OSError, ValueError):
            continue
        for b in d.get("blocks", []):
            typen.add(b.get("type"))
            daten = b.get("data") or {}
            for feld in ("action", "interactionType"):
                if daten.get(feld):
                    handlungen_im_kapitel.add(daten[feld])

    erlaubte_typen = set(tcs.get("blocktypen", []))
    if erlaubte_typen:
        for t in sorted(x for x in typen - erlaubte_typen if x):
            befunde.append(("blocktyp nicht erklaert", "tcs/",
                            "Kapitel benutzt %s, erklaert sind %s"
                            % (t, ", ".join(sorted(erlaubte_typen)))))

    erklaerte = set(tcs.get("handlungen", []))
    for h in sorted(erklaerte - handlungen_im_kapitel):
        befunde.append(("handlung unbenutzt", "modul.json",
                        "%s ist erklaert, wird aber in keinem Kapitel des Moduls aufgerufen" % h))
    for h in sorted(handlungen_im_kapitel - erklaerte):
        befunde.append(("handlung nicht erklaert", "tcs/",
                        "Kapitel ruft %s auf, steht nicht in "
                        "vertraeglichkeit.inhalt.tcs.handlungen" % h))

    hat_handler = any("SceneActionHandler" in text for _, text in quellen)
    if erklaerte and not hat_handler:
        befunde.append(("handler fehlt", os.path.basename(ordner),
                        "Handlungen erklaert, aber kein SceneActionHandler im Modul. "
                        "Dann kann sie niemand ausloesen."))

    # --- Optionale Abhaengigkeiten muessen wirklich abschaltbar sein ---
    for o in liste.optional:
        name = o.get("assembly")
        if not name:
            continue
        gefunden = None
        for pfad, d in _asmdefs(ordner):
            if d.get("name") == name:
                gefunden = (pfad, d)
        if gefunden is None:
            befunde.append(("optional fehlt", name,
                            "in braucht.optional genannt, aber keine Assembly "
                            "dieses Namens im Modul"))
            continue

        pfad, d = gefunden
        if not d.get("defineConstraints"):
            befunde.append(("nicht abschaltbar", os.path.basename(pfad),
                            "optionale Assembly ohne defineConstraints: sie wird immer "
                            "uebersetzt und bricht, wenn das Paket fehlt"))
        if not d.get("versionDefines"):
            befunde.append(("nicht abschaltbar", os.path.basename(pfad),
                            "optionale Assembly ohne versionDefines: das Symbol wird nie "
                            "gesetzt, sie wird also nie uebersetzt"))

        # Ein Prefab darf kein Skript aus einer abschaltbaren Assembly nennen.
        # Ohne das Paket ist das ein fehlendes Skript, und das sieht man erst in
        # der Szene -- also spaet und bei jemand anderem.
        guids = set()
        for dp, _, fns in os.walk(os.path.dirname(pfad)):
            for fn in fns:
                if not fn.endswith(".cs.meta"):
                    continue
                try:
                    with open(os.path.join(dp, fn), "rb") as fh:
                        m = GUID.search(fh.read(4096))
                except OSError:
                    continue
                if m:
                    guids.add(m.group(1).decode())
        for dp, _, fns in os.walk(ordner):
            for fn in fns:
                if not fn.endswith((".prefab", ".unity")):
                    continue
                try:
                    with open(os.path.join(dp, fn), "rb") as fh:
                        daten = fh.read()
                except OSError:
                    continue
                if any(g.encode() in daten for g in guids):
                    befunde.append((
                        "prefab haengt an optional", fn,
                        "nennt ein Skript aus %s. Ohne das Paket ist das ein fehlendes "
                        "Skript -- solche Teile von Hand verdrahten oder in ein eigenes "
                        "Prefab legen" % name))

    return befunde


# ---------------------------------------------------------------------------
# Pruefung 2: Einbau in ein frisches Projekt
# ---------------------------------------------------------------------------

def unity_exe():
    basis = r"C:\Program Files\Unity\Hub\Editor"
    if not os.path.isdir(basis):
        return None
    fassungen = sorted(os.listdir(basis), reverse=True)
    for f in fassungen:
        exe = os.path.join(basis, f, "Editor", "Unity.exe")
        if os.path.isfile(exe):
            return exe
    return None


def pruefe_einbau(ordner, liste):
    """Legt ein leeres Projekt an, baut das Modul ein, uebersetzt und testet."""
    exe = unity_exe()
    if not exe:
        print("   Unity nicht gefunden — Einbaupruefung uebersprungen.")
        return None

    probe = os.path.join(os.environ.get("TEMP", "."), "modul-probe-" + liste.name)
    shutil.rmtree(probe, ignore_errors=True)
    os.makedirs(probe, exist_ok=True)

    print(f"   Lege ein leeres Projekt an: {probe}")
    subprocess.run([exe, "-batchmode", "-nographics", "-createProject", probe, "-quit",
                    "-logFile", probe + "-anlegen.log"], check=False)

    manifest = os.path.join(probe, "Packages", "manifest.json")
    if not os.path.isfile(manifest):
        print("   Das Projekt wurde nicht angelegt. Siehe " + probe + "-anlegen.log")
        return False
    with open(manifest, encoding="utf-8") as fh:
        m = json.load(fh)
    m.setdefault("dependencies", {})
    m["dependencies"]["com.unity.test-framework"] = "1.6.0"

    # Angemeldete Abhaengigkeiten eintragen, so wie sie im Hauptprojekt stehen.
    #
    # Zwei Faelle, und der zweite ist leicht zu uebersehen: Ein Paket kann im
    # Hauptprojekt als Abhaengigkeit stehen (dann uebernehmen wir die
    # Fassungsangabe) oder eingebettet unter Packages/ liegen (dann steht es in
    # keiner dependencies-Liste und muss als Dateiverweis eingetragen werden).
    # Unsere eigenen Pakete sind eingebettet, also ist der zweite Fall der
    # Normalfall.
    with open(os.path.join(PAKETE, "manifest.json"), encoding="utf-8") as fh:
        haupt = json.load(fh)["dependencies"]
    fehlend = []
    for paket in liste.pakete:
        if paket in haupt:
            m["dependencies"][paket] = haupt[paket]
            continue
        eingebettet = os.path.join(PAKETE, paket)
        if os.path.isfile(os.path.join(eingebettet, "package.json")):
            m["dependencies"][paket] = "file:" + eingebettet.replace("\\", "/")
            m.setdefault("testables", []).append(paket)
            print(f"   {paket}: eingebettetes Paket, als Dateiverweis eingetragen")
        else:
            fehlend.append(paket)
    if fehlend:
        print("   Nicht aufloesbar, der Einbau wird daran scheitern: "
              + ", ".join(fehlend))

    ist_paket = os.path.isfile(os.path.join(ordner, "package.json"))
    if ist_paket:
        m["dependencies"][liste.name] = "file:" + ordner.replace("\\", "/")
        m.setdefault("testables", []).append(liste.name)
    else:
        ziel = os.path.join(probe, "Assets", os.path.basename(ordner))
        shutil.copytree(ordner, ziel)

    with open(manifest, "w", encoding="utf-8", newline="\n") as fh:
        fh.write(json.dumps(m, indent=2) + "\n")

    log = probe + "-tests.log"
    ergebnis = probe + "-tests.xml"
    print("   Uebersetze und teste im leeren Projekt ...")
    subprocess.run([exe, "-batchmode", "-nographics", "-runTests",
                    "-testPlatform", "EditMode", "-projectPath", probe,
                    "-testResults", ergebnis, "-logFile", log], check=False)

    fehler = []
    if os.path.isfile(log):
        with open(log, encoding="utf-8", errors="ignore") as fh:
            for zeile in fh:
                if re.search(r"error CS\d+", zeile):
                    fehler.append(zeile.strip())
    if fehler:
        print(f"   {len(set(fehler))} Uebersetzungsfehler im leeren Projekt:")
        for f in sorted(set(fehler))[:8]:
            print("      " + f[:160])
        return False

    if os.path.isfile(ergebnis):
        import xml.etree.ElementTree as ET
        r = ET.parse(ergebnis).getroot()
        print(f"   Tests: {r.get('passed')} von {r.get('total')} bestanden")
        return r.get("failed") in (None, "0")

    print("   Uebersetzt ohne Fehler, keine Tests gefunden.")
    return True


# ---------------------------------------------------------------------------

def kandidaten():
    gefunden = []
    if os.path.isdir(PAKETE):
        for e in sorted(os.listdir(PAKETE)):
            p = os.path.join(PAKETE, e)
            if os.path.isdir(p) and os.path.isfile(os.path.join(p, "package.json")) \
                    and e.startswith("com.github"):
                gefunden.append(p)
    for dp, dns, fns in os.walk(ASSETS):
        dns[:] = [d for d in dns if not d.endswith("~")]
        if "modul.json" in fns:
            gefunden.append(dp)
    return gefunden


def main():
    p = argparse.ArgumentParser()
    p.add_argument("ordner", nargs="?", help="Modul- oder Paketordner")
    p.add_argument("--alle", action="store_true", help="alle gefundenen Module pruefen")
    p.add_argument("--probe", action="store_true",
                   help="zusaetzlich in ein leeres Unity-Projekt einbauen")
    args = p.parse_args()

    ziele = kandidaten() if args.alle else ([args.ordner] if args.ordner else [])
    if not ziele:
        p.print_help()
        return 1

    index = guid_index()
    asm_index, doppelt = assembly_index()
    print(f"{len(index)} GUIDs und {len(asm_index)} Assemblies zugeordnet "
          f"(Projekt, Pakete, Paketzwischenlager)")
    for name, pfade in sorted(doppelt.items()):
        print(f"  DOPPELTER ASSEMBLYNAME  {name}")
        for pfad in pfade:
            print(f"      {os.path.relpath(pfad, ROOT)}")
    print()

    schlimm = 0
    for ordner in ziele:
        ordner = os.path.abspath(ordner)
        if not os.path.isdir(ordner):
            print(f"=== {ordner}: gibt es nicht")
            schlimm += 1
            continue

        liste, befunde = pruefe_dichtheit(ordner, index, asm_index)
        print(f"=== {liste.name}   ({liste.quelle or 'ohne Stueckliste'})")
        print(f"    angemeldet: {', '.join(sorted(liste.pakete)) or 'keine Pakete'}")
        if liste.optional:
            for o in liste.optional:
                print(f"    optional:   {o.get('paket', '?')} "
                      f"({o.get('assembly', '?')}) -- {o.get('wofuer', '')}")

        lecks = [b for b in befunde if b[0] == "leck"]
        rest = [b for b in befunde if b[0] != "leck"]
        if not befunde:
            print("    dicht: kein Verweis nach draussen.")
        for art, wo, was in lecks:
            print(f"    LECK        {wo}: {was}")
        for art, wo, was in rest[:12]:
            print(f"    {art:<18}{wo}: {was}")
        if len(rest) > 12:
            print(f"    ... und {len(rest) - 12} weitere")

        if lecks:
            schlimm += 1

        # Pruefung 3 gilt nur fuer Module mit modul.json; ein UPM-Paket hat
        # keinen vertraeglichkeit-Block und soll auch keinen brauchen.
        if liste.quelle == "modul.json":
            zu = pruefe_zusicherungen(ordner, liste)
            if not zu:
                stufe = liste.zusicherung.get("stufe")
                print(f"    zugesichert: Stufe {stufe}, geprueft und zutreffend.")
            else:
                for art, wo, was in zu:
                    print(f"    {art:<26}{wo}: {was}")
                schlimm += 1

        if args.probe:
            ok = pruefe_einbau(ordner, liste)
            if ok is False:
                schlimm += 1
        print()

    return 1 if schlimm else 0


if __name__ == "__main__":
    sys.exit(main())
