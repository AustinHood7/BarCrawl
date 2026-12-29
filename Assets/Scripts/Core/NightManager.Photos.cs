using System;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>One picture and what's written on it.</summary>
public struct PhotoInfo : INetworkSerializable
{
    public int Id;
    public Moment Moment;
    public ulong Client;
    public FixedString128Bytes Caption;
    public FixedString32Bytes City;
    public short Clock, Night;   // game minutes since the start of the night
    public float Score;
    public int Length;

    /// <summary>As much of it as goes on the paper.</summary>
    public static FixedString128Bytes Fit(string text) { var f = default(FixedString128Bytes); f.CopyFromTruncated(text ?? ""); return f; }
    public static FixedString32Bytes FitCity(string text) { var f = default(FixedString32Bytes); f.CopyFromTruncated(text ?? ""); return f; }

    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        s.SerializeValue(ref Id); s.SerializeValue(ref Moment); s.SerializeValue(ref Client); s.SerializeValue(ref Caption);
        s.SerializeValue(ref City); s.SerializeValue(ref Clock); s.SerializeValue(ref Night); s.SerializeValue(ref Score); s.SerializeValue(ref Length);
    }
}

public sealed class Photo
{
    public PhotoInfo Info;
    public byte[] Jpg;
    Texture2D _texture;
    public Texture2D Texture
    {
        get
        {
            if (_texture == null && Jpg != null)
            {
                _texture = new Texture2D(2, 2, TextureFormat.RGB24, false) { name = "Photo", wrapMode = TextureWrapMode.Clamp };
                _texture.LoadImage(Jpg, true);
            }
            return _texture;
        }
    }
    public void Drop() { if (_texture != null) UnityEngine.Object.Destroy(_texture); _texture = null; }
}

/// <summary>
/// The night's photos and the ones on the fridge (Core Mode only). Every machine's hidden camera (<see cref="CameraRoll"/>)
/// keeps its own player's best and sends them up when the night is over. The host owns the album: which pictures belong
/// to last night, which hang on the fridge and which of last night's is up there. That list is replicated, the pictures
/// follow in small pieces, also to late joiners. Leaving takes nothing away. The fridge is saved on the host's disk.
/// </summary>
public partial class NightManager
{
    struct PhotoBook : INetworkSerializeByMemcpy, IEquatable<PhotoBook>
    {
        public FixedList64Bytes<int> Roll, Fridge;
        public bool Equals(PhotoBook o) => Roll.Equals(o.Roll) && Fridge.Equals(o.Fridge);
    }

    const int PhotoPart = 4000, PhotoMax = 120000, FridgeSize = 6, RollSize = 12;
    readonly NetworkVariable<PhotoBook> _book = new();
    readonly Dictionary<int, Photo> _photos = new();
    readonly List<Photo> _roll = new(), _fridge = new();
    struct Outgoing { public ulong to; public PhotoInfo info; public byte[] jpg; public int at; }
    readonly List<Outgoing> _outgoing = new();
    readonly Dictionary<ulong, (PhotoInfo info, byte[] jpg, int got)> _incoming = new();
    float _nextPart, _saveFridgeAt = -1f;
    int _photoId;
    bool _picked;   // host: somebody chose, stop choosing for them

    /// <summary>Last night's pictures that have arrived here, first to last.</summary>
    public IReadOnlyList<Photo> LastNight => _roll;
    public IReadOnlyList<Photo> Fridge => _fridge;
    /// <summary>Every picture of last night is here.</summary>
    public bool RollReady => _roll.Count > 0 && _roll.Count == _book.Value.Roll.Length;
    /// <summary>Changes whenever something on the fridge or in the roll does.</summary>
    public int PhotoVersion { get; private set; }
    public bool OnFridge(Photo p) { var book = _book.Value; return p != null && book.Fridge.Contains(p.Info.Id); }

    // ── every machine ──

    void TickPhotos()
    {
        if (_outgoing.Count > 0 && Time.unscaledTime >= _nextPart)
        {
            _nextPart = Time.unscaledTime + .1f;
            // One piece for everybody who's waiting for something.
            var served = new HashSet<ulong>();
            for (int i = 0; i < _outgoing.Count; i++)
            {
                var o = _outgoing[i];
                if (!served.Add(o.to)) continue;
                int n = Mathf.Min(PhotoPart, o.jpg.Length - o.at);
                var part = new byte[n];
                Buffer.BlockCopy(o.jpg, o.at, part, 0, n);
                if (IsServer) PhotoDownRpc(o.info, o.at, part, RpcTarget.Single(o.to, RpcTargetUse.Temp));
                else PhotoUpRpc(o.info, o.at, part);
                o.at += n;
                if (o.at >= o.jpg.Length) _outgoing.RemoveAt(i--); else _outgoing[i] = o;
            }
        }
        if (_saveFridgeAt > 0f && Time.unscaledTime > _saveFridgeAt) { _saveFridgeAt = -1f; SaveFridge(); }
    }

