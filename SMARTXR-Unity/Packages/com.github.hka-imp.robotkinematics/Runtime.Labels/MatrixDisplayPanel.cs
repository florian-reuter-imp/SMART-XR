using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SmartXR.Kinematics.Labels
{
    /// <summary>
    /// Zeigt eine Matrix als Tafel im Raum, mit Kopfzeile und der
    /// Moeglichkeit, eine Zeile oder Spalte hervorzuheben.
    ///
    /// WOFUER
    /// ------
    /// Wo Kinematik gelehrt wird, ist die Matrix der Gegenstand selbst. Eine
    /// Folie, die T0_3 = T0_1 · T1_2 · T2_3 behauptet, ueberzeugt erst, wenn
    /// daneben die Zahlen stehen und sich mitbewegen. Und das Hervorheben
    /// einer Spalte ist der Moment, in dem aus „die dritte Spalte ist die
    /// Achse" eine Beobachtung wird.
    ///
    /// Die Tafel baut sich selbst: Canvas im Weltraum, Hintergrund,
    /// Kopfzeile, Gitter. Es gibt also kein Prefab mitzuliefern und keine
    /// Schriftart einzustellen -- ein Bauteil an ein leeres GameObject, und
    /// sie steht.
    ///
    /// WARUM IN DER LABELS-ASSEMBLY
    /// ----------------------------
    /// Sie braucht TextMeshPro und Unitys UI. Der rechnende Teil des Pakets
    /// bleibt davon frei; siehe <see cref="FrameDrawer"/>.
    /// </summary>
    [RequireComponent(typeof(Canvas))]
    public class MatrixDisplayPanel : MonoBehaviour
    {
        /// <summary>
        /// Die Masse der Tafel in Canvas-Einheiten. Die Werte haengen
        /// zusammen: Das Gitter sitzt auf den Ankern unten, und seine
        /// Zellgroesse wird daraus gerechnet. Wer eine Zahl aendert, muss
        /// die anderen mitdenken -- deshalb stehen sie beieinander und
        /// nicht im Code verstreut.
        /// </summary>
        private const float PanelWidth = 400f;
        private const float PanelHeight = 300f;
        private const float GridLeft = 0.03f, GridRight = 0.97f;
        private const float GridBottom = 0.05f, GridTop = 0.85f;
        private const float CellSpacing = 2f;

        [SerializeField] private int rows = 4;
        [SerializeField] private int cols = 4;

        // 0,5 m statt vormals 0,4: Eine Tafel, die in VR aus zwei Metern
        // Abstand noch lesbar sein soll, braucht diese Breite. Der Wert ist
        // die Untergrenze des vorgegebenen Bereichs fuer Bedienflaechen
        // (0,5 bis 1 m) und nicht geraten.
        [Tooltip("Breite der Tafel in Metern. 0,5 bis 1,0 ist in VR lesbar.")]
        [SerializeField] private float worldWidthMeters = 0.5f;

        [SerializeField] private Color cellColor = new Color(0f, 0f, 0f, 0.58f);
        [SerializeField] private Color textColor = Color.white;

        [Tooltip("Nachkommastellen je Zelle.")]
        [SerializeField] private int decimals = 3;

        private TextMeshProUGUI headerText;
        private Image[] cellImages;
        private TextMeshProUGUI[] cellTexts;
        private Transform grid;
        private string format = "F3";

        private void Awake()
        {
            format = "F" + Mathf.Clamp(decimals, 0, 9);
            BuildUI();
            Configure(rows, cols);
        }

        /// <summary>Stellt die Tafel auf eine andere Groesse um.</summary>
        public void Configure(int newRows, int newCols)
        {
            rows = Mathf.Max(1, newRows);
            cols = Mathf.Max(1, newCols);
            RebuildCells();
        }

        public void SetHeader(string text)
        {
            if (headerText != null) headerText.text = text;
        }

        /// <summary>
        /// Schreibt die Zahlen. Passt die Groesse von selbst an, wenn die
        /// Matrix anders aussieht als die Tafel -- eine 6x6-Jacobi-Matrix
        /// und eine 4x4-Transformation sollen dieselbe Tafel benutzen
        /// koennen.
        /// </summary>
        public void SetMatrix(double[,] matrix)
        {
            if (matrix == null) return;

            int rCount = matrix.GetLength(0);
            int cCount = matrix.GetLength(1);

            if (rCount != rows || cCount != cols) Configure(rCount, cCount);
            if (cellTexts == null) return;

            ClearHighlights();

            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    cellTexts[r * cols + c].text = matrix[r, c].ToString(format);
        }

        /// <summary>Dasselbe aus einer Unity-Matrix.</summary>
        public void SetMatrix(Matrix4x4 matrix) => SetMatrix(Rigid4.ToDouble(matrix));

        public void HighlightColumn(int columnIndex, Color color)
        {
            if (cellImages == null || columnIndex < 0 || columnIndex >= cols) return;

            for (int r = 0; r < rows; r++)
                cellImages[r * cols + columnIndex].color = color;
        }

        public void HighlightRow(int rowIndex, Color color)
        {
            if (cellImages == null || rowIndex < 0 || rowIndex >= rows) return;

            for (int c = 0; c < cols; c++)
                cellImages[rowIndex * cols + c].color = color;
        }

        public void ClearHighlights()
        {
            if (cellImages == null) return;

            for (int i = 0; i < cellImages.Length; i++)
                cellImages[i].color = cellColor;
        }

        private void BuildUI()
        {
            var canvas = GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;

            CanvasScaler scaler = GetComponent<CanvasScaler>() ?? gameObject.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 20f;

            if (GetComponent<GraphicRaycaster>() == null)
                gameObject.AddComponent<GraphicRaycaster>();

            var panelRect = GetComponent<RectTransform>();
            panelRect.sizeDelta = new Vector2(PanelWidth, PanelHeight);

            // Von Canvas-Einheiten auf Meter: Die Tafel ist PanelWidth breit
            // und soll worldWidthMeters messen.
            float scale = worldWidthMeters / PanelWidth;
            panelRect.localScale = new Vector3(scale, scale, scale);

            var bg = new GameObject("Hintergrund", typeof(RectTransform), typeof(Image));
            bg.transform.SetParent(transform, false);
            Stretch(bg.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);
            bg.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.35f);

            var header = new GameObject("Kopfzeile", typeof(RectTransform), typeof(TextMeshProUGUI));
            header.transform.SetParent(bg.transform, false);
            Stretch(header.GetComponent<RectTransform>(), new Vector2(0f, 0.88f), Vector2.one);
            headerText = header.GetComponent<TextMeshProUGUI>();
            headerText.alignment = TextAlignmentOptions.Center;
            headerText.fontSize = 16f;
            headerText.color = textColor;
            headerText.text = "Matrix";

            var gridGo = new GameObject("Gitter", typeof(RectTransform), typeof(GridLayoutGroup));
            gridGo.transform.SetParent(bg.transform, false);
            Stretch(gridGo.GetComponent<RectTransform>(),
                    new Vector2(GridLeft, GridBottom), new Vector2(GridRight, GridTop));
            grid = gridGo.transform;
        }

        /// <summary>
        /// Spannt ein RectTransform zwischen zwei Ankern auf, ohne Rand.
        /// Vier Zeilen, die vorher dreimal untereinander standen.
        /// </summary>
        private static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private void RebuildCells()
        {
            if (grid == null) return;

            for (int i = grid.childCount - 1; i >= 0; i--)
                Destroy(grid.GetChild(i).gameObject);

            var gl = grid.GetComponent<GridLayoutGroup>();
            gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            gl.constraintCount = cols;
            gl.spacing = new Vector2(CellSpacing, CellSpacing);

            // Aus den Ankern gerechnet statt aus festen Zahlen. Vorher stand
            // hier 376 und 232 -- die Breite passte zu den Ankern, die Hoehe
            // nicht, und niemand konnte sehen, woher die Zahlen kamen.
            float totalW = PanelWidth * (GridRight - GridLeft);
            float totalH = PanelHeight * (GridTop - GridBottom);

            gl.cellSize = new Vector2(
                (totalW - (cols - 1) * CellSpacing) / cols,
                (totalH - (rows - 1) * CellSpacing) / rows);

            cellImages = new Image[rows * cols];
            cellTexts = new TextMeshProUGUI[rows * cols];

            for (int i = 0; i < rows * cols; i++)
            {
                var cell = new GameObject("Zelle_" + i, typeof(RectTransform), typeof(Image));
                cell.transform.SetParent(grid, false);

                Image img = cell.GetComponent<Image>();
                img.color = cellColor;

                var txtObj = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
                txtObj.transform.SetParent(cell.transform, false);
                Stretch(txtObj.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);

                var txt = txtObj.GetComponent<TextMeshProUGUI>();
                txt.alignment = TextAlignmentOptions.Center;
                txt.fontSize = 12f;
                txt.color = textColor;
                txt.text = 0.0.ToString(format);

                cellImages[i] = img;
                cellTexts[i] = txt;
            }
        }
    }
}
