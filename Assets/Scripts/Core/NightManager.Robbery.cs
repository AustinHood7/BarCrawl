using UnityEngine;

/// <summary>
/// Bar earnings that change hands in the street. The host edits the payout of one stop that isn't banked yet, so every
/// total on every machine follows by itself. The stop still counts as visited. Banked money can't be touched.
/// </summary>
public partial class NightManager
{
    const int MostHaul = 150;

    /// <summary>What this player has earned at bars and not brought home.</summary>
    internal int Carried(ulong client)
    {
        int sum = 0;
        foreach (var d in _drinks) if (d.Client == client && !d.Secured) sum += d.Reward;
        return sum;
    }

    /// <summary>Host: a mugger takes 40% of it, out of the stop that paid best. Returns how much.</summary>
    internal int ServerTakeHaul(ulong client, out int bar)
    {
        bar = -1;
        if (!IsServer || CurrentPhase != NightPhase.Run) return 0;
        int best = -1;
        for (int i = 0; i < _drinks.Count; i++)
            if (_drinks[i].Client == client && !_drinks[i].Secured && _drinks[i].Reward > 0 && (best < 0 || _drinks[i].Reward > _drinks[best].Reward)) best = i;
        if (best < 0) return 0;
        var record = _drinks[best];
        int amount = Mathf.Min(record.Reward, MostHaul, Mathf.Max(5, Mathf.RoundToInt(Carried(client) * 0.4f / 5f) * 5));
        record.Reward -= amount;
        bar = record.Bar;
        _drinks[best] = record;
        return amount;
    }

    /// <summary>Host: it came back. If its owner is already home it goes straight into the bank.</summary>
    internal void ServerReturnHaul(NetworkPlayer owner, int bar, int amount)
    {
        if (!IsServer || amount <= 0 || CurrentPhase != NightPhase.Run) return;
        for (int i = 0; i < _drinks.Count; i++)
        {
            var record = _drinks[i];
            if (record.Client != owner.OwnerClientId || record.Bar != bar) continue;
            record.Reward += amount;
            _drinks[i] = record;
            if (record.Secured) owner.ServerBank(amount);
            return;
        }
    }
}
