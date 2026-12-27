using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Host only. Approximate the compass choices as players drink at successive bars.
// Sample actual walkable paths, then move the stalls out of traffic onto clear pavement.
internal static class EncounterRoutes
{
    internal struct Site
    {
        public Vector3 position, facing;
        public int kind;   // what suits this place, or -1
    }

    internal static List<Site> Plan(CityGenerator city,CityLayout layout,int quota,out int routes,out int covered,out int routeStops,List<Site> reserves)
    {
        var doors = new List<Vector3> { city.MeetingDoor.position };
        foreach (var bar in city.Bars) doors.Add(bar.transform.position);
        var paths = new List<Vector3[]>();
        var pairs = new HashSet<int>();
        var path = new NavMeshPath();
        void AddPath(int i,int j)
        {
            if (!pairs.Add(Mathf.Min(i,j)*32+Mathf.Max(i,j))) return;
            if (NavMesh.SamplePosition(doors[i],out var a,3,NavMesh.AllAreas) &&
                NavMesh.SamplePosition(doors[j],out var b,3,NavMesh.AllAreas) &&
                NavMesh.CalculatePath(a.position,b.position,NavMesh.AllAreas,path) &&
                path.status==NavMeshPathStatus.PathComplete) paths.Add(path.corners);
        }

        // Follow the HUD's nearest unvisited bar from each doorway, then head home.
        var visited = new HashSet<int>();
        int current=0;
        while (visited.Count<quota && visited.Count<city.Bars.Count)
        {
            int next=-1;
            for (int j=1;j<doors.Count;j++)
                if (!visited.Contains(j) && (next<0 || (doors[j]-doors[current]).sqrMagnitude <
                    (doors[next]-doors[current]).sqrMagnitude)) next=j;
            AddPath(current,next);
            visited.Add(next);
            current=next;
        }
        if (city.Home)
        {
            doors.Add(city.Home.position);
            AddPath(current,doors.Count-1);
            doors.RemoveAt(doors.Count-1);
        }
        int priority=paths.Count;
        for (int i=0;i<doors.Count;i++)
        {
            var nearest = new List<int>();
            for (int j=1;j<doors.Count;j++) if (j!=i) nearest.Add(j);
            nearest.Sort((a,b) => (doors[a]-doors[i]).sqrMagnitude.CompareTo((doors[b]-doors[i]).sqrMagnitude));
            for (int rank=0;rank<Mathf.Min(3,nearest.Count);rank++)
            {
                AddPath(i,nearest[rank]);
            }
        }

        routes = paths.Count;
        var sites = new List<Site>();
        var rng = new System.Random(layout.seed ^ 0x47931);
        // Vary only the alternatives, independently of city generation.
        for (int i=paths.Count-1;i>priority;i--)
        {
            int j = rng.Next(priority,i+1);
            (paths[i],paths[j]) = (paths[j],paths[i]);
        }
        bool Served(Vector3[] line)
        {
            foreach (var s in sites)
                for (int k=1;k<line.Length;k++)
                {
                    Vector3 d = line[k]-line[k-1];
                    float t = Mathf.Clamp01(Vector3.Dot(s.position-line[k-1],d)/Mathf.Max(.001f,d.sqrMagnitude));
                    if ((line[k-1]+d*t-s.position).sqrMagnitude < 81f) return true;
                }
            return false;
        }
        // Even on overlapping legs, try for a fresh encounter before filling other streets.
        for (int i=0;i<priority;i++) TryPlace(paths[i]);
        routeStops=sites.Count;
        var places=new List<CityLayout.Area>(layout.areas);
        places.Sort((a,b) => (a.name=="Back lot").CompareTo(b.name=="Back lot") is var late && late!=0 ? late :
            Rank(a).CompareTo(Rank(b)));   // back lots only get what the proper places leave
        int Rank(CityLayout.Area a) => layout.areas.FindIndex(x => x.spot==a.spot);
        foreach (var a in places)
        {
            Vector3 world=layout.World(a.spot);
            if (sites.Count>=city.Bars.Count+8) break;
            if (sites.Exists(s => (s.position-world).sqrMagnitude<18*18) || doors.Exists(d => (d-world).sqrMagnitude<64)) continue;
            if (!NavMesh.SamplePosition(world,out var hit,.8f,NavMesh.AllAreas)) { Debug.LogWarning("EncounterRoutes: no footing at the "+a.name); continue; }
            sites.Add(new Site { position=world, facing=layout.WorldDir(a.spot,a.facing), kind=(int)a.kind });
        }
        int most=Mathf.Max(city.Bars.Count+2,sites.Count+6);
        foreach (var line in paths)
        {
            if (sites.Count>=most) break;
            if (Served(line)) continue;
            TryPlace(line);
            if (sites.Count>=5 && paths.FindAll(Served).Count*4>=routes*3) break;
        }
        covered=paths.FindAll(Served).Count;

        // Finish the original route plan first, then look for spare blocks for late-night crews.
        int initial=sites.Count;
        foreach (var line in paths)
        {
            TryPlace(line);
            if (sites.Count>=initial+2) break;
        }
        reserves.AddRange(sites.GetRange(initial,sites.Count-initial));
        sites.RemoveRange(initial,sites.Count-initial);
        return sites;

        void TryPlace(Vector3[] line)
        {
            float length=0;
            for (int i=1;i<line.Length;i++) length+=Vector3.Distance(line[i-1],line[i]);
            float ideal = length*(.35f+.30f*(float)rng.NextDouble());
            float best = float.MaxValue, walked=0;
            Site choice=default;
            for (int i=1;i<line.Length;i++)
            {
                Vector3 d=line[i]-line[i-1];
                float span=d.magnitude;
                for (float step=0;step<span;step+=2f)
                {
                    float score=Mathf.Abs(walked+step-ideal);
                    if (score>=best) continue;
                    Vector3 p=layout.Flat(line[i-1]+d*(step/span));
                    foreach (float x in layout.xs) TrySide(Vector3.right,x,p.x);
                    foreach (float z in layout.zs) TrySide(Vector3.forward,z,p.z);

                    void TrySide(Vector3 axis,float center,float coordinate)
                    {
                        float offset=coordinate-center;
                        float shift=layout.roadWidth*.5f+layout.sidewalkWidth*.55f-Mathf.Abs(offset);
                        float cost=score+Mathf.Abs(shift)*2f;
                        if (Mathf.Abs(shift)>6f || cost>=best) return;
                        Vector3 normal=axis*Mathf.Sign(offset);
                        Vector3 local=p+normal*shift;
                        local.y=layout.sidewalkHeight;
                        // Leave intersections, doors and alley entrances open.
                        foreach (float cross in axis.x==0 ? layout.xs : layout.zs)
                            if (Mathf.Abs((axis.x==0 ? local.x : local.z)-cross)<layout.roadWidth*.5f+1.5f) return;
                        if (!layout.ClearAt(local,1.05f)) return;
                        Vector3 world=layout.World(local);
                        foreach (var door in doors) if ((door-world).sqrMagnitude<100) return;
                        if (city.Home && (city.Home.position-world).sqrMagnitude<100) return;
                        foreach (var s in sites) if ((s.position-world).sqrMagnitude<24*24) return;
                        if (!NavMesh.SamplePosition(world,out var hit,.5f,NavMesh.AllAreas)) return;
                        foreach (var c in Physics.OverlapBox(world+Vector3.up*1.2f,new Vector3(1,1,1),
                            Quaternion.identity,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                            if (!c.attachedRigidbody) return;
                        best=cost;
                        choice=new Site { position=world, facing=-layout.WorldDir(local,normal), kind=-1 };
                    }
                }
                walked+=span;
            }
            if (best<float.MaxValue) sites.Add(choice);
        }
    }
}
