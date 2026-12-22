using System.Globalization;
using System.Text;
using SmartXR.Kinematics;
using SmartXR.Showcase;
using TMPro;
using UnityEngine;

namespace SmartXR.ForwardKinematics.Showcase
{
    /// <summary>
    /// Die Parametertafel unter der Erklaerung: eine Zeile je Gelenk, mal
    /// als DH-Tabelle, mal als URDF-Ursprung. Die Zahlen kommen aus
    /// <see cref="ConventionView"/>, also aus denselben Daten, aus denen die
    /// Rahmen gezeichnet werden. Die Zeile des gewaehlten Gelenks ist rot,
    /// wie seine Beschriftung im Raum.
    /// </summary>
    public sealed class ConventionTable : MonoBehaviour
    {
        /// <summary>Gleiches Rot wie die Beschriftung des gewaehlten Rahmens.</summary>
        private const string Rot = "#ff4d4d";

        public ConventionView View;

        /// <summary>Wahr: DH-Tabelle, falsch: URDF-Tabelle.</summary>
        public bool ShowDh = true;

        /// <summary>
        /// Ein Satz unter der DH-Tabelle, wenn d<sub>1</sub> negativ ist,
        /// oder leer. Den Wortlaut kennt der Stand, weil er weiss, welches
        /// Modell er zeigt.
        ///
        /// WARUM DAS AUF DIE TAFEL GEHOERT
        /// -------------------------------
        /// Beim KR 10 zeigt z<sub>0</sub> nach unten wie im URDF von KUKA
        /// (Achse 0 0 -1), und damit ist d<sub>1</sub> negativ. Wer die
        /// Tabelle mit einem Lehrbuch vergleicht, sieht dort meist
        /// +400 mm und haelt die Tafel fuer falsch. Beides ist richtig; der
        /// Unterschied ist die Wahl von z<sub>0</sub>.
        /// </summary>
        public string NegativeD1Note = "";

        private TextMeshProUGUI _kopf;
        private TextMeshProUGUI _tabelle;
        private float _naechste;
        private string _zuletzt;
        private readonly StringBuilder _sb = new StringBuilder(2048);

        /// <summary>
        /// Legt die Tafel unter der Erklaerung des Standes an, gleiche Seite
        /// und Neigung wie diese.
        /// </summary>
        public static ConventionTable Create(ShowcaseStation stand, ConventionView view)
        {
            Canvas flaeche = ShowcaseStyle.Surface(stand.Root, "Parameter table", 1.0f, 0.62f);
            flaeche.transform.localPosition = new Vector3(
                ShowcaseStation.BoardSide, 0.82f, ShowcaseStation.BoardDistance);
            flaeche.transform.localRotation = ShowcaseStation.SurfaceRotation(+1f);

            var inhalt = new GameObject("Inhalt", typeof(RectTransform));
            inhalt.transform.SetParent(flaeche.transform, false);
            ShowcaseStyle.Fill((RectTransform)inhalt.transform, ShowcaseStyle.PanelPadding);

            var tafel = flaeche.gameObject.AddComponent<ConventionTable>();
            tafel.View = view;

            tafel._kopf = ShowcaseStyle.Text(inhalt.transform, "", ShowcaseStyle.FontSmall,
                                             ShowcaseStyle.Accent);
            tafel._kopf.enableAutoSizing = true;
            tafel._kopf.fontSizeMin = 20f;
            tafel._kopf.fontSizeMax = ShowcaseStyle.FontSmall;
            var kopfRt = (RectTransform)tafel._kopf.transform;
            kopfRt.anchorMin = new Vector2(0f, 1f);
            kopfRt.anchorMax = new Vector2(1f, 1f);
            kopfRt.pivot = new Vector2(0.5f, 1f);
            kopfRt.offsetMin = new Vector2(0f, -95f);
            kopfRt.offsetMax = Vector2.zero;

            tafel._tabelle = ShowcaseStyle.Text(inhalt.transform, "", ShowcaseStyle.FontSmall,
                                                ShowcaseStyle.TextColor);
            tafel._tabelle.enableAutoSizing = true;
            tafel._tabelle.fontSizeMin = 18f;
            tafel._tabelle.fontSizeMax = ShowcaseStyle.FontSmall;
            tafel._tabelle.enableWordWrapping = false;
            var tabRt = (RectTransform)tafel._tabelle.transform;
            tabRt.anchorMin = Vector2.zero;
            tabRt.anchorMax = Vector2.one;
            tabRt.offsetMin = Vector2.zero;
            tabRt.offsetMax = new Vector2(0f, -105f);

            tafel.Refresh();
            return tafel;
        }

