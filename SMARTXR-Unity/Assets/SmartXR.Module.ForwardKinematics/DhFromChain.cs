using SmartXR.Kinematics;
using UnityEngine;

namespace SmartXR.ForwardKinematics
{
    /// <summary>
    /// Eine Zeile der DH-Tabelle in der modifizierten Konvention (Craig):
    ///     T(i-1 -> i) = Rx(alpha_(i-1)) * Tx(a_(i-1)) * Rz(theta_i) * Tz(d_i)
    /// Zeile i haelt also a und alpha des vorigen Rahmens und d, theta des
    /// eigenen. Laengen in Metern, Winkel in Radiant.
    /// </summary>
    public struct DhRow
    {
        /// <summary>a_(i-1): Abstand der Achsen i-1 und i laengs x_(i-1).</summary>
        public float A;

        /// <summary>alpha_(i-1): Winkel von z_(i-1) nach z_i um x_(i-1).</summary>
        public float Alpha;

        /// <summary>d_i ohne Gelenkwert: Abstand laengs z_i.</summary>
        public float D;

        /// <summary>Fester Anteil von theta_i; der Gelenkwert kommt dazu.</summary>
        public float ThetaOffset;

        /// <summary>Schubgelenk: Der Gelenkwert geht in d statt in theta.</summary>
        public bool Prismatic;

        /// <summary>theta_i fuer den Gelenkwert q.</summary>
        public float Theta(float q) => Prismatic ? ThetaOffset : ThetaOffset + q;

        /// <summary>d_i fuer den Gelenkwert q.</summary>
        public float Distance(float q) => Prismatic ? D + q : D;
    }

    /// <summary>
    /// Eine DH-Beschreibung: Rahmen 0, eine Zeile je Gelenk, und der feste
    /// Rest bis zum Flansch.
    /// </summary>
    public sealed class DhModel
    {
        /// <summary>Rahmen 0 im Fussrahmen der Kette, aus der abgeleitet wurde.</summary>
        public Pose Base = Pose.identity;

        public DhRow[] Rows = new DhRow[0];

        /// <summary>Der Flansch im Rahmen n, fest.</summary>
        public Pose Tool = Pose.identity;

        /// <summary>Groesste Flanschabweichung zur Kette ueber die Pruefstellungen, Meter.</summary>
        public float CheckDistance;

        /// <summary>Groesste Winkelabweichung dazu, Grad.</summary>
        public float CheckAngle;

        public int Dof => Rows.Length;

        /// <summary>Ein Schritt der Tabelle, Laengen in Metern, Winkel in Radiant.</summary>
        public static Pose Step(Pose frame, float a, float alpha, float d, float theta)
        {
            Quaternion rx = frame.rotation * Quaternion.AngleAxis(alpha * Mathf.Rad2Deg, Vector3.right);
            Vector3 pos = frame.position + frame.rotation * new Vector3(a, 0f, 0f)
                          + rx * new Vector3(0f, 0f, d);
            return new Pose(pos, rx * Quaternion.AngleAxis(theta * Mathf.Rad2Deg, Vector3.forward));
        }

        /// <summary>Rahmen 0, wenn der Kettenfuss bei <paramref name="basis"/> steht.</summary>
        public Pose Frame0(Pose basis) => SerialChain.Compose(basis, Base.position, Base.rotation);

        /// <summary>
        /// Alle Rahmen 1..n fuer die Gelenkwerte q; Rueckgabe ist der Flansch.
        /// </summary>
        public Pose Frames(float[] q, Pose basis, Pose[] frames)
        {
            Pose f = Frame0(basis);
            for (int i = 0; i < Rows.Length; i++)
            {
                DhRow r = Rows[i];
                f = Step(f, r.A, r.Alpha, r.Distance(q[i]), r.Theta(q[i]));
                if (frames != null && i < frames.Length) frames[i] = f;
            }
            return SerialChain.Compose(f, Tool.position, Tool.rotation);
        }

