using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>What the wardrobe can change. Colour slots index a palette owned by the character.</summary>
public enum AppearanceSlot : byte { Body, Skin, Hair, HairColor, Top, TopColor, Bottom, BottomColor, Shoes, Hat, Glasses, Accessory, Eyes, Jacket, Face, Beard, Stubble, Marks, HatColor }

/// <summary>
/// A player's look: one option index per <see cref="AppearanceSlot"/>. Chosen by the owner in the wardrobe,
/// saved locally (PlayerPrefs) and synced through <c>NetworkPlayer</c> (owner-written NetworkVariable), so
/// every machine dresses each player the same. What the indices mean is up to the character
/// (<see cref="IAppearanceTarget"/>); out-of-range values are wrapped there.
/// </summary>
[Serializable]
public struct PlayerAppearance : INetworkSerializable, IEquatable<PlayerAppearance>
{
    public const int SlotCount = 19;
    const string PrefsKey = "BarCrawl.Appearance";

    public byte body, skin, hair, hairColor, top, topColor, bottom, bottomColor, shoes, hat, glasses, accessory, eyes, jacket, face, beard, stubble, marks, hatColor;
    /// <summary>False until the owner has written a real appearance (lets the character keep its default look).</summary>
    public bool valid;

    public byte Get(AppearanceSlot s) => s switch
    {
        AppearanceSlot.Body => body, AppearanceSlot.Skin => skin, AppearanceSlot.Hair => hair, AppearanceSlot.HairColor => hairColor,
        AppearanceSlot.Top => top, AppearanceSlot.TopColor => topColor, AppearanceSlot.Bottom => bottom, AppearanceSlot.BottomColor => bottomColor,
        AppearanceSlot.Shoes => shoes, AppearanceSlot.Hat => hat, AppearanceSlot.Glasses => glasses, AppearanceSlot.Eyes => eyes, AppearanceSlot.Jacket => jacket, AppearanceSlot.Face => face,
        AppearanceSlot.Beard => beard, AppearanceSlot.Stubble => stubble, AppearanceSlot.Marks => marks, AppearanceSlot.HatColor => hatColor, _ => accessory,
    };

    public void Set(AppearanceSlot s, int v)
    {
        byte b = (byte)Mathf.Clamp(v, 0, 255);
        switch (s)
        {
            case AppearanceSlot.Body: body = b; break;
            case AppearanceSlot.Skin: skin = b; break;
            case AppearanceSlot.Hair: hair = b; break;
            case AppearanceSlot.HairColor: hairColor = b; break;
            case AppearanceSlot.Top: top = b; break;
            case AppearanceSlot.TopColor: topColor = b; break;
            case AppearanceSlot.Bottom: bottom = b; break;
            case AppearanceSlot.BottomColor: bottomColor = b; break;
            case AppearanceSlot.Shoes: shoes = b; break;
            case AppearanceSlot.Hat: hat = b; break;
            case AppearanceSlot.Glasses: glasses = b; break;
            case AppearanceSlot.Jacket: jacket = b; break;
            case AppearanceSlot.Beard: beard = b; break;
            case AppearanceSlot.Stubble: stubble = b; break;
            case AppearanceSlot.Marks: marks = b; break;
            case AppearanceSlot.HatColor: hatColor = b; break;
            case AppearanceSlot.Face: face = b; break;
            case AppearanceSlot.Eyes: eyes = b; break;
            default: accessory = b; break;
        }
    }

    /// <summary>A random look (each index 0..255; the character wraps it into its option range).</summary>
    public static PlayerAppearance Random(int seed)
    {
        var r = new System.Random(seed);
        var a = new PlayerAppearance { valid = true };
        for (int i = 0; i < SlotCount; i++) a.Set((AppearanceSlot)i, r.Next(256));
        return a;
    }

    /// <summary>Keep legacy choices. Missing slots default to the original look.</summary>
    public static PlayerAppearance Load()
    {
        string s = PlayerPrefs.GetString(PrefsKey, "");
        var parts = s.Split(',');
        if (parts.Length != 12 && parts.Length != 13 && parts.Length != 15 && parts.Length != 18 && parts.Length != SlotCount) return new PlayerAppearance { valid = true };
        var a = new PlayerAppearance { valid = true };
        for (int i = 0; i < parts.Length; i++) a.Set((AppearanceSlot)i, int.TryParse(parts[i], out int v) ? v : 0);
        return a;
    }

    public void Save()
    {
        var vals = new string[SlotCount];
        for (int i = 0; i < SlotCount; i++) vals[i] = Get((AppearanceSlot)i).ToString();
        PlayerPrefs.SetString(PrefsKey, string.Join(",", vals));
        PlayerPrefs.Save();
    }

    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        s.SerializeValue(ref body); s.SerializeValue(ref skin); s.SerializeValue(ref hair); s.SerializeValue(ref hairColor);
        s.SerializeValue(ref top); s.SerializeValue(ref topColor); s.SerializeValue(ref bottom); s.SerializeValue(ref bottomColor);
        s.SerializeValue(ref shoes); s.SerializeValue(ref hat); s.SerializeValue(ref glasses); s.SerializeValue(ref accessory);
        s.SerializeValue(ref eyes); s.SerializeValue(ref jacket); s.SerializeValue(ref face);
        s.SerializeValue(ref beard); s.SerializeValue(ref stubble); s.SerializeValue(ref marks); s.SerializeValue(ref hatColor); s.SerializeValue(ref valid);
    }

    public bool Equals(PlayerAppearance o)
    {
        if (valid != o.valid) return false;
        for (int i = 0; i < SlotCount; i++) if (Get((AppearanceSlot)i) != o.Get((AppearanceSlot)i)) return false;
        return true;
    }
    public override bool Equals(object obj) => obj is PlayerAppearance o && Equals(o);
    public override int GetHashCode()
    {
        int h = valid ? 1 : 0;
        for (int i = 0; i < SlotCount; i++) h = h * 31 + Get((AppearanceSlot)i);
        return h;
    }
}

/// <summary>
/// Implemented by the character model's dressing component (CharacterOutfit). NetworkPlayer finds it in its
/// children and calls <see cref="Apply"/>; the wardrobe UI asks it what each slot offers.
/// </summary>
public interface IAppearanceTarget
{
    void Apply(PlayerAppearance a);
    /// <summary>How many options a slot has (colour slots: palette size). 0 hides the slot in the wardrobe.</summary>
    int OptionCount(AppearanceSlot slot);
    string OptionName(AppearanceSlot slot, int index);
}
