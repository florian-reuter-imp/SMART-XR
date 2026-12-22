// Verhaltensbaum-Server fuer SMART-XR.
//
// WOZU
// ----
// Bisher hat Unity einzelne Befehle geschickt: fahre dorthin, fuehre die
// geplante Bahn aus. Ein Ablauf -- "warte auf das Teil, greife, lege ab,
// wiederhole" -- musste in Unity nachgebaut werden. Das ist genau die
// Nachahmung, die wir nicht wollen.
//
// Hier laeuft stattdessen ein echter Verhaltensbaum in BehaviorTree.CPP,
// also derselben Bibliothek, mit der auch in der Industrie Roboterablaeufe
// beschrieben werden. Unity schickt den Baum als XML, startet ihn und
// bekommt den Zustand jedes Knotens zurueck.
//
// WARUM XML UND NICHT GROOT2
// --------------------------
// Groot2 ist der grafische Editor dazu, aber kommerziell. Das Austauschformat
// ist das XML von BehaviorTree.CPP, und das ist offen. Deshalb ist Groot2 hier
// nur Zuschauer: Wenn es installiert ist, kann es sich auf den Monitor-Port
// legen und den laufenden Baum live mitlesen. Gebaut werden die Ablaeufe in
// der Unity-Oberflaeche, und dieselben Dateien kann Groot2 oeffnen. Keine
// Abhaengigkeit, aber Anschluss.
//
// SCHNITTSTELLE
// -------------
//   /smartxr/bt_tree      (String)  XML des Baums, ersetzt den laufenden
//   /smartxr/bt_command   (String)  Befehle, siehe unten
//   /smartxr/bt_status    (String)  JSON: Zustand je Knoten, fuer Unity
//   /smartxr/motion_done  (Bool)    Quittung von Planer oder Bahnausfuehrer
//   /smartxr/signal/<name> (Bool)   Sensoren und Stellsignale, frei benannt
//   /smartxr/execute_trajectory (JointTrajectory)  an den Bahnausfuehrer
//   /smartxr/cancel_motion (Bool)   angehaltener Bewegungsknoten: Abbruch
//
// Befehle auf /smartxr/bt_command:
//   start            laufen lassen (setzt nach Pause fort)
//   stop             anhalten und den Baum zuruecksetzen (haltTree)
//   pause            Takt anhalten, Baum bleibt, wo er ist; eine laufende
//                    Bewegung faehrt zu Ende
//   tick             genau ein Tick, danach pausiert
//   tick_rate <hz>   Takt im Laufen aendern
//   reset            anhalten, Zustaende leeren
//   set_time <s>     nur mit Parameter test_clock:=true: Uhr fuer Wait,
//                    WaitForSignal und Bewegungszeitgrenze stellen
//
// Die Bewegungsknoten benutzen bewusst die Topics, die der bestehende
// Stapel schon fahren kann (/unity_joint_goal, /unity_waypoints,
// /unity_start_planning). Der Planer veroeffentlicht die Bahn auf
// /unity_planned_trajectory; wartet gerade ein Bewegungsknoten, reicht der
// Server genau diese eine Bahn an /smartxr/execute_trajectory weiter, und
// der Ausfuehrer faehrt sie sofort. Der Ablauf von Hand aus Unity (Bahn
// zeigen, dann /unity_execute_trajectory) bleibt davon unberuehrt.

#include <atomic>
#include <chrono>
#include <map>
#include <memory>
#include <mutex>
#include <set>
#include <sstream>
#include <string>
#include <vector>

#include "behaviortree_cpp/bt_factory.h"
#include "behaviortree_cpp/loggers/abstract_logger.h"
#include "behaviortree_cpp/loggers/groot2_publisher.h"

#include "geometry_msgs/msg/pose_array.hpp"
#include "rclcpp/rclcpp.hpp"
#include "sensor_msgs/msg/joint_state.hpp"
#include "std_msgs/msg/bool.hpp"
#include "std_msgs/msg/string.hpp"
#include "trajectory_msgs/msg/joint_trajectory.hpp"

namespace smartxr_bt
{

using namespace std::chrono_literals;

// ---------------------------------------------------------------------------
// Gemeinsamer Zusammenhang, den alle Knoten brauchen.
// ---------------------------------------------------------------------------
struct Context
{
  /// Roher Zeiger und keine SharedPtr: Der Zusammenhang gehoert dem Knoten
  /// und lebt nie laenger als er. Eine SharedPtr darauf waere im
  /// Konstruktor ohnehin nicht zu haben (shared_from_this gibt es dort noch
  /// nicht), und genau daran ist die erste Fassung gescheitert -- der Zeiger
  /// blieb leer, und der erste Baustein, der node->now() aufrief, liess den
  /// Server abstuerzen.
  rclcpp::Node * node = nullptr;

