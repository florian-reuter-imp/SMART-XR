using System.Collections.Generic;
using SmartXR.Kinematics;
using UnityEngine;

namespace SmartXR.Workspace
{
    /// <summary>
    /// Baut aus den Abtastwerten von
    /// <see cref="ReachabilityEnvelope"/> ein Netz.
    ///
    /// Reine Umformung: Punkte hinein, Netz heraus. Keine Szene, kein
    /// Material, kein Editor -- deshalb pruefbar.
    ///
    /// DAS GITTER
    /// ----------
    /// Die Abtastwerte kommen zeilenweise: erst alle Spalten der obersten
    /// Zeile, dann die der naechsten. Die Spalten laufen umlaufend ohne
    /// doppelte Nahtspalte, die letzte schliesst also an die erste an.
    /// Daraus werden Vierecke zwischen je zwei Zeilen, jedes aus zwei
    /// Dreiecken.
    ///
    /// Ein Punkt des Netzes entspricht genau einem Abtastwert, mit gleichem
    /// Index. Das ist Absicht und kostet ein paar ungenutzte Punkte: So
    /// laesst sich ein Dreieck im Netz auf die Richtung zurueckfuehren, aus
    /// der es kam.
    ///
    /// NICHT GEFUNDENE RICHTUNGEN
    /// --------------------------
    /// Wo nichts erreichbar war, steht <see cref="EnvelopeSample.Found"/>
    /// auf falsch. Diese Punkte bleiben im Ursprung liegen, und
    /// <b>jedes Dreieck, das einen davon beruehrt, wird ausgelassen.</b>
    /// Ohne das bekommt das Netz an solchen Stellen eine Delle, die bis in
    /// den Ursprung reicht -- der Fehler sieht aus wie eine Einkerbung im
    /// Arbeitsraum und ist in Wirklichkeit ein Loch im Netz.
    ///
    /// Das Netz darf also Loecher haben. Es ist keine geschlossene Huelle,
    /// sondern die Flaeche ueber den Richtungen, in denen etwas gefunden
    /// wurde.
    ///
    /// EIN NETZBAU FUER ALLES
    /// ----------------------
    /// Die gebackene Huelle (<see cref="Build"/>) und die Schalen aus
    /// <see cref="WorkspaceShells"/> (<see cref="BuildShell"/>, auch
    /// aufgeschnitten) laufen durch denselben Kern. Dazu kommen Gitterlinien
    /// und die Schnittkante fuer <see cref="WorkspaceShellView"/>.
    /// </summary>
    public static class WorkspaceHullMesh
    {
        /// <summary>
        /// Baut das Netz. <paramref name="reuse"/> wird geleert und neu
        /// gefuellt, wenn es uebergeben wird -- sonst entsteht ein neues.
        /// </summary>
        /// <param name="samples">
        /// Zeilenweise, genau <paramref name="meridians"/> *
        /// <paramref name="parallels"/> Eintraege.
        /// </param>
        /// <param name="meridians">Spalten des Gitters.</param>
        /// <param name="parallels">Zeilen des Gitters.</param>
        /// <param name="closePoles">
        /// Deckel an den beiden Polen. Die Pole werden nicht abgetastet (dort
        /// fielen alle Spalten zusammen), ihre Weite wird also aus der
        /// angrenzenden Zeile gemittelt -- <b>geschaetzt, nicht gemessen.</b>
        /// Ohne Deckel bleibt das Netz oben und unten offen; die gebackenen
        /// Huellen im Projekt sind so entstanden.
        /// </param>
        public static Mesh Build(
            EnvelopeSample[] samples, int meridians, int parallels,
            bool closePoles = true, Mesh reuse = null)
        {
            if (samples == null) throw new System.ArgumentNullException(nameof(samples));
            if (meridians < 3)
                throw new System.ArgumentOutOfRangeException(nameof(meridians), "Mindestens drei Spalten.");
            if (parallels < 2)
                throw new System.ArgumentOutOfRangeException(nameof(parallels), "At least two rows.");
            if (samples.Length != meridians * parallels)
                throw new System.ArgumentException(
                    $"{samples.Length} samples do not fit a grid of "
                    + $"{meridians} x {parallels} = {meridians * parallels}.",
                    nameof(samples));

            var dirs = new Vector3[samples.Length];
            var radii = new float[samples.Length];
            var found = new bool[samples.Length];
            for (int i = 0; i < samples.Length; i++)
            {
                dirs[i] = samples[i].Direction;
                radii[i] = samples[i].Radius;
                found[i] = samples[i].Found;
            }

            return BuildCore(dirs, radii, found, meridians, parallels,
                             closePoles, capsNeedFullRow: false, cutHalf: false,
                             reuse, "Workspace hull", Vector3.zero);
        }

