using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Starre Transformationen als 4x4-Matrix in <c>double[,]</c>, dazu die
    /// Umrechnung nach Unity und zurueck.
    ///
    /// WOFUER UEBERHAUPT 4x4-MATRIZEN
    /// ------------------------------
    /// Das Paket rechnet sonst mit <see cref="Pose"/>, also Lage und Drehung
    /// getrennt. Das ist handlicher und zahlenmaessig stabiler. Wo aber
    /// Kinematik gelehrt wird, ist die 4x4-Matrix der Gegenstand selbst:
    /// Eine Folie, die T0_3 = T0_1 * T1_2 * T2_3 zeigt, braucht die Matrizen
    /// und nicht ein Paar aus Vektor und Quaternion.
    ///
    /// Deshalb <c>double</c> und nicht <c>float</c>: Ein Produkt aus sechs
    /// Matrizen sammelt Fehler, und auf einer Tafel soll in der letzten
    /// Spalte nicht 0,49999 stehen.
    ///
    /// WOHER DAS KOMMT
    /// ---------------
    /// Diese Hilfen lagen im Anwendungsprojekt in <c>KR10Kinematics</c>
    /// -- einer Klasse, die drei Dinge unter einem Namen
    /// vereinte, der nur zu einem passte: die Masse eines KUKA KR 10, eine
    /// allgemeine DH-Vorwaertskinematik und diese voellig roboterfreien
    /// Matrizenhilfen. Elf Dateien benutzten sie, die meisten nur fuer
    /// <c>ToMatrix4x4</c> und <c>WrapToPi</c> -- und schleppten die Masse
    /// eines bestimmten Roboters mit, nur um eine Matrix umzurechnen.
    /// </summary>
    public static class Rigid4
    {
        /// <summary>Die Einheitsmatrix.</summary>
        public static double[,] Identity()
        {
            var m = new double[4, 4];
            m[0, 0] = m[1, 1] = m[2, 2] = m[3, 3] = 1.0;
            return m;
        }

        /// <summary>
        /// Produkt zweier 4x4-Matrizen.
        ///
        /// Leitet an <see cref="SmallMatrix.Multiply"/> weiter, statt die
        /// Schleife ein zweites Mal hinzuschreiben. Eine eigene
        /// 4x4-Multiplikation waere ein paar Nanosekunden schneller und eine
        /// zweite Wahrheit -- und bei zwei Wahrheiten weicht irgendwann eine
        /// ab.
        /// </summary>
        public static double[,] Mul(double[,] a, double[,] b) => SmallMatrix.Multiply(a, b);

        /// <summary>
        /// Kehrmatrix einer <b>starren</b> Transformation, also einer aus
        /// Drehung und Verschiebung ohne Skalierung oder Scherung.
        ///
        /// Fuer [R p; 0 1] ist das [Rᵀ, -Rᵀp; 0 1] -- ohne jede Division.
        /// Das ist nicht nur schneller als eine allgemeine Inversion,
        /// sondern auch genauer: Es gibt keinen Pivot, der klein werden
        /// koennte.
        ///
        /// <b>Die Voraussetzung wird nicht geprueft.</b> Auf einer Matrix
        /// mit Skalierung liefert die Formel stillschweigend Unsinn. Fuer
        /// alles andere gibt es <see cref="SmallMatrix.TryInvert"/>.
        /// </summary>
        public static double[,] InverseRigid(double[,] t)
        {
            double[,] r = Identity();

            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    r[i, j] = t[j, i];

            for (int i = 0; i < 3; i++)
                r[i, 3] = -(r[i, 0] * t[0, 3] + r[i, 1] * t[1, 3] + r[i, 2] * t[2, 3]);

            return r;
        }

        /// <summary>Nach Unity, mit Verlust auf <c>float</c>.</summary>
        public static Matrix4x4 ToMatrix4x4(double[,] d)
        {
            var m = new Matrix4x4();
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                    m[r, c] = (float)d[r, c];
            return m;
        }

        /// <summary>Aus Unity.</summary>
        public static double[,] ToDouble(Matrix4x4 m)
        {
            var d = new double[4, 4];
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                    d[r, c] = m[r, c];
            return d;
        }

        /// <summary>Die Verschiebung, also die vierte Spalte.</summary>
        public static Vector3 Position(double[,] t) =>
            new Vector3((float)t[0, 3], (float)t[1, 3], (float)t[2, 3]);

        /// <summary>
        /// Die dritte Spalte der Drehung. Bei Denavit-Hartenberg ist das die
        /// Achse des naechsten Gelenks -- der Grund, warum diese eine Spalte
        /// einen eigenen Namen verdient.
        /// </summary>
        public static Vector3 AxisZ(double[,] t) =>
            new Vector3((float)t[0, 2], (float)t[1, 2], (float)t[2, 2]);

        /// <summary>Die erste Spalte der Drehung.</summary>
        public static Vector3 AxisX(double[,] t) =>
            new Vector3((float)t[0, 0], (float)t[1, 0], (float)t[2, 0]);

        /// <summary>Die zweite Spalte der Drehung.</summary>
        public static Vector3 AxisY(double[,] t) =>
            new Vector3((float)t[0, 1], (float)t[1, 1], (float)t[2, 1]);

        /// <summary>
        /// Baut eine starre Transformation aus einer Unity-Pose. Bequemer
        /// als der Weg ueber <see cref="Matrix4x4.TRS"/>, wenn die Skalierung
        /// ohnehin eins ist.
        /// </summary>
        public static double[,] FromPose(Pose pose) =>
            ToDouble(Matrix4x4.TRS(pose.position, pose.rotation, Vector3.one));

        /// <summary>
        /// Zurueck zur Pose. Die Drehung wird aus den Spalten gelesen; ist
        /// die Matrix nicht orthogonal, kommt die naechstgelegene Drehung
        /// heraus.
        /// </summary>
        public static Pose ToPose(double[,] t)
        {
            Quaternion rot = Quaternion.LookRotation(AxisZ(t), AxisY(t));
            return new Pose(Position(t), rot);
        }
    }
}