  rclcpp::Publisher<sensor_msgs::msg::JointState>::SharedPtr joint_goal;
  rclcpp::Publisher<geometry_msgs::msg::PoseArray>::SharedPtr waypoints;
  rclcpp::Publisher<std_msgs::msg::Bool>::SharedPtr start_planning;
  rclcpp::Publisher<std_msgs::msg::Bool>::SharedPtr cancel_motion;

  std::vector<std::string> arm_joints;
  double motion_timeout = 30.0;

  // Quittung des Bahnausfuehrers. Wird vor jeder Bewegung zurueckgesetzt.
  // Zwei Werte, weil "fertig" und "geglueckt" nicht dasselbe sind: Ein
  // abgelehnter Auftrag soll den Ablauf sofort scheitern lassen und nicht
  // erst in die Zeitueberschreitung laufen.
  std::atomic<bool> motion_done{false};
  std::atomic<bool> motion_ok{false};

  // Ein Bewegungsknoten hat einen Auftrag geschickt und wartet auf die
  // geplante Bahn. Genau die naechste Bahn des Planers wird dann zur
  // Ausfuehrung weitergereicht, danach ist die Marke wieder unten.
  std::atomic<bool> awaiting_plan{false};

  // Wie oft eine laufende Bewegung angehalten wurde. Geht im Status mit,
  // damit ein Pruefstand das Anhalten sehen kann.
  std::atomic<uint64_t> motion_halts{0};

  // Uhr. Normal die der Node; mit test_clock stellt der Befehl set_time
  // sie, damit Wartezeiten im Pruefstand nicht von der Wanduhr abhaengen.
  bool test_clock = false;
  std::atomic<double> fake_seconds{0.0};

  rclcpp::Time now() const
  {
    if (test_clock) {
      return rclcpp::Time(
        static_cast<int64_t>(fake_seconds.load() * 1e9),
        node->get_clock()->get_clock_type());
    }
    return node->now();
  }

  // Zuletzt empfangener Wert je Signaltopic, plus die Abonnements dazu.
  std::mutex signal_mutex;
  std::map<std::string, bool> signals;
  std::map<std::string, rclcpp::Subscription<std_msgs::msg::Bool>::SharedPtr> signal_subs;

  /// Legt das Abonnement an, falls es fehlt. Der Server ruft das beim Laden
  /// des Baums fuer jedes darin genannte Signal auf, nicht erst beim ersten
  /// Lesen: Sonst galt ein Signal im ersten Tick immer als false, auch wenn
  /// der Sensor laengst true meldete.
  ///
  /// QoS: zuverlaessig, aber fluechtig (volatile). Eine nachtraeglich
  /// zustellende Einstellung (transient_local) waere schoener, ist aber mit
  /// fluechtigen Verlegern nicht vertraeglich -- und die Unity-Bruecke
  /// (ros_tcp_endpoint 0.7.0) verlegt immer fluechtig. Mit transient_local
  /// kaeme von Unity gar nichts mehr an.
  void subscribe(const std::string & name)
  {
    if (name.empty() || name.front() == '{') {return;}  // Blackboard-Verweis
    const std::string topic = "/smartxr/signal/" + name;
    std::lock_guard<std::mutex> lock(signal_mutex);
    if (signal_subs.find(topic) != signal_subs.end()) {return;}
    signal_subs[topic] = node->create_subscription<std_msgs::msg::Bool>(
      topic, rclcpp::QoS(10).reliable(),
      [this, topic](const std_msgs::msg::Bool::SharedPtr msg) {
        std::lock_guard<std::mutex> inner(signal_mutex);
        signals[topic] = msg->data;
      });
    RCLCPP_INFO(node->get_logger(), "Hoere auf Signal %s", topic.c_str());
  }

  /// Letzter Wert. Ein noch nie gesehenes Signal gilt als false -- nicht
  /// als Fehler, denn der Sensor hat vielleicht noch nichts gesendet.
  bool signal(const std::string & name)
  {
    subscribe(name);
    const std::string topic = "/smartxr/signal/" + name;
    std::lock_guard<std::mutex> lock(signal_mutex);
    auto it = signals.find(topic);
    return it != signals.end() && it->second;
  }

  /// Veroeffentlicht Stellsignale. Die Verleger liegen als Mitglied und
  /// nicht als funktionslokales static: Ein static ueberlebte den Knoten
  /// und haette beim Beenden auf eine abgebaute Node zugegriffen.
  ///
  /// transient_local mit Tiefe 1: Wer spaeter abonniert und es auch so
  /// verlangt, bekommt den letzten gesetzten Wert nachgereicht. Fluechtige
  /// Abonnenten (Unity, der Server selbst) sind damit vertraeglich.
  std::map<std::string, rclcpp::Publisher<std_msgs::msg::Bool>::SharedPtr> signal_pubs;

