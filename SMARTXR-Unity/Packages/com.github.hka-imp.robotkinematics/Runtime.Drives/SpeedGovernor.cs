using System.Collections.Generic;

namespace SmartXR.Kinematics.Drives
{
    /// <summary>
    /// Ein Gelenk, dessen Antrieb sich von aussen bremsen und anhalten
    /// laesst.
    ///
    /// WOFUER
    /// ------
    /// Fuer Sicherheitszonen: Betritt jemand den Langsambereich, soll der
    /// Roboter langsamer werden; betritt er den Haltebereich, soll er
    /// stehen.
    ///
    /// WARUM NICHT JEDES GELENK DAS KANN -- UND WARUM DAS RICHTIG IST
    /// --------------------------------------------------------------
    /// Diese Schnittstelle ist <b>absichtlich optional</b>. Sie wird nur
    /// dort umgesetzt, wo ein Antrieb <b>eigenstaendig faehrt</b>, also wo
    /// er ein Ziel bekommt und sich danach selbst mit seiner eigenen
    /// Geschwindigkeit dorthin bewegt. Bei einem realvirtual-Drive ist das
    /// so, und deshalb braucht es dort einen Griff, um ihm in die
    /// Geschwindigkeit zu fahren.
    ///
    /// Ein <see cref="ArticulationJointActuator"/> faehrt <b>nicht</b>
    /// eigenstaendig: Er folgt dem Sollwert, den ihm jemand je Bild
    /// vorgibt. Wer dort langsamer werden will, gibt den Sollwert langsamer
    /// vor -- und genau das tut <see cref="IkPath.SpeedOverride"/>, das
    /// unser eigener, backendneutraler Griff ist.
    ///
    /// <b>Die Folgerung, die man nicht uebersehen darf:</b> Der Weg ueber
    /// die Bahn ist der <b>allgemeine</b>, der Weg ueber die Gelenke der
    /// <b>ergaenzende</b>. Wer nur die Gelenke bremst, bremst auf
    /// Articulation Bodies nichts; wer nur die Bahn bremst, laesst
    /// realvirtual-Drives weiterfahren, die schon ein Ziel haben. Ein
    /// Sicherheitsbauteil muss <b>beides</b> tun.
    ///
    /// Eine Umsetzung fuer Articulation Bodies zu erfinden, die eine
    /// Geschwindigkeitsbegrenzung <i>nachahmt</i>, waere verlockend und
    /// falsch: Sie wuerde vorgeben, etwas zu begrenzen, was ohnehin nur dem
    /// Sollwert folgt -- und damit zweimal bremsen, wenn die Bahn schon
    /// bremst.
    ///
    /// BREMSEN UND ANHALTEN SIND NICHT DASSELBE
    /// ----------------------------------------
    /// <see cref="SpeedFactor"/> auf 0 heisst: faehrt mit Geschwindigkeit
    /// null, behaelt aber sein Ziel. <see cref="Halt"/> heisst: Ziel
    /// verwerfen und hier stehen bleiben. Der Unterschied zeigt sich beim
    /// Loslassen -- nach einem Faktor 0 faehrt der Antrieb weiter zum alten
    /// Ziel, nach einem Halt bleibt er, wo er ist.
    ///
    /// Fuer eine Haltezone ist <see cref="Halt"/> das Richtige: Nach dem
    /// Freigeben soll der Roboter nicht ueberraschend losfahren, weil er
    /// noch ein Ziel von vor einer Minute kennt.
    /// </summary>
    public interface ISpeedGovernor
    {
        /// <summary>
        /// Faktor auf die eingestellte Geschwindigkeit. 1 laesst sie
        /// unveraendert, 0,3 bremst auf ein Drittel, 0 auf Stillstand.
        ///
        /// <b>Bezug ist der eingestellte Wert, nicht der aktuelle.</b> Die
        /// Umsetzung merkt sich die Geschwindigkeit beim ersten Setzen und
        /// rechnet jeden Faktor darauf. Sonst wuerde zweimal 0,5 nacheinander
        /// auf ein Viertel bremsen, und ein Zuruecksetzen auf 1 waere nicht
        /// mehr moeglich -- der urspruengliche Wert waere verloren.
        ///
        /// Wer die Geschwindigkeit im Inspektor aendert, waehrend ein Faktor
        /// unter 1 anliegt, aendert sie am gemerkten Wert vorbei. Dann erst
        /// auf 1 zuruecksetzen.
        /// </summary>
        float SpeedFactor { get; set; }

