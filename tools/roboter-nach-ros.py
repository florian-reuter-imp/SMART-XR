#!/usr/bin/env python3
"""Holt einen Roboter aus der Bibliothek in den ROS-Stapel.

WOZU
----
Im Docker-Stapel steckte bisher genau ein Roboter: der SO-101, mit von Hand
geschriebener MoveIt-Konfiguration. Die Unity-Bibliothek kennt dagegen 229.
Dieses Skript schliesst die Luecke: Es nimmt einen Roboter aus dem
URDF-Datensatz, legt daraus zwei ROS-Pakete an und schreibt die
MoveIt-Konfiguration dazu. Danach kann derselbe Weg -- Unity plant, MoveIt
rechnet, der Controller fuehrt aus -- mit jedem Roboter der Bibliothek
gefahren werden.

WARUM AUS DEM DATENSATZ UND NICHT AUS UNITY
-------------------------------------------
Die Bibliothek *stammt* aus diesem Datensatz. Die Originale haben alles, was
ROS braucht und was beim Import nach Unity verloren geht: Gelenkgrenzen,
Massen, Kollisionsgeometrie, Gelenknamen. Aus Unity-Transformen ein URDF
zurueckzurechnen waere ein Umweg mit Verlusten.

WAS ENTSTEHT
------------
    ws/src/generated/<support>/            das Original, als ROS-Paket
    ws/src/generated/<name>_moveit/        Konfiguration zum Planen und Fahren

Beides unter `generated/`, weil es aus dem geklonten Datensatz abgeleitet ist
und nicht ins Repo gehoert -- so wie der Datensatz selbst nicht hineingehoert.

AUFRUF
------
    python tools/roboter-nach-ros.py abbIrb120
    python tools/roboter-nach-ros.py --liste
    python tools/roboter-nach-ros.py kr10r900_2 --ausfuehrbar

Danach im Container:
    colcon build && ros2 launch <name>_moveit <name>_moveit.launch.py
"""

import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATENSATZ = os.path.join(ROOT, "SMARTXR-Unity", "Assets", "Robots", "repo", "urdf_files")
ZIEL = os.path.join(ROOT, "SMART-XR-Docker", "v4", "ws", "src", "generated")

# Herkunft des Datensatzes. Der Stand ist in docs/Roboter-holen.md
# festgeschrieben; ist der Datensatz ein eigener git-Klon, wird der Stand
# stattdessen dort gelesen.
DATENSATZ_URL = "https://github.com/Daniella1/urdf_files_dataset"
DATENSATZ_COMMIT = "81f4cdac42c3a51ba88833180db5bf3697988c87"


# ---------------------------------------------------------------------------
# Datensatz durchsuchen
# ---------------------------------------------------------------------------

def finde_urdf(name):
    """Alle URDF-Dateien, deren Name passt."""
    treffer = []
    gesucht = name.lower()
    if gesucht.endswith(".urdf"):
        gesucht = gesucht[:-5]
    for dp, _, fns in os.walk(DATENSATZ):
        for fn in fns:
            if not fn.lower().endswith(".urdf"):
                continue
            if fn[:-5].lower() == gesucht:
                treffer.append(os.path.join(dp, fn))
    return treffer


def alle_namen():
    namen = []
    for dp, _, fns in os.walk(DATENSATZ):
        for fn in fns:
            if fn.lower().endswith(".urdf"):
                namen.append(fn[:-5])
    return sorted(set(namen))


# ---------------------------------------------------------------------------
# URDF auswerten
# ---------------------------------------------------------------------------

class Gelenk:
    def __init__(self, element):
        self.name = element.get("name")
        self.typ = element.get("type")
        self.parent = element.find("parent").get("link") if element.find("parent") is not None else None
        self.child = element.find("child").get("link") if element.find("child") is not None else None
        limit = element.find("limit")
        self.lower = float(limit.get("lower", 0)) if limit is not None else 0.0
        self.upper = float(limit.get("upper", 0)) if limit is not None else 0.0
        self.velocity = float(limit.get("velocity", 1.0)) if limit is not None else 1.0
        self.effort = float(limit.get("effort", 100.0)) if limit is not None else 100.0

    @property
    def beweglich(self):
        return self.typ in ("revolute", "continuous", "prismatic")


def lies_urdf(pfad):
    baum = ET.parse(pfad)
    wurzel = baum.getroot()
    gelenke = [Gelenk(e) for e in wurzel.findall("joint")]
    links = [e.get("name") for e in wurzel.findall("link")]
    return wurzel, links, gelenke


