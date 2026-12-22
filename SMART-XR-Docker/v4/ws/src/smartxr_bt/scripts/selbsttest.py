#!/usr/bin/env python3
"""Selbsttest des Verhaltensbaum-Servers, ohne Unity und ohne Roboter.

WOZU
----
Wenn in der Szene nichts passiert, ist die Frage immer dieselbe: Liegt es an
Unity, an der Verbindung oder am Server? Dieser Test beantwortet den letzten
Teil. Er schickt einen kleinen Baum, startet ihn und liest den Zustand mit.
Laeuft er durch, ist die ROS-Seite in Ordnung, und man kann in Unity
weitersuchen.

AUFRUF (im Container, bei laufendem Stapel)
-------------------------------------------
    ros2 run smartxr_bt selbsttest.py

Der Baum braucht weder MoveIt noch einen Roboter: Er setzt ein Signal,
wartet darauf und haelt kurz an. Damit sind Laden, Takten, Signalweg und
Zustandsmeldung geprueft -- alles, was nicht am Roboter haengt.

NEBENBEI GEPRUEFT: DER SIGNALWEG BRAUCHT EINEN TAKT
---------------------------------------------------
Ein Signal geht ueber ein Topic. Wer "Signal setzen" und "Signal pruefen"
unmittelbar hintereinander in eine Reihenfolge haengt, bekommt beim ersten
Durchlauf einen Fehlschlag: Die Meldung ist noch nicht zurueck. Deshalb
steht hier "Auf Signal warten" und nicht "Signal pruefen" -- und deshalb
gehoert das in jede Anleitung.
"""

import sys
import time

import rclpy
from rclpy.node import Node
from std_msgs.msg import String


BAUM = """<root BTCPP_format="4" main_tree_to_execute="MainTree">
  <BehaviorTree ID="MainTree">
    <Sequence name="Selbsttest">
      <SetSignal name="Signal setzen" signal="selbsttest" value="true"/>
      <WaitForSignal name="Auf Signal warten" signal="selbsttest" timeout="5.0"/>
      <Wait name="Kurz warten" seconds="0.2"/>
    </Sequence>
  </BehaviorTree>
</root>
"""


class Selbsttest(Node):
    def __init__(self):
        super().__init__("smartxr_bt_selbsttest")
        self.tree_pub = self.create_publisher(String, "/smartxr/bt_tree", 10)
        self.cmd_pub = self.create_publisher(String, "/smartxr/bt_command", 10)
        self.create_subscription(String, "/smartxr/bt_status", self.zustand, 10)
        self.meldungen = []
        self.fertig = False

    def zustand(self, msg):
        self.meldungen.append(msg.data)
        if '"state":"success"' in msg.data:
            self.get_logger().info("Ablauf erfolgreich beendet.")
            self.fertig = True
        elif '"state":"failure"' in msg.data or '"state":"error"' in msg.data:
            self.get_logger().error("Ablauf gescheitert: " + msg.data)
            self.fertig = True


def main():
    rclpy.init()
    knoten = Selbsttest()

    # Erst dem Server Zeit geben, die Topics zu finden.
    ende = time.time() + 5.0
    while time.time() < ende and knoten.count_publishers("/smartxr/bt_status") == 0:
        rclpy.spin_once(knoten, timeout_sec=0.1)
    if knoten.count_publishers("/smartxr/bt_status") == 0:
        knoten.get_logger().error(
            "Kein Verhaltensbaum-Server zu sehen. Laeuft der Stapel, "
            "und ist smartxr_bt gebaut?")
        rclpy.shutdown()
        return 1

    knoten.get_logger().info("Server gefunden, schicke den Baum.")
    knoten.tree_pub.publish(String(data=BAUM))

    ende = time.time() + 1.0
    while time.time() < ende:
        rclpy.spin_once(knoten, timeout_sec=0.1)

    knoten.get_logger().info("Starte den Ablauf.")
    knoten.cmd_pub.publish(String(data="start"))

    ende = time.time() + 15.0
    while time.time() < ende and not knoten.fertig:
        rclpy.spin_once(knoten, timeout_sec=0.1)

    erfolg = knoten.fertig and any('"state":"success"' in m for m in knoten.meldungen)
    knoten.get_logger().info(f"{len(knoten.meldungen)} Zustandsmeldungen empfangen.")
    if not erfolg:
        knoten.get_logger().error("Selbsttest nicht bestanden.")
        if knoten.meldungen:
            knoten.get_logger().error("Letzte Meldung: " + knoten.meldungen[-1])

    rclpy.shutdown()
    return 0 if erfolg else 1


if __name__ == "__main__":
    sys.exit(main())