  rclcpp::Publisher<std_msgs::msg::Bool>::SharedPtr signal_publisher(const std::string & name)
  {
    const std::string topic = "/smartxr/signal/" + name;
    auto it = signal_pubs.find(topic);
    if (it == signal_pubs.end()) {
      signal_pubs[topic] = node->create_publisher<std_msgs::msg::Bool>(
        topic, rclcpp::QoS(1).reliable().transient_local());
      it = signal_pubs.find(topic);

      // Ein Signal, das wir selbst setzen, wollen wir auch lesen koennen.
      // Ohne das Abonnement blieben SetSignal und CheckSignal zwei Welten.
      subscribe(name);
    }
    return it->second;
  }
};

using ContextPtr = std::shared_ptr<Context>;

/// Zerlegt "0.1;-0.2;0.3" in Zahlen. Semikolon, weil das XML-Attribute
/// nicht mit Kommas in Konflikt bringt.
static std::vector<double> parseNumbers(const std::string & text)
{
  std::vector<double> werte;
  std::stringstream ss(text);
  std::string teil;
  while (std::getline(ss, teil, ';')) {
    if (teil.empty()) {continue;}
    try {
      werte.push_back(std::stod(teil));
    } catch (const std::exception &) {
      // Unlesbares still ueberspringen; der Knoten meldet die Laenge.
    }
  }
  return werte;
}

// ---------------------------------------------------------------------------
// Basis fuer alles, was eine Bewegung anstoesst und auf die Quittung wartet.
// ---------------------------------------------------------------------------
class MotionNode : public BT::StatefulActionNode
{
public:
  MotionNode(const std::string & name, const BT::NodeConfig & config, ContextPtr ctx)
  : BT::StatefulActionNode(name, config), ctx_(std::move(ctx)) {}

protected:
  /// Sendet den Befehl. false bedeutet: Eingaben unbrauchbar.
  virtual bool sendCommand() = 0;

  BT::NodeStatus onStart() override
  {
    ctx_->motion_done = false;
    ctx_->motion_ok = false;
    // Vor dem Senden: Der Planer kann schneller antworten, als dieser
    // Aufruf zurueckkehrt.
    ctx_->awaiting_plan = true;
    if (!sendCommand()) {
      ctx_->awaiting_plan = false;
      return BT::NodeStatus::FAILURE;
    }
    begonnen_ = ctx_->now();
    return BT::NodeStatus::RUNNING;
  }

  BT::NodeStatus onRunning() override
  {
    if (ctx_->motion_done) {
      ctx_->awaiting_plan = false;
      if (!ctx_->motion_ok) {
        RCLCPP_WARN(ctx_->node->get_logger(), "%s: Bewegung gescheitert", name().c_str());
      }
      return ctx_->motion_ok ? BT::NodeStatus::SUCCESS : BT::NodeStatus::FAILURE;
    }

    const double wartet = (ctx_->now() - begonnen_).seconds();
    if (wartet > ctx_->motion_timeout) {
      ctx_->awaiting_plan = false;
      RCLCPP_WARN(
        ctx_->node->get_logger(),
        "%s: keine Quittung nach %.1f s -- gilt als gescheitert",
        name().c_str(), wartet);
      return BT::NodeStatus::FAILURE;
    }
    return BT::NodeStatus::RUNNING;
  }

  void onHalted() override
  {
    // Anhalten heisst anhalten: Eine Bahn, die erst danach fertig geplant
    // ist, wird nicht mehr weitergereicht, und /smartxr/cancel_motion bricht
    // beim Ausfuehrer den laufenden Auftrag am Regler ab (der Arm bleibt
    // stehen und haelt) und beim Planer eine noch laufende Planung. Beide
    // melden fuer den abgebrochenen Auftrag nichts mehr; eine verspaetete
    // Quittung landete sonst im naechsten Bewegungsknoten.
    ctx_->awaiting_plan = false;
    ctx_->motion_done = false;
    ++ctx_->motion_halts;
    std_msgs::msg::Bool abbruch;
    abbruch.data = true;
    ctx_->cancel_motion->publish(abbruch);
    RCLCPP_INFO(ctx_->node->get_logger(), "%s abgebrochen", name().c_str());
  }

  ContextPtr ctx_;

private:
  rclcpp::Time begonnen_;
};

// --- Gelenkziel ------------------------------------------------------------
class MoveToJoints : public MotionNode
{
public:
  MoveToJoints(const std::string & name, const BT::NodeConfig & config, ContextPtr ctx)
  : MotionNode(name, config, std::move(ctx)) {}