def kette(links, gelenke):
    """Die Kette vom Fuss bis zur Spitze, als Liste von Gelenken.

    Die Regel ist einfach und traegt weit: **Ein Arm ist eine serielle
    Kette, ein Greifer verzweigt.** Vom Fussglied aus wird deshalb so lange
    weitergegangen, wie es genau ein bewegliches Folgegelenk gibt. Wo sich
    der Weg in mehrere bewegliche Zweige teilt, endet der Arm und die Hand
    beginnt.

    Der naive Ansatz -- nimm den laengsten Weg -- scheitert hier sichtbar:
    Bei einem Arm mit Dreifingergreifer ist der laengste Weg der durch einen
    Finger, und dann zaehlt ein Fingergelenk zum Arm.

    Fuehrt hinter dem letzten beweglichen Gelenk noch ein festes weiter --
    meist tool0 oder flange --, wird es mitgenommen: Darauf will man planen.
    """
    kinder = {}
    for g in gelenke:
        kinder.setdefault(g.parent, []).append(g)
    alle_kinder = {g.child for g in gelenke}
    wurzeln = [l for l in links if l not in alle_kinder]
    if not wurzeln:
        return None, None, "Kein Fussglied gefunden (die Kette ist geschlossen?)."

    fuss = wurzeln[0]
    weg = []
    glied = fuss
    besucht = set()

    while glied not in besucht:
        besucht.add(glied)
        folgende = kinder.get(glied, [])
        beweglich = [g for g in folgende if g.beweglich]
        fest = [g for g in folgende if not g.beweglich]

        if len(beweglich) > 1:
            break                      # hier beginnt die Hand
        if len(beweglich) == 1:
            weg.append(beweglich[0])
            glied = beweglich[0].child
            continue
        if len(fest) == 1:
            # Festes Zwischenglied: mitnehmen und weitersehen. So kommt
            # tool0 mit, und ein fester Sockel haelt den Lauf nicht auf.
            weg.append(fest[0])
            glied = fest[0].child
            continue
        break

    if not any(g.beweglich for g in weg):
        return None, None, ("Der Weg vom Fuss verzweigt sich sofort in mehrere bewegliche "
                            "Zweige. Das ist kein einzelner Arm (Fahrgestell, Doppelarm?).")
    return fuss, weg, None


def spitze(weg):
    """Letztes Glied des Wegs. Ein abschliessendes festes Gelenk -- meist
    tool0 oder flange -- wird mitgenommen: Darauf will man planen."""
    return weg[-1].child if weg else None


# ---------------------------------------------------------------------------
# Dateien schreiben
# ---------------------------------------------------------------------------

def schreib(pfad, inhalt):
    os.makedirs(os.path.dirname(pfad), exist_ok=True)
    with open(pfad, "w", encoding="utf-8", newline="\n") as fh:
        fh.write(inhalt)


def paket_xml(name, beschreibung, abhaengigkeiten, lizenzen):
    """lizenzen: Liste von (Bezeichner, Datei oder None).

    package.xml Format 3 erlaubt mehrere <license>-Eintraege und ein
    Attribut file, das auf den Lizenztext im Paket zeigt (REP 149).
    """
    deps = "\n".join(f"  <exec_depend>{d}</exec_depend>" for d in abhaengigkeiten)
    liz = "\n".join(
        f'  <license file="{datei}">{kennung}</license>' if datei
        else f"  <license>{kennung}</license>"
        for kennung, datei in lizenzen)
    return f"""<?xml version="1.0"?>
<package format="3">
  <name>{name}</name>
  <version>0.1.0</version>
  <description>{beschreibung}</description>
  <maintainer email="florian.reuter@h-ka.de">Florian Reuter</maintainer>
{liz}

  <buildtool_depend>ament_cmake</buildtool_depend>
{deps}

  <export>
    <build_type>ament_cmake</build_type>
  </export>
</package>
"""


def cmake(name, ordner):
    verzeichnisse = " ".join(ordner)
    return f"""cmake_minimum_required(VERSION 3.8)
project({name})

find_package(ament_cmake REQUIRED)

install(DIRECTORY {verzeichnisse} DESTINATION share/${{PROJECT_NAME}})

ament_package()
"""