    void SortPhotos()
    {
        var book = _book.Value;
        _roll.Clear(); _fridge.Clear();
        foreach (int id in book.Roll) if (_photos.TryGetValue(id, out var p)) _roll.Add(p);
        foreach (int id in book.Fridge) if (_photos.TryGetValue(id, out var p)) _fridge.Add(p);
        var gone = new List<int>();
        foreach (var p in _photos) if (!book.Roll.Contains(p.Key) && !book.Fridge.Contains(p.Key) && (IsServer || p.Key < _photoId)) gone.Add(p.Key);
        foreach (int id in gone) { _photos[id].Drop(); _photos.Remove(id); }
        _roll.Sort((a, b) => a.Info.Clock.CompareTo(b.Info.Clock));
        PhotoVersion++;
    }

    void OnBook(PhotoBook before, PhotoBook now)
    {
        // A picture can overtake the list it's on: only throw away what an older list had.
        foreach (int id in now.Roll) _photoId = Mathf.Max(_photoId, id);
        foreach (int id in now.Fridge) _photoId = Mathf.Max(_photoId, id);
        SortPhotos();
    }

    void ClearPhotos()
    {
        foreach (var p in _photos.Values) p.Drop();
        _photos.Clear(); _roll.Clear(); _fridge.Clear(); _outgoing.Clear(); _incoming.Clear();
        if (_saveFridgeAt > 0f) SaveFridge();
        _saveFridgeAt = -1f;
        PhotoVersion++;
    }

    /// <summary>This machine's best pictures of its own player, once the night is over.</summary>
    internal void HandIn(PhotoInfo info, byte[] jpg)
    {
        if (!IsSpawned || !Core || jpg == null || jpg.Length > PhotoMax) return;
        info.Length = jpg.Length;
        if (IsServer) ServerTakePhoto(NetworkManager.LocalClientId, info, jpg);
        else _outgoing.Add(new Outgoing { to = NetworkManager.ServerClientId, info = info, jpg = jpg });
    }

    /// <summary>Anybody: this one goes on the fridge instead.</summary>
    public void PinPhoto(Photo p) { if (IsSpawned && p != null) PinPhotoRpc(p.Info.Id); }

    // Puts pieces back together. They arrive in order.
    bool Collect(ulong from, PhotoInfo info, int at, byte[] part, out byte[] whole)
    {
        whole = null;
        if (part == null || info.Length <= 0 || info.Length > PhotoMax) return false;
        if (at == 0) _incoming[from] = (info, new byte[info.Length], 0);
        if (!_incoming.TryGetValue(from, out var now) || now.got != at || now.info.Length != info.Length || at + part.Length > info.Length) { _incoming.Remove(from); return false; }
        Buffer.BlockCopy(part, 0, now.jpg, at, part.Length);
        now.got += part.Length;
        if (now.got < info.Length) { _incoming[from] = now; return false; }
        _incoming.Remove(from);
        whole = now.jpg;
        return whole.Length > 3 && whole[0] == 0xFF && whole[1] == 0xD8;
    }

