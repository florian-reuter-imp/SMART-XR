#!/usr/bin/env python3
"""Equivalence harness: replays the Unity golden traces against BehaviorTree.CPP.

WHAT IT PROVES
--------------
The Unity module has its own runner (BtLocalRunner.cs) that claims to follow
the rules of BehaviorTree.CPP v4. Its tests replay golden traces from
SMARTXR-Unity/Assets/SmartXR.Module.BehaviorTrees/BehaviorTrees.Tests/
Equivalence/*.json. This script replays the SAME files against the real
library, through smartxr_bt's bt_server, one tick at a time, and compares
every node's status after every tick. If both pass, Unity and ROS agree.

HOW
---
* Starts its own bt_server with test_clock:=true on a private ROS domain, so
  it needs neither MoveIt nor a robot and never touches a running stack.
* Per step: "set_time <t>" (controls Wait and WaitForSignal), publishes the
  step's signals on /smartxr/signal/<name>, injects the motion answer as
  /smartxr/motion_done (success -> true, failure -> false, running ->
  nothing), then sends "tick" and reads the status published after it.
* Compares the tree result, every node's status (absent = IDLE) and whether
  a running motion was halted (motion_halts counter in the status).

RUN (from SMART-XR-Docker/v4, image built):
    docker compose run --rm --no-deps \
      -v "../../SMARTXR-Unity/Assets/SmartXR.Module.BehaviorTrees/BehaviorTrees.Tests/Equivalence:/cases:ro" \
      sim bash -lc "source /ws/install/setup.bash && python3 /ws/src/smartxr_bt/test/equivalence.py /cases"

Exit code 0 when every step of every case matches, 1 otherwise.
"""

import glob
import json
import os
import subprocess
import sys
import time

DOMAIN = os.environ.get("EQUIVALENCE_DOMAIN_ID", "77")
os.environ["ROS_DOMAIN_ID"] = DOMAIN

import rclpy  # noqa: E402  (domain must be set before rclpy initialises)
from rclpy.node import Node  # noqa: E402
from std_msgs.msg import Bool, String  # noqa: E402

# Time for messages on other topics (signals, motion_done) to arrive before
# the tick command. Different topics have no ordering guarantee in DDS.
SETTLE = 0.3


class Harness(Node):
    def __init__(self):
        super().__init__("smartxr_bt_equivalence")
        self.tree_pub = self.create_publisher(String, "/smartxr/bt_tree", 10)
        self.cmd_pub = self.create_publisher(String, "/smartxr/bt_command", 10)
        self.done_pub = self.create_publisher(Bool, "/smartxr/motion_done", 10)
        self.signal_pubs = {}
        self.last = None
        self.count = 0
        self.create_subscription(String, "/smartxr/bt_status", self.on_status, 10)

    def on_status(self, msg):
        try:
            self.last = json.loads(msg.data)
            self.count += 1
        except ValueError:
            pass

    def signal_pub(self, name):
        if name not in self.signal_pubs:
            self.signal_pubs[name] = self.create_publisher(
                Bool, "/smartxr/signal/" + name, 10)
        return self.signal_pubs[name]

    def spin_for(self, seconds):
        end = time.time() + seconds
        while time.time() < end:
            rclpy.spin_once(self, timeout_sec=0.02)

    def wait_for(self, pred, timeout, what):
        end = time.time() + timeout
        while time.time() < end:
            rclpy.spin_once(self, timeout_sec=0.05)
            if pred():
                return True
        raise TimeoutError(what)

    def command(self, text):
        self.cmd_pub.publish(String(data=text))


def node_statuses(status):
    return {n["name"]: n.get("status", "IDLE") for n in status.get("nodes", [])}


def tree_node_names(xml):
    import xml.etree.ElementTree as ET
    root = ET.fromstring(xml)
    names = []
    for el in root.iter():
        if el.tag in ("root", "BehaviorTree", "TreeNodesModel"):
            continue
        if "name" in el.attrib:
            names.append(el.attrib["name"])
    return names