  static BT::PortsList providedPorts()
  {
    return {BT::InputPort<std::string>("joints", "Gelenkwinkel in Radiant, mit Semikolon getrennt")};
  }

protected:
  bool sendCommand() override
  {
    std::string text;
    if (!getInput("joints", text)) {
      RCLCPP_ERROR(ctx_->node->get_logger(), "%s: Eingang joints fehlt", name().c_str());
      return false;
    }
    const auto werte = parseNumbers(text);
    if (werte.size() != ctx_->arm_joints.size()) {
      RCLCPP_ERROR(
        ctx_->node->get_logger(), "%s: %zu Werte, erwartet %zu",
        name().c_str(), werte.size(), ctx_->arm_joints.size());
      return false;
    }

    sensor_msgs::msg::JointState msg;
    msg.header.stamp = ctx_->node->now();
    msg.name = ctx_->arm_joints;
    msg.position = werte;
    ctx_->joint_goal->publish(msg);
    return true;
  }
};

// --- Kartesisches Ziel -----------------------------------------------------
class MoveToPose : public MotionNode
{
public:
  MoveToPose(const std::string & name, const BT::NodeConfig & config, ContextPtr ctx)
  : MotionNode(name, config, std::move(ctx)) {}

  static BT::PortsList providedPorts()
  {
    return {BT::InputPort<std::string>("pose", "x;y;z;qx;qy;qz;qw im Roboterfuss")};
  }

protected:
  bool sendCommand() override
  {
    std::string text;
    if (!getInput("pose", text)) {
      RCLCPP_ERROR(ctx_->node->get_logger(), "%s: Eingang pose fehlt", name().c_str());
      return false;
    }
    const auto w = parseNumbers(text);
    if (w.size() != 7) {
      RCLCPP_ERROR(
        ctx_->node->get_logger(), "%s: %zu Werte, erwartet 7", name().c_str(), w.size());
      return false;
    }

    geometry_msgs::msg::PoseArray msg;
    msg.header.stamp = ctx_->node->now();
    msg.header.frame_id = "base_link";
    geometry_msgs::msg::Pose p;
    p.position.x = w[0]; p.position.y = w[1]; p.position.z = w[2];
    p.orientation.x = w[3]; p.orientation.y = w[4];
    p.orientation.z = w[5]; p.orientation.w = w[6];
    msg.poses.push_back(p);
    ctx_->waypoints->publish(msg);

    std_msgs::msg::Bool los;
    los.data = true;
    ctx_->start_planning->publish(los);
    return true;
  }
};

// --- Warten ----------------------------------------------------------------
class Wait : public BT::StatefulActionNode
{
public:
  Wait(const std::string & name, const BT::NodeConfig & config, ContextPtr ctx)
  : BT::StatefulActionNode(name, config), ctx_(std::move(ctx)) {}

  static BT::PortsList providedPorts()
  {
    return {BT::InputPort<double>("seconds", 1.0, "Wartezeit in Sekunden")};
  }

  BT::NodeStatus onStart() override
  {
    getInput("seconds", sekunden_);
    begonnen_ = ctx_->now();
    return BT::NodeStatus::RUNNING;
  }

  BT::NodeStatus onRunning() override
  {
    return (ctx_->now() - begonnen_).seconds() >= sekunden_
           ? BT::NodeStatus::SUCCESS : BT::NodeStatus::RUNNING;
  }

  void onHalted() override {}

private:
  ContextPtr ctx_;
  double sekunden_ = 1.0;
  rclcpp::Time begonnen_;
};

// --- Signal pruefen --------------------------------------------------------
// Das ist die Stelle, an der Sensoren hereinkommen: egal ob ein
// realvirtual-Sensor in der Unity-Szene, ein Kollisionsbereich oder spaeter
// ein echter Geber -- alle senden einen Bool auf /smartxr/signal/<name>.
class CheckSignal : public BT::ConditionNode
{
public:
  CheckSignal(const std::string & name, const BT::NodeConfig & config, ContextPtr ctx)
  : BT::ConditionNode(name, config), ctx_(std::move(ctx)) {}

  static BT::PortsList providedPorts()
  {
    return {BT::InputPort<std::string>("signal", "Name des Signals, ohne Pfad")};
  }

