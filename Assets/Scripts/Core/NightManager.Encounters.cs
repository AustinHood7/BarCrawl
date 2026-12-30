using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public partial class NightManager
{
    public enum StreetKind : byte { Food, Dealer, Rivals, Dice, Vending }
    public struct StreetStop : INetworkSerializeByMemcpy, IEquatable<StreetStop>
    {
        public int Seed;
        public StreetKind Kind;
        public Vector3 Position, Facing;
        public Mixer Offer;
        public bool Used;
        public byte Roll, Tier;
        public CrewRole Role;   // Core Mode: who these are (Old = by chaos)
        public byte Size, Side; // how many; a war's two crews stand next to each other in the list: 1 = first, 2 = second
        public int Jackpot => Tier>=5 ? 28 : Tier>=2 ? 20 : 14;
        public int CrewSize => Role!=CrewRole.Old ? Size : Tier>=5 ? 4 : Tier>=3 ? 3 : 2;
        public float AggroRange => Role!=CrewRole.Old ? Role switch { CrewRole.Mugger => 8f, CrewRole.War => 7.5f, CrewRole.Boss => 7f, _ => 6f } : Tier>=5 ? 9f : Tier>=3 ? 7.5f : 5.5f;
        public double PlayedAt;
        public int Cost => Kind==StreetKind.Dice ? 5 : Kind==StreetKind.Vending ? 4 : 0;
        public int Payout => Roll==6 ? Jackpot : Roll>=4 ? 8 : 0;
        public string Result => Kind==StreetKind.Dice ? $"ROLL {Roll}   {((Payout==0) ? "BUST" : "$"+Payout)}" :
            Roll<=2 ? "BAD CAN!" : Roll<=4 ? "PINBALL" : "ROMAN CANDLE";
        public bool Equals(StreetStop s) => Seed==s.Seed && Kind==s.Kind && Position.Equals(s.Position) &&
            Facing.Equals(s.Facing) && Offer==s.Offer && Role==s.Role && Size==s.Size && Side==s.Side && Tier==s.Tier && Used==s.Used && Roll==s.Roll && PlayedAt==s.PlayedAt;
        public Color Tint => Kind switch {
            StreetKind.Dice => new Color(1,.7f,.12f),
            StreetKind.Vending => new Color(.1f,.94f,1),
            StreetKind.Food => new Color(.24f,1f,.63f),
            StreetKind.Dealer => new Color(.89f,.47f,1),
            _ => new Color(1,.25f,.13f) };
        public string Name => Kind switch {
            StreetKind.Dice => "HIGH ROLLER", StreetKind.Vending => "MYSTERY FIZZ",
            StreetKind.Food => "NIGHT BITES", StreetKind.Dealer => "SIDE DEAL", _ => Role switch {
                CrewRole.Loose => "TROUBLE", CrewRole.Mugger => "MUGGER", CrewRole.Bouncer => "THE BOUNCER", CrewRole.Boss => "THE BOSS",
                CrewRole.War => Side==1 ? "EAST SIDE" : "WEST SIDE", _ => "RIVAL CREW" } };
        public string Prompt(NetworkPlayer p)
        {
            if (Kind==StreetKind.Food) return "Free slice   +20% sobriety   ·   steady your feet";
            if (Kind==StreetKind.Rivals && Role!=CrewRole.Old) return Role switch {
                CrewRole.Mugger => CrewSize>1 ? "Muggers   ·   They want your money" : "Mugger   ·   He wants your money",
                CrewRole.Armed => $"{CrewSize} rivals with bottles and pipes   ·   Keep your distance",
                CrewRole.Bouncer => "A bouncer and his friends   ·   Keep your distance",
                CrewRole.War => "Two crews at war   ·   Don't get in between",
                CrewRole.Boss => "The boss and his crew   ·   Something about him is off",
                _ => $"{CrewSize} brawlers   ·   Keep your distance" };
            if (Kind==StreetKind.Rivals) return $"{CrewSize} rivals   ·   Keep your distance";
            if (Cost>p.Cash) return $"{Name}   ·   Need ${Cost}";
            if (Kind==StreetKind.Dice) return $"Bet $5   ·   1–3 lose   /   4–5 pay $8   /   6 pays ${Jackpot}";
            if (Kind==StreetKind.Vending) return Tier>=4 ? "$4   ·   2 in 3 double traits   /   1 in 3 knockdown" : "$4 mystery can   ·   2 in 3 new mix   /   1 in 3 knockdown";
            if (p.Mix.Empty) return "Dealer   ·   Get a drink first";
            if (p.Mix.Additive==Offer) return "Already using "+Drinks.MixName(Offer);
            if (p.Cash<3) return "Dealer   ·   Need $3";
            return $"$3   {Drinks.MixName(Offer)}   ·   {Drinks.Effect(p.Mix.Move,Offer)}";
        }
    }

    NetworkList<StreetStop> _encounters;
    readonly List<StreetStand> _stands = new();
    bool _planned;
    // Independent of the world seed. Only the server rolls, after validating a purchase.
    readonly System.Random _streetChance = new();
#if UNITY_EDITOR
    internal byte ReviewRoll;
#endif
    internal int RouteCount, RoutesCovered, RouteStops;
#if UNITY_EDITOR || BARCRAWL_SPAWN_CHECK
    internal NetworkList<StreetStop> ReviewStops => _encounters;
    internal bool Planned => _planned;
    internal List<EncounterRoutes.Site> ReviewReserves => _reserves;
#endif
    const float UseRange=3.1f;
    readonly List<EncounterRoutes.Site> _reserves = new();
    readonly Dictionary<int,int> _rivalsSpawned = new();
    int _deployed;

    void DeployRivals()
    {
        int wanted=ChaosLevel>=5 ? 2 : ChaosLevel>=3 ? 1 : 0;
        while (_deployed<wanted && _deployed<_reserves.Count)
        {
            var site=_reserves[_deployed];
            foreach (var player in NetworkPlayer.All)
                if (player && (player.transform.position-site.position).sqrMagnitude<16*16) return;
            _encounters.Add(new StreetStop { Seed=Night.Seed, Kind=StreetKind.Rivals,
                Position=site.position, Facing=site.facing, Tier=ChaosLevel });
            _deployed++;
        }
    }
    internal static int RivalId(int index) => 20000+4*index;

    // Rotate the easy stops by seed. Leave room for a drink before a trade or a fight.
    static StreetKind RouteKind(int seed,int index)
    {
        int slot=index%5;
        if (slot==2) return StreetKind.Rivals;
        if (slot==3) return StreetKind.Dealer;
        int choice=((int)((uint)seed%3)+(slot==4 ? 2 : slot))%3;
        return choice switch { 0=>StreetKind.Food, 1=>StreetKind.Dice, _=>StreetKind.Vending };
    }

    void ClearStops()
    {
        foreach (var stand in _stands) stand.Dispose();
        _stands.Clear();
        _reserves.Clear();
        _rivalsSpawned.Clear();
        _deployed=0;
        _planned=false;
        RouteCount=RoutesCovered=RouteStops=0;
    }

    void TickEncounters()
    {
        var crowd=PedestrianSystem.Instance;
        if (!city || !city.HasCity || !crowd || crowd.Layout==null || crowd.Layout.seed!=Night.Seed) return;
        if (IsServer && !_planned && CityNavMesh.Ready && city.MeetingDoor)
        {
            _planned=true;
            if (Kind!=NightKind.None) { PlanCrews(crowd.Layout); return; }
            var sites=EncounterRoutes.Plan(city,crowd.Layout,Core ? 3 : Night.Bars - 3,out RouteCount,out RoutesCovered,out RouteStops,_reserves);
            for (int i=0;i<sites.Count;i++)
            {
                var site=sites[i];
                var kind=site.kind>=0 ? (StreetKind)site.kind : RouteKind(Night.Seed,i);
                if (Core && !CoreMode.Has(kind)) continue;
                _encounters.Add(new StreetStop { Seed=Night.Seed, Tier=ChaosLevel, Position=site.position, Facing=site.facing,
                    Kind=kind, Offer=((i^Night.Seed)&1)==0 ? Mixer.SparkDust : Mixer.Jellybeans });
            }
        }
        if (CurrentPhase!=NightPhase.Run || ClockMinutes>=SunriseMinutes)
        {
            foreach (var stand in _stands) stand.Hide();
            return;
        }
        if (IsServer && Kind==NightKind.None) DeployRivals();
        for (int i=0;i<_encounters.Count;i++)
        {
            var s=_encounters[i];
            if (s.Seed!=Night.Seed) return;
            if (IsServer && !s.Used && s.Tier!=ChaosLevel)
            {
                s.Tier=ChaosLevel;
                _encounters[i]=s;
            }
            int id=RivalId(i);
            if (i==_stands.Count)
            {
                _stands.Add(new StreetStand(s,crowd.Layout.root));
                if (s.Kind!=StreetKind.Rivals && s.Kind!=StreetKind.Vending)
                    crowd.AddEncounterPerson(id,id,s.Position-s.Facing*.53f,s.Facing,false);
            }
            if (s.Kind==StreetKind.Rivals)
            {
                _rivalsSpawned.TryGetValue(i,out int count);
                for (int k=count;k<s.CrewSize;k++)
                {
                    var side=Vector3.Cross(Vector3.up,s.Facing)*(s.Role==CrewRole.War && k==2 ? 0f : k%2==0 ? -.72f : .72f);
                    var position=s.Position+side+(k>=2 ? s.Facing*.98f : Vector3.zero);
                    crowd.AddEncounterPerson(id+k,id,position,s.Facing,true,enforcer:k==3,profile:NightPlan.Fighter(s.Role,k));
                    if (IsServer && s.Role==CrewRole.Armed) ArmRival(crowd.Find(id+k),k);
                    _rivalsSpawned[i]=k+1;
                }
            }
            _stands[i].Draw(s,NetworkManager.ServerTime.Time);
            if (s.Role==CrewRole.War) ShowWar(i,s,crowd);
            if (IsServer && s.Role==CrewRole.Boss && s.Used) TickBoss(i,s,crowd);
            if (!IsServer || s.Used || s.Kind!=StreetKind.Rivals || !PedestrianNet.Instance) continue;
            foreach (var p in NetworkPlayer.All)
            {
                // A dog nobody minds, a taxi sign everybody sees.
                var hat=p.Kit.Hat;
                float notice=s.AggroRange*(hat==Loot.TaxiSign ? 1.8f : 1f)*(p.Wears(Ware.Slippers) ? WareTable.SlipperNotice : 1f);
                if (hat==Loot.DogHead || !CanReachStop(p,s,notice) && !OneOfThemSees(p,id,s,notice)) continue;
                bool started=false;
                for (int k=0;k<s.CrewSize;k++)
                {
                    var rival=crowd.Find(id+k);
                    if (!rival || rival.Hurt || rival.Combat==null || rival.Combat.Scared(Time.time)) continue;
                    rival.Combat.Provoke(p.OwnerClientId,0,Time.time);
                    PedestrianNet.Instance.SendCombatAction(rival,PedReaction.Pursue,p.OwnerClientId,p.transform.position);
                    started=true;
                }
                if (!started) continue;
                ConsumeStop(i,s,p.OwnerClientId);
                break;
            }
        }
    }

    bool CanReachStop(NetworkPlayer p,StreetStop s,float range)
    {
        if (!p || !p.IsSpawned || p.Controller.IsFallen || p.Controller.IsGettingUp || IsHome(p.OwnerClientId)) return false;
        Vector3 from=p.transform.position, delta=s.Position+Vector3.up-from;
        return delta.sqrMagnitude<=range*range && ClearReach(from,delta,delta.magnitude);
    }

    // The middle of where they stand may be behind a parking meter. They aren't.
    bool OneOfThemSees(NetworkPlayer p,int id,StreetStop s,float range)
    {
        if (s.Role==CrewRole.Old || p.Controller.IsFallen || p.Controller.IsGettingUp || IsHome(p.OwnerClientId)) return false;
        for (int k=0;k<s.CrewSize;k++)
        {
            var one=PedestrianSystem.Instance.Find(id+k);
            if (!one || one.Hurt) continue;
            Vector3 delta=one.transform.position+Vector3.up*1.4f-p.transform.position;
            if (delta.sqrMagnitude<=range*range && ClearReach(p.transform.position,delta,delta.magnitude)) return true;
        }
        return false;
    }

    internal int NearbyStop(NetworkPlayer p,out StreetStop stop)
    {
        stop=default;
        if (CurrentPhase!=NightPhase.Run || !p || ClockMinutes>=SunriseMinutes) return -1;
        for (int i=0;i<_encounters.Count;i++)
        {
            var s=_encounters[i];
            if (s.Seed!=Night.Seed || s.Used || !CanReachStop(p,s,s.Kind==StreetKind.Rivals ? s.AggroRange+5.5f : UseRange)) continue;
            stop=s;
            return i;
        }
        return -1;
    }

    internal void UseStop(int index) => UseStopRpc(Night.Seed,index);

    [Rpc(SendTo.Server)]
    void UseStopRpc(int seed,int index,RpcParams args=default)
    {
        ulong id=args.Receive.SenderClientId;
        if (seed!=Night.Seed || CurrentPhase!=NightPhase.Run || ClockMinutes>=SunriseMinutes ||
            index<0 || index>=_encounters.Count || !NetworkManager.ConnectedClients.TryGetValue(id,out var client) ||
            !client.PlayerObject || !client.PlayerObject.TryGetComponent<NetworkPlayer>(out var p)) return;
        var s=_encounters[index];
        if (s.Used || s.Kind==StreetKind.Rivals || !CanReachStop(p,s,UseRange)) return;
        if (s.Cost>0)
        {
            if (p.Cash<s.Cost) return;
            s.Roll=(byte)_streetChance.Next(1,7);
            if (p.Has(BarGood.Dice) && s.Roll<=(s.Kind==StreetKind.Dice ? 3 : 2)) s.Roll=(byte)_streetChance.Next(1,7);
#if UNITY_EDITOR
            if (ReviewRoll is >=1 and <=6) { s.Roll=ReviewRoll; ReviewRoll=0; }
#endif
            s.PlayedAt=NetworkManager.ServerTime.Time;
            if (s.Kind==StreetKind.Dice) p.Cash+=s.Payout-s.Cost;
            else
            {
                p.Cash-=s.Cost;
                if (s.Roll<=2) p.BadCanRpc();
                else
                {
                    var drink=s.Roll<=4 ? DrinkType.IPA : DrinkType.Fireball;
                    s.Offer=s.Roll<=4 ? Mixer.Jellybeans : Mixer.SparkDust;
                    var info=Drinks.Get(drink);
                    var mix=p.Mix.Pour(info,s.Offer);
                    p.ServerSetMix(s.Tier>=4 ? mix.Pour(info,s.Offer) : mix);
                    p.DrinkRpc(drink,s.Offer);
                }
            }
        }
        else if (s.Kind==StreetKind.Dealer)
        {
            if (p.Cash<3 || p.Mix.Empty || p.Mix.Additive==s.Offer) return;
            p.Cash-=3;
            p.ServerSetMix(p.Mix.WithMixer(s.Offer));
        }
        else { p.ServerHeal(40f); p.EatStreetFoodRpc(); }
        ConsumeStop(index,s,id);
    }

    void ConsumeStop(int index,StreetStop s,ulong id)
    {
        s.Used=true;
        _encounters[index]=s;
        StreetResultRpc(id,s.Kind,s.Offer,s.Roll,s.Tier,s.Role);
        if (s.Kind==StreetKind.Rivals && s.Role!=CrewRole.Old) ServerMet(id,NightPlan.FoeOf(s.Role),false);
        if (s.Cost>0 || s.Kind==StreetKind.Rivals) ReportTrouble(id,3);
    }

    public event Action<string,Color> StreetResult;
    [Rpc(SendTo.Everyone,InvokePermission=RpcInvokePermission.Server)]
    void StreetResultRpc(ulong id,StreetKind kind,Mixer offer,byte roll,byte tier,CrewRole role)
    {
        if (NetworkManager.LocalClientId!=id) return;
        var stop=new StreetStop {Kind=kind,Roll=roll,Tier=tier};
        string text=kind switch {
            StreetKind.Dice => stop.Payout==0 ? $"Rolled {roll}   ·   Lost $5" :
                $"Rolled {roll}   ·   Paid ${stop.Payout}   ·   Net +${stop.Payout-stop.Cost}",
            StreetKind.Vending => roll<=2 ? "Bad can!   ·   Knocked down" :
                roll<=4 ? "Pinball   ·   Hold jump to bounce" : "Roman Candle   ·   F / B to cast",
            StreetKind.Food => "Free slice   ·   Balance restored",
            StreetKind.Dealer => Drinks.MixName(offer)+" added to your drink",
            _ => role switch {
                CrewRole.Mugger => "Mugger!   ·   Stay on your feet or he has your money",
                CrewRole.Armed => "They have bottles and pipes   ·   Run or fight!",
                CrewRole.Bouncer => "One of them blocks punches   ·   Shove him, then hit him",
                CrewRole.War => "Both crews turn on you   ·   Run or fight!",
                CrewRole.Boss => "The boss's crew   ·   Run or fight!",
                _ => "Rival crew   ·   Run or fight!" } };
        StreetResult?.Invoke(text,stop.Tint);
    }
}