# ---------------------------------------------------------------------------
# Lizenz der Quelle
# ---------------------------------------------------------------------------
#
# WARUM DAS NOETIG IST
# --------------------
# Das Beschreibungspaket ist eine Kopie fremder Dateien: URDF und Netze aus
# dem Datensatz, die ihrerseits von Herstellern, ROS-Industrial oder MathWorks
# stammen. Die MIT-Lizenz des Datensatzes deckt nur, woran Daniella Tola
# Rechte hat. Frueher stand hier pauschal MIT; das war falsch. Jetzt wird die
# Lizenz gelesen, die neben der Quelle liegt, und mitkopiert. Was sich nicht
# bestimmen laesst, heisst NOASSERTION -- der SPDX-Begriff fuer "keine
# Aussage" -- und die NOTICE.md sagt es ausdruecklich.

def erkenne_lizenz(text):
    """SPDX-Bezeichner aus einem Lizenztext, sonst None."""
    t = " ".join(text.split()).lower()
    if "apache license" in t and "version 2.0" in t:
        return "Apache-2.0"
    if "permission is hereby granted, free of charge" in t:
        return "MIT"
    if "redistribution and use in source and binary forms" in t:
        return "BSD-3-Clause" if "neither the name" in t else "BSD-2-Clause"
    return None


def finde_lizenzdateien(quelle):
    """Lizenzdateien im Quellordner, sonst im naechsten Elternordner mit
    welchen, hoechstens bis zum Datensatzordner. Liefert [(pfad, spdx)]."""
    ordner = os.path.abspath(quelle)
    grenze = os.path.normcase(os.path.abspath(DATENSATZ))
    while True:
        funde = []
        for fn in sorted(os.listdir(ordner)):
            low = fn.lower()
            if low.endswith(".meta"):
                continue
            if low.endswith(".rights") or low.startswith(("license", "licence", "copying")):
                pfad = os.path.join(ordner, fn)
                if os.path.isfile(pfad):
                    with open(pfad, encoding="utf-8", errors="replace") as fh:
                        funde.append((pfad, erkenne_lizenz(fh.read())))
        if funde or os.path.normcase(ordner) == grenze:
            return funde
        oben = os.path.dirname(ordner)
        if oben == ordner:
            return funde
        ordner = oben


def quellverweise(quelle, urdf_pfad):
    """source-link aus meta-information.json fuer genau diese URDF-Datei."""
    pfad = os.path.join(quelle, "meta-information.json")
    if not os.path.isfile(pfad):
        return []
    try:
        with open(pfad, encoding="utf-8") as fh:
            meta = json.load(fh)
    except (OSError, ValueError):
        return []
    datei = os.path.basename(urdf_pfad)
    links = []
    for r in meta.get("robots", []):
        if any(os.path.basename(u) == datei for u in r.get("urdf", [])):
            link = r.get("source-link")
            if link and link not in links:
                links.append(link)
    return links


def datensatz_stand():
    """(Commit, woher die Angabe stammt)."""
    repo = os.path.dirname(DATENSATZ)
    if os.path.isdir(os.path.join(repo, ".git")):
        try:
            aus = subprocess.run(["git", "-C", repo, "rev-parse", "HEAD"],
                                 capture_output=True, text=True, timeout=10)
            if aus.returncode == 0 and aus.stdout.strip():
                return aus.stdout.strip(), "read from the local clone"
        except (OSError, subprocess.SubprocessError):
            pass
    return DATENSATZ_COMMIT, "pinned in docs/Roboter-holen.md; the local copy has no git metadata"


def lizenz_uebernehmen(quelle, urdf_pfad, ziel, praefix):
    """Kopiert die Lizenztexte der Quelle nach ziel und liefert
    (lizenzen fuer package.xml, Zeilen fuer NOTICE.md)."""
    funde = finde_lizenzdateien(quelle)
    lizenzen, zeilen = [], []
    for i, (pfad, spdx) in enumerate(funde):
        name = f"{praefix}{'' if len(funde) == 1 else '-' + str(i + 1)}"
        shutil.copyfile(pfad, os.path.join(ziel, name))
        lizenzen.append((spdx or "NOASSERTION", name))
        zeilen.append(f"- `{name}`: copied from "
                      f"`{os.path.relpath(pfad, os.path.dirname(DATENSATZ))}`, "
                      f"recognised as **{spdx or 'not recognised'}**")
    if not lizenzen:
        lizenzen.append(("NOASSERTION", None))
        zeilen.append("- No licence file was found next to the source or in its parent "
                      "folders. The licence of these files is **not known**.")
    return lizenzen, zeilen


