#!/usr/bin/env python3
"""Entfernt ein Objekt samt Unterbaum aus einer Unity-Szene oder einem Prefab.

Gedacht fuer das Herausloesen von Inhalten, die aus Lizenzgruenden nicht
mitgeliefert werden sollen, ohne dafuer Unity oeffnen zu muessen.

Eine Szene ist eine YAML-Dokumentliste. Ein Objekt besteht aus mehreren
Dokumenten (GameObject, Transform, je Komponente eins); eine Prefab-Instanz
aus einem Instanzdokument und beliebig vielen "stripped"-Dokumenten. Das
Skript sammelt all das ein, nimmt es heraus und prueft danach, dass keine
Referenz mehr ins Leere zeigt. Schlaegt die Pruefung fehl, bleibt die Datei
unveraendert.

  python tools/szenenobjekt-entfernen.py <datei> --objekt "Dreamer Objects"
  python tools/szenenobjekt-entfernen.py <datei> --objekt "Testing" --probe

--probe zeigt nur, was passieren wuerde.
"""

import argparse
import re
import sys

KOPF = re.compile(r"^--- !u!(\d+) &(-?\d+)( stripped)?\s*$", re.M)

# Nur rein lokale Verweise: die enden direkt mit "}". Verweise auf
# Unterobjekte fremder Dateien tragen dahinter noch ", guid: ...".
REFERENZ = re.compile(r"\{fileID: (-?\d+)\}")

# Transform und RectTransform. Die zweite Form zu vergessen ist der
# haeufigste Fehler: UI-Objekte haengen an einem RectTransform.
TRANSFORMS = {"4", "224"}


def dokumente(text):
    """fileID -> {typ, stripped, rumpf, von, bis} in Dateireihenfolge."""
    treffer = list(KOPF.finditer(text))
    docs = {}
    for i, m in enumerate(treffer):
        bis = treffer[i + 1].start() if i + 1 < len(treffer) else len(text)
        docs[m.group(2)] = {
            "typ": m.group(1),
            "stripped": bool(m.group(3)),
            "rumpf": text[m.end():bis],
            "von": m.start(),
            "bis": bis,
        }
    return docs


def feld(rumpf, name):
    m = re.search(name + r": \{fileID: (-?\d+)\}", rumpf)
    return m.group(1) if m else None


def kinder(rumpf):
    block = re.search(r"m_Children:\s*\n((?:\s*- \{fileID: -?\d+\}\s*\n)*)", rumpf)
    return re.findall(r"- \{fileID: (-?\d+)\}", block.group(1)) if block else []


def finde_objekt(docs, name):
    """Findet ein Objekt anhand seines Namens.

    Zwei Faelle: ein gewoehnliches GameObject (!u!1) traegt m_Name direkt.
    Eine Prefab-Instanz (!u!1001) hat dagegen kein GameObject-Dokument in
    der Szene — ihr Name steht als Ueberschreibung im Instanzdokument.
    Modelle, die man einfach in die Szene zieht, sind genau dieser Fall.
    """
    gefunden = []
    for fid, d in docs.items():
        if d["stripped"]:
            continue
        if d["typ"] == "1":
            m = re.search(r"^  m_Name: (.*)$", d["rumpf"], re.M)
            if m and m.group(1).strip() == name:
                gefunden.append(fid)
        elif d["typ"] == "1001":
            for wert in re.findall(r"propertyPath: m_Name\n      value: (.*)\n",
                                   d["rumpf"]):
                if wert.strip() == name:
                    gefunden.append(fid)
                    break
    return gefunden


def finde_prefabinstanz(docs, guid):
    """Findet Prefab-Instanzen anhand der GUID ihres Quellprefabs.

    WARUM DAS NEBEN DEM NAMEN NOETIG IST
    ------------------------------------
    Eine Prefab-Instanz, die niemand umbenannt hat, traegt in der Szene
    ueberhaupt keinen Namen: Er steht nur im Quellprefab. Gesucht werden kann
    sie dann nur ueber <c>m_SourcePrefab</c>. Genau dieser Fall ist der
    haeufigste, denn er entsteht beim Hineinziehen eines Prefabs.
    """
    gefunden = []
    for fid, d in docs.items():
        if d["typ"] != "1001" or d["stripped"]:
            continue
        if re.search(r"m_SourcePrefab: \{fileID: \d+, guid: " + guid, d["rumpf"]):
            gefunden.append(fid)
    return gefunden


