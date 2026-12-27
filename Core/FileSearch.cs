using System;
using System.Collections.Generic;
using System.IO;

namespace NINA.Plugin.QualitySessionMeter.Core;

public static class FileSearch {
    /// <summary>Every file below a folder. A protected subfolder, as on a drive root, is passed over instead of ending the search.</summary>
    public static IEnumerable<string> All(string folder, string pattern) {
        var pending = new Stack<string>();
        pending.Push(folder);
        while (pending.Count > 0) {
            string current = pending.Pop();
            string[] files, folders;
            try {
                files = Directory.GetFiles(current, pattern);
                folders = Directory.GetDirectories(current);
            } catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { continue; }
            foreach (string file in files) yield return file;
            foreach (string child in folders) {
                // A junction can point back to a parent folder and never end.
                FileAttributes attributes;
                try { attributes = File.GetAttributes(child); } catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { continue; }
                if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) == 0) pending.Push(child);
            }
        }
    }
}