def notice(titel, urdf_pfad, quelle, zeilen, eigenes=None):
    commit, woher = datensatz_stand()
    links = quellverweise(quelle, urdf_pfad)
    teile = [f"# {titel}", "",
             "Generated by `tools/roboter-nach-ros.py` (SMART-XR). This folder is local "
             "output: it is gitignored and not part of a SMART-XR release.", ""]
    if eigenes:
        teile += [eigenes, ""]
    teile += ["## Source of the robot model", "",
              f"- Dataset: {DATENSATZ_URL}",
              f"- Dataset commit: `{commit}` ({woher})",
              f"- File in the dataset: `{os.path.relpath(urdf_pfad, os.path.dirname(DATENSATZ))}`"]
    teile += [f"- Original source named by the dataset: {l}" for l in links] or \
             ["- Original source: not named in the dataset metadata"]
    teile += ["", "## Licence of the robot model files", ""] + zeilen + [
        "",
        "**Redistribution rights are not established.** The licence above is the one "
        "found next to the files in the dataset. SMART-XR has not verified that it "
        "covers every file, in particular the meshes, which are usually derived from "
        "manufacturer CAD data. The dataset's own MIT licence only covers what its "
        "author holds rights to. Check the original source before passing these "
        "files on.", ""]
    return "\n".join(teile)


def kopiere_beschreibung(urdf_pfad, support_name):
    """Legt das Originalpaket an: URDF und Meshes, unveraendert.

    Der Paketname bleibt der des Datensatzes. Dadurch stimmen die
    package://-Verweise in der URDF-Datei weiterhin, und es muss nichts
    umgeschrieben werden -- die haeufigste Fehlerquelle beim Umziehen von
    Robotermodellen.
    """
    quelle = os.path.dirname(os.path.dirname(urdf_pfad))   # .../<support>/
    ziel = os.path.join(ZIEL, support_name)

    for unterordner in ("urdf", "meshes"):
        von = os.path.join(quelle, unterordner)
        if not os.path.isdir(von):
            continue
        nach = os.path.join(ziel, unterordner)
        if os.path.isdir(nach):
            shutil.rmtree(nach)
        # .meta und Materialien sind Spuren des Unity-Imports im
        # Datensatzordner und haben in einem ROS-Paket nichts zu suchen.
        shutil.copytree(von, nach,
                        ignore=shutil.ignore_patterns("*.meta", "*.mat", "Materials"))

    vorhanden = [o for o in ("urdf", "meshes") if os.path.isdir(os.path.join(ziel, o))]
    lizenzen, zeilen = lizenz_uebernehmen(quelle, urdf_pfad, ziel, "LICENSE")
    schreib(os.path.join(ziel, "NOTICE.md"),
            notice(f"{support_name}: third-party robot model", urdf_pfad, quelle, zeilen))
    schreib(os.path.join(ziel, "package.xml"),
            paket_xml(support_name,
                      f"Robotermodell {support_name}, unveraendert uebernommen aus dem "
                      "URDF-Datensatz (Daniella Tola). Herkunft und Lizenz: NOTICE.md.",
                      [], lizenzen))
    schreib(os.path.join(ziel, "CMakeLists.txt"), cmake(support_name, vorhanden))
    return ziel, vorhanden, lizenzen, zeilen


def ros2_control_block(gelenke):
    zeilen = []
    for g in gelenke:
        zeilen.append(f"""    <joint name="{g.name}">
      <command_interface name="position">
        <param name="min">{g.lower}</param>
        <param name="max">{g.upper}</param>
      </command_interface>
      <state_interface name="position">
        <param name="initial_value">0.0</param>
      </state_interface>
    </joint>""")
    return """
  <!-- Von tools/roboter-nach-ros.py angefuegt.
       Der Datensatz beschreibt nur die Mechanik; zum Fahren braucht ros2_control
       zusaetzlich Schnittstellen. mock_components simuliert sie, ohne Hardware. -->
  <ros2_control name="GenericSystem" type="system">
    <hardware>
      <plugin>mock_components/GenericSystem</plugin>
      <param name="calculate_dynamics">true</param>
    </hardware>
""" + "\n".join(zeilen) + """
  </ros2_control>
"""


def schreib_urdf_mit_control(urdf_pfad, moveit_name, gelenke):
    with open(urdf_pfad, encoding="utf-8") as fh:
        text = fh.read()
    if "<ros2_control" in text:
        neu = text
    else:
        neu = text.replace("</robot>", ros2_control_block(gelenke) + "</robot>")
        # Kennzeichnung der Aenderung, wie Apache-2.0 Abschnitt 4 sie verlangt.
        neu = neu.replace("<robot", "<!-- Modified by SMART-XR tools/roboter-nach-ros.py: "
                          "ros2_control block added. Origin and licence: NOTICE.md -->\n<robot", 1)
    ziel = os.path.join(ZIEL, moveit_name, "urdf", os.path.basename(urdf_pfad))
    schreib(ziel, neu)
    return ziel


