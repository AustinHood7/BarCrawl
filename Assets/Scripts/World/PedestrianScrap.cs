using UnityEngine;

/// <summary>Blows between two people of the crowd, for show: they stand where they stand and nobody is hurt. Every machine works
/// out the same one from the shared clock (NightManager.ShowWar), as long as neither has anything better to do.</summary>
public partial class PedestrianBody
{
    GuardDirection _scrapSide;
    PedestrianBody _scrapWith;
    float _scrapT;
    int _scrapFrame = -9;

    /// <summary>In a scrap with somebody else of the crowd right now.</summary>
    internal bool Scrapping => Time.frameCount - _scrapFrame < 3;

    /// <summary>This moment of it: throwing a punch from this side, or taking the other one's (None).</summary>
    internal void Scrap(GuardDirection side, float t, PedestrianBody with)
    {
        if (side == GuardDirection.None && _scrapT < PunchContact && t >= PunchContact)
        {
            _ik?.Recoil(transform.position - with.transform.position, .7f, with._scrapSide);
            CombatFX.Hit(transform, transform.position + Vector3.up * 1.35f, .45f, false, echo: true);
        }
        _scrapSide = side; _scrapT = t; _scrapWith = with; _scrapFrame = Time.frameCount;
    }

    void TickScrap()
    {
        if (!Scrapping || _scrapWith == null || _ik == null) return;
        Face(Flat(_scrapWith.transform.position - transform.position), Time.deltaTime, 8f);
        _ik.Look(_scrapWith.transform.position + Vector3.up * 1.5f);
        if (_scrapSide != GuardDirection.None) _ik.Punch(_scrapSide, _scrapT, false, false);
        else _ik.Guard(GuardDirection.High);
    }
}
