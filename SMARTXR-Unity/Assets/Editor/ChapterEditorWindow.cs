using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public class ChapterEditorWindow : EditorWindow
{
    Vector2 _scroll;
    string _title = "";
    string _body = "";
    string _generatedJson = "";
    int _selectedChapter = 0;
    string[] _chapterPaths = new string[0];
    string[] _chapterNames = new string[0];

    [Serializable]
    class SlideData { public string title; public string[] text; }
    [Serializable]
    class Block { public string id; public string type = "Slide"; public SlideData data; }

    [MenuItem("Tools/Chapter Editor")]
    public static void ShowWindow()
    {
        GetWindow<ChapterEditorWindow>("Chapter Editor");
    }

    void OnEnable()
    {
        RefreshChapters();
    }

    void RefreshChapters()
    {
        string basePath = Path.Combine(Application.dataPath, "StreamingAssets", "TCS", "FinalScenes");
        if (!Directory.Exists(basePath)) { _chapterPaths = new string[0]; _chapterNames = new string[0]; return; }
        var files = Directory.GetFiles(basePath, "*.json", SearchOption.AllDirectories)
            .Where(p => p.Replace("\\","/").Contains("/chapters/") )
            .ToArray();
        _chapterPaths = files;
        _chapterNames = files.Select(p => p.Substring(basePath.Length+1).Replace('\\','/')).ToArray();
        if (_selectedChapter >= _chapterPaths.Length) _selectedChapter = 0;
    }

    void OnGUI()
    {
        EditorGUILayout.BeginVertical();
        EditorGUILayout.Space();

        if (GUILayout.Button("Refresh Chapters")) RefreshChapters();

        if (_chapterPaths.Length == 0)
        {
            EditorGUILayout.HelpBox("No chapter JSON files found under Assets/StreamingAssets/TCS/FinalScenes/.../chapters/", MessageType.Warning);
            EditorGUILayout.EndVertical();
            return;
        }

        _selectedChapter = EditorGUILayout.Popup("Chapter File", _selectedChapter, _chapterNames);
        EditorGUILayout.LabelField("Path", _chapterPaths[_selectedChapter]);

        EditorGUILayout.Space();
        _title = EditorGUILayout.TextField("Slide Title", _title);
        EditorGUILayout.LabelField("Slide Body (blank line -> paragraph split)");
        _body = EditorGUILayout.TextArea(_body, GUILayout.Height(120));

        EditorGUILayout.Space();
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Generate Block")) GenerateBlock();
        if (GUILayout.Button("Commit To Chapter")) CommitToChapter();
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Generated JSON Block (copy/paste)");
        _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.Height(200));
        EditorGUILayout.TextArea(_generatedJson);
        EditorGUILayout.EndScrollView();

        EditorGUILayout.EndVertical();
    }

    void GenerateBlock()
    {
        if (string.IsNullOrWhiteSpace(_title) || string.IsNullOrWhiteSpace(_body))
        {
            EditorUtility.DisplayDialog("Invalid input", "Please provide a non-empty title and body.", "OK");
            return;
        }

        var paragraphs = SplitParagraphs(_body);
        var block = new Block {
            id = "slide_000",
            data = new SlideData { title = _title, text = paragraphs }
        };

        // Determine next id from selected chapter preview (best-effort)
        try {
            string content = File.ReadAllText(_chapterPaths[_selectedChapter]);
            int next = GetNextSlideNumber(content);
            block.id = $"slide_{next:D3}";
        } catch { block.id = "slide_001"; }

        _generatedJson = JsonUtility.ToJson(block, true);
    }

    void CommitToChapter()
    {
        if (string.IsNullOrWhiteSpace(_generatedJson)) { GenerateBlock(); if (string.IsNullOrWhiteSpace(_generatedJson)) return; }

        string path = _chapterPaths[_selectedChapter];
        try {
            BackupFile(path);
            string content = File.ReadAllText(path);
            int blocksIndex = content.IndexOf("\"blocks\"");
            if (blocksIndex == -1) { EditorUtility.DisplayDialog("Cannot find blocks", "Target chapter file does not contain a 'blocks' array.", "OK"); return; }
            int openBracket = content.IndexOf('[', blocksIndex);
            if (openBracket == -1) { EditorUtility.DisplayDialog("Parse error", "Cannot locate blocks array start.", "OK"); return; }
            int closeBracket = FindMatchingBracket(content, openBracket);
            if (closeBracket == -1) { EditorUtility.DisplayDialog("Parse error", "Cannot locate blocks array end.", "OK"); return; }

            string inner = content.Substring(openBracket+1, closeBracket-openBracket-1).Trim();
            bool empty = string.IsNullOrEmpty(inner);
            string toInsert = _generatedJson;
            // Ensure proper indentation: prefix with 2 spaces
            var lines = toInsert.Split(new[] {"\r\n","\n"}, StringSplitOptions.None);
            for (int i=0;i<lines.Length;i++) lines[i] = "      " + lines[i];
            toInsert = string.Join(Environment.NewLine, lines);

            string newContent;
            if (empty)
            {
                newContent = content.Substring(0, openBracket+1) + Environment.NewLine + toInsert + Environment.NewLine + content.Substring(closeBracket);
            }
            else
            {
                // insert with comma
                newContent = content.Substring(0, closeBracket) + ",\n" + toInsert + content.Substring(closeBracket);
            }

            File.WriteAllText(path, newContent);
            AssetDatabase.Refresh();
            EditorUtility.DisplayDialog("Success", "Block appended and file backed up (.bak).", "OK");
            // regenerate to update id
            GenerateBlock();
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            EditorUtility.DisplayDialog("Error", e.Message, "OK");
        }
    }

    static string[] SplitParagraphs(string body)
    {
        var parts = Regex.Split(body.Trim(), @"(\r?\n){2,}").Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
        // Also split single-line paragraphs into lines if there are explicit linebreaks
        for (int i=0;i<parts.Length;i++) parts[i] = parts[i].Replace("\r","\n").Trim();
        return parts;
    }

    static int GetNextSlideNumber(string content)
    {
        var matches = Regex.Matches(content, "\"id\"\\s*:\\s*\"slide_(\\d+)\"");
        int max = 0;
        foreach (Match m in matches)
        {
            if (int.TryParse(m.Groups[1].Value, out int v)) if (v>max) max = v;
        }
        return max+1;
    }

    static void BackupFile(string path)
    {
        string bak = path + ".bak";
        File.Copy(path, bak, true);
    }

    static int FindMatchingBracket(string s, int openIndex)
    {
        int depth = 0;
        for (int i=openIndex;i<s.Length;i++)
        {
            if (s[i] == '[') depth++;
            else if (s[i] == ']') { depth--; if (depth==0) return i; }
        }
        return -1;
    }
}