def srdf(robotername, fuss, spitzenglied, arm, greifer):
    def gruppe(name, gelenke):
        if not gelenke:
            return ""
        zeilen = "\n".join(f'    <joint name="{g.name}" />' for g in gelenke)
        return f'  <group name="{name}">\n{zeilen}\n  </group>\n'

    heim = "\n".join(f'    <joint name="{g.name}" value="0" />' for g in arm)

    # Nachbarglieder duerfen sich beruehren, sonst findet der Planer nie
    # einen Weg. Das ist die Mindestmenge; eine vollstaendige
    # Kollisionsmatrix erzeugt der MoveIt Setup Assistant.
    nachbarn = []
    for a, b in zip(arm, arm[1:]):
        nachbarn.append(f'  <disable_collisions link1="{a.parent}" link2="{a.child}" '
                        f'reason="Adjacent" />')
    if arm:
        nachbarn.append(f'  <disable_collisions link1="{arm[-1].parent}" '
                        f'link2="{arm[-1].child}" reason="Adjacent" />')

    # Der Bezugsrahmen muss ausserhalb des Roboters liegen. Heisst das
    # Fussglied selbst schon "world" -- im Datensatz kommt das vor --, zeigte
    # das virtuelle Gelenk sonst auf sich selbst.
    aussen = "map" if fuss == "world" else "world"

    return f"""<?xml version="1.0" encoding="UTF-8"?>
<!-- Von tools/roboter-nach-ros.py erzeugt. Ergaenzt das URDF um das, was
     MoveIt zusaetzlich wissen muss: welche Gelenke zum Arm gehoeren, wie die
     Grundstellung heisst und welche Glieder sich beruehren duerfen. -->
<robot name="{robotername}">
{gruppe("arm", arm)}{gruppe("gripper", greifer)}  <group_state name="home" group="arm">
{heim}
  </group_state>

  <virtual_joint name="virtual_joint" type="fixed" parent_frame="{aussen}" child_link="{fuss}" />

{chr(10).join(nachbarn)}
</robot>
"""


def kinematics_yaml():
    return """# Von tools/roboter-nach-ros.py erzeugt.
#
# KDL, weil es immer vorhanden ist und mit jeder Bauart umgeht. Fuer die 80
# Roboter der Bibliothek, die ortho-parallel mit spaerischem Handgelenk
# gebaut sind, rechnet Unity die Rueckwaertstransformation ohnehin selbst
# geschlossen und uebergibt Gelenkwinkel -- dann plant MoveIt nur noch die
# Bahn, und der Loeser hier wird gar nicht gebraucht.
arm:
  kinematics_solver: kdl_kinematics_plugin/KDLKinematicsPlugin
  kinematics_solver_search_resolution: 0.005
  kinematics_solver_timeout: 0.05
  position_only_ik: false
"""


def joint_limits_yaml(arm):
    zeilen = []
    for g in arm:
        beschl = max(0.5, round(g.velocity * 2.0, 3))
        zeilen.append(f"""  {g.name}:
    has_velocity_limits: true
    max_velocity: {g.velocity}
    has_acceleration_limits: true
    max_acceleration: {beschl}""")
    return ("""# Von tools/roboter-nach-ros.py aus den Grenzen im URDF erzeugt.
# Die Beschleunigung steht nicht im URDF; angesetzt ist das Doppelte der
# Geschwindigkeit, was fuer eine Simulation ruhig faehrt.
default_velocity_scaling_factor: 0.3
default_acceleration_scaling_factor: 0.3

joint_limits:
""" + "\n".join(zeilen) + "\n")


def controllers_yaml(arm, greifer):
    def liste(gelenke, einzug="      "):
        return "\n".join(f'{einzug}- "{g.name}"' for g in gelenke)

    greifer_block = ""
    if greifer:
        greifer_block = f"""
    gripper_controller:
      type: joint_trajectory_controller/JointTrajectoryController

gripper_controller:
  ros__parameters:
    joints:
{liste(greifer, "      ")}
    command_interfaces:
      - position
    state_interfaces:
      - position
"""

    return f"""# Von tools/roboter-nach-ros.py erzeugt.
controller_manager:
  ros__parameters:
    update_rate: 100  # Hz

    arm_controller:
      type: joint_trajectory_controller/JointTrajectoryController

    joint_state_broadcaster:
      type: joint_state_broadcaster/JointStateBroadcaster
{greifer_block}
arm_controller:
  ros__parameters:
    joints:
{liste(arm)}
    command_interfaces:
      - position
    state_interfaces:
      - position
    allow_integration_in_goal_trajectories: true
"""


