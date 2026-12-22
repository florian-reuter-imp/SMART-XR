using System;
using UnityEngine;

namespace SmartXR.Kinematics
{
    public enum JointKind
    {
        /// <summary>Drehgelenk. Gelenkwert in Radiant.</summary>
        Revolute,

        /// <summary>Schubgelenk. Gelenkwert in Metern.</summary>
        Prismatic
    }

    /// <summary>Ein Gelenk der Kette, beschrieben in der Ruhelage.</summary>
    [Serializable]
    public struct ChainJoint
    {
        public string Name;
        public JointKind Kind;

        /// <summary>Lage dieses Gelenkrahmens im Rahmen des vorigen Gelenks
        /// (nach dessen Bewegung), wenn dieses Gelenk bei null steht.</summary>
        public Vector3 OriginPosition;

        /// <inheritdoc cref="OriginPosition"/>
        public Quaternion OriginRotation;

        /// <summary>Bewegungsachse als Einheitsvektor im eigenen Rahmen.</summary>
        public Vector3 Axis;

        /// <summary>Grenzen in Radiant bzw. Metern. Ist <see cref="Upper"/>
        /// nicht groesser als <see cref="Lower"/>, gilt das Gelenk als unbegrenzt.</summary>
        public float Lower;

        /// <inheritdoc cref="Lower"/>
        public float Upper;

        public bool HasLimits => Upper > Lower;

        public float Clamp(float value) => HasLimits ? Mathf.Clamp(value, Lower, Upper) : value;
    }

    /// <summary>
    /// Eine offene kinematische Kette beliebiger Laenge — das allgemeine
    /// Modell eines seriellen Roboters.
    ///
    /// Anders als <see cref="OpwRobot"/> setzt sie keine bestimmte Bauart
    /// voraus: Sie beschreibt jedes Gelenk durch seine Lage relativ zum
    /// vorigen und seine Bewegungsachse. Daraus folgen Vorwaertsrechnung und
    /// geometrische Jacobi-Matrix fuer jeden Seriellroboter, ob sechs Achsen
    /// mit spaerischem Handgelenk, SCARA, Siebenachser oder Portal.
    ///
    /// Aufbau:
    ///     Rahmen_i = Rahmen_(i-1) * Ursprung_i * Bewegung_i(q_i)
    /// mit Bewegung = Drehung um die Achse (Drehgelenk) oder Verschiebung
    /// entlang der Achse (Schubgelenk), jeweils im eigenen Rahmen.
    ///
    /// Die Kette wird typischerweise aus einem Unity-Robotermodell
    /// abgelesen (siehe RobotChainBuilder in SmartXR.Kinematics.Drives),
    /// laesst sich aber genauso von Hand aufbauen.
    /// </summary>
    [Serializable]
    public sealed class SerialChain
    {
        public ChainJoint[] Joints = new ChainJoint[0];

        /// <summary>Werkzeugpunkt im Rahmen des letzten Gelenks.</summary>
        public Vector3 TcpPosition = Vector3.zero;

        /// <inheritdoc cref="TcpPosition"/>
        public Quaternion TcpRotation = Quaternion.identity;

        public int Dof => Joints.Length;

        /// <summary>Pose des Werkzeugpunkts fuer die Gelenkwerte q.</summary>
        /// <param name="basis">Pose des Kettenfusses (in Welt oder in einem
        /// beliebigen Bezugssystem — das Ergebnis liegt dann im selben).</param>
        public Pose Forward(float[] q, Pose basis)
        {
            Pose frame = basis;
            for (int i = 0; i < Joints.Length; i++)
                frame = Step(frame, i, q[i]);
            return Compose(frame, TcpPosition, TcpRotation);
        }