  BT::NodeStatus tick() override
  {
    std::string signal;
    if (!getInput("signal", signal)) {return BT::NodeStatus::FAILURE;}
    return ctx_->signal(signal) ? BT::NodeStatus::SUCCESS : BT::NodeStatus::FAILURE;
  }

private:
  ContextPtr ctx_;
};

// --- Auf ein Signal warten -------------------------------------------------
class WaitForSignal : public BT::StatefulActionNode
{
public:
  WaitForSignal(const std::string & name, const BT::NodeConfig & config, ContextPtr ctx)
  : BT::StatefulActionNode(name, config), ctx_(std::move(ctx)) {}

  static BT::PortsList providedPorts()
  {
    return {
      BT::InputPort<std::string>("signal", "Name des Signals"),
      BT::InputPort<double>("timeout", 0.0, "Abbruch nach n Sekunden, 0 = nie")
    };
  }

  BT::NodeStatus onStart() override
  {
    getInput("signal", signal_);
    getInput("timeout", timeout_);
    begonnen_ = ctx_->now();
    return BT::NodeStatus::RUNNING;
  }

  BT::NodeStatus onRunning() override
  {
    if (ctx_->signal(signal_)) {return BT::NodeStatus::SUCCESS;}
    if (timeout_ > 0.0 && (ctx_->now() - begonnen_).seconds() > timeout_) {
      return BT::NodeStatus::FAILURE;
    }
    return BT::NodeStatus::RUNNING;
  }

  void onHalted() override {}

private:
  ContextPtr ctx_;
  std::string signal_;
  double timeout_ = 0.0;
  rclcpp::Time begonnen_;
};

// --- Signal setzen ---------------------------------------------------------
class SetSignal : public BT::SyncActionNode
{
public:
  SetSignal(const std::string & name, const BT::NodeConfig & config, ContextPtr ctx)
  : BT::SyncActionNode(name, config), ctx_(std::move(ctx)) {}

  static BT::PortsList providedPorts()
  {
    return {
      BT::InputPort<std::string>("signal", "Name des Signals"),
      BT::InputPort<bool>("value", true, "Wert")
    };
  }

  BT::NodeStatus tick() override
  {
    std::string signal;
    bool wert = true;
    if (!getInput("signal", signal)) {return BT::NodeStatus::FAILURE;}
    getInput("value", wert);

    std_msgs::msg::Bool msg;
    msg.data = wert;
    ctx_->signal_publisher(signal)->publish(msg);
    return BT::NodeStatus::SUCCESS;
  }

private:
  ContextPtr ctx_;
};

// ---------------------------------------------------------------------------
// Beobachter, der jede Zustandsaenderung fuer Unity festhaelt.
// ---------------------------------------------------------------------------
class StatusCollector : public BT::StatusChangeLogger
{
public:
  explicit StatusCollector(BT::TreeNode * root)
  : BT::StatusChangeLogger(root) {}

  void callback(
    BT::Duration, const BT::TreeNode & node,
    BT::NodeStatus, BT::NodeStatus status) override
  {
    std::lock_guard<std::mutex> lock(mutex_);
    auto & e = zustaende_[node.UID()];
    e.name = node.name();
    e.typ = node.registrationName();
    e.status = BT::toStr(status);
    // Das letzte Ende in diesem Tick festhalten. BT.CPP setzt fertige
    // Kinder oft im selben Tick wieder auf IDLE; ohne dieses Feld saehe
    // Unity von einer gescheiterten Bedingung nichts.
    if (status == BT::NodeStatus::SUCCESS || status == BT::NodeStatus::FAILURE) {
      e.ergebnis = BT::toStr(status);
    }
    geaendert_ = true;
  }

  /// Vor jedem Tick: Ergebnisse gelten je Tick.
  void neuerTakt()
  {
    std::lock_guard<std::mutex> lock(mutex_);
    for (auto & [uid, e] : zustaende_) {e.ergebnis.clear();}
  }

  void flush() override {}

  /// JSON mit allen bekannten Knoten. Absichtlich von Hand gebaut: eine
  /// JSON-Bibliothek dafuer in den Stapel zu holen waere unverhaeltnismaessig.
  std::string toJson(
    const std::string & lauf, uint64_t takt, bool pausiert, uint64_t halts)
  {
    std::lock_guard<std::mutex> lock(mutex_);
    geaendert_ = false;
    std::ostringstream os;
    os << "{\"state\":\"" << lauf << "\",\"tick\":" << takt
       << ",\"paused\":" << (pausiert ? "true" : "false")
       << ",\"motion_halts\":" << halts << ",\"nodes\":[";
    bool erst = true;
    for (const auto & [uid, e] : zustaende_) {
      if (!erst) {os << ",";}
      erst = false;
      os << "{\"uid\":" << uid
         << ",\"name\":\"" << escape(e.name)
         << "\",\"type\":\"" << escape(e.typ)
         << "\",\"status\":\"" << e.status
         << "\",\"result\":\"" << e.ergebnis << "\"}";
    }
    os << "]}";
    return os.str();
  }