def moveit_controllers_yaml(arm, greifer):
    """Verbindet MoveIt mit ros2_control.

    Achtung auf die Form: Diese Datei wird in der Startdatei als
    Woerterbuch geladen und dem Knoten als Parameter uebergeben. Dann darf
    **kein** ros__parameters-Mantel darin stehen -- sonst heissen die
    Parameter am Ende moveit_simple_controller_manager.ros__parameters.*,
    und move_group meldet "No controller_names specified". Der Mantel
    gehoert nur in Dateien, die als Pfad uebergeben werden, wie
    ros2_controllers.yaml.
    """
    namen = ["arm_controller"] + (["gripper_controller"] if greifer else [])
    liste = chr(10).join(f"    - {n}" for n in namen)
    bloecke = []
    for name, gelenke in (("arm_controller", arm), ("gripper_controller", greifer)):
        if not gelenke:
            continue
        joints = chr(10).join(f'      - "{g.name}"' for g in gelenke)
        bloecke.append(f"""  {name}:
    type: FollowJointTrajectory
    action_ns: follow_joint_trajectory
    default: true
    joints:
{joints}""")
    return f"""# Von tools/roboter-nach-ros.py erzeugt.
moveit_controller_manager: moveit_simple_controller_manager/MoveItSimpleControllerManager

moveit_simple_controller_manager:
  controller_names:
{liste}

{chr(10).join(bloecke)}
"""


def ompl_yaml(arm):
    """Planerauswahl. Ohne diese Datei plant OMPL mit Vorgaben und meldet,
    dass es keine Konfiguration findet -- es laeuft, sieht aber nach Fehler
    aus."""
    return """# Von tools/roboter-nach-ros.py erzeugt.
planner_configs:
  RRTConnectkConfigDefault:
    type: geometric::RRTConnect
    range: 0.0

arm:
  planner_configs:
    - RRTConnectkConfigDefault
  projection_evaluator: joints(%s)
  longest_valid_segment_fraction: 0.005
""" % ",".join(g.name for g in arm[:2])


# Die Namen der Planungsadapter haben sich zwischen den ROS-Fassungen
# geaendert. Wer die falschen eintraegt, bekommt beim Start von move_group
# eine Reihe von Fehlern -- genau daran ist die erste Fassung dieses
# Werkzeugs gescheitert. Deshalb steht es hier je Fassung ausgeschrieben.
PLANUNG = {
    "humble": """{
        "planning_plugin": "ompl_interface/OMPLPlanner",
        "request_adapters": "default_planner_request_adapters/ResolveConstraintFrames "
                            "default_planner_request_adapters/FixWorkspaceBounds "
                            "default_planner_request_adapters/FixStartStateBounds "
                            "default_planner_request_adapters/FixStartStateCollision "
                            "default_planner_request_adapters/FixStartStatePathConstraints "
                            "default_planner_request_adapters/AddTimeOptimalParameterization",
        "start_state_max_bounds_error": 0.1,
    }""",
    # Ab Jazzy: planning_plugins als Liste, Antwortadapter getrennt, und die
    # pruefenden Adapter heissen Validate... und CheckStartState... statt Fix...
    "jazzy": """{
        "planning_plugins": ["ompl_interface/OMPLPlanner"],
        "request_adapters": "default_planner_request_adapters/ResolveConstraintFrames "
                            "default_planner_request_adapters/ValidateWorkspaceBounds "
                            "default_planner_request_adapters/CheckStartStateBounds "
                            "default_planner_request_adapters/CheckStartStateCollision",
        "response_adapters": "default_planner_response_adapters/AddTimeOptimalParameterization",
        "start_state_max_bounds_error": 0.1,
    }""",
}


