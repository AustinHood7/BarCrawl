using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Buying things over a crawl bar's counter. The host checks range, hours, stock and cash and hands the goods over
/// (<see cref="NetworkPlayer.Goods"/>, or a weapon slot). What a bar sells comes from <see cref="BarConcept"/>; only what
/// is gone is synced, so late joiners see the same shelves. Goods last until the next night starts, leaving drops them.
/// </summary>
public partial class NightManager
{
    /// <summary>Two bits per bar: that slot's only piece has been sold tonight.</summary>
    readonly NetworkVariable<int> _sold = new();

    public BarConcept Concept(int venue) => BarConcept.At(_night.Value.Seed, venue);
    public bool Sold(int venue, int slot) => (_sold.Value & (1 << (venue * BarConcept.GoodSlots + slot))) != 0;

    /// <summary>Where you stand to be served.</summary>
    public Transform OrderPoint(int venue) => city == null ? null : venue == MeetingVenue ? city.MeetingOrderPoint
        : venue >= 0 && venue < city.Bars.Count ? city.Bars[venue].OrderPoint : null;

    /// <summary>Tonight's price for this player here.</summary>
    public int Price(DrinkType drink, int venue, ulong client, Mixer additive = Mixer.Plain)
    {
        var info = Drinks.Get(drink);
        if (Core && venue == MeetingVenue && info.Alcoholic) return 0;   // one each on the house, see PregamesAllowed
        int price = Price(info, additive);
        if (Core && _night.Value.Twist == Twist.DrunkTown && info.Alcoholic) price = Mathf.Max(1, price / 2);
        if (venue < 0) return price;
        var night = Concept(venue).Night;
        if (night == HouseNight.HappyHour) return Mathf.Max(1, price / 2);
        if (night == HouseNight.OnTheHouse && info.Alcoholic && !HasDrunkAt(venue, client)) return Price(info, additive) - info.Price;
        int round = info.Alcoholic && venue != MeetingVenue && NetworkPlayer.Of(client) is { } who ? who.Level(Perk.FirstRound) : 0;
        if (round > 0 && DrinksFor(client) == 0) return round > 1 ? Price(info, additive) - info.Price : Mathf.Max(1, price / 2);
        return price;
    }

    /// <summary>Why this player can't have what's in that slot (null = they can). Mirrors the host's checks.</summary>
    public string WhyNot(int venue, int slot, NetworkPlayer player)
    {
        if (player == null || venue < 0 || city == null || venue >= city.Bars.Count || slot < 0 || slot >= Concept(venue).Goods.Length) return "Not for sale";
        var good = Concept(venue).Goods[slot];
        var info = BarGoods.Get(good);
        if (!VenueOpen(venue, player.OwnerClientId)) return BarsOpen ? "Closed" : "Not until the crawl starts";
        if (Sold(venue, slot)) return "Sold out";
        if (info.Kept && player.Has(good)) return "You already have one";
        if (good == BarGood.Buyer) return Offer(player, out _) > 0 ? null : player.Kit.Hand != Loot.None ? "He doesn't want that" : "Bring him a find in your hand";
        var held = Equipped(player.OwnerClientId);
        bool full = player.Kit.Pocket != Loot.None && (player.Kit.Hand != Loot.None || held.Kind != WeaponKind.None);
        if ((info.Tool != Loot.None || good == BarGood.Prize) && full) return "Hands and pocket full";
        if (Core && good == BarGood.Bat && player.Kit.Hand != Loot.None) return "Hands full";
        if (good is BarGood.Bat or BarGood.Pistol && (held.Kind != WeaponKind.None || player.Grappling || player.FistUp)) return "Hands full";
        if (good is BarGood.Bat or BarGood.Pistol && !FreeGearSlot(out _)) return "Not tonight";
        if (good == BarGood.Ammo && held.Kind != WeaponKind.Pistol) return "You need a pistol in hand";
        if (good == BarGood.Ammo && held.Reserve >= MaxReserve) return "Pockets full of rounds";
        if (player.Cash < info.Price) return "Not enough cash";
        return null;
    }

