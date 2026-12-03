// Moves assets listed in Temp/w4_moves.txt ("src|dst" per line) with AssetDatabase.MoveAsset in one import batch.
// Run: unity command script eval --file Tools/Refactor/UnityBatchMove.cs
using System.Collections.Generic;
using System.IO;
using UnityEditor;

string[] lines = File.ReadAllLines("Temp/w4_moves.txt");
int moved = 0;
List<string> errors = new List<string>();
foreach (string line in lines)
{
    if (line.Trim().Length == 0) continue;
    string[] pair = line.Split('|');
    string folder = Path.GetDirectoryName(pair[1]).Replace('\\', '/');
    string[] parts = folder.Split('/');
    string current = parts[0];
    for (int i = 1; i < parts.Length; i++)
    {
        string next = current + "/" + parts[i];
        if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
        current = next;
    }
}
AssetDatabase.StartAssetEditing();
foreach (string line in lines)
{
    if (line.Trim().Length == 0) continue;
    string[] pair = line.Split('|');
    string message = AssetDatabase.MoveAsset(pair[0], pair[1]);
    if (message.Length == 0) moved++;
    else errors.Add(pair[0] + ": " + message);
}
AssetDatabase.StopAssetEditing();
AssetDatabase.Refresh();
return "moved " + moved + "; errors " + errors.Count + "\n" + string.Join("\n", errors);
