#ifndef BARCRAWL_POWER
#define BARCRAWL_POWER
// The town's electricity. World/CityPower.cs writes these and does the same sum for the real lights: change both.
float4 _Blackout;       // xy = what the dark closes in on, z = metres round it that still have power (0 = no blackout), w = depth of the dips
float4 _LastLamp;       // xy = the one lamp that goes its own way, z = how bright, w = its reach (0 = there is none)
float _Dark;            // 0 = an ordinary night, 1 = everything is dead, also what isn't on the grid
half CityPower(float3 ws)
{
    if (_Blackout.z <= 0 || ws.y < -25) return 1;              // the crew's house has its own fuse box
    if (_LastLamp.w > 0 && distance(ws.xz, _LastLamp.xy) < _LastLamp.w) return _LastLamp.z;
    float2 cell = (floor(ws.xz / 18) + 0.5) * 18;              // a block goes at once
    if (distance(cell, _Blackout.xy) >= _Blackout.z) return 0;
    return 1 - _Blackout.w * (0.5 + 0.5 * sin(distance(ws.xz, _Blackout.xy) * 0.045 - _Time.y * 2.4));   // under half a dip a second
}
#endif