    bool FreeGearSlot(out int slot)
    {
        for (slot = 0; slot < _gear.Count; slot++) if (_gear[slot].Kind == WeaponKind.None) return true;
        return _gear.Count < Slots;
    }

    /// <summary>A line for the local player only.</summary>
    internal void Tell(string line) => StreetResult?.Invoke(line, UIKit.Good);

    public void RequestGood(int venue, int slot)
    {
        if (IsSpawned) BuyGoodRpc(_night.Value.Seed, venue, slot);
    }

    /// <summary>Someone bought something over a bar: (client, what, bar). Raised on every machine.</summary>
    public event Action<ulong, BarGood, int> GoodSold;

    [Rpc(SendTo.Server)]
    void BuyGoodRpc(int seed, int venue, int slot, RpcParams args = default)
    {
        ulong id = args.Receive.SenderClientId;
        if (seed != _night.Value.Seed || city == null || !city.HasCity) return;
        var po = NetworkManager.ConnectedClients.TryGetValue(id, out var client) ? client.PlayerObject : null;
        var player = po != null ? po.GetComponent<NetworkPlayer>() : null;
        var at = OrderPoint(venue);
        if (player == null || at == null) return;
        string why = (player.transform.position - at.position).magnitude > orderRange ? "Too far from the bar" : WhyNot(venue, slot, player);
        if (why != null)
        {
            PurchaseRejectedRpc(why, RpcTarget.Single(id, RpcTargetUse.Temp));
            return;
        }
        var good = Concept(venue).Goods[slot];
        var info = BarGoods.Get(good);
        player.Cash -= info.Price;
        if (info.Single) _sold.Value |= 1 << (venue * BarConcept.GoodSlots + slot);
        switch (good)
        {
            case BarGood.Sandwich:
            case BarGood.Pie:
                player.ServerHeal(60f);
                player.EatStreetFoodRpc();
                break;
            case BarGood.Ammo:
                var gun = Equipped(id);
                gun.Reserve = Mathf.Min(MaxReserve, gun.Reserve + 12);
                _gear[gun.Slot] = gun;
                break;
            case BarGood.Bat:
            case BarGood.Pistol:
                FreeGearSlot(out int free);
                var item = new Gear { Kind = good == BarGood.Bat ? WeaponKind.Bat : WeaponKind.Pistol, Owner = id, Slot = free, Rounds = good == BarGood.Pistol ? Magazine : Core ? CoreMode.BatHits : 0 };
                lastPosition[free] = player.transform.position;
                if (free < _gear.Count) _gear[free] = item; else _gear.Add(item);
                break;
            case BarGood.Buyer:
                int pays = Offer(player, out var sold);
                if (pays <= 0) return;
                if (LootTable.Get(sold).Worn) player.ServerWear(Loot.None); else player.ServerPutDown(sold);
                player.Cash += pays;
                FoundRpc(id, $"${pays} for the {LootTable.Get(sold).Name.ToLowerInvariant()}", true);
                return;
            case BarGood.Prize:
                var prize = LootTable.Prizes[_luck.Next(LootTable.Prizes.Length)];
                if (player.Kit.Has(prize)) prize = LootTable.Prizes[(Array.IndexOf(LootTable.Prizes, prize) + 1) % LootTable.Prizes.Length];
                player.ServerTake(prize);
                FoundRpc(id, LootTable.Get(prize).Name, true);
                return;
            case var _ when info.Tool != Loot.None:
                player.ServerTake(info.Tool);
                break;
            default:
                player.ServerGiveGood(good);
                break;
        }
        GoodSoldRpc(id, good, venue);
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void GoodSoldRpc(ulong client, BarGood good, int venue) => GoodSold?.Invoke(client, good, venue);
}
