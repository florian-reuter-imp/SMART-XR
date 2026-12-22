using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Die eine Umrechnung zwischen Unitys Rechenrahmen und dem
    /// rechtshaendigen Rahmen der realen Welt (URDF, ROS, DH, Lehrbuch).
    ///
    /// DIE ABBILDUNG
    /// -------------
    /// Unity: x rechts, y oben, z vorn, linkshaendig.
    /// Real (REP-103): x vorn, y links, z oben, rechtshaendig.
    ///     real  = (u.z, -u.x, u.y)
    ///     unity = (-r.y, r.z, r.x)
    /// Das ist dieselbe Abbildung wie im URDF-Importer
    /// (<c>Unity(x,y,z) = ROS(-y, z, x)</c>) und in <c>To&lt;FLU&gt;</c>.
    /// Als Matrix P mit real = P * unity hat sie die Determinante -1: Sie
    /// ist eine Spiegelung. Daraus folgt alles Weitere.
    ///
    /// DREHUNGEN UND IHR DREHSINN
    /// --------------------------
    /// Eine Drehmatrix wird konjugiert: R_real = P * R_unity * P^T. Das ist
    /// wieder eine echte Drehung (Determinante +1). Eine Drehung um die
    /// Unity-Achse a mit dem Winkel w wird dabei zu einer Drehung um
    /// <b>-P*a</b> mit <b>demselben</b> Winkel w (gleichwertig: um P*a mit
    /// -w). Drehachsen sind Axialvektoren und wechseln unter der Spiegelung
    /// ihr Vorzeichen. Deshalb gibt es zwei Arten von Vektoren:
    ///   Punkt und Richtung (Lage, Verschiebung, Schubachse): P * v.
    ///   Axialvektor (Drehachse, Winkelgeschwindigkeit, Moment): -P * v.
    /// Als Quaternion: (x, y, z, w) wird zu (-z, x, -y, w).
    ///
    /// GELENKE
    /// -------
    /// Ein Drehgelenk mit Unity-Achse a und Gelenkwert q ist real ein
    /// Drehgelenk um -P*a mit <b>demselben</b> q. Ein Schubgelenk mit
    /// Richtung a ist real eines laengs P*a, ebenfalls mit demselben q. Der
    /// Gelenkwert aendert sich also nie, nur die Achse. Geprueft an KR 10
    /// und SO-101: So kommen genau die Achsen der URDF-Dateien heraus.
    ///
    /// ZEICHNEN
    /// --------
    /// Ein realer Rahmen wird in Unity mit den Bildern seiner Achsen
    /// gezeichnet: x_real = rot * vorn, y_real = rot * links, z_real =
    /// rot * oben (<see cref="TriadInUnity"/>). Das Dreibein ist dann
    /// rechtshaendig, steht aber in einer linkshaendigen Welt. Das ist
    /// gewollt: Man sieht dieselben Rahmen wie in RViz oder im Lehrbuch.
    /// </summary>
    public static class RealFrame
    {
        /// <summary>P als 4x4-Matrix: real = Mirror * unity.</summary>
        public static readonly Matrix4x4 Mirror = new Matrix4x4(
            new Vector4(0f, -1f, 0f, 0f),   // Spalte 0: Bild von Unity-x
            new Vector4(0f, 0f, 1f, 0f),    // Spalte 1: Bild von Unity-y
            new Vector4(1f, 0f, 0f, 0f),    // Spalte 2: Bild von Unity-z
            new Vector4(0f, 0f, 0f, 1f));

        // --- Punkte und Richtungen -----------------------------------------

        /// <summary>Punkt oder Richtung von Unity nach real.</summary>
        public static Vector3 PointToReal(Vector3 u) => new Vector3(u.z, -u.x, u.y);

        /// <summary>Punkt oder Richtung von real nach Unity.</summary>
        public static Vector3 PointToUnity(Vector3 r) => new Vector3(-r.y, r.z, r.x);

        /// <summary>Wie <see cref="PointToReal"/>; fuer Richtungen, damit der Aufruf sagt, was er meint.</summary>
        public static Vector3 DirectionToReal(Vector3 u) => PointToReal(u);

        /// <summary>Wie <see cref="PointToUnity"/>.</summary>
        public static Vector3 DirectionToUnity(Vector3 r) => PointToUnity(r);

        /// <summary>Drehachse, Winkelgeschwindigkeit, Moment: von Unity nach real, mit Vorzeichenwechsel.</summary>
        public static Vector3 AxialToReal(Vector3 u) => -PointToReal(u);

        /// <summary>Axialvektor von real nach Unity, mit Vorzeichenwechsel.</summary>
        public static Vector3 AxialToUnity(Vector3 r) => -PointToUnity(r);

        // --- Gelenke ---------------------------------------------------------

        /// <summary>
        /// Gelenkachse nach real: Drehgelenk als Axialvektor, Schubgelenk als
        /// Richtung. Der Gelenkwert bleibt dabei unveraendert.
        /// </summary>
        public static Vector3 JointAxisToReal(Vector3 axis, JointKind kind)
            => kind == JointKind.Revolute ? AxialToReal(axis) : DirectionToReal(axis);

        /// <summary>Kehrwert zu <see cref="JointAxisToReal"/>.</summary>
        public static Vector3 JointAxisToUnity(Vector3 axis, JointKind kind)
            => kind == JointKind.Revolute ? AxialToUnity(axis) : DirectionToUnity(axis);

        // --- Drehungen und Posen -------------------------------------------

        /// <summary>R_real = P * R_unity * P^T, als Quaternion.</summary>
        public static Quaternion RotationToReal(Quaternion u) => new Quaternion(-u.z, u.x, -u.y, u.w);

        /// <summary>Kehrwert zu <see cref="RotationToReal"/>.</summary>
        public static Quaternion RotationToUnity(Quaternion r) => new Quaternion(r.y, -r.z, -r.x, r.w);

        public static Pose PoseToReal(Pose u) => new Pose(PointToReal(u.position), RotationToReal(u.rotation));

        public static Pose PoseToUnity(Pose r) => new Pose(PointToUnity(r.position), RotationToUnity(r.rotation));

        /// <summary>Homogene Matrix: M_real = P * M_unity * P^T.</summary>
        public static Matrix4x4 MatrixToReal(Matrix4x4 u) => Mirror * u * Mirror.transpose;

        /// <summary>Homogene Matrix: M_unity = P^T * M_real * P.</summary>
        public static Matrix4x4 MatrixToUnity(Matrix4x4 r) => Mirror.transpose * r * Mirror;

        // --- Roll, Pitch, Yaw wie im URDF ----------------------------------

        /// <summary>
        /// Roll, Pitch, Yaw in Radiant einer <b>realen</b> Drehung, wie im
        /// URDF: R = Rz(yaw) * Ry(pitch) * Rx(roll), feste Achsen.
        /// Bei Pitch = +-90 Grad ist die Zerlegung nicht eindeutig; dann
        /// gilt yaw = 0 und der Rest steht in roll.
        /// </summary>
        public static Vector3 ToRpy(Quaternion real)
        {
            Matrix4x4 m = Matrix4x4.Rotate(real);
            float sp = Mathf.Clamp(-m.m20, -1f, 1f);
            float pitch = Mathf.Asin(sp);
            float roll, yaw;
            if (Mathf.Abs(sp) < 0.99999f)
            {
                roll = Mathf.Atan2(m.m21, m.m22);
                yaw = Mathf.Atan2(m.m10, m.m00);
            }
            else
            {
                // Kardansperre: R = Ry(pitch) * Rx(roll), also yaw = 0.
                pitch = sp > 0f ? Mathf.PI / 2f : -Mathf.PI / 2f;
                roll = Mathf.Atan2(-m.m12, m.m11);
                yaw = 0f;
            }
            return new Vector3(roll, pitch, yaw);
        }

        /// <summary>Kehrwert zu <see cref="ToRpy"/>; Winkel in Radiant.</summary>
        public static Quaternion FromRpy(Vector3 rpy)
            => Quaternion.AngleAxis(rpy.z * Mathf.Rad2Deg, Vector3.forward)
               * Quaternion.AngleAxis(rpy.y * Mathf.Rad2Deg, Vector3.up)
               * Quaternion.AngleAxis(rpy.x * Mathf.Rad2Deg, Vector3.right);

        // --- Zeichnen ----------------------------------------------------------

        /// <summary>
        /// Die Matrix, mit der ein Rahmen in Unity gezeichnet wird, damit
        /// rot, gruen, blau die <b>realen</b> Achsen x, y, z zeigen.
        /// <paramref name="unityPose"/> ist die Pose in Unity (Welt), etwa
        /// ein Link-Transform. Spalten: rot*vorn, rot*links, rot*oben, Lage.
        /// Das Ergebnis ist ein rechtshaendiges Dreibein in einer
        /// linkshaendigen Welt; das ist Absicht.
        /// </summary>
        public static Matrix4x4 TriadInUnity(Pose unityPose)
        {
            Quaternion r = unityPose.rotation;
            Vector3 p = unityPose.position;
            return new Matrix4x4(
                r * XInUnity,
                r * YInUnity,
                r * ZInUnity,
                new Vector4(p.x, p.y, p.z, 1f));
        }

        /// <summary>
        /// Die realen Achsen x, y, z als lokale Unity-Richtungen eines
        /// Transforms: vorn, links, oben.
        ///
        /// WARUM ALS EIGENE KONSTANTEN
        /// ---------------------------
        /// Fuer alles, was ein Dreibein als Koerper baut statt es mit
        /// <see cref="TriadInUnity"/> zu zeichnen, etwa das greifbare
        /// Werkzeugziel. Befund aus der Brille vom 24.11.: *"das drag tool
        /// ist noch linkshaendig"*. Es hatte rot auf Unity-x gelegt, gruen
        /// auf y, blau auf z. Mit diesen drei Richtungen zeigt ein Koerper
        /// dieselben Achsen wie die Rahmen an Stand 13.
        /// </summary>
        public static readonly Vector3 XInUnity = Vector3.forward;

        /// <summary>Reale y-Achse als lokale Unity-Richtung: links.</summary>
        public static readonly Vector3 YInUnity = Vector3.left;

        /// <summary>Reale z-Achse als lokale Unity-Richtung: oben.</summary>
        public static readonly Vector3 ZInUnity = Vector3.up;

        /// <summary>
        /// Ein rechtshaendiges Dreibein an einem Gelenkrahmen, dessen z auf
        /// der realen Gelenkachse liegt, im positiven Drehsinn (wie DH).
        ///
        /// WARUM NICHT EINFACH <see cref="TriadInUnity"/>
        /// ----------------------------------------------
        /// Weil manche Ketten ihre Rahmen in Unity-Rechnung so gebaut haben,
        /// dass Unity-z die Gelenkachse ist (<c>OpwChain.Build</c>). Deren
        /// reales Bild hat die Achse auf -x, und ein Stand, der sagt "blau
        /// ist die Drehachse", luege dann. Hier wird z deshalb aus der Achse
        /// gesetzt und x aus dem realen x des Rahmens, senkrecht dazu
        /// gelegt. Das ist eine feste Drehung je Rahmen, nicht eine andere
        /// Lage.
        ///
        /// Drehgelenk: Die reale Achse ist ein Axialvektor, in Unity also
        /// <c>-rot * a</c> (siehe oben). Schubgelenk: <c>rot * a</c>.
        /// </summary>
        /// <param name="unityPose">Gelenkrahmen in Unity (Welt).</param>
        /// <param name="unityAxis">Gelenkachse im eigenen Rahmen, Unity-Rechnung.</param>
        public static Matrix4x4 JointTriadInUnity(Pose unityPose, Vector3 unityAxis, JointKind kind)
        {
            Quaternion r = unityPose.rotation;
            Vector3 p = unityPose.position;

            Vector3 z = r * unityAxis.normalized;
            if (kind == JointKind.Revolute) z = -z;
            if (z.sqrMagnitude < 1e-12f) return TriadInUnity(unityPose);
            z.Normalize();

            Vector3 x = Vector3.ProjectOnPlane(r * XInUnity, z);
            if (x.sqrMagnitude < 1e-6f) x = Vector3.ProjectOnPlane(r * YInUnity, z);
            x.Normalize();

            // y = z x x im realen (rechtshaendigen) Sinn. Unitys
            // Vector3.Cross rechnet dieselbe Formel, gezeichnet in der
            // linkshaendigen Welt ist das Bild aber gespiegelt: daher das
            // Minus. Probe: x vorn, z oben ergibt y links.
            Vector3 y = -Vector3.Cross(z, x);

            return new Matrix4x4(x, y, z, new Vector4(p.x, p.y, p.z, 1f));
        }

        /// <summary>
        /// Eine Kette aus Unity in den realen Rahmen: Ursprung, Drehung und
        /// Achse je Gelenk, dazu der Werkzeugpunkt. Gelenkwerte und Grenzen
        /// bleiben, wie sie sind. Fuer jede Stellung q gilt dann
        /// Rahmen_real(q) = P * Rahmen_unity(q) * P^T.
        /// </summary>
        public static SerialChain ChainToReal(SerialChain unity)
        {
            if (unity == null) return null;
            var joints = new ChainJoint[unity.Joints.Length];
            for (int i = 0; i < joints.Length; i++)
            {
                ChainJoint j = unity.Joints[i];
                joints[i] = new ChainJoint
                {
                    Name = j.Name,
                    Kind = j.Kind,
                    OriginPosition = PointToReal(j.OriginPosition),
                    OriginRotation = RotationToReal(j.OriginRotation),
                    Axis = JointAxisToReal(j.Axis, j.Kind),
                    Lower = j.Lower,
                    Upper = j.Upper,
                };
            }
            return new SerialChain
            {
                Joints = joints,
                TcpPosition = PointToReal(unity.TcpPosition),
                TcpRotation = RotationToReal(unity.TcpRotation),
            };
        }
    }
}