        /// <summary>
        /// Vorwaertsrechnung mit allen Zwischenergebnissen: Ursprung und
        /// Achse jedes Gelenks sowie die Werkzeugpose.
        /// </summary>
        public Pose Frames(float[] q, Pose basis, Vector3[] origins, Vector3[] axes)
        {
            Pose frame = basis;
            for (int i = 0; i < Joints.Length; i++)
            {
                ref readonly ChainJoint j = ref Joints[i];
                Pose rest = Compose(frame, j.OriginPosition, j.OriginRotation);
                if (origins != null) origins[i] = rest.position;
                if (axes != null) axes[i] = (rest.rotation * j.Axis).normalized;
                frame = Move(rest, j, q[i]);
            }
            return Compose(frame, TcpPosition, TcpRotation);
        }

        /// <summary>
        /// Vorwaertsrechnung mit der vollen Pose jedes Gelenkrahmens — anders
        /// als <see cref="Frames(float[], Pose, Vector3[], Vector3[])"/>, das
        /// nur Ursprung und Achse liefert.
        ///
        /// <paramref name="jointFrames"/> enthaelt danach je Gelenk den Rahmen
        /// <em>nach</em> dessen Bewegung. Rueckgabe ist die Werkzeugpose.
        /// Gebraucht fuer die Anzeige der Koordinatensysteme T0_i.
        /// </summary>
        public Pose Frames(float[] q, Pose basis, Pose[] jointFrames)
        {
            Pose frame = basis;
            for (int i = 0; i < Joints.Length; i++)
            {
                frame = Step(frame, i, q[i]);
                if (jointFrames != null && i < jointFrames.Length)
                    jointFrames[i] = frame;
            }
            return Compose(frame, TcpPosition, TcpRotation);
        }

        /// <summary>
        /// Geometrische Jacobi-Matrix, 6 x Dof. Zeilen 0–2: lineare
        /// Geschwindigkeit des Werkzeugpunkts, Zeilen 3–5: Winkelgeschwindigkeit,
        /// beides im Bezugssystem von <paramref name="basis"/>.
        /// </summary>
        public double[,] Jacobian(float[] q, Pose basis)
        {
            int n = Joints.Length;
            var origins = new Vector3[n];
            var axes = new Vector3[n];
            Pose tcp = Frames(q, basis, origins, axes);

            var jac = new double[6, n];
            for (int i = 0; i < n; i++)
            {
                Vector3 lin, ang;
                if (Joints[i].Kind == JointKind.Revolute)
                {
                    lin = Vector3.Cross(axes[i], tcp.position - origins[i]);
                    ang = axes[i];
                }
                else
                {
                    lin = axes[i];
                    ang = Vector3.zero;
                }
                jac[0, i] = lin.x; jac[1, i] = lin.y; jac[2, i] = lin.z;
                jac[3, i] = ang.x; jac[4, i] = ang.y; jac[5, i] = ang.z;
            }
            return jac;
        }

        public float[] ClampToLimits(float[] q)
        {
            for (int i = 0; i < q.Length && i < Joints.Length; i++)
                q[i] = Joints[i].Clamp(q[i]);
            return q;
        }

        // ------------------------------------------------------------

        private Pose Step(Pose frame, int i, float q)
        {
            ref readonly ChainJoint j = ref Joints[i];
            return Move(Compose(frame, j.OriginPosition, j.OriginRotation), j, q);
        }

        private static Pose Move(Pose rest, in ChainJoint j, float q)
        {
            return j.Kind == JointKind.Revolute
                ? new Pose(rest.position, rest.rotation * Quaternion.AngleAxis(q * Mathf.Rad2Deg, j.Axis))
                : new Pose(rest.position + rest.rotation * (j.Axis * q), rest.rotation);
        }

        public static Pose Compose(Pose parent, Vector3 localPosition, Quaternion localRotation)
            => new Pose(parent.position + parent.rotation * localPosition,
                        parent.rotation * localRotation);

        /// <summary>Lage von <paramref name="child"/> im Rahmen von <paramref name="parent"/>.</summary>
        public static Pose Relative(Pose parent, Pose child)
        {
            Quaternion inv = Quaternion.Inverse(parent.rotation);
            return new Pose(inv * (child.position - parent.position), inv * child.rotation);
        }
    }
}