def launch_py(moveit_name, urdf_datei, srdf_datei, distro):
    planung = PLANUNG[distro]
    return f'''"""Von tools/roboter-nach-ros.py erzeugt.

Startet alles, was zum Planen und Fahren gebraucht wird: Gelenkzustaende,
ros2_control mit nachgebildeter Hardware, die Controller und move_group.
Eigenstaendig, damit sich ein Roboter einzeln ausprobieren laesst, ohne den
uebrigen Stapel.
"""

import os

from ament_index_python.packages import get_package_share_directory
from launch import LaunchDescription
from launch_ros.actions import Node
import yaml


PAKET = "{moveit_name}"

# Fuer ROS 2 {distro} erzeugt.
PLANUNG = {planung}


def datei(*teile):
    return os.path.join(get_package_share_directory(PAKET), *teile)


def lade_yaml(*teile):
    with open(datei(*teile), encoding="utf-8") as fh:
        return yaml.safe_load(fh)


def lade_text(*teile):
    with open(datei(*teile), encoding="utf-8") as fh:
        return fh.read()


def generate_launch_description():
    beschreibung = {{"robot_description": lade_text("urdf", "{urdf_datei}")}}
    semantik = {{"robot_description_semantic": lade_text("config", "{srdf_datei}")}}
    kinematik = {{"robot_description_kinematics": lade_yaml("config", "kinematics.yaml")}}
    grenzen = {{"robot_description_planning": lade_yaml("config", "joint_limits.yaml")}}

    planung = PLANUNG
    ompl = lade_yaml("config", "ompl_planning.yaml")

    steuerung = lade_yaml("config", "moveit_controllers.yaml")

    return LaunchDescription([
        Node(
            package="robot_state_publisher",
            executable="robot_state_publisher",
            output="screen",
            parameters=[beschreibung],
        ),
        Node(
            package="controller_manager",
            executable="ros2_control_node",
            output="screen",
            parameters=[beschreibung, datei("config", "ros2_controllers.yaml")],
        ),
        Node(
            package="controller_manager",
            executable="spawner",
            arguments=["joint_state_broadcaster", "-c", "/controller_manager"],
        ),
        Node(
            package="controller_manager",
            executable="spawner",
            arguments=["arm_controller", "-c", "/controller_manager"],
        ),
        Node(
            package="moveit_ros_move_group",
            executable="move_group",
            output="screen",
            parameters=[beschreibung, semantik, kinematik, grenzen, planung, ompl, steuerung,
                        {{"publish_robot_description_semantic": True}}],
        ),
    ])
'''


# ---------------------------------------------------------------------------