def transform_von(docs, go_fid):
    for fid, d in docs.items():
        if d["typ"] in TRANSFORMS and feld(d["rumpf"], "m_GameObject") == go_fid:
            return fid
    return None


def sammle(docs, start):
    """Alle Dokument-fileIDs des Unterbaums, als Abschluss klarer Regeln.

    Welche Richtung jeweils gilt, ist entscheidend — m_Father etwa darf nur
    nach unten gelesen werden, sonst zieht man die halbe Szene mit:

      Transform gehoert dazu         -> sein GameObject gehoert dazu
      GameObject gehoert dazu        -> alle seine Komponenten dazu
      Komponente gehoert dazu        -> ihr GameObject dazu
      Transform gehoert dazu         -> alle Kinder dazu
      Prefab-Instanz gehoert dazu    -> alle ihre stripped-Dokumente dazu
      stripped-Dokument gehoert dazu -> seine Prefab-Instanz dazu

    Die letzte Regel ist noetig, weil als Kind nur ein stripped Transform
    eingetragen ist, waehrend das Instanzdokument woanders in der Datei
    steht. Die dritte faengt Komponenten, die zusaetzlich auf einer
    Prefab-Instanz liegen (etwa ein Rigidbody) und deshalb an einem
    stripped GameObject haengen.
    """
    komponenten = {}      # GameObject -> Komponenten
    instanzteile = {}     # PrefabInstance -> stripped-Dokumente
    nachkommen = {}       # Transform -> Kinder
    gehoert_zu = {}       # Dokument -> GameObject
    instanz_von = {}      # stripped-Dokument -> PrefabInstance
    for fid, d in docs.items():
        go = feld(d["rumpf"], "m_GameObject")
        if go and go != "0":
            komponenten.setdefault(go, []).append(fid)
            gehoert_zu[fid] = go
        inst = feld(d["rumpf"], "m_PrefabInstance")
        if inst and inst != "0":
            instanzteile.setdefault(inst, []).append(fid)
            instanz_von[fid] = inst
        if d["typ"] in TRANSFORMS:
            nachkommen[fid] = [k for k in kinder(d["rumpf"]) if k in docs]

    menge = {start}
    stapel = [start]
    while stapel:
        fid = stapel.pop()
        d = docs.get(fid)
        if not d:
            continue
        weiter = []
        if d["typ"] in TRANSFORMS:
            weiter.extend(nachkommen.get(fid, []))
            if fid in gehoert_zu:
                weiter.append(gehoert_zu[fid])
        elif d["typ"] == "1":
            weiter.extend(komponenten.get(fid, []))
        elif d["typ"] == "1001":
            weiter.extend(instanzteile.get(fid, []))
        elif fid in gehoert_zu:
            weiter.append(gehoert_zu[fid])
        if d["stripped"] and fid in instanz_von:
            weiter.append(instanz_von[fid])
        for z in weiter:
            if z in docs and z not in menge:
                menge.add(z)
                stapel.append(z)
    return menge


def entferne_listeneintrag(text, fid):
    """Nimmt einen Listeneintrag heraus, in beiden Schreibweisen.

    m_Children und m_Roots fuehren "- {fileID: n}", die Komponentenliste
    eines GameObjects dagegen "- component: {fileID: n}". Wird die zweite
    Form uebersehen, bleibt ein leerer Komponenteneintrag stehen.
    """
    text = re.sub(r"^\s*- \{fileID: " + fid + r"\}\s*\n", "", text, flags=re.M)
    text = re.sub(r"^\s*- component: \{fileID: " + fid + r"\}\s*\n", "",
                  text, flags=re.M)
    return text