        /// <summary>Wahr, solange <see cref="Halt"/> anliegt.</summary>
        bool IsHalted { get; }

        /// <summary>
        /// Haelt sofort an und verwirft das Ziel: Der Antrieb bleibt, wo er
        /// ist, auch wenn ihm vorher etwas anderes gesagt wurde.
        /// </summary>
        void Halt();

        /// <summary>
        /// Nimmt den Halt zurueck. Der Antrieb faehrt davon <b>nicht</b> von
        /// selbst los -- er wartet auf das naechste Ziel.
        /// </summary>
        void Release();
    }

    /// <summary>
    /// Wendet eine Begrenzung auf eine Gelenkliste an und sagt, wie viele
    /// Gelenke sie befolgt haben.
    ///
    /// WARUM DIE ZAHL ZURUECKKOMMT
    /// ---------------------------
    /// Weil „nichts passiert" und „alles passiert" sonst gleich aussehen.
    /// Ein Sicherheitsbauteil, das sechs Gelenke bremsen will und keines
    /// erreicht, muss das sagen koennen -- und bei Articulation Bodies ist
    /// genau das der Normalfall und <b>kein Fehler</b>, weil dort die Bahn
    /// bremst. Der Unterschied zwischen „kein Fehler" und „stiller Ausfall"
    /// liegt darin, dass jemand die Zahl ansieht.
    /// </summary>
    public static class SpeedGovernors
    {
        /// <summary>Wie viele der Gelenke sich ueberhaupt bremsen lassen.</summary>
        public static int Count(IList<IJointActuator> joints)
        {
            if (joints == null) return 0;

            int n = 0;
            for (int i = 0; i < joints.Count; i++)
                if (joints[i] is ISpeedGovernor) n++;
            return n;
        }

        /// <summary>
        /// Setzt den Faktor auf allen Gelenken, die es koennen. Liefert
        /// deren Zahl.
        /// </summary>
        public static int Apply(IList<IJointActuator> joints, float factor)
        {
            if (joints == null) return 0;

            int n = 0;
            for (int i = 0; i < joints.Count; i++)
            {
                if (!(joints[i] is ISpeedGovernor g)) continue;
                g.SpeedFactor = factor;
                n++;
            }
            return n;
        }

        /// <summary>Haelt alle Gelenke an, die es koennen. Liefert deren Zahl.</summary>
        public static int Halt(IList<IJointActuator> joints)
        {
            if (joints == null) return 0;

            int n = 0;
            for (int i = 0; i < joints.Count; i++)
            {
                if (!(joints[i] is ISpeedGovernor g)) continue;
                g.Halt();
                n++;
            }
            return n;
        }

        /// <summary>
        /// Nimmt Halt und Begrenzung zurueck. Liefert die Zahl der Gelenke,
        /// die es konnten.
        ///
        /// Setzt auch <see cref="ISpeedGovernor.SpeedFactor"/> auf 1 --
        /// sonst bliebe nach einer Haltezone die Bremse der Langsamzone
        /// liegen, und der Roboter waere danach dauerhaft langsam, ohne dass
        /// eine Zone aktiv ist.
        /// </summary>
        public static int Release(IList<IJointActuator> joints)
        {
            if (joints == null) return 0;

            int n = 0;
            for (int i = 0; i < joints.Count; i++)
            {
                if (!(joints[i] is ISpeedGovernor g)) continue;
                g.Release();
                g.SpeedFactor = 1f;
                n++;
            }
            return n;
        }
    }
}