  bool geaendert()
  {
    std::lock_guard<std::mutex> lock(mutex_);
    return geaendert_;
  }

  void leeren()
  {
    std::lock_guard<std::mutex> lock(mutex_);
    zustaende_.clear();
    geaendert_ = true;
  }

private:
  struct Eintrag
  {
    std::string name;
    std::string typ;
    std::string status;
    std::string ergebnis;   // SUCCESS oder FAILURE in diesem Tick, sonst leer
  };

  static std::string escape(const std::string & s)
  {
    std::string out;
    for (char c : s) {
      if (c == '"' || c == '\\') {out += '\\';}
      out += c;
    }
    return out;
  }

  std::mutex mutex_;
  std::map<uint16_t, Eintrag> zustaende_;
  bool geaendert_ = true;
};

// ---------------------------------------------------------------------------
// Der Server.
// ---------------------------------------------------------------------------
class BtServer : public rclcpp::Node
{
public:
  BtServer()
  : rclcpp::Node("smartxr_bt_server")
  {
    takt_hz_ = declare_parameter<double>("tick_rate", 20.0);
    groot2_port_ = declare_parameter<int>("groot2_port", 1667);
    const auto startdatei = declare_parameter<std::string>("tree_file", "");

    ctx_ = std::make_shared<Context>();
    ctx_->node = this;          // ohne das stuerzt der erste Baustein ab
    ctx_->arm_joints = declare_parameter<std::vector<std::string>>(
      "arm_joints", std::vector<std::string>{"1", "2", "3", "4", "5"});
    ctx_->motion_timeout = declare_parameter<double>("motion_timeout", 30.0);
    ctx_->test_clock = declare_parameter<bool>("test_clock", false);

    status_pub_ = create_publisher<std_msgs::msg::String>("/smartxr/bt_status", 10);
    ctx_->joint_goal = create_publisher<sensor_msgs::msg::JointState>("/unity_joint_goal", 10);
    ctx_->waypoints = create_publisher<geometry_msgs::msg::PoseArray>("/unity_waypoints", 10);
    ctx_->start_planning = create_publisher<std_msgs::msg::Bool>("/unity_start_planning", 10);
    ctx_->cancel_motion = create_publisher<std_msgs::msg::Bool>("/smartxr/cancel_motion", 10);
    execute_pub_ = create_publisher<trajectory_msgs::msg::JointTrajectory>(
      "/smartxr/execute_trajectory", 10);

    tree_sub_ = create_subscription<std_msgs::msg::String>(
      "/smartxr/bt_tree", 10,
      [this](const std_msgs::msg::String::SharedPtr msg) {loadTree(msg->data);});

    command_sub_ = create_subscription<std_msgs::msg::String>(
      "/smartxr/bt_command", 10,
      [this](const std_msgs::msg::String::SharedPtr msg) {command(msg->data);});

    done_sub_ = create_subscription<std_msgs::msg::Bool>(
      "/smartxr/motion_done", 10,
      [this](const std_msgs::msg::Bool::SharedPtr msg) {
        ctx_->motion_ok = msg->data;
        ctx_->motion_done = true;
      });

    // Die geplante Bahn eines Bewegungsknotens zur Ausfuehrung weiterreichen.
    // Nur wenn ein Knoten darauf wartet, und nur diese eine: Eine Bahn, die
    // Unity von Hand plant, bleibt beim Ausfuehrer liegen, bis Unity
    // /unity_execute_trajectory schickt.
    plan_sub_ = create_subscription<trajectory_msgs::msg::JointTrajectory>(
      "/unity_planned_trajectory", 10,
      [this](const trajectory_msgs::msg::JointTrajectory::SharedPtr msg) {
        if (ctx_->awaiting_plan.exchange(false)) {
          execute_pub_->publish(*msg);
          RCLCPP_INFO(
            get_logger(), "Bahn mit %zu Punkten zur Ausfuehrung weitergereicht",
            msg->points.size());
        }
      });

    timerSetzen(takt_hz_);

    // Herzschlag: spaetestens nach einer Sekunde ohne Meldung, unabhaengig
    // vom Takt des Baums (geprueft viermal je Sekunde). So
    // weiss Unity auch waehrend einer langen Bewegung, dass der Server lebt,
    // und muss nicht mit einer grossen Zeitgrenze raten.
    heartbeat_ = create_wall_timer(250ms, [this]() {
        if (std::chrono::steady_clock::now() - zuletzt_gesendet_ >= 1s) {
          publishStatus(zustand_);
        }
      });

    RCLCPP_INFO(
      get_logger(),
      "Verhaltensbaum-Server bereit. Baum auf /smartxr/bt_tree, "
      "Befehle auf /smartxr/bt_command, Zustand auf /smartxr/bt_status.");
    if (ctx_->test_clock) {
      RCLCPP_WARN(get_logger(), "test_clock ist an: Die Uhr stellt nur set_time.");
    }

    if (!startdatei.empty()) {loadFile(startdatei);}
  }

private:
  void registerNodes(BT::BehaviorTreeFactory & factory)
  {
    factory.registerNodeType<MoveToJoints>("MoveToJoints", ctx_);
    factory.registerNodeType<MoveToPose>("MoveToPose", ctx_);
    factory.registerNodeType<Wait>("Wait", ctx_);
    factory.registerNodeType<CheckSignal>("CheckSignal", ctx_);
    factory.registerNodeType<WaitForSignal>("WaitForSignal", ctx_);
    factory.registerNodeType<SetSignal>("SetSignal", ctx_);
  }

