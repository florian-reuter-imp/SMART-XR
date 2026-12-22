#!/usr/bin/env python3
"""End-to-end checks: behaviour trees move the SO-101 through MoveIt.

RUN (stack running, from SMART-XR-Docker/v4):
    docker compose exec sim bash -lc \
      "source /ws/install/setup.bash && python3 /ws/src/smartxr_bt/test/motion_check.py [MODE]"

MODES
  (none)          Two MoveToJoints in a Sequence. Passes when the tree ends
                  in success, both nodes report SUCCESS and /joint_states
                  reached each goal.
  --unreachable   The first move is a pose 5 m away. The tree must FAIL
                  within seconds (the planner reports the IK failure on
                  /smartxr/motion_done), not after the server's 30 s timeout,
                  and the arm must not move.
  --halt          A long move under a ReactiveSequence guard. Mid-way the
                  guard signal drops, the node is halted, the server sends
                  /smartxr/cancel_motion and the executor cancels the
                  controller goal. Passes when the arm stops within 1 s well
                  short of the goal, the tree fails, and a following move
                  succeeds (no stale motion_done left behind).
"""

import json
import sys
import time

import rclpy
from rclpy.node import Node
from sensor_msgs.msg import JointState
from std_msgs.msg import Bool, String

GOAL_A = [0.4, -0.3, 0.3, 0.2, 0.0]
GOAL_B = [-0.4, 0.2, -0.2, -0.3, 0.5]
# Out-of-range joint goals are no failure test: MoveIt clamps them to the
# limits. A pose 5 m away cannot be solved by IK, so planning must fail.
UNREACHABLE_POSE = "5;5;5;0;0;0;1"
HALT_FROM = [-1.6, 0.0, 0.0, 0.0, 0.0]
HALT_TO = [1.6, 0.0, 0.0, 0.0, 0.0]
JOINTS = ["1", "2", "3", "4", "5"]
TOL = 0.05
GUARD = "motion_check_go"


def j(v):
    return ";".join("%g" % x for x in v)


def wrap(body):
    return ('<root BTCPP_format="4" main_tree_to_execute="MainTree">'
            '<BehaviorTree ID="MainTree">%s</BehaviorTree></root>' % body)


def move(name, goal):
    return '<MoveToJoints name="%s" joints="%s"/>' % (name, j(goal))


class Check(Node):
    def __init__(self):
        super().__init__("smartxr_bt_motion_check")
        self.tree_pub = self.create_publisher(String, "/smartxr/bt_tree", 10)
        self.cmd_pub = self.create_publisher(String, "/smartxr/bt_command", 10)
        self.guard_pub = self.create_publisher(Bool, "/smartxr/signal/" + GUARD, 10)
        self.status = None
        self.results = {}
        self.joints = None
        self.trace = []           # (time, joints)
        self.create_subscription(String, "/smartxr/bt_status", self.on_status, 10)
        self.create_subscription(JointState, "/joint_states", self.on_joints, 10)

    def on_status(self, msg):
        self.status = json.loads(msg.data)
        for n in self.status.get("nodes", []):
            r = n.get("result") or ""
            if n.get("status") in ("SUCCESS", "FAILURE"):
                r = n["status"]
            if r:
                self.results[n["name"]] = r

    def on_joints(self, msg):
        pos = dict(zip(msg.name, msg.position))
        if all(k in pos for k in JOINTS):
            self.joints = [pos[k] for k in JOINTS]
            self.trace.append((time.time(), list(self.joints)))

    def spin_until(self, pred, timeout):
        end = time.time() + timeout
        while time.time() < end:
            rclpy.spin_once(self, timeout_sec=0.02)
            if pred():
                return True
        return False

    def wait(self, seconds):
        self.spin_until(lambda: False, seconds)

    def run_tree(self, xml, timeout=60, before_start=None):
        """Load, start, wait for the end. Returns (state, seconds)."""
        self.cmd_pub.publish(String(data="stop"))
        self.wait(0.5)
        self.tree_pub.publish(String(data=xml))
        self.wait(1.0)
        if before_start:
            before_start()
        self.results.clear()
        t0 = time.time()
        self.cmd_pub.publish(String(data="start"))
        self.spin_until(lambda: self.status.get("state") == "running", 5)
        self.spin_until(
            lambda: self.status.get("state") in ("success", "failure", "error"), timeout)
        return self.status.get("state"), time.time() - t0


def near(a, b):
    return all(abs(x - y) < TOL for x, y in zip(a, b))


def fmt(v):
    return "[" + ", ".join("%.3f" % x for x in v) + "]"