    [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
    void PhotoDownRpc(PhotoInfo info, int at, byte[] part, RpcParams args)
    {
        if (!Collect(NetworkManager.ServerClientId, info, at, part, out var jpg)) return;
        _photos[info.Id] = new Photo { Info = info, Jpg = jpg };
        SortPhotos();
    }

    // ── host ──

    [Rpc(SendTo.Server)]
    void PhotoUpRpc(PhotoInfo info, int at, byte[] part, RpcParams args = default)
    {
        if (Core && Collect(args.Receive.SenderClientId, info, at, part, out var jpg)) ServerTakePhoto(args.Receive.SenderClientId, info, jpg);
    }

    [Rpc(SendTo.Server)]
    void PinPhotoRpc(int id, RpcParams args = default)
    {
        var book = _book.Value;
        if (!Core || _phase.Value == NightPhase.Run || !book.Roll.Contains(id)) return;
        _picked = true;
        ServerPin(id);
    }

    void ServerTakePhoto(ulong from, PhotoInfo info, byte[] jpg)
    {
        var book = _book.Value;
        int theirs = 0;
        foreach (int id in book.Roll) if (_photos.TryGetValue(id, out var p) && p.Info.Client == from) theirs++;
        if (book.Roll.Length >= RollSize || theirs >= 7 || !Enum.IsDefined(typeof(Moment), info.Moment) || !float.IsFinite(info.Score)) return;
        info.Id = ++_photoId;
        info.Client = from;
        info.Score = Mathf.Clamp(info.Score, 0f, 100f);
        var photo = new Photo { Info = info, Jpg = jpg };
        _photos[info.Id] = photo;
        foreach (ulong id in NetworkManager.ConnectedClientsIds) ServerSend(id, photo);
        book.Roll.Add(info.Id);
        _book.Value = book;
        if (_picked || info.Moment == Moment.Before) return;
        // The best story goes up, until somebody disagrees.
        foreach (var p in _roll) if (p != photo && OnFridge(p) && p.Info.Score >= info.Score) return;
        ServerPin(info.Id);
    }

    void ServerPin(int id)
    {
        var book = _book.Value;
        if (book.Fridge.Contains(id)) return;
        for (int i = book.Fridge.Length - 1; i >= 0; i--) if (book.Roll.Contains(book.Fridge[i])) book.Fridge.RemoveAt(i);
        var fridge = new FixedList64Bytes<int> { id };
        foreach (int old in book.Fridge) if (fridge.Length < FridgeSize) fridge.Add(old);
        book.Fridge = fridge;
        _book.Value = book;
        _saveFridgeAt = Time.unscaledTime + 2f;
    }

    void ServerSend(ulong to, Photo p)
    {
        if (to != NetworkManager.ServerClientId) _outgoing.Add(new Outgoing { to = to, info = p.Info, jpg = p.Jpg });
    }

    void ServerSendAlbum(ulong to)
    {
        foreach (var p in _fridge) ServerSend(to, p);
        foreach (var p in _roll) if (!OnFridge(p)) ServerSend(to, p);
    }

    void ServerForgetPhotos(ulong client)
    {
        _outgoing.RemoveAll(o => o.to == client);
        _incoming.Remove(client);
    }

    /// <summary>A new night starts: last night's pictures go, except the one on the fridge.</summary>
    void ServerNewRoll()
    {
        _picked = false;
        var book = _book.Value;
        book.Roll.Clear();
        _book.Value = book;
    }

    // ── the fridge on the host's disk ──

    [Serializable] class SavedPhoto { public string file, caption, city; public int moment, clock, night; public float score; }
    [Serializable] class SavedFridge { public List<SavedPhoto> photos = new(); }
    static string FridgeFolder => Path.Combine(Application.persistentDataPath, "fridge");

    void LoadFridge()
    {
        _book.Value = default;
        _photoId = 0;
        if (ThrowawayHouse) return;
        try
        {
            string list = Path.Combine(FridgeFolder, "fridge.json");
            if (!File.Exists(list)) return;
            var book = default(PhotoBook);
            foreach (var s in JsonUtility.FromJson<SavedFridge>(File.ReadAllText(list)).photos)
            {
                string file = Path.Combine(FridgeFolder, Path.GetFileName(s.file));
                if (book.Fridge.Length >= FridgeSize || !File.Exists(file)) continue;
                var jpg = File.ReadAllBytes(file);
                if (jpg.Length > PhotoMax) continue;
                var info = new PhotoInfo { Id = ++_photoId, Moment = (Moment)s.moment, Client = ulong.MaxValue, Caption = PhotoInfo.Fit(s.caption), City = PhotoInfo.FitCity(s.city), Clock = (short)s.clock, Night = (short)s.night, Score = s.score, Length = jpg.Length };
                _photos[info.Id] = new Photo { Info = info, Jpg = jpg };
                book.Fridge.Add(info.Id);
            }
            _book.Value = book;
            SortPhotos();
        }
        catch (Exception e) { Debug.LogWarning("NightManager: couldn't read the fridge: " + e.Message); }
    }

    void SaveFridge()
    {
        if (ThrowawayHouse) return;
        try
        {
            Directory.CreateDirectory(FridgeFolder);
            var saved = new SavedFridge();
            for (int i = 0; i < _fridge.Count; i++)
            {
                var info = _fridge[i].Info;
                string file = $"photo{i}.jpg";
                File.WriteAllBytes(Path.Combine(FridgeFolder, file), _fridge[i].Jpg);
                saved.photos.Add(new SavedPhoto { file = file, caption = info.Caption.ToString(), city = info.City.ToString(), moment = (int)info.Moment, clock = info.Clock, night = info.Night, score = info.Score });
            }
            File.WriteAllText(Path.Combine(FridgeFolder, "fridge.json"), JsonUtility.ToJson(saved));
        }
        catch (Exception e) { Debug.LogWarning("NightManager: couldn't save the fridge: " + e.Message); }
    }
}