  void timerSetzen(double hz)
  {
    if (!(hz > 0.0)) {
      RCLCPP_WARN(get_logger(), "tick_rate %.3f ist ungueltig", hz);
      return;
    }
    takt_hz_ = hz;
    timer_ = create_wall_timer(
      std::chrono::duration<double>(1.0 / hz), [this]() {
        if (tree_ && laeuft_) {einTick();}
      });
  }

  void loadFile(const std::string & pfad)
  {
    try {
      BT::BehaviorTreeFactory factory;
      registerNodes(factory);
      setTree(factory.createTreeFromFile(pfad));
      RCLCPP_INFO(get_logger(), "Baum aus %s geladen", pfad.c_str());
      publishStatus("idle");
    } catch (const std::exception & e) {
      RCLCPP_ERROR(get_logger(), "Baum %s nicht ladbar: %s", pfad.c_str(), e.what());
    }
  }

  void loadTree(const std::string & xml)
  {
    try {
      BT::BehaviorTreeFactory factory;
      registerNodes(factory);
      setTree(factory.createTreeFromText(xml));
      RCLCPP_INFO(get_logger(), "Neuer Baum empfangen, %zu Zeichen", xml.size());
      publishStatus("idle");
    } catch (const std::exception & e) {
      RCLCPP_ERROR(get_logger(), "Baum nicht ladbar: %s", e.what());
      fehler_ = e.what();
      publishStatus("error");
    }
  }

  void setTree(BT::Tree && baum)
  {
    laeuft_ = false;
    fehler_.clear();
    // Reihenfolge beachten: Beobachter und Monitor haengen am Baum und
    // muessen vor ihm verschwinden.
    collector_.reset();
    groot_.reset();
    if (tree_) {tree_->haltTree();}
    tree_ = std::make_unique<BT::Tree>(std::move(baum));
    collector_ = std::make_unique<StatusCollector>(tree_->rootNode());
    try {
      groot_ = std::make_unique<BT::Groot2Publisher>(*tree_, groot2_port_);
      RCLCPP_INFO(get_logger(), "Groot2 kann auf Port %d mitlesen", groot2_port_);
    } catch (const std::exception & e) {
      // Kein Grund zur Aufregung: Der Monitor ist eine Zugabe.
      RCLCPP_WARN(get_logger(), "Groot2-Monitor nicht verfuegbar: %s", e.what());
    }
    takt_ = 0;

    // Alle Signale, die der Baum nennt, gleich jetzt abonnieren. Sonst
    // entsteht das Abonnement erst im ersten Tick, und bis die erste
    // Nachricht da ist, gilt jedes Signal als false.
    std::set<std::string> namen;
    static_cast<const BT::Tree &>(*tree_).applyVisitor([&namen](const BT::TreeNode * n) {
        const auto & ports = n->config().input_ports;
        auto it = ports.find("signal");
        if (it != ports.end()) {namen.insert(it->second);}
      });
    for (const auto & name : namen) {ctx_->subscribe(name);}
  }