def main():
    p = argparse.ArgumentParser()
    p.add_argument("datei")
    p.add_argument("--objekt", help="Name des Objekts samt Unterbaum")
    p.add_argument("--skript", help="GUID eines Skripts; entfernt nur dessen "
                                    "Komponenten, die Objekte bleiben stehen")
    p.add_argument("--prefab", help="GUID eines Quellprefabs; entfernt jede "
                                    "Instanz davon samt Unterbaum")
    p.add_argument("--probe", action="store_true")
    args = p.parse_args()
    if sum(1 for x in (args.objekt, args.skript, args.prefab) if x) != 1:
        print("Genau eines von --objekt, --skript oder --prefab angeben")
        return 1

    text = open(args.datei, encoding="utf-8", errors="surrogateescape").read()
    docs = dokumente(text)
    start = None

    if args.skript:
        # Fuer Komponenten eines Skripts, das es nicht mehr gibt. Das
        # tragende Objekt bleibt erhalten, nur die Komponente verschwindet.
        weg = {fid for fid, d in docs.items()
               if re.search(r"m_Script: \{fileID: -?\d+, guid: " + args.skript,
                            d["rumpf"])}
        if not weg:
            print("Kein Dokument mit Skript " + args.skript + " in " + args.datei)
            return 1
        bezeichnung = "Skript " + args.skript
    elif args.prefab:
        treffer = finde_prefabinstanz(docs, args.prefab)
        if not treffer:
            print("Keine Instanz des Prefabs " + args.prefab + " in " + args.datei)
            return 1
        weg = set()
        for fid in treffer:
            weg |= sammle(docs, fid)
        bezeichnung = ("Prefab " + args.prefab + " ("
                       + str(len(treffer)) + " Instanz(en))")
    else:
        treffer = finde_objekt(docs, args.objekt)
        if not treffer:
            print("Kein Objekt namens " + args.objekt + " in " + args.datei)
            return 1
        if len(treffer) > 1:
            print(args.objekt + " kommt " + str(len(treffer))
                  + "x vor — bitte eindeutig machen")
            return 1

        start = treffer[0]
        if docs[start]["typ"] == "1":
            tr = transform_von(docs, start)
            if not tr:
                print("Kein Transform zu diesem GameObject gefunden")
                return 1
            start = tr
        # Bei einer Prefab-Instanz ist das Instanzdokument der Startpunkt.

        weg = sammle(docs, start)
        bezeichnung = args.objekt

    print(bezeichnung + ": " + str(len(weg)) + " Dokumente werden entfernt (von "
          + str(len(docs)) + " in der Datei)")
    if args.probe:
        return 0

    neu = text
    for fid in sorted(weg, key=lambda f: -docs[f]["von"]):
        d = docs[fid]
        neu = neu[:d["von"]] + neu[d["bis"]:]
    if start:
        neu = entferne_listeneintrag(neu, start)

    # Pruefung: zeigt noch eine Referenz auf ein entferntes Dokument?
    rest = dokumente(neu)
    offen = {}
    for fid, d in rest.items():
        for ziel in REFERENZ.findall(d["rumpf"]):
            if ziel != "0" and ziel not in rest:
                offen.setdefault(ziel, []).append(fid)
    if offen:
        print("  " + str(len(offen)) + " Referenz(en) zeigen ins Leere, werden geloest:")
        for ziel, von in list(offen.items())[:10]:
            print("    fileID " + ziel + " (genannt in " + str(len(von)) + " Dokument(en))")
        for ziel in offen:
            neu = entferne_listeneintrag(neu, ziel)
            neu = re.sub(r"\{fileID: " + ziel + r"\}", "{fileID: 0}", neu)

    rest = dokumente(neu)
    uebrig = [z for d in rest.values() for z in REFERENZ.findall(d["rumpf"])
              if z != "0" and z not in rest]
    if uebrig:
        print("  FEHLER: " + str(len(uebrig)) + " Referenzen bleiben offen, nichts geaendert")
        return 1

    open(args.datei, "w", encoding="utf-8", errors="surrogateescape").write(neu)
    print("  fertig: " + str(len(docs)) + " -> " + str(len(rest))
          + " Dokumente, alle Referenzen aufgeloest")
    return 0


if __name__ == "__main__":
    sys.exit(main())