def main():
    p = argparse.ArgumentParser()
    p.add_argument("name", nargs="?", help="Name des Roboters, wie die URDF-Datei heisst")
    p.add_argument("--liste", action="store_true", help="alle verfuegbaren Namen zeigen")
    p.add_argument("--distro", default="humble", choices=sorted(PLANUNG),
                   help="ROS-Fassung, fuer die die Startdatei geschrieben wird")
    p.add_argument("--max-gelenke", type=int, default=8,
                   help="mehr Gelenke in der Kette gelten als ungeeignet")
    p.add_argument("--ziel", default=None,
                   help="anderer Ausgabeordner (Vorgabe: SMART-XR-Docker/v4/ws/src/generated)")
    args = p.parse_args()
    if args.ziel:
        global ZIEL
        ZIEL = os.path.abspath(args.ziel)

    if not os.path.isdir(DATENSATZ):
        print(f"Der Datensatz fehlt: {DATENSATZ}\n"
              "Einmal setup.ps1 laufen lassen (oder ohne -SkipRobots).")
        return 1

    if args.liste:
        namen = alle_namen()
        print(f"{len(namen)} Roboter im Datensatz:\n")
        for i in range(0, len(namen), 4):
            print("   " + "".join(n.ljust(28) for n in namen[i:i + 4]))
        return 0

    if not args.name:
        p.print_help()
        return 1

    treffer = finde_urdf(args.name)
    if not treffer:
        print(f"'{args.name}' nicht im Datensatz. Mit --liste nachsehen.")
        return 1
    if len(treffer) > 1:
        print(f"'{args.name}' kommt mehrfach vor:")
        for t in treffer:
            print("   " + os.path.relpath(t, DATENSATZ))
        print("Bitte eindeutig machen (die Datei von Hand uebergeben).")
        return 1

    urdf_pfad = treffer[0]
    support = os.path.basename(os.path.dirname(os.path.dirname(urdf_pfad)))
    wurzel, links, gelenke = lies_urdf(urdf_pfad)
    robotername = wurzel.get("name") or args.name

    fuss, weg, fehler = kette(links, gelenke)
    if fehler:
        print(f"{args.name}: {fehler}")
        return 1

    arm = [g for g in weg if g.beweglich]
    greifer = [g for g in gelenke if g.beweglich and g not in arm]
    tip = spitze(weg)

    print(f"=== {args.name}")
    print(f"    Quelle:      {os.path.relpath(urdf_pfad, ROOT)}")
    print(f"    Robotername: {robotername}")
    print(f"    Fuss:        {fuss}")
    print(f"    Spitze:      {tip}")
    print(f"    Arm:         {len(arm)} Gelenke — {', '.join(g.name for g in arm)}")
    if greifer:
        print(f"    Weitere:     {len(greifer)} — {', '.join(g.name for g in greifer)}")

    if len(arm) > args.max_gelenke:
        print(f"\n    {len(arm)} Gelenke in einer Kette: Das ist kein einzelner Arm "
              "(Fahrgestell, Doppelarm?). Abgebrochen.")
        return 1

    moveit_name = f"{args.name.lower()}_moveit"

    beschr_pfad, ordner, fremd_lizenzen, fremd_zeilen = kopiere_beschreibung(urdf_pfad, support)
    print(f"\n    Beschreibungspaket: {os.path.relpath(beschr_pfad, ROOT)} "
          f"({', '.join(ordner)})")

    urdf_datei = os.path.basename(urdf_pfad)
    srdf_datei = f"{args.name.lower()}.srdf"
    schreib_urdf_mit_control(urdf_pfad, moveit_name, arm + greifer)
    schreib(os.path.join(ZIEL, moveit_name, "config", srdf_datei),
            srdf(robotername, fuss, tip, arm, greifer))
    schreib(os.path.join(ZIEL, moveit_name, "config", "kinematics.yaml"), kinematics_yaml())
    schreib(os.path.join(ZIEL, moveit_name, "config", "joint_limits.yaml"),
            joint_limits_yaml(arm))
    schreib(os.path.join(ZIEL, moveit_name, "config", "ros2_controllers.yaml"),
            controllers_yaml(arm, greifer))
    schreib(os.path.join(ZIEL, moveit_name, "config", "moveit_controllers.yaml"),
            moveit_controllers_yaml(arm, greifer))
    schreib(os.path.join(ZIEL, moveit_name, "config", "ompl_planning.yaml"), ompl_yaml(arm))
    schreib(os.path.join(ZIEL, moveit_name, "launch", f"{moveit_name}.launch.py"),
            launch_py(moveit_name, urdf_datei, srdf_datei, args.distro))
    # Konfiguration und Startdatei sind eigene Arbeit: Apache-2.0 wie das
    # Repository. Die URDF-Datei darin ist aber eine Bearbeitung der fremden
    # (ros2_control-Block ergaenzt) und behaelt deren Lizenz.
    moveit_pfad = os.path.join(ZIEL, moveit_name)
    shutil.copyfile(os.path.join(ROOT, "LICENSE"), os.path.join(moveit_pfad, "LICENSE"))
    urdf_lizenzen, urdf_zeilen = lizenz_uebernehmen(
        os.path.dirname(os.path.dirname(urdf_pfad)), urdf_pfad, moveit_pfad, "LICENSE-urdf")
    schreib(os.path.join(moveit_pfad, "NOTICE.md"),
            notice(f"{moveit_name}: MoveIt configuration", urdf_pfad,
                   os.path.dirname(os.path.dirname(urdf_pfad)), urdf_zeilen,
                   eigenes="`config/` and `launch/` were written by the generator and are "
                           "SMART-XR work under Apache-2.0 (`LICENSE`). `urdf/` holds a copy "
                           "of the robot's URDF with a ros2_control block added; that file is "
                           "a modified third-party file and keeps the licence below "
                           "(Apache-2.0 section 4: modified files must say so)."))
    schreib(os.path.join(ZIEL, moveit_name, "package.xml"),
            paket_xml(moveit_name, f"MoveIt-Konfiguration fuer {robotername}, erzeugt aus dem "
                                    "URDF-Datensatz. Herkunft und Lizenzen: NOTICE.md.",
                      ["moveit_ros_move_group", "moveit_planners_ompl", "moveit_simple_controller_manager",
                       "robot_state_publisher", "controller_manager", "joint_trajectory_controller",
                       "joint_state_broadcaster", support],
                      [("Apache-2.0", "LICENSE")] + urdf_lizenzen))
    schreib(os.path.join(ZIEL, moveit_name, "CMakeLists.txt"),
            cmake(moveit_name, ["config", "launch", "urdf"]))

    print(f"    MoveIt-Paket:       {os.path.relpath(os.path.join(ZIEL, moveit_name), ROOT)}")
    print(f"""
    Im Container:
        cd /ws && colcon build --packages-select {support} {moveit_name}
        source install/setup.bash
        ros2 launch {moveit_name} {moveit_name}.launch.py

    Fuer den Verhaltensbaum-Server die Gelenknamen eintragen:
        arm_joints: [{', '.join(repr(g.name) for g in arm)}]""")
    return 0


if __name__ == "__main__":
    sys.exit(main())
