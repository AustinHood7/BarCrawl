using Unity.Netcode;

/// <summary>
/// What this player bought over a bar tonight, one bit per <see cref="BarGood"/>. The host writes it (purchase, use, new night),
/// everyone reads it. Movement and punches use it on the owner, damage and muggings on the host.
/// </summary>
public partial class NetworkPlayer
{
    readonly NetworkVariable<int> _goods = new();
    public int Goods => _goods.Value;
    public bool Has(BarGood good) => (_goods.Value & (1 << (int)good)) != 0;

    internal void ServerGiveGood(BarGood good) { if (IsServer) _goods.Value |= 1 << (int)good; }
    internal void ServerClearGoods() { if (IsServer) _goods.Value = 0; }
    bool ServerUseGood(BarGood good)
    {
        if (!IsServer || !Has(good)) return false;
        _goods.Value &= ~(1 << (int)good);
        return true;
    }
}