  void command(const std::string & zeile)
  {
    std::istringstream ss(zeile);
    std::string befehl;
    ss >> befehl;

    if (befehl == "set_time") {
      double s = 0.0;
      if (!ctx_->test_clock || !(ss >> s)) {
        RCLCPP_WARN(get_logger(), "set_time braucht test_clock:=true und eine Zahl");
        return;
      }
      ctx_->fake_seconds = s;
      return;
    }
    if (befehl == "tick_rate") {
      double hz = 0.0;
      if (!(ss >> hz)) {
        RCLCPP_WARN(get_logger(), "tick_rate braucht eine Zahl in Hertz");
        return;
      }
      timerSetzen(hz);
      RCLCPP_INFO(get_logger(), "Takt jetzt %.2f Hz", takt_hz_);
      return;
    }

    if (!tree_ && befehl != "reset") {
      RCLCPP_WARN(get_logger(), "Befehl '%s' ohne Baum", befehl.c_str());
      return;
    }
    if (befehl == "start") {
      laeuft_ = true;
      RCLCPP_INFO(get_logger(), "Ablauf gestartet");
      publishStatus("running");
    } else if (befehl == "pause") {
      laeuft_ = false;
      RCLCPP_INFO(get_logger(), "Ablauf pausiert");
      publishStatus(zustand_);
    } else if (befehl == "tick") {
      laeuft_ = false;
      einTick();
      // Nach einem Einzelschritt immer melden, auch ohne Aenderung: Wer
      // schrittweise geht, will jeden Schritt sehen.
      publishStatus(zustand_);
    } else if (befehl == "stop") {
      laeuft_ = false;
      if (tree_) {tree_->haltTree();}
      RCLCPP_INFO(get_logger(), "Ablauf gestoppt");
      publishStatus("idle");
    } else if (befehl == "reset") {
      laeuft_ = false;
      if (tree_) {tree_->haltTree();}
      if (collector_) {collector_->leeren();}
      ctx_->motion_halts = 0;
      takt_ = 0;
      publishStatus(tree_ ? "idle" : "no_tree");
    } else {
      RCLCPP_WARN(get_logger(), "Unbekannter Befehl: %s", befehl.c_str());
    }
  }

  /// Ein Tick wie Tree::tickOnce. Meldet bei Ende oder Aenderung.
  void einTick()
  {
    BT::NodeStatus status = BT::NodeStatus::IDLE;
    if (collector_) {collector_->neuerTakt();}
    try {
      status = tree_->tickOnce();
    } catch (const std::exception & e) {
      RCLCPP_ERROR(get_logger(), "Fehler im Ablauf: %s", e.what());
      fehler_ = e.what();
      laeuft_ = false;
      publishStatus("error");
      return;
    }
    ++takt_;

    if (status == BT::NodeStatus::SUCCESS || status == BT::NodeStatus::FAILURE) {
      laeuft_ = false;
      publishStatus(status == BT::NodeStatus::SUCCESS ? "success" : "failure");
      return;
    }
    zustand_ = "running";
    if (laeuft_ && collector_ && collector_->geaendert()) {publishStatus("running");}
  }

  void publishStatus(const std::string & lauf)
  {
    zustand_ = lauf;
    zuletzt_gesendet_ = std::chrono::steady_clock::now();
    std_msgs::msg::String msg;
    const bool pausiert = tree_ && !laeuft_ && lauf == "running";
    msg.data = collector_
      ? collector_->toJson(lauf, takt_, pausiert, ctx_->motion_halts.load())
      : "{\"state\":\"" + lauf + "\",\"tick\":0,\"paused\":false,"
        "\"motion_halts\":0,\"nodes\":[]}";
    status_pub_->publish(msg);
  }

  ContextPtr ctx_;
  std::unique_ptr<BT::Tree> tree_;
  std::unique_ptr<StatusCollector> collector_;
  std::unique_ptr<BT::Groot2Publisher> groot_;

  rclcpp::Publisher<std_msgs::msg::String>::SharedPtr status_pub_;
  rclcpp::Publisher<trajectory_msgs::msg::JointTrajectory>::SharedPtr execute_pub_;
  rclcpp::Subscription<std_msgs::msg::String>::SharedPtr tree_sub_;
  rclcpp::Subscription<std_msgs::msg::String>::SharedPtr command_sub_;
  rclcpp::Subscription<std_msgs::msg::Bool>::SharedPtr done_sub_;
  rclcpp::Subscription<trajectory_msgs::msg::JointTrajectory>::SharedPtr plan_sub_;
  rclcpp::TimerBase::SharedPtr timer_;
  rclcpp::TimerBase::SharedPtr heartbeat_;

  bool laeuft_ = false;
  uint64_t takt_ = 0;
  double takt_hz_ = 20.0;
  int groot2_port_ = 1667;
  std::string fehler_;
  // Was zuletzt gemeldet wurde; der Herzschlag wiederholt es. So bleibt ein
  // "success" stehen, bis jemand neu startet, statt nach einer Sekunde von
  // einem "idle" ueberschrieben zu werden.
  std::string zustand_ = "no_tree";
  std::chrono::steady_clock::time_point zuletzt_gesendet_{};
};

}  // namespace smartxr_bt

int main(int argc, char ** argv)
{
  rclcpp::init(argc, argv);
  rclcpp::spin(std::make_shared<smartxr_bt::BtServer>());
  rclcpp::shutdown();
  return 0;
}
