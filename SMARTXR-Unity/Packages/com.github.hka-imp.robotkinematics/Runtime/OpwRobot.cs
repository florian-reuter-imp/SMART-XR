using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Sechsachser mit ortho-paralleler Basis und spaerischem Handgelenk.
    ///
    /// Aufbau der Kette: Achse 1 dreht um z, die Achsen 2 und 3 drehen um
    /// parallele y-Achsen, und die Achsen 4 bis 6 schneiden sich in einem
    /// Punkt, dem Handgelenkmittelpunkt. Weil sich Lage und Orientierung
    /// dadurch entkoppeln, laesst sich die Rueckwaertstransformation
    /// geschlossen angeben — ohne Iteration und ohne Startwert.
    ///
    /// Die Gesamtdrehung ist
    ///     R = Rz(q1) * Ry(q2+q3) * Rz(q4) * Ry(q5) * Rz(q6)
    /// Die Achsen 2 und 3 stehen parallel, deshalb treten sie nur als
    /// Summe auf. Die hinteren drei bilden eine ZYZ-Folge, aus der sich
    /// die Handgelenkwinkel direkt ablesen lassen.
    ///
    /// Siehe <see cref="OpwParameters"/> fuer Herkunft und Geltungsbereich.
    /// </summary>
    public sealed class OpwRobot : IRobotKinematics
    {
        private const float Eps = 1e-6f;

        private readonly OpwParameters _p;
        private readonly float _k;      // Laenge der Strecke Achse 3 -> Handgelenk
        private readonly float _psi3;   // Winkel, um den a2 diese Strecke kippt

        public OpwRobot(OpwParameters parameters)
        {
            _p = parameters;
            _k = Mathf.Sqrt(_p.a2 * _p.a2 + _p.c3 * _p.c3);
            _psi3 = Mathf.Atan2(_p.a2, _p.c3);
        }

        public string TypeName => "6R, ortho-parallele Basis, spaerisches Handgelenk (OPW)";
        public int JointCount => 6;
        public int SolutionCount => 8;

        // ----------------------------------------------------------------
        // Vorwaerts
        // ----------------------------------------------------------------

        public Pose Forward(float[] joints)
        {
            float q1 = _p.ToInternal(0, joints[0]);
            float q2 = _p.ToInternal(1, joints[1]);
            float q3 = _p.ToInternal(2, joints[2]);
            float q4 = _p.ToInternal(3, joints[3]);
            float q5 = _p.ToInternal(4, joints[4]);
            float q6 = _p.ToInternal(5, joints[5]);

            Vector3 wrist = WristFromArm(q1, q2, q3);

            Matrix4x4 r = Rz(q1) * Ry(q2 + q3) * Rz(q4) * Ry(q5) * Rz(q6);

            // Der Flansch sitzt c4 vor dem Handgelenk, in dessen z-Richtung.
            Vector3 flange = wrist + r.MultiplyVector(new Vector3(0f, 0f, _p.c4));

            return new Pose(flange, r.rotation);
        }

        // ----------------------------------------------------------------
        // Handgelenkmittelpunkt
        // ----------------------------------------------------------------

        /// <summary>
        /// Abstand vom Handgelenkmittelpunkt zum Flansch entlang der
        /// Werkzeugachse (z des Flanschs), in OPW-Schreibweise c4.
        /// </summary>
        public float WristToFlange => _p.c4;

        /// <summary>
        /// Der Handgelenkmittelpunkt zu einer Flanschpose, im Rahmen des
        /// Loesers: der erste Schritt der Rueckwaertsrechnung. Vom Flansch
        /// aus c4 entgegen seiner z-Achse.
        ///
        /// Dieser Punkt haengt nur an den Achsen 1 bis 3; die Achsen 4 bis 6
        /// drehen um ihn herum und verschieben ihn nicht. Genau das macht die
        /// geschlossene Loesung moeglich: erst die Lage des Handgelenks, dann
        /// die Orientierung.
        /// </summary>
        public Vector3 WristCenter(Pose flange)
            => flange.position - flange.rotation * new Vector3(0f, 0f, _p.c4);

        /// <summary>
        /// Der Handgelenkmittelpunkt zu einem Gelenkwinkelsatz (Bogenmass,
        /// aeussere Zaehlung wie bei <see cref="Forward"/>). Braucht nur die
        /// ersten drei Winkel.
        /// </summary>
        public Vector3 WristCenter(float[] joints)
            => WristFromArm(_p.ToInternal(0, joints[0]),
                            _p.ToInternal(1, joints[1]),
                            _p.ToInternal(2, joints[2]));

        /// <summary>Handgelenkmittelpunkt aus den inneren Winkeln der Achsen 1 bis 3.</summary>
        private Vector3 WristFromArm(float q1, float q2, float q3)
        {
            // Zuerst in der Armebene ...
            float cx1 = _p.c2 * Mathf.Sin(q2) + _k * Mathf.Sin(q2 + q3 + _psi3) + _p.a1;
            float cy1 = _p.b;
            float cz1 = _p.c2 * Mathf.Cos(q2) + _k * Mathf.Cos(q2 + q3 + _psi3);

            // ... dann um Achse 1 gedreht und auf die Fusshoehe gehoben.
            float s1 = Mathf.Sin(q1), c1 = Mathf.Cos(q1);
            return new Vector3(cx1 * c1 - cy1 * s1,
                               cx1 * s1 + cy1 * c1,
                               cz1 + _p.c1);
        }

        // ----------------------------------------------------------------
        // Rueckwaerts
        // ----------------------------------------------------------------

        public int SolveAll(Pose target, IkSolution[] results)
        {
            for (int i = 0; i < SolutionCount && i < results.Length; i++)
                results[i] = IkSolution.Unreachable(6, "nicht berechnet");

            Matrix4x4 r = Matrix4x4.Rotate(target.rotation);

            // Schritt 1: Vom Flansch auf den Handgelenkmittelpunkt zurueck.
            Vector3 c = WristCenter(target);

            // Schritt 2: Die drei Armachsen aus der Lage des Handgelenks.
            float rxy = c.x * c.x + c.y * c.y - _p.b * _p.b;
            if (rxy < 0f)
                return Fail(results, "Handgelenk liegt innerhalb des seitlichen Versatzes b");

            float nx1 = Mathf.Sqrt(rxy) - _p.a1;
            float dz = c.z - _p.c1;

            float s1sq = nx1 * nx1 + dz * dz;
            float s2sq = (nx1 + 2f * _p.a1) * (nx1 + 2f * _p.a1) + dz * dz;
            float sA = Mathf.Sqrt(s1sq);
            float sB = Mathf.Sqrt(s2sq);
            float ksq = _k * _k;

            float atanB = Mathf.Atan2(_p.b, nx1 + _p.a1);
            float atanC = Mathf.Atan2(c.y, c.x);

            // Zwei Stellungen der Achse 1: nach vorne und nach hinten greifend.
            float q1a = atanC - atanB;
            float q1b = atanC + atanB - Mathf.PI;

            // Je Stellung zwei Ellbogenlagen, macht vier Armkonfigurationen.
            var arms = new ArmConfig[4];
            arms[0] = Arm(q1a, sA, s1sq, ksq, nx1, dz, +1, false);
            arms[1] = Arm(q1b, sB, s2sq, ksq, nx1 + 2f * _p.a1, dz, +1, true);
            arms[2] = Arm(q1a, sA, s1sq, ksq, nx1, dz, -1, false);
            arms[3] = Arm(q1b, sB, s2sq, ksq, nx1 + 2f * _p.a1, dz, -1, true);

            int valid = 0;
            for (int a = 0; a < 4; a++)
            {
                if (!arms[a].Ok) continue;

                // Schritt 3: Das Handgelenk traegt den Rest der Drehung.
                // Rw = (Rz(q1) Ry(q2+q3))^T * R ist eine reine ZYZ-Folge.
                Matrix4x4 armRot = Rz(arms[a].Q1) * Ry(arms[a].Q2 + arms[a].Q3);
                Matrix4x4 rw = armRot.transpose * r;

                float q5 = Mathf.Atan2(Mathf.Sqrt(rw.m02 * rw.m02 + rw.m12 * rw.m12), rw.m22);
                float q4, q6;

                if (Mathf.Abs(Mathf.Sin(q5)) < Eps)
                {
                    // Gestrecktes Handgelenk: q4 und q6 drehen um dieselbe
                    // Achse und sind einzeln nicht bestimmbar. Wir legen q4
                    // auf null und schlagen alles auf q6.
                    q4 = 0f;
                    q6 = Mathf.Atan2(-rw.m01, rw.m00);
                }
                else
                {
                    q4 = Mathf.Atan2(rw.m12, rw.m02);
                    q6 = Mathf.Atan2(rw.m21, -rw.m20);
                }

                // Beide Handgelenkstellungen: normal und durchgeschlagen.
                valid += Emit(results, a * 2, arms[a], q4, q5, q6);
                valid += Emit(results, a * 2 + 1, arms[a],
                              WrapPi(q4 + Mathf.PI), -q5, WrapPi(q6 + Mathf.PI));
            }

            return valid;
        }

        private struct ArmConfig
        {
            public float Q1, Q2, Q3;
            public bool Ok;
        }

        /// <summary>Eine Armkonfiguration: Achse 1 fest, Ellbogen oben oder unten.</summary>
        private ArmConfig Arm(float q1, float s, float ssq, float ksq,
                              float nx, float dz, int elbow, bool flipped)
        {
            var none = new ArmConfig { Ok = false };
            if (s < Eps) return none;

            float cos2 = (ssq + _p.c2 * _p.c2 - ksq) / (2f * s * _p.c2);
            float cos3 = (ssq - _p.c2 * _p.c2 - ksq) / (2f * _p.c2 * _k);
            if (Mathf.Abs(cos2) > 1f + Eps || Mathf.Abs(cos3) > 1f + Eps)
                return none;

            float ang2 = Mathf.Acos(Mathf.Clamp(cos2, -1f, 1f));
            float ang3 = Mathf.Acos(Mathf.Clamp(cos3, -1f, 1f));

            float baseAngle = flipped ? -Mathf.Atan2(nx, dz) : Mathf.Atan2(nx, dz);

            return new ArmConfig
            {
                Q1 = q1,
                Q2 = elbow * -ang2 + baseAngle,
                Q3 = elbow * ang3 - _psi3,
                Ok = true
            };
        }

        private int Emit(IkSolution[] results, int index, ArmConfig arm,
                         float q4, float q5, float q6)
        {
            if (index >= results.Length) return 0;

            var joints = new float[6];
            joints[0] = _p.ToExternal(0, WrapPi(arm.Q1));
            joints[1] = _p.ToExternal(1, WrapPi(arm.Q2));
            joints[2] = _p.ToExternal(2, WrapPi(arm.Q3));
            joints[3] = _p.ToExternal(3, WrapPi(q4));
            joints[4] = _p.ToExternal(4, WrapPi(q5));
            joints[5] = _p.ToExternal(5, WrapPi(q6));

            results[index] = new IkSolution { Reachable = true, Joints = joints, Note = null };
            return 1;
        }

        private static int Fail(IkSolution[] results, string why)
        {
            for (int i = 0; i < results.Length; i++)
                results[i] = IkSolution.Unreachable(6, why);
            return 0;
        }

        // ----------------------------------------------------------------
        // Kleinkram
        // ----------------------------------------------------------------

        /// <summary>Faltet einen Winkel auf das Intervall (-pi, pi].</summary>
        public static float WrapPi(float a)
        {
            while (a > Mathf.PI) a -= 2f * Mathf.PI;
            while (a <= -Mathf.PI) a += 2f * Mathf.PI;
            return a;
        }

        private static Matrix4x4 Rz(float t)
        {
            float c = Mathf.Cos(t), s = Mathf.Sin(t);
            var m = Matrix4x4.identity;
            m.m00 = c; m.m01 = -s;
            m.m10 = s; m.m11 = c;
            return m;
        }

        private static Matrix4x4 Ry(float t)
        {
            float c = Mathf.Cos(t), s = Mathf.Sin(t);
            var m = Matrix4x4.identity;
            m.m00 = c; m.m02 = s;
            m.m20 = -s; m.m22 = c;
            return m;
        }
    }
}