        /// <summary>
        /// Rahmen i+1 (Index i ab 0) ohne Gelenkbewegung: theta = 0 bei
        /// Drehgelenken, d ohne Gelenkwert bei Schubgelenken.
        /// </summary>
        public Pose Helper(Pose previous, int i)
        {
            DhRow r = Rows[i];
            return Step(previous, r.A, r.Alpha, r.D, r.Prismatic ? r.ThetaOffset : 0f);
        }
    }

    /// <summary>
    /// Leitet aus einer Kette die DH-Tabelle ab, modifizierte Konvention
    /// (Craig), aus den Gelenkachsen in der Nullstellung.
    ///
    /// DIE REGELN
    /// ----------
    /// z_i liegt auf Achse i, in deren Drehsinn. x_i liegt auf dem
    /// gemeinsamen Lot von Achse i zu Achse i+1, der Ursprung dort, wo das
    /// Lot Achse i trifft. Sind zwei Achsen parallel, ist das Lot nicht
    /// eindeutig; dann gilt d_i = 0. Schneiden sie sich, liegt x_i auf
    /// z_i x z_(i+1). Rahmen 0 liegt auf Achse 1, mit x so nah wie moeglich
    /// am x des Kettenfusses; der letzte Rahmen uebernimmt x vom vorigen.
    ///
    /// Danach wird gegengerechnet: Die Tabelle muss fuer mehrere
    /// Stellungen denselben Flansch liefern wie die Kette.
    /// </summary>
    public static class DhFromChain
    {
        private const float Parallel = 1e-4f;
        private const float Null = 1e-6f;

        /// <param name="tool">Flansch im Rahmen des letzten Kettengelenks
        /// (zusaetzlich zum TCP der Kette).</param>
        public static DhModel Derive(SerialChain chain, Pose tool)
        {
            if (chain == null || chain.Dof == 0) return null;
            int n = chain.Dof;

            var q0 = new float[n];
            var p = new Vector3[n];
            var z = new Vector3[n];
            Pose flansch = chain.Frames(q0, Pose.identity, p, z);
            flansch = SerialChain.Compose(flansch, tool.position, tool.rotation);

            var o = new Vector3[n + 1];
            var x = new Vector3[n + 1];
            var zz = new Vector3[n + 1];

            // Rahmen 0: auf Achse 1, naechster Punkt zum Kettenfuss.
            zz[0] = z[0];
            o[0] = p[0] + z[0] * Vector3.Dot(Vector3.zero - p[0], z[0]);
            x[0] = Senkrecht(Vector3.right, z[0]);
            if (x[0] == Vector3.zero) x[0] = Senkrecht(Vector3.up, z[0]);

            // Wo x des vorigen Rahmens die aktuelle Achse trifft.
            Vector3 treffer = o[0];

            for (int i = 1; i <= n; i++)
            {
                Vector3 pi = p[i - 1];
                Vector3 zi = z[i - 1];
                zz[i] = zi;

                if (i == n)
                {
                    o[i] = treffer;
                    x[i] = Senkrecht(x[i - 1], zi);
                    if (x[i] == Vector3.zero) x[i] = Irgendeine(zi);
                    break;
                }

                Vector3 pn = p[i];
                Vector3 zn = z[i];
                Vector3 kreuz = Vector3.Cross(zi, zn);

                if (kreuz.magnitude > Parallel)
                {
                    // Gemeinsames Lot zweier nicht paralleler Geraden.
                    Vector3 w = pn - pi;
                    float b = Vector3.Dot(zi, zn);
                    float d = Vector3.Dot(zi, w);
                    float e = Vector3.Dot(zn, w);
                    float s = (d - b * e) / (1f - b * b);
                    float t = s * b - e;
                    Vector3 aufI = pi + zi * s;
                    Vector3 aufN = pn + zn * t;

                    o[i] = aufI;
                    Vector3 lot = aufN - aufI;
                    if (lot.magnitude > Null)
                    {
                        x[i] = lot.normalized;
                    }
                    else
                    {
                        // Schneidende Achsen: Vorzeichen so, dass x moeglichst
                        // wenig gegen den vorigen Rahmen dreht.
                        x[i] = kreuz.normalized;
                        if (Vector3.Dot(x[i], x[i - 1]) < -1e-4f) x[i] = -x[i];
                    }
                    treffer = aufN;
                }
                else
                {
                    // Parallel: Ursprung dort, wo das vorige Lot ankommt (d_i = 0).
                    o[i] = treffer;
                    Vector3 v = pn - o[i];
                    v -= zi * Vector3.Dot(v, zi);
                    if (v.magnitude > Null)
                    {
                        x[i] = v.normalized;
                        treffer = o[i] + v;
                    }
                    else
                    {
                        x[i] = Senkrecht(x[i - 1], zi);
                        if (x[i] == Vector3.zero) x[i] = Irgendeine(zi);
                        treffer = o[i];
                    }
                }
            }

            var model = new DhModel
            {
                Base = new Pose(o[0], Drehung(zz[0], x[0])),
                Rows = new DhRow[n],
            };

            for (int i = 1; i <= n; i++)
            {
                Vector3 dO = o[i] - o[i - 1];
                model.Rows[i - 1] = new DhRow
                {
                    A = Vector3.Dot(dO, x[i - 1]),
                    Alpha = Mathf.Atan2(Vector3.Dot(Vector3.Cross(zz[i - 1], zz[i]), x[i - 1]),
                                        Vector3.Dot(zz[i - 1], zz[i])),
                    D = Vector3.Dot(dO, zz[i]),
                    ThetaOffset = Mathf.Atan2(Vector3.Dot(Vector3.Cross(x[i - 1], x[i]), zz[i]),
                                              Vector3.Dot(x[i - 1], x[i])),
                    Prismatic = chain.Joints[i - 1].Kind == JointKind.Prismatic,
                };
            }

            Pose letzter = new Pose(o[n], Drehung(zz[n], x[n]));
            model.Tool = SerialChain.Relative(letzter, flansch);

            Gegenrechnen(model, chain, tool);
            return model;
        }