        /// <summary>
        /// Netz einer Schale aus Weiten je Richtung, ohne EnvelopeSample.
        /// Gefunden heisst hier: Weite groesser 0. So liefert
        /// <see cref="WorkspaceShells"/> beide Schalen, die aeussere und die
        /// Grenze des Innenlochs.
        /// </summary>
        /// <param name="directions">Zeilenweise wie <see cref="ReachabilityEnvelope.GridDirections"/>.</param>
        /// <param name="radii">Weite je Richtung, 0 oder kleiner fuer nicht gefunden.</param>
        /// <param name="capsNeedFullRow">
        /// Deckel nur, wenn die ganze Randzeile gefunden ist. Fuer die
        /// Innenschale: Ein Deckel ueber einer lueckenhaften Zeile waere geraten.
        /// </param>
        /// <param name="cutHalf">
        /// Nur die Haelfte mit z &gt;= 0 (siehe <see cref="KeepsColumn"/>), fuer
        /// den aufgeschnittenen Blick.
        /// </param>
        /// <param name="center">
        /// Ausgangspunkt der Strahlen. Fuer den Hohlraum um die Schulter
        /// dessen Mitte; fuer den Schnitt muss er auf der Hochachse liegen
        /// (z = 0).
        /// </param>
        public static Mesh BuildShell(
            Vector3[] directions, float[] radii, int meridians, int parallels,
            bool closePoles, bool capsNeedFullRow, bool cutHalf, Mesh reuse = null,
            Vector3 center = default)
        {
            Pruefen(directions, radii, meridians, parallels);

            var found = new bool[radii.Length];
            for (int i = 0; i < radii.Length; i++) found[i] = radii[i] > 0f;

            return BuildCore(directions, radii, found, meridians, parallels,
                             closePoles, capsNeedFullRow, cutHalf, reuse,
                             cutHalf ? "Workspace shell (cut)" : "Workspace shell", center);
        }

        /// <summary>
        /// Ob die Viereckspalte <paramref name="col"/> (zwischen col und
        /// col+1) im aufgeschnittenen Netz bleibt. Es bleibt die Haelfte mit
        /// z &gt;= 0. Bei gerader Spaltenzahl liegt der Schnitt genau auf den
        /// Spalten 0 und meridians/2, also in der Ebene z = 0 durch die
        /// Hochachse.
        /// </summary>
        public static bool KeepsColumn(int col, int meridians) => col < meridians / 2;

        private static void Pruefen(Vector3[] directions, float[] radii, int meridians, int parallels)
        {
            if (directions == null) throw new System.ArgumentNullException(nameof(directions));
            if (radii == null) throw new System.ArgumentNullException(nameof(radii));
            if (meridians < 3)
                throw new System.ArgumentOutOfRangeException(nameof(meridians), "At least three columns.");
            if (parallels < 2)
                throw new System.ArgumentOutOfRangeException(nameof(parallels), "At least two rows.");
            if (directions.Length != meridians * parallels || radii.Length != directions.Length)
                throw new System.ArgumentException(
                    $"{directions.Length} directions and {radii.Length} radii do not fit "
                    + $"a grid of {meridians} x {parallels} = {meridians * parallels}.");
        }