def run_case(h, path):
    with open(path, encoding="utf-8") as f:
        case = json.load(f)
    name = case["name"]
    rows = []

    # Publishers for every signal of the case first, so discovery is done
    # before the tree is loaded and the server subscribes.
    signal_names = set()
    for step in case["steps"]:
        for s in step.get("signals") or []:
            signal_names.add(s["name"])
    for s in signal_names:
        h.signal_pub(s)

    h.command("reset")
    h.spin_for(0.2)
    before = h.count
    h.tree_pub.publish(String(data=case["xml"]))
    h.wait_for(lambda: h.count > before and h.last.get("state") == "idle", 10,
               name + ": tree not loaded")
    # The heartbeat also says "idle"; give the tree message (another topic
    # than the commands, so not ordered with them) time to be processed.
    h.spin_for(1.0)
    # The server subscribes to the tree's signals at load time; wait until
    # those subscriptions are matched with our publishers.
    for s in signal_names:
        pub = h.signal_pub(s)
        h.wait_for(lambda: pub.get_subscription_count() > 0, 10,
                   name + ": server did not subscribe to " + s)

    halts_before = h.last.get("motion_halts", 0)
    names = tree_node_names(case["xml"])

    for i, step in enumerate(case["steps"], start=1):
        h.command("set_time %r" % float(step.get("time", 0.0)))
        for s in step.get("signals") or []:
            h.signal_pub(s["name"]).publish(Bool(data=bool(s["value"])))
        motion = (step.get("motion") or "running").lower()
        if motion in ("success", "failure"):
            h.done_pub.publish(Bool(data=(motion == "success")))
        h.spin_for(SETTLE)

        before = h.count
        h.command("tick")
        h.wait_for(lambda: h.count > before and h.last.get("tick") == i, 10,
                   "%s tick %d: no status" % (name, i))
        st = h.last
        actual_nodes = node_statuses(st)
        halts = st.get("motion_halts", 0)
        halted = halts > halts_before
        halts_before = halts

        result = st.get("state", "?").upper()
        exp_result = step["result"].upper()
        if result != exp_result:
            rows.append((name, i, "(tree result)", exp_result, result))
        if bool(step.get("motion_halted", False)) != halted:
            rows.append((name, i, "(motion halted)",
                         str(bool(step.get("motion_halted", False))), str(halted)))
        expected = {e["name"]: e["status"].upper() for e in step["nodes"]}
        for n in names:
            exp = expected.get(n, "?")
            act = actual_nodes.get(n, "IDLE").upper()
            if exp != act:
                rows.append((name, i, n, exp, act))
    h.command("reset")
    h.spin_for(0.2)
    return len(case["steps"]), rows


def main():
    folder = sys.argv[1] if len(sys.argv) > 1 else "/cases"
    files = sorted(glob.glob(os.path.join(folder, "*.json")))
    if not files:
        print("No cases in " + folder)
        return 2

    server = subprocess.Popen(
        ["ros2", "run", "smartxr_bt", "bt_server", "--ros-args",
         "-p", "test_clock:=true", "-p", "tick_rate:=1.0",
         "-p", "groot2_port:=1677", "-r", "__node:=smartxr_bt_equivalence_server"],
        stdout=subprocess.DEVNULL if "-q" in sys.argv else None,
        stderr=subprocess.STDOUT)

    rclpy.init()
    h = Harness()
    failures = []
    summary = []
    try:
        h.wait_for(lambda: h.last is not None, 30, "bt_server did not report")
        for path in files:
            steps, rows = run_case(h, path)
            failures.extend(rows)
            summary.append((os.path.basename(path), steps, len(rows)))
    finally:
        h.destroy_node()
        rclpy.shutdown()
        server.terminate()
        try:
            server.wait(timeout=10)
        except subprocess.TimeoutExpired:
            server.kill()

    print()
    print("| Case | Ticks | Mismatches |")
    print("|---|---|---|")
    for f, steps, n in summary:
        print("| %s | %d | %d |" % (f, steps, n))
    if failures:
        print()
        print("| Case | Tick | Node | Expected | Actual (BT.CPP) |")
        print("|---|---|---|---|---|")
        for row in failures:
            print("| %s | %d | %s | %s | %s |" % row)
        return 1
    print("\nAll cases match BehaviorTree.CPP.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