        /// <summary>Wechselt zwischen DH- und URDF-Tabelle.</summary>
        public void Toggle()
        {
            ShowDh = !ShowDh;
            Refresh();
        }

        private void LateUpdate()
        {
            // Zehnmal je Sekunde genuegt fuer eine Tafel, die man liest.
            if (Time.unscaledTime < _naechste) return;
            _naechste = Time.unscaledTime + 0.1f;
            Refresh();
        }

        public void Refresh()
        {
            if (_kopf == null || _tabelle == null) return;

            string kopf;
            _sb.Length = 0;

            float[] q = View != null ? View.JointValues : null;
            if (View == null || q == null || View.Chain == null)
            {
                kopf = "Parameter table";
                _sb.Append("No chain read yet.");
            }
            else if (ShowDh)
            {
                kopf = DhTabelle(q);
            }
            else
            {
                kopf = UrdfTabelle(q);
            }

            string text = _sb.ToString();
            if (text == _zuletzt && _kopf.text == kopf) return;
            _zuletzt = text;
            _kopf.text = kopf;
            _tabelle.text = text;
        }

        // ------------------------------------------------------------------

        private string DhTabelle(float[] q)
        {
            DhModel dh = View.Dh;
            if (dh == null)
            {
                _sb.Append("No DH table: the closed-form model could not be derived for this arm.");
                return "<b>DH parameters</b>";
            }

            int n = Mathf.Min(dh.Dof, q.Length);
            _sb.Append("<b>Joint<pos=13%>a<sub>i-1</sub> [mm]<pos=30%>alpha<sub>i-1</sub> [°]"
                       + "<pos=49%>d<sub>i</sub> [mm]<pos=64%>theta<sub>i</sub> [°] = offset + q</b>\n");

            for (int i = 0; i < n; i++)
            {
                DhRow r = dh.Rows[i];
                bool rot = i == View.SelectedJoint;
                if (rot) _sb.Append("<color=").Append(Rot).Append('>');

                _sb.Append(i + 1)
                   .Append("<pos=13%>").Append(Mm(r.A))
                   .Append("<pos=30%>").Append(Grad(r.Alpha));

                if (r.Prismatic)
                {
                    _sb.Append("<pos=49%>").Append(Mm(r.D)).Append(" + ").Append(Mm(q[i]))
                       .Append("<pos=64%>").Append(Grad(r.ThetaOffset));
                }
                else
                {
                    _sb.Append("<pos=49%>").Append(Mm(r.D))
                       .Append("<pos=64%>").Append(Grad(r.ThetaOffset))
                       .Append(" + ").Append(Grad1(q[i]))
                       .Append(" = ").Append(Grad1(r.Theta(q[i])));
                }

                if (rot) _sb.Append("</color>");
                _sb.Append('\n');
            }

            _sb.Append("<size=85%><color=#a0a8b4>");
            _sb.Append("DH 0 in the URDF base: ").Append(PoseText(View.DhBaseInChain)).Append('\n');
            _sb.Append("Flange in DH ").Append(n).Append(": ").Append(PoseText(dh.Tool)).Append('\n');
            _sb.Append("Table reproduces the model to ")
               .Append(F(dh.CheckDistance * 1000f, 2)).Append(" mm.");
            // Nur bei negativem d1: Stimmt das Vorzeichen einmal nicht mehr,
            // steht auch kein Satz da, der es erklaert.
            if (!string.IsNullOrEmpty(NegativeD1Note) && n > 0 && dh.Rows[0].D < 0f)
                _sb.Append('\n').Append(NegativeD1Note);
            _sb.Append("</color></size>");

            return "<b>DH parameters, modified convention (Craig)</b>\n"
                   + "T<sub>i-1,i</sub> = Rot<sub>x</sub>(alpha<sub>i-1</sub>) · "
                   + "Trans<sub>x</sub>(a<sub>i-1</sub>) · Rot<sub>z</sub>(theta<sub>i</sub>) · "
                   + "Trans<sub>z</sub>(d<sub>i</sub>)";
        }