def check_two_moves(c):
    reached = {"A": False, "B": False}

    def watch():
        if c.joints is not None:
            reached["A"] |= near(c.joints, GOAL_A)
            reached["B"] |= near(c.joints, GOAL_B)

    start = list(c.joints)
    xml = wrap('<Sequence name="Two moves">%s%s</Sequence>'
               % (move("Move A", GOAL_A), move("Move B", GOAL_B)))
    c.cmd_pub.publish(String(data="stop"))
    c.wait(0.5)
    c.tree_pub.publish(String(data=xml))
    c.wait(1.0)
    c.results.clear()
    t0 = time.time()
    c.cmd_pub.publish(String(data="start"))
    c.spin_until(lambda: (watch(), c.status.get("state") == "running")[1], 5)
    c.spin_until(lambda: (watch(), c.status.get("state") in ("success", "failure"))[1], 60)
    state, took = c.status.get("state"), time.time() - t0
    print("start joints: %s" % fmt(start))
    print("end joints:   %s" % fmt(c.joints))
    print("tree state: %s after %.1f s; node results: %s" % (state, took, c.results))
    print("goal A reached: %s, goal B reached: %s" % (reached["A"], reached["B"]))
    return (state == "success" and reached["A"] and reached["B"]
            and c.results.get("Move A") == "SUCCESS" and c.results.get("Move B") == "SUCCESS")


def check_unreachable(c):
    start = list(c.joints)
    xml = wrap('<Sequence name="Two moves"><MoveToPose name="Move A" pose="%s"/>%s</Sequence>'
               % (UNREACHABLE_POSE, move("Move B", GOAL_B)))
    state, took = c.run_tree(xml, timeout=40)
    print("start joints: %s" % fmt(start))
    print("end joints:   %s" % fmt(c.joints))
    print("tree state: %s after %.1f s; node results: %s" % (state, took, c.results))
    return state == "failure" and took < 15 and c.results.get("Move A") == "FAILURE" \
        and near(start, c.joints)


def check_halt(c):
    # 1) Bring the arm to one end.
    state, _ = c.run_tree(wrap(move("To start", HALT_FROM)))
    if state != "success" or not near(c.joints, HALT_FROM):
        print("could not reach the start position: %s %s" % (state, fmt(c.joints)))
        return False

    # 2) Long move to the other end under a guard; drop the guard mid-way.
    xml = wrap('<ReactiveSequence name="Guarded"><CheckSignal name="Go?" signal="%s"/>%s'
               '</ReactiveSequence>' % (GUARD, move("Long move", HALT_TO)))

    def guard_on():
        c.guard_pub.publish(Bool(data=True))
        c.wait(0.5)

    c.cmd_pub.publish(String(data="stop"))
    c.wait(0.5)
    c.tree_pub.publish(String(data=xml))
    c.wait(1.0)
    guard_on()
    c.results.clear()
    c.cmd_pub.publish(String(data="start"))
    # Wait until joint 1 has covered a quarter of the way.
    quarter = HALT_FROM[0] + 0.25 * (HALT_TO[0] - HALT_FROM[0])
    if not c.spin_until(lambda: c.joints[0] > quarter, 20):
        print("the long move never started: %s" % fmt(c.joints))
        return False
    halt_at = time.time()
    pos_at_halt = c.joints[0]
    c.guard_pub.publish(Bool(data=False))
    c.spin_until(lambda: c.status.get("state") in ("failure", "success"), 10)
    tree_state = c.status.get("state")
    c.wait(2.0)

    # When did joint 1 last move noticeably?
    moving = [t for (t, p), (_, q) in zip(c.trace, c.trace[1:])
              if t >= halt_at and abs(q[0] - p[0]) > 0.003]
    last_motion = (max(moving) - halt_at) if moving else 0.0
    final = c.joints[0]
    print("halt at joint1=%.3f; arm last moved %.2f s after the halt; holds at %.3f "
          "(goal %.1f); tree %s; results %s"
          % (pos_at_halt, last_motion, final, HALT_TO[0], tree_state, c.results))
    stopped = last_motion < 1.0 and final < HALT_TO[0] - 0.5

    # 3) The next move must work: no stale motion_done, executor free.
    state, took = c.run_tree(wrap(move("Next move", GOAL_A)))
    print("next move: %s after %.1f s, at %s" % (state, took, fmt(c.joints)))
    return (stopped and tree_state == "failure" and c.results.get("Next move") == "SUCCESS"
            and state == "success" and near(c.joints, GOAL_A))


def main():
    rclpy.init()
    c = Check()
    ok = False
    try:
        if not c.spin_until(lambda: c.status is not None and c.joints is not None, 15):
            print("FAIL: no /smartxr/bt_status or /joint_states (is the stack running?)")
            return 1
        if "--unreachable" in sys.argv:
            ok = check_unreachable(c)
        elif "--halt" in sys.argv:
            ok = check_halt(c)
        else:
            ok = check_two_moves(c)
        print("PASS" if ok else "FAIL")
    finally:
        c.cmd_pub.publish(String(data="stop"))
        c.wait(0.3)
        c.destroy_node()
        rclpy.shutdown()
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
