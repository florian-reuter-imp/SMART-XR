using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using SmartXR.Showcase;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace SmartXR.RobotImport.Tests
{
    /// <summary>
    /// Acceptance tests for the local robot library (A6 and A7 in
    /// the library test import).
    ///
    /// They need the imported library under <c>Assets/Robots/Prefabs</c>,
    /// which is local data and never in the repository. Without it both
    /// tests are ignored, not failed: a fresh clone has no library, and
    /// that is correct.
    /// </summary>
    public class BibliothekTests
    {
        private const string LibraryFolder = "Assets/Robots/Prefabs";

        /// <summary>Optional cap for A7 (environment variable), 0 or unset = all robots.</summary>
        private const string LimitVariable = "SMARTXR_A7_LIMIT";

        private static List<GameObject> LibraryPrefabs()
        {
            var list = new List<GameObject>();
#if UNITY_EDITOR
            if (!AssetDatabase.IsValidFolder(LibraryFolder)) return list;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { LibraryFolder }))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (go != null) list.Add(go);
            }
#endif
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return list;
        }

        private static void IgnoreWithoutLibrary(List<GameObject> prefabs)
        {
            if (prefabs.Count == 0)
                Assert.Ignore($"No robot library under {LibraryFolder}. Import it first "
                              + "(docs/Roboter-holen.md); without it there is nothing to test.");
        }

        private static void WriteReport(string file, string text)
        {
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "RobotImportLogs");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, file), text);
        }

        /// <summary>
        /// A6: the catalogue of the library station lists every robot of the
        /// library plus the models shipped with the Showcase.
        ///
        /// The catalogue lives in <c>ShowcaseIntegration</c>, which sits in
        /// Assembly-CSharp and cannot be referenced from here; it is reached
        /// by reflection. A project without it ignores this test.
        /// </summary>
        [UnityTest]
        public IEnumerator A6_KatalogListetDieBibliothek()
        {
            List<GameObject> prefabs = LibraryPrefabs();
            IgnoreWithoutLibrary(prefabs);

            yield return ShowcaseRobots.Load();

            Type integration = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("SmartXR.Showcase.Integration.ShowcaseIntegration", false))
                .FirstOrDefault(t => t != null);
            if (integration == null)
                Assert.Ignore("ShowcaseIntegration is not part of this project.");

            const BindingFlags Static = BindingFlags.NonPublic | BindingFlags.Static;
            integration.GetField("bibliothek", Static)?.SetValue(null, null);
            integration.GetField("bibliothekVollstaendig", Static)?.SetValue(null, false);
            MethodInfo bibliothek = integration.GetMethod("Bibliothek", Static);
            Assert.IsNotNull(bibliothek, "ShowcaseIntegration.Bibliothek() not found; was it renamed?");

            // Seit dem 23.11. liefert Bibliothek() Eintraege mit Name und
            // Pfad statt geladener Prefabs (RobotLibraryIndex.Model); gelesen
            // wird deshalb der Name, ueber Reflexion wie der Rest hier.
            var catalogue = ((IEnumerable)bibliothek.Invoke(null, null)).Cast<object>().ToArray();
            var names = new HashSet<string>(catalogue.Select(EntryName), StringComparer.OrdinalIgnoreCase);

            var withBodies = prefabs.Where(p => p.GetComponentInChildren<ArticulationBody>(true) != null).ToList();
            var missing = withBodies.Where(p => !names.Contains(p.name)).Select(p => p.name).ToList();
            var expected = new HashSet<string>(withBodies.Select(p => p.name), StringComparer.OrdinalIgnoreCase);
            foreach (string shipped in ShowcaseRobots.Names) expected.Add(shipped);

            var sb = new StringBuilder();
            sb.AppendLine($"library prefabs: {prefabs.Count}, with Articulation Body: {withBodies.Count}");
            sb.AppendLine($"shipped (Resources/bundle): {ShowcaseRobots.Names.Count} ({ShowcaseRobots.Origin})");
            sb.AppendLine($"catalogue entries: {catalogue.Length}, expected: {expected.Count}");
            sb.AppendLine($"library robots missing in the catalogue: {missing.Count} {string.Join(", ", missing)}");
            WriteReport("a6-katalog.txt", sb.ToString());
            Debug.Log("[A6] " + sb);

            Assert.IsEmpty(missing, "robots of the library missing in the catalogue");
            Assert.AreEqual(expected.Count, catalogue.Length, "catalogue size");
        }

        private static string EntryName(object entry)
        {
            if (entry is GameObject go) return go.name;
            return entry?.GetType().GetField("Name")?.GetValue(entry) as string;
        }

        /// <summary>
        /// A7: every robot of the library stands on the pedestal. Placed and
        /// anchored the way the Showcase does it
        /// (<see cref="ShowcaseRobots.Anchor"/>), then 30 physics steps: no
        /// error in the log (PhysX reports there), the root does not move, and
        /// no link moves more than 5 cm once the model is placed.
        /// </summary>
        [UnityTest]
        [Timeout(3600000)]
        public IEnumerator A7_JederRoboterStehtAufDemPodest()
        {
            List<GameObject> prefabs = LibraryPrefabs();
            IgnoreWithoutLibrary(prefabs);

            if (int.TryParse(Environment.GetEnvironmentVariable(LimitVariable), out int limit) && limit > 0)
                prefabs = prefabs.Take(limit).ToList();

            LogAssert.ignoreFailingMessages = true;
            int frameRate = Time.captureFramerate;
            Time.captureFramerate = Mathf.RoundToInt(1f / Time.fixedDeltaTime);

            var log = new List<string>();
            Application.LogCallback listen = (msg, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                    log.Add(msg.Split('\n')[0]);
            };

            var failures = new List<string>();
            int drifting = 0;
            var sb = new StringBuilder();
            var pedestal = new GameObject("Pedestal");
            pedestal.transform.position = new Vector3(0f, 0.8f, 0f);

            Application.logMessageReceived += listen;
            try
            {
                foreach (GameObject prefab in prefabs)
                {
                    log.Clear();
                    GameObject robot = UnityEngine.Object.Instantiate(prefab, pedestal.transform);
                    robot.transform.localPosition = Vector3.zero;
                    robot.transform.localRotation = Quaternion.identity;
                    string anchored = ShowcaseRobots.Anchor(robot);

                    // Anchor sets joints whose rest pose lies outside their
                    // limits straight onto the limit. The transforms follow
                    // with the next physics step; measured from there on.
                    for (int i = 0; i < 2; i++) yield return new WaitForFixedUpdate();

                    ArticulationBody[] bodies = robot.GetComponentsInChildren<ArticulationBody>(true);
                    Vector3[] start = bodies.Select(b => robot.transform.InverseTransformPoint(b.transform.position)).ToArray();
                    Vector3 rootStart = robot.transform.position;

                    for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();

                    float drift = 0f;
                    string worst = "";
                    for (int i = 0; i < bodies.Length; i++)
                    {
                        if (bodies[i] == null) continue;
                        float d = (robot.transform.InverseTransformPoint(bodies[i].transform.position) - start[i]).magnitude;
                        if (d > drift) { drift = d; worst = bodies[i].name; }
                    }
                    float rootMoved = (robot.transform.position - rootStart).magnitude;

                    var problems = new List<string>();
                    if (log.Count > 0) problems.Add($"{log.Count} errors: {string.Join(" | ", log.Distinct().Take(3))}");
                    if (rootMoved > 0.01f) problems.Add($"root moved {rootMoved * 100f:F1} cm");

                    // Until 14.11. a moving link was only reported: 25 of 238
                    // robots, all with a rest pose outside their joint limits
                    // (Kinova joint_3, FR3 joint4/6, KR 150 a2). Anchor now
                    // puts such joints onto the limit before the measurement
                    // starts, so a link that still moves is a real fault.
                    string moved = drift > 0.05f ? $"link '{worst}' moved {drift * 100f:F1} cm" : "";
                    if (moved.Length > 0) { drifting++; problems.Add(moved); }

                    string line = $"{prefab.name}: {(problems.Count == 0 ? "ok" : string.Join("; ", problems))}"
                                  + $" | {anchored}";
                    sb.AppendLine(line);
                    if (problems.Count > 0) failures.Add(line);

                    UnityEngine.Object.Destroy(robot);
                    yield return null;
                }
            }
            finally
            {
                Application.logMessageReceived -= listen;
                Time.captureFramerate = frameRate;
                LogAssert.ignoreFailingMessages = false;
                UnityEngine.Object.Destroy(pedestal);
            }

            string head = $"{prefabs.Count} robots placed, {failures.Count} failing (errors, root moved or a link moved more than 5 cm), "
                          + $"{drifting} of them because a link moved\n";
            WriteReport("a7-podest.txt", head + sb);
            Debug.Log("[A7] " + head + string.Join("\n", failures.Take(30)));

            Assert.IsEmpty(failures, head + string.Join("\n", failures.Take(30)));
        }
    }
}