        private string UrdfTabelle(float[] q)
        {
            SerialChain kette = View.Chain;
            int n = Mathf.Min(kette.Dof, q.Length);

            _sb.Append("<b>Joint<pos=10%>origin xyz [mm]<pos=40%>origin rpy [°]"
                       + "<pos=67%>axis<pos=83%>q [°]</b>\n");

            for (int i = 0; i < n; i++)
            {
                ChainJoint j = kette.Joints[i];
                bool rot = i == View.SelectedJoint;
                if (rot) _sb.Append("<color=").Append(Rot).Append('>');

                // Die Kette rechnet in Unity; angezeigt wird real, wie in der
                // URDF-Datei (RealFrame). Der Gelenkwert bleibt dabei gleich.
                Vector3 p = RealFrame.PointToReal(j.OriginPosition) * 1000f;
                Vector3 rpy = Rpy(RealFrame.RotationToReal(j.OriginRotation));
                Vector3 achse = RealFrame.JointAxisToReal(j.Axis, j.Kind);

                _sb.Append(i + 1)
                   .Append("<pos=10%>").Append(F(p.x, 1)).Append("  ").Append(F(p.y, 1))
                   .Append("  ").Append(F(p.z, 1))
                   .Append("<pos=40%>").Append(F(rpy.x, 1)).Append("  ").Append(F(rpy.y, 1))
                   .Append("  ").Append(F(rpy.z, 1))
                   .Append("<pos=67%>").Append(Achse(achse))
                   .Append("<pos=83%>");

                if (j.Kind == JointKind.Prismatic) _sb.Append(Mm(q[i])).Append(" mm");
                else _sb.Append(Grad1(q[i]));

                if (rot) _sb.Append("</color>");
                _sb.Append('\n');
            }

            _sb.Append("<size=85%><color=#a0a8b4>");
            _sb.Append("Flange in URDF ").Append(n).Append(": ")
               .Append(PoseText(RealFrame.PoseToReal(new Pose(kette.TcpPosition, kette.TcpRotation))))
               .Append('\n');
            _sb.Append("As in the URDF file, in mm and degrees. "
                       + "rpy: R = Rot<sub>z</sub>(y) · Rot<sub>y</sub>(p) · Rot<sub>x</sub>(r).");
            _sb.Append("</color></size>");

            return "<b>URDF joints, as in the URDF file</b>\n"
                   + "frame<sub>i</sub> = frame<sub>i-1</sub> · origin(xyz, rpy) · Rot(axis, q<sub>i</sub>)";
        }

        // ------------------------------------------------------------------

        /// <summary>
        /// Roll, Pitch, Yaw in Grad einer realen Drehung, wie im URDF
        /// (RealFrame.ToRpy).
        /// </summary>
        private static Vector3 Rpy(Quaternion real) => RealFrame.ToRpy(real) * Mathf.Rad2Deg;

        /// <summary>Eine reale Pose als Text.</summary>
        private static string PoseText(Pose p)
        {
            Vector3 x = p.position * 1000f;
            Vector3 rpy = Rpy(p.rotation);
            return $"xyz ({F(x.x, 0)}, {F(x.y, 0)}, {F(x.z, 0)}) mm, "
                   + $"rpy ({F(rpy.x, 1)}, {F(rpy.y, 1)}, {F(rpy.z, 1)})°";
        }

        /// <summary>Achse wie im URDF, "0 0 -1"; ganzzahlig, wenn sie auf einer Koordinatenachse liegt.</summary>
        private static string Achse(Vector3 a)
        {
            a = a.normalized;
            bool achsparallel = Mathf.Abs(a.x) > 0.9999f || Mathf.Abs(a.y) > 0.9999f
                                || Mathf.Abs(a.z) > 0.9999f;
            int stellen = achsparallel ? 0 : 2;
            return $"{F(a.x, stellen)} {F(a.y, stellen)} {F(a.z, stellen)}";
        }

        private static string Mm(float meter) => F(meter * 1000f, 0);
        private static string Grad(float rad) => F(rad * Mathf.Rad2Deg, 0);
        private static string Grad1(float rad) => F(rad * Mathf.Rad2Deg, 1);

        /// <summary>Mit Punkt als Dezimalzeichen und ohne "-0".</summary>
        private static string F(float v, int stellen)
        {
            float halb = 0.5f * Mathf.Pow(10f, -stellen);
            if (Mathf.Abs(v) < halb) v = 0f;
            return v.ToString("F" + stellen, CultureInfo.InvariantCulture);
        }
    }
}