        /// <summary>
        /// Der eine Netzbau fuer Huelle und Schalen. Ein Punkt je Richtung mit
        /// gleichem Index, Dreiecke nur zwischen gefundenen Punkten.
        /// </summary>
        private static Mesh BuildCore(
            Vector3[] dirs, float[] radii, bool[] found, int meridians, int parallels,
            bool closePoles, bool capsNeedFullRow, bool cutHalf, Mesh reuse, string name,
            Vector3 center)
        {
            var vertices = new List<Vector3>(dirs.Length + 2);
            for (int i = 0; i < dirs.Length; i++)
                vertices.Add(center + (found[i] ? dirs[i] * radii[i] : Vector3.zero));

            var tris = new List<int>(6 * meridians * (parallels - 1));

            for (int row = 0; row < parallels - 1; row++)
            {
                for (int col = 0; col < meridians; col++)
                {
                    if (cutHalf && !KeepsColumn(col, meridians)) continue;

                    int next = (col + 1) % meridians;

                    int a = row * meridians + col;
                    int b = row * meridians + next;
                    int c = (row + 1) * meridians + next;
                    int d = (row + 1) * meridians + col;

                    bool okA = found[a], okB = found[b];
                    bool okC = found[c], okD = found[d];

                    // Jedes Dreieck einzeln pruefen: Von einem Viereck, dem
                    // eine Ecke fehlt, bleibt immer noch eines der beiden
                    // Dreiecke brauchbar.
                    if (okA && okB && okD) { tris.Add(a); tris.Add(b); tris.Add(d); }
                    if (okB && okC && okD) { tris.Add(b); tris.Add(c); tris.Add(d); }
                }
            }

            if (closePoles)
            {
                AddCap(radii, found, vertices, tris, meridians, 0, true, capsNeedFullRow,
                       cutHalf, center);
                AddCap(radii, found, vertices, tris, meridians, parallels - 1, false,
                       capsNeedFullRow, cutHalf, center);
            }

            Mesh mesh = reuse ?? new Mesh();
            mesh.Clear();
            mesh.name = name;

            // UInt16 traegt bis 65535 Punkte. Das Gitter des Projekts hat
            // 1152; erst ab etwa 255 x 255 wird UInt32 noetig.
            mesh.indexFormat = vertices.Count > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;

            mesh.SetVertices(vertices);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Deckel an einem Pol, aus der angrenzenden Zeile gemittelt. Fehlt
        /// die ganze Zeile, entsteht kein Deckel.
        /// </summary>
        private static void AddCap(
            float[] radii, bool[] found, List<Vector3> vertices, List<int> tris,
            int meridians, int row, bool up, bool needFullRow, bool cutHalf, Vector3 center)
        {
            float radius = PoleRadius(radii, found, meridians, row, needFullRow);
            if (radius <= 0f) return;

            int pole = vertices.Count;
            vertices.Add(center + new Vector3(0f, up ? radius : -radius, 0f));

            for (int col = 0; col < meridians; col++)
            {
                if (cutHalf && !KeepsColumn(col, meridians)) continue;

                int next = (col + 1) % meridians;
                int a = row * meridians + col;
                int b = row * meridians + next;

                if (!found[a] || !found[b]) continue;

                // Am oberen Pol laeuft die Wicklung andersherum als am
                // unteren, sonst zeigt einer der beiden Deckel nach innen.
                if (up) { tris.Add(pole); tris.Add(b); tris.Add(a); }
                else { tris.Add(pole); tris.Add(a); tris.Add(b); }
            }
        }

        /// <summary>
        /// Weite am Pol, gemittelt aus der Randzeile; 0 heisst: kein Deckel.
        /// </summary>
        private static float PoleRadius(float[] radii, bool[] found, int meridians,
                                        int row, bool needFullRow)
        {
            float sum = 0f;
            int count = 0;
            for (int col = 0; col < meridians; col++)
            {
                int i = row * meridians + col;
                if (!found[i]) continue;
                sum += radii[i];
                count++;
            }

            if (count == 0 || (needFullRow && count < meridians)) return 0f;
            return sum / count;
        }

        /// <summary>
        /// Gitterlinien auf einer Schale (MeshTopology.Lines): jede Zeile und
        /// jede <paramref name="meridianStep"/>-te Spalte. Ohne Licht ist eine
        /// durchscheinende Flaeche nur ein Farbschleier, die Linien geben ihr
        /// die Form. Gefunden heisst Weite groesser 0.
        /// </summary>
        public static Mesh BuildWireframe(
            Vector3[] directions, float[] radii, int meridians, int parallels,
            bool cutHalf, int meridianStep = 2, Mesh reuse = null, int parallelStep = 1,
            Vector3 center = default)
        {
            Pruefen(directions, radii, meridians, parallels);
            if (meridianStep < 1) meridianStep = 1;
            if (parallelStep < 1) parallelStep = 1;

            var vertices = new List<Vector3>(directions.Length);
            for (int i = 0; i < directions.Length; i++)
                vertices.Add(center + (radii[i] > 0f ? directions[i] * radii[i] : Vector3.zero));

            var lines = new List<int>(4 * directions.Length);
            for (int row = 0; row < parallels; row++)
            {
                for (int col = 0; col < meridians; col++)
                {
                    int a = row * meridians + col;

                    // Breitenlinien nur jede parallelStep-te Zeile, von der
                    // Mitte aus gezaehlt, damit der Aequator dabei ist.
                    bool zeileZeigen = (row - parallels / 2) % parallelStep == 0;
                    if (zeileZeigen && (!cutHalf || KeepsColumn(col, meridians)))
                    {
                        int b = row * meridians + (col + 1) % meridians;
                        if (radii[a] > 0f && radii[b] > 0f) { lines.Add(a); lines.Add(b); }
                    }

                    // Spalte 0 und meridians/2 sind die Schnittkanten und
                    // bleiben auch im aufgeschnittenen Netz.
                    bool spalteBleibt = !cutHalf || col <= meridians / 2;
                    if (row < parallels - 1 && col % meridianStep == 0 && spalteBleibt)
                    {
                        int d = (row + 1) * meridians + col;
                        if (radii[a] > 0f && radii[d] > 0f) { lines.Add(a); lines.Add(d); }
                    }
                }
            }

            Mesh mesh = reuse ?? new Mesh();
            mesh.Clear();
            mesh.name = cutHalf ? "Workspace wireframe (cut)" : "Workspace wireframe";
            mesh.indexFormat = vertices.Count > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetIndices(lines, MeshTopology.Lines, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Die Schnittkante in der Ebene z = 0 als Linienzuege: Spalte 0 von
        /// oben nach unten, dann Spalte meridians/2 von unten nach oben, ueber
        /// die Pole verbunden. Wo ein Strahl nichts fand, reisst der Zug ab.
        /// Nur bei gerader Spaltenzahl liegt das genau in der Ebene.
        /// </summary>
        /// <param name="closePoles">Wie beim Netz: Pole mitnehmen.</param>
        /// <param name="capsNeedFullRow">Wie beim Netz: Pol nur bei voller Randzeile.</param>
        public static List<Vector3[]> SectionPolylines(
            Vector3[] directions, float[] radii, int meridians, int parallels,
            bool closePoles, bool capsNeedFullRow, Vector3 center = default)
        {
            Pruefen(directions, radii, meridians, parallels);

            var found = new bool[radii.Length];
            for (int i = 0; i < radii.Length; i++) found[i] = radii[i] > 0f;

            float oben = closePoles ? PoleRadius(radii, found, meridians, 0, capsNeedFullRow) : 0f;
            float unten = closePoles
                ? PoleRadius(radii, found, meridians, parallels - 1, capsNeedFullRow)
                : 0f;

            var pfad = new List<Vector3>();
            var gueltig = new List<bool>();
            void Dazu(Vector3 p, bool ok) { pfad.Add(center + p); gueltig.Add(ok); }

            int halb = meridians / 2;
            Dazu(new Vector3(0f, oben, 0f), oben > 0f);
            for (int row = 0; row < parallels; row++)
            {
                int i = row * meridians;
                Dazu(found[i] ? directions[i] * radii[i] : Vector3.zero, found[i]);
            }
            Dazu(new Vector3(0f, -unten, 0f), unten > 0f);
            for (int row = parallels - 1; row >= 0; row--)
            {
                int i = row * meridians + halb;
                Dazu(found[i] ? directions[i] * radii[i] : Vector3.zero, found[i]);
            }
            Dazu(new Vector3(0f, oben, 0f), oben > 0f);

            var zuege = new List<Vector3[]>();
            var stueck = new List<Vector3>();
            for (int k = 0; k <= pfad.Count; k++)
            {
                if (k < pfad.Count && gueltig[k]) { stueck.Add(pfad[k]); continue; }
                if (stueck.Count >= 2) zuege.Add(stueck.ToArray());
                stueck.Clear();
            }
            return zuege;
        }

        /// <summary>
        /// Das eingeschlossene Volumen in Kubikmetern, als Summe der
        /// Tetraeder vom Ursprung zu jedem Dreieck.
        ///
        /// WARUM DAS EINE SINNVOLLE ZAHL IST
        /// ---------------------------------
        /// Sie macht zwei Huellen vergleichbar: derselbe Roboter mit und
        /// ohne Achsgrenzen, oder "erreichbar" gegen "geschickt". Dass die
        /// zweite Zahl kleiner ist, ist der ganze Lehrinhalt -- und so steht
        /// sie als Zahl da und nicht als Behauptung.
        ///
        /// Bei einem Netz mit Loechern ist sie nur ein Richtwert: Was kein
        /// Dreieck hat, traegt nichts bei.
        /// </summary>
        public static float EnclosedVolume(Mesh mesh)
        {
            if (mesh == null) return 0f;

            Vector3[] v = mesh.vertices;
            int[] t = mesh.triangles;

            double sum = 0.0;
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                sum += Vector3.Dot(a, Vector3.Cross(b, c)) / 6.0;
            }

            return (float)System.Math.Abs(sum);
        }
    }
}
