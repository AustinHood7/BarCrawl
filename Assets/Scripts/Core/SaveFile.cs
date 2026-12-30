using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

/// <summary>
/// Everything that outlives a session, in one file on this machine (Application.persistentDataPath/barcrawl.save): this player's
/// caps, upgrades, clothes, look, recipes and lifetime earnings, and what this machine keeps as a host (its house, lockers).
/// Named texts, so whoever owns a value decides what's in it. Nothing here is synced.
/// The file starts with a version and a checksum of the rest. It is written next to the old one and then swapped, and the old
/// one stays as the backup. A damaged file is put aside (never deleted) and the backup is read instead.
/// Before this file existed the same names lived in PlayerPrefs: what isn't in the file yet is read from there, and those are never changed.
/// Tests get an empty save in memory. The two-copy checks of the real start use files of their own.
/// </summary>
public static class SaveFile
{
    const string Magic = "BARCRAWL SAVE";
    public const int Version = 1;

    [Serializable] class Body { public List<string> names = new(), values = new(); }

    static Dictionary<string, string> _real;
    static readonly Dictionary<string, string> _pretend = new();
    static bool _sound, _frozen;   // the file on disk is good enough to become the backup; made by a newer game, hands off

    /// <summary>Is this a test? Then nothing is read from or written to what the player has.</summary>
    static bool Pretend => !_elsewhere && (NightManager.ThrowawayHouse || PlayTest.Running);
    static bool Check =>
#if BARCRAWL_SPAWN_CHECK
        true;
#else
        false;
#endif

    static string _folder;
    static bool _elsewhere;
    /// <summary>Tests: somewhere else, read again from there. Null: back to normal.</summary>
    public static string Folder
    {
        get
        {
            if (_folder != null) return _folder;
            string at = Application.persistentDataPath;
            if (Check)
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-saveName");
                at = Path.Combine(at, "check", i >= 0 && i + 1 < args.Length ? args[i + 1] : "check" + System.Diagnostics.Process.GetCurrentProcess().Id);
            }
            return _folder = at;
        }
        set { _folder = value; _elsewhere = value != null; _real = null; }
    }
    static string Main => Path.Combine(Folder, "barcrawl.save");
    static string Backup => Main + ".backup";

    // ── reading ──

    public static string GetString(string name, string none = "")
    {
        if (Pretend) return _pretend.TryGetValue(name, out var test) ? test : none;
        Load();
        if (_real.TryGetValue(name, out var value)) return value;
        return Check ? none : PlayerPrefs.GetString(name, none);
    }

    public static int GetInt(string name, int none = 0)
    {
        if (Pretend) return _pretend.TryGetValue(name, out var test) && int.TryParse(test, out int t) ? t : none;
        Load();
        if (_real.TryGetValue(name, out var value)) return int.TryParse(value, out int n) ? n : none;
        return Check ? none : PlayerPrefs.GetInt(name, none);
    }

    public static bool HasKey(string name)
    {
        if (Pretend) return _pretend.ContainsKey(name);
        Load();
        return _real.ContainsKey(name) || !Check && PlayerPrefs.HasKey(name);
    }

    static void Load()
    {
        if (_real != null) return;
        _frozen = false;
        _real = Read(Main, out _sound);
        if (_real != null) return;
        if (File.Exists(Main) && !_frozen)
        {
            Debug.LogWarning("SaveFile: the save is damaged, using the backup.");
            try { File.Copy(Main, Main + ".damaged", true); } catch (Exception e) { Debug.LogWarning("SaveFile: " + e.Message); }
        }
        _real = Read(Backup, out _) ?? new();
    }

    static Dictionary<string, string> Read(string path, out bool sound)
    {
        sound = false;
        try
        {
            if (!File.Exists(path)) return null;
            string text = File.ReadAllText(path, Encoding.UTF8);
            int a = text.IndexOf('\n'), b = a < 0 ? -1 : text.IndexOf('\n', a + 1);
            if (b < 0 || !text.StartsWith(Magic) || !int.TryParse(text.Substring(Magic.Length, a - Magic.Length).Trim(), out int version)) return null;
            string body = text.Substring(b + 1);
            if (text.Substring(a + 1, b - a - 1).Trim() != Sum(body)) return null;
            if (version > Version) { _frozen = true; Debug.LogWarning($"SaveFile: written by a newer game (version {version}). It won't be changed."); }
            var read = JsonUtility.FromJson<Body>(body);
            if (read == null || read.names.Count != read.values.Count) return null;
            var all = new Dictionary<string, string>();
            for (int i = 0; i < read.names.Count; i++) all[read.names[i]] = read.values[i];
            sound = true;
            return all;
        }
        catch (Exception e) { Debug.LogWarning("SaveFile: " + e.Message); return null; }
    }

    static string Sum(string text)
    {
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
        var hex = new StringBuilder();
        foreach (byte x in hash) hex.Append(x.ToString("x2"));
        return hex.ToString();
    }

    // ── writing ──

    public static void SetInt(string name, int value) => SetString(name, value.ToString());

    /// <summary>On disk when this returns, unless the disk refuses. Then it stays in memory and goes along with the next one.</summary>
    public static void SetString(string name, string value)
    {
        if (Pretend) { _pretend[name] = value; return; }
        Load();
        if (_real.TryGetValue(name, out var old) && old == value) return;
        _real[name] = value;
        if (_frozen) return;
        try
        {
            Directory.CreateDirectory(Folder);
            var all = new Body();
            foreach (var pair in _real) { all.names.Add(pair.Key); all.values.Add(pair.Value); }
            string body = JsonUtility.ToJson(all), next = Main + ".new";
            var bytes = new UTF8Encoding(false).GetBytes($"{Magic} {Version}\n{Sum(body)}\n{body}");
            using (var file = new FileStream(next, FileMode.Create, FileAccess.Write)) { file.Write(bytes, 0, bytes.Length); file.Flush(true); }
            if (!File.Exists(Main)) File.Move(next, Main);
            else if (_sound) File.Replace(next, Main, Backup);
            else File.Replace(next, Main, null);   // never let a damaged file become the backup
            _sound = true;
        }
        catch (Exception e) { Debug.LogWarning("SaveFile: couldn't write, " + e.Message); }
    }
}