        /// <summary>Flansch aus Tabelle gegen Flansch aus Kette, an einigen Stellungen.</summary>
        private static void Gegenrechnen(DhModel model, SerialChain chain, Pose tool)
        {
            int n = chain.Dof;
            var q = new float[n];
            model.CheckDistance = 0f;
            model.CheckAngle = 0f;

            for (int k = 0; k < 5; k++)
            {
                for (int j = 0; j < n; j++)
                {
                    float welle = Mathf.Sin(k * 1.7f + j * 0.9f);
                    q[j] = chain.Joints[j].Kind == JointKind.Prismatic ? welle * 0.1f : welle * 1.2f;
                }

                Pose ausKette = chain.Forward(q, Pose.identity);
                ausKette = SerialChain.Compose(ausKette, tool.position, tool.rotation);
                Pose ausTabelle = model.Frames(q, Pose.identity, null);

                model.CheckDistance = Mathf.Max(model.CheckDistance,
                    Vector3.Distance(ausKette.position, ausTabelle.position));
                model.CheckAngle = Mathf.Max(model.CheckAngle,
                    Quaternion.Angle(ausKette.rotation, ausTabelle.rotation));
            }
        }

        /// <summary>Anteil von v senkrecht zu z, normiert; null, wenn keiner bleibt.</summary>
        private static Vector3 Senkrecht(Vector3 v, Vector3 z)
        {
            Vector3 r = v - z * Vector3.Dot(v, z);
            return r.magnitude > 1e-4f ? r.normalized : Vector3.zero;
        }

        private static Vector3 Irgendeine(Vector3 z)
        {
            Vector3 r = Senkrecht(Vector3.right, z);
            if (r == Vector3.zero) r = Senkrecht(Vector3.up, z);
            return r;
        }

        /// <summary>Rechtssystem mit z und x; y = z x x.</summary>
        private static Quaternion Drehung(Vector3 z, Vector3 x)
            => Quaternion.LookRotation(z, Vector3.Cross(z, x));
    }
}
