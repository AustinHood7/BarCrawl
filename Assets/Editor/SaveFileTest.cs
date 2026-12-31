using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>Edit mode, under a second, in a folder of its own under Temp: writing, reading again, damage, a newer version, the old PlayerPrefs. Logs/save_file.txt.</summary>
static class SaveFileTest
{
    [MenuItem("BarCrawl/Test/Save File")]
    static void Run()
    {
        var log = new StringBuilder();
        int bad = 0;
        void Expect(bool ok, string what) { if (!ok) bad++; log.AppendLine((ok ? "ok  " : "PROBLEM ") + what); }
        string at = Path.GetFullPath("Temp/SaveFileTest"), file = Path.Combine(at, "barcrawl.save");
        const string Old = "BarCrawl.SaveFileTest";
        if (Directory.Exists(at)) Directory.Delete(at, true);
        void Again() => SaveFile.Folder = at;
        try
        {
            Again();
            PlayerPrefs.SetString(Old, "from before"); PlayerPrefs.SetInt(Old + ".n", 7);
            Expect(SaveFile.GetString(Old) == "from before" && SaveFile.GetInt(Old + ".n") == 7 && !File.Exists(file), "what was saved the old way is read, nothing written yet");
            SaveFile.SetString(Old, "new"); SaveFile.SetInt("caps", 41);
            Again();
            Expect(SaveFile.GetString(Old) == "new" && SaveFile.GetInt("caps") == 41 && PlayerPrefs.GetString(Old) == "from before", "read again after a restart; the old one is untouched");
            SaveFile.SetInt("caps", 42);
            Expect(File.Exists(file + ".backup") && !File.Exists(file + ".new"), "backup there, nothing half written left");
            var bytes = File.ReadAllBytes(file); bytes[bytes.Length - 5] ^= 1; File.WriteAllBytes(file, bytes);
            Again();
            Expect(SaveFile.GetInt("caps") == 41 && File.Exists(file + ".damaged"), "one bit flipped: the backup, and the damaged one is kept aside");
            SaveFile.SetInt("caps", 43);
            Again();
            Expect(SaveFile.GetInt("caps") == 43, "goes on from there");
            File.WriteAllBytes(file, new byte[3]);
            Again();
            Expect(SaveFile.GetInt("caps") == 41, "cut off by a power cut: the last good backup");
            File.Delete(file);
            Again();
            Expect(SaveFile.GetInt("caps") == 41, "gone altogether: the backup");
            SaveFile.SetInt("caps", 50);
            File.WriteAllText(file, File.ReadAllText(file).Replace("BARCRAWL SAVE 1\n", "BARCRAWL SAVE 99\n"));
            string before = File.ReadAllText(file);
            Again();
            SaveFile.SetInt("caps", 1);
            Expect(File.ReadAllText(file) == before, "a save from a newer game is never overwritten");
        }
        catch (System.Exception e) { bad++; log.AppendLine("PROBLEM " + e); }
        finally { SaveFile.Folder = null; PlayerPrefs.DeleteKey(Old); PlayerPrefs.DeleteKey(Old + ".n"); }
        log.AppendLine("Finished: " + (bad == 0 ? "passed" : bad + " problems"));
        File.WriteAllText("Logs/save_file.txt", log.ToString());
    }
}
