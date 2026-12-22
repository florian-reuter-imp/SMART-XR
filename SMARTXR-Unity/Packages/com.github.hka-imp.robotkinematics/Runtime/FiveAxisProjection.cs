using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Bauform eines Fünfachsers: eine Drehung um die Hochachse, drei
    /// zueinander parallele Nickgelenke, eine Drehung um die Werkzeugachse.
    /// Der SO-101 ist so gebaut, viele kleine Arme ebenso.
    /// </summary>
    public struct FiveAxisStructure
    {
        /// <summary>Achse des ersten Gelenks — sie dreht die Arbeitsebene.</summary>
        public Vector3 Up;

        /// <summary>
        /// Normale der Arbeitsebene in der Nullstellung, also die gemeinsame
        /// Richtung der Nickgelenke.
        /// </summary>
        public Vector3 PlaneNormalAtZero;

        /// <summary>
        /// Seitlicher Versatz der Kette gegenüber der Achse des ersten
        /// Gelenks. Ist er nicht null, läuft der Arm neben seiner Drehachse.
        /// </summary>
        public float LateralOffset;

        /// <summary>Punkt auf der Achse des ersten Gelenks.</summary>
        public Vector3 FirstAxisPoint;
    }

    /// <summary>
    /// Was ein Fünfachser von einer gewünschten Pose halten kann — und was
    /// nicht.
    /// </summary>
    public struct FiveAxisProjectionResult
    {
        /// <summary>Ob die Lage überhaupt im Arbeitsbereich liegen kann.</summary>
        public bool PositionReachable;

        /// <summary>Die nächstgelegene Pose, die der Arm einnehmen kann.</summary>
        public Pose Achievable;

        /// <summary>
        /// Wie weit die gewünschte Anfahrrichtung aus der Arbeitsebene zeigt,
        /// in Grad. Das ist genau die Drehung, die dem Arm fehlt — und das
        /// Maß, das man am Griff anzeigen sollte.
        /// </summary>
        public float DroppedYawDegrees;

        /// <summary>Winkel des ersten Gelenks, der zu dieser Lage gehört.</summary>
        public float FirstJointAngle;

        /// <summary>
        /// Die Wunschrichtung steht fast senkrecht auf der Arbeitsebene. Dann
        /// ist die Projektion unbestimmt; es bleibt bei der bisherigen
        /// Anfahrrichtung.
        /// </summary>
        public bool Degenerate;
    }

    /// <summary>
    /// Ein Arm mit fünf Gelenken kann keine beliebige Pose einnehmen: Es
    /// fehlt eine Drehung. Diese Klasse sagt, welche — und liefert die
    /// nächstgelegene erreichbare Pose.
    ///
    /// <b>Warum genau eine Drehung fehlt.</b> Das erste Gelenk dreht die
    /// Arbeitsebene, die drei Nickgelenke bewegen das Werkzeug <em>in</em>
    /// dieser Ebene, das fünfte rollt um die Werkzeugachse. Erreichbar sind
    /// damit Position (3), Nicken (1) und Rollen (1). Nicht frei wählbar ist
    /// die Gierung des Werkzeugs: Das erste Gelenk richtet die Ebene auf den
    /// Zielpunkt aus, womit die Gierung feststeht. Anders gesagt — man kann
    /// das Werkzeug nicht um die Senkrechte drehen, <em>ohne den Punkt zu
    /// bewegen</em>.
    ///
    /// <b>Wofür das gut ist.</b> Statt eine unerfüllbare Pose an den Löser zu
    /// geben und eine nichtssagende Fehlermeldung zu bekommen, rechnet man
    /// vorher aus, was davon übrig bleibt. Das lässt sich anzeigen: Hier
    /// steht das Werkzeug wirklich, und so weit liegt dein Wunsch daneben.
    ///
    /// <b>Voraussetzung an den Werkzeugpunkt.</b> Er muss auf der Rollachse
    /// liegen, sonst verschiebt das Rollen ihn und die Zerlegung gilt nicht
    /// mehr. <see cref="TryAnalyze"/> prüft das.
    /// </summary>
    public static class FiveAxisProjection
    {
        /// <summary>Wie weit Achsen abweichen dürfen, um als parallel zu gelten.</summary>
        public const float AxisTolerance = 0.02f;

        /// <summary>
        /// Liest die Bauform aus der Kette. Falsch, wenn es kein Fünfachser
        /// der beschriebenen Art ist.
        /// </summary>
        public static bool TryAnalyze(SerialChain chain, Pose basis,
                                      out FiveAxisStructure structure, out string problem)
        {
            structure = default;
            problem = null;

            if (chain == null || chain.Dof != 5)
            {
                problem = $"Kette hat {chain?.Dof ?? 0} Gelenke, erwartet sind fünf.";
                return false;
            }

            for (int i = 0; i < 5; i++)
                if (chain.Joints[i].Kind != JointKind.Revolute)
                {
                    problem = $"Gelenk {i + 1} ist kein Drehgelenk.";
                    return false;
                }

            var zero = new float[5];
            var origins = new Vector3[5];
            var axes = new Vector3[5];
            Pose tcp = chain.Frames(zero, basis, origins, axes);

            Vector3 up = axes[0].normalized;
            Vector3 n = axes[1].normalized;

            if (Mathf.Abs(Vector3.Dot(up, n)) > 0.1f)
            {
                problem = "The second joint is not perpendicular to the first.";
                return false;
            }

            for (int i = 2; i <= 3; i++)
                if (1f - Mathf.Abs(Vector3.Dot(axes[i].normalized, n)) > AxisTolerance)
                {
                    problem = $"Joint {i + 1} is not parallel to joint 2.";
                    return false;
                }

            // Das fünfte Gelenk muss entlang des Werkzeugs zeigen, und der
            // Werkzeugpunkt muss auf dieser Achse liegen — sonst verschiebt
            // das Rollen ihn.
            Vector3 roll = axes[4].normalized;
            Vector3 toTcp = tcp.position - origins[4];
            if (toTcp.magnitude > 1e-4f &&
                1f - Mathf.Abs(Vector3.Dot(roll, toTcp.normalized)) > AxisTolerance)
            {
                problem = "The tool point lies off the roll axis of the fifth joint.";
                return false;
            }

            structure = new FiveAxisStructure
            {
                Up = up,
                PlaneNormalAtZero = n,
                FirstAxisPoint = origins[0],
                LateralOffset = Vector3.Dot(tcp.position - origins[0], n)
            };
            return true;
        }

        /// <summary>
        /// Die nächstgelegene Pose, die der Arm einnehmen kann.
        /// </summary>
        /// <param name="desired">Wunschpose im selben Rahmen wie <paramref name="basis"/>.</param>
        /// <param name="approachAxis">
        /// Welche Achse des Werkzeugs die Anfahrrichtung ist. Nach Konvention
        /// die Z-Achse.
        /// </param>
        /// <param name="preferredFirstJointDegrees">
        /// Bisherige Stellung des ersten Gelenks. Taugen beide Arbeitsebenen
        /// gleich gut, wird die genommen, die näher daran liegt.
        /// </param>
        public static FiveAxisProjectionResult Project(in FiveAxisStructure structure,
                                                       Pose desired,
                                                       Vector3 approachAxis = default,
                                                       float preferredFirstJointDegrees = 0f)
        {
            if (approachAxis == default) approachAxis = Vector3.forward;

            var result = new FiveAxisProjectionResult { Achievable = desired };

            // 1) Welche Arbeitsebene gehört zu dieser Position? Gesucht ist
            //    der Winkel des ersten Gelenks, bei dem der Zielpunkt im
            //    seitlich versetzten Arbeitsfeld liegt.
            Vector3 w = desired.position - structure.FirstAxisPoint;
            Vector3 n0 = structure.PlaneNormalAtZero;
            Vector3 m0 = Vector3.Cross(structure.Up, n0).normalized;

            float a = Vector3.Dot(w, n0);
            float b = Vector3.Dot(w, m0);
            float radius = Mathf.Sqrt(a * a + b * b);

            if (radius < Mathf.Abs(structure.LateralOffset) - 1e-4f)
            {
                // Der Punkt liegt innerhalb des Zylinders, den der seitliche
                // Versatz freilässt.
                result.PositionReachable = false;
                return result;
            }

            result.PositionReachable = true;

            // a cos(q1) + b sin(q1) = Versatz, also q1 = atan2(b, a) ± acos(Versatz / Radius).
            // Das sind die beiden Arbeitsebenen durch den Zielpunkt: Arm nach
            // vorn und Arm nach hinten. Ohne seitlichen Versatz fallen sie
            // zusammen, mit Versatz nicht — deshalb muss gewaehlt werden.
            float phase = Mathf.Atan2(b, a);
            float inner = radius > 1e-6f
                ? Mathf.Clamp(structure.LateralOffset / radius, -1f, 1f)
                : 0f;
            float spread = Mathf.Acos(inner);

            Vector3 approach = (desired.rotation * approachAxis).normalized;

            // Von beiden Ebenen die nehmen, die zur Wunschrichtung passt —
            // sie verliert am wenigsten. Bei gleicher Eignung entscheidet die
            // Naehe zur bisherigen Stellung, damit der Arm nicht umschlaegt.
            float best = 0f, bestOut = float.MaxValue;
            for (int k = 0; k < 2; k++)
            {
                float candidate = k == 0 ? phase - spread : phase + spread;
                float outside = Mathf.Abs(Vector3.Dot(approach, Rotate(n0, structure.Up, candidate)));

                bool better = outside < bestOut - 1e-3f;
                bool asGood = Mathf.Abs(outside - bestOut) <= 1e-3f &&
                              Mathf.Abs(Mathf.DeltaAngle(candidate * Mathf.Rad2Deg, preferredFirstJointDegrees)) <
                              Mathf.Abs(Mathf.DeltaAngle(best * Mathf.Rad2Deg, preferredFirstJointDegrees));

                if (k == 0 || better || asGood) { best = candidate; bestOut = outside; }
            }

            result.FirstJointAngle = best;

            // 2) Normale der Arbeitsebene für diesen Winkel.
            Vector3 n = Rotate(n0, structure.Up, result.FirstJointAngle);

            // 3) Die Anfahrrichtung muss in der Ebene liegen. Der Anteil
            //    entlang der Normalen ist genau die fehlende Gierung.
            float outOfPlane = Vector3.Dot(approach, n);
            result.DroppedYawDegrees = Mathf.Asin(Mathf.Clamp(Mathf.Abs(outOfPlane), 0f, 1f)) * Mathf.Rad2Deg;

            Vector3 inPlane = approach - outOfPlane * n;
            if (inPlane.sqrMagnitude < 1e-6f)
            {
                // Die Wunschrichtung steht senkrecht auf der Ebene: Jede
                // Richtung in der Ebene wäre gleich weit entfernt.
                result.Degenerate = true;
                return result;
            }

            inPlane.Normalize();

            // 4) Die kleinste Drehung, die die Anfahrrichtung in die Ebene
            //    legt. Sie lässt das Rollen um die Werkzeugachse so weit wie
            //    möglich unberührt.
            Quaternion correction = Quaternion.FromToRotation(approach, inPlane);
            result.Achievable = new Pose(desired.position, correction * desired.rotation);
            return result;
        }

        private static Vector3 Rotate(Vector3 v, Vector3 axis, float radians)
            => Quaternion.AngleAxis(radians * Mathf.Rad2Deg, axis) * v;
    }
}
