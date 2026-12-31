using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public partial class NightManager
{
    // Only the total crosses the wire. Trouble belongs to the crew even after a disconnect.
    readonly NetworkVariable<int> _chaos = new();
    readonly Dictionary<ulong,double> _nextFightPoint = new();
    int _trouble;
    public int Chaos => _chaos.Value;
    public byte ChaosLevel => (byte)(1 + Chaos / 20);
    public string ChaosName => ChaosLevel switch {
        1 => "Low key", 2 => "Buzzing", 3 => "Rowdy", 4 => "Wild", _ => "Mayhem" };

    void ResetChaos()
    {
        _nextFightPoint.Clear();
        _trouble=0;
        _chaos.Value=0;
    }

    void TickChaos()
    {
        if (Core || CurrentPhase!=NightPhase.Run || ClockMinutes>=SunriseMinutes) return;
        // Keep the pressure steady even when the displayed clock speeds up at last call.
        int total=Mathf.Min(80,_trouble+Mathf.FloorToInt(RunSeconds/10f));
        if (total>Chaos) _chaos.Value=total;
    }

    internal void ReportTrouble(ulong id,int points,bool fight=false)
    {
        if (!IsServer || Core || CurrentPhase!=NightPhase.Run || ClockMinutes>=SunriseMinutes ||
            Chaos>=80 || IsHome(id) || !NetworkManager.ConnectedClients.ContainsKey(id)) return;
        if (fight)
        {
            // Count a crowd hit once, even when several bodies take the impulse.
            double now=NetworkManager.ServerTime.Time;
            if (_nextFightPoint.TryGetValue(id,out double next) && now<next) return;
            _nextFightPoint[id]=now+1;
        }
        _trouble+=points;
        TickChaos();
    }
}
