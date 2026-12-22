using System.Collections.Generic;
using UnityEngine;

namespace SmartXR.Showcase
{
    /// <summary>
    /// Der Vorhang vor der Buehne eines schlafenden Standes: Er haelt jeden
    /// Renderer darunter aus, solange der Stand schlaeft, und zwar in jedem
    /// Bild und nicht nur einmal beim Einschlafen.
    ///
    /// WARUM EINMAL NICHT GENUEGT
    /// --------------------------
    /// Befund vom 16.11.: An schlafenden Staenden standen Dreibeine,
    /// Beschriftungen und Boegen. <see cref="ShowcaseStation.Sleep"/> schaltete
    /// die Renderer der Buehne genau einmal ab. Danach zeichnete jeder, der
    /// sein eigenes <c>LateUpdate</c> hat, munter weiter: Der
    /// <c>FrameDrawer</c> setzt bei jedem <c>DrawFrame</c> seine Linien
    /// wieder auf <c>enabled</c>, die Ansichten des Moduls
    /// Vorwaertstransformation, die Wegpunktschilder und die Arbeitsraumhuellen
    /// legen neue Linien und Schriften an, und ein Robotermodell, das erst
    /// nach dem Einschlafen geladen wird, war beim Abschalten noch gar nicht
    /// da.
    ///
    /// Jedem dieser Zeichner beizubringen, dass sein Stand schlaeft, waere
    /// ein Flicken je Zeichner, und der naechste neue Zeichner faengt von
    /// vorn an. Der Vorhang kennt keinen davon: Er sieht nur Renderer unter
    /// der Buehne und laeuft nach allen anderen (Ausfuehrungsreihenfolge
    /// ganz hinten), also nach dem letzten <c>LateUpdate</c> und vor dem
    /// Zeichnen des Bildes.
    ///
    /// WAS ER KOSTET
    /// -------------
    /// Die Liste der Renderer wird nur neu gesammelt, wenn sich die Zahl der
    /// Transforms in der Hierarchie geaendert hat oder ein gemerkter Renderer
    /// zerstoert wurde. Sonst ist ein Bild ein Durchlauf ueber die gemerkte
    /// Liste mit einer Abfrage je Renderer. Ein wacher Stand kostet nichts.
    ///
    /// WAS BEIM WECKEN ZURUECKKOMMT
    /// ----------------------------
    /// Nur, was der Vorhang selbst abgeschaltet hat. Was ein Stand vor dem
    /// Einschlafen bewusst verborgen hatte (ein abgeschaltetes Dreibein,
    /// eine verlorene Linie), bleibt verborgen. Die alte Fassung schaltete
    /// beim Wecken alle Renderer der Buehne ein, auch diese.
    ///
    /// Abgeschaltet wird weiterhin nichts per <c>SetActive</c>: Die Buehne
    /// traegt Articulation-Hierarchien, und warum die kein Abschalten
    /// ueberstehen, steht an <c>ShowcaseStation.Zeigen</c>.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    internal sealed class StageCurtain : MonoBehaviour
    {
        /// <summary>Die Buehne, die der Vorhang verdeckt.</summary>
        internal Transform Stage;

        /// <summary>Ob der Vorhang gerade zu ist.</summary>
        internal bool Closed { get; private set; }

        private readonly List<Renderer> liste = new List<Renderer>();
        private readonly HashSet<Renderer> abgeschaltet = new HashSet<Renderer>();
        private int gezaehlt = -1;
        private bool veraltet = true;

        /// <summary>Zieht den Vorhang zu und schaltet sofort alles ab.</summary>
        internal void Close()
        {
            Closed = true;
            veraltet = true;
            Durchgang();
        }

        /// <summary>
        /// Zieht den Vorhang auf und schaltet wieder ein, was er selbst
        /// abgeschaltet hatte.
        /// </summary>
        internal void Open()
        {
            Closed = false;
            foreach (Renderer r in abgeschaltet)
                if (r != null) r.enabled = true;
            abgeschaltet.Clear();
            liste.Clear();
            veraltet = true;
        }

        private void LateUpdate()
        {
            if (Closed) Durchgang();
        }

        private void Durchgang()
        {
            if (Stage == null) return;

            // Die Zahl gilt fuer die ganze Hierarchie bis zur Wurzel, also
            // fuer die ganze Schau. Aendert sich irgendwo etwas, sammelt
            // jeder Vorhang neu; das geschieht beim Aufbau und selten danach.
            int zahl = Stage.hierarchyCount;
            if (veraltet || zahl != gezaehlt)
            {
                Stage.GetComponentsInChildren(true, liste);
                gezaehlt = zahl;
                veraltet = false;
            }

            for (int i = 0; i < liste.Count; i++)
            {
                Renderer r = liste[i];
                if (r == null)
                {
                    // Zerstoert: Beim naechsten Bild neu sammeln. Ein
                    // Zeichner, der je Bild eines zerstoert und eines anlegt,
                    // laesst die Zahl gleich, und genau den faengt das.
                    veraltet = true;
                    continue;
                }
                if (!r.enabled) continue;
                r.enabled = false;
                abgeschaltet.Add(r);
            }

            if (abgeschaltet.Count > 4 * liste.Count + 64)
                abgeschaltet.RemoveWhere(r => r == null);
        }
    }
}
