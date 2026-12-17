using System;

public static class NpcCombatTests
{
#if UNITY_EDITOR
    [UnityEditor.MenuItem("BarCrawl/Test/NPC combat decisions")]
#endif
    public static void Run()
    {
        void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        var profile = new NpcCombatProfile();
        Check(profile.CanPickUp(NpcWeapon.Bottle, 2f, false, false), "Ignored loose bottle");
        Check(!profile.CanPickUp(NpcWeapon.Pipe, 1f, true, false), "Stole held pipe");
        Check(!profile.CanPickUp(NpcWeapon.Plank, 1f, false, true), "Picked up broken plank");
        Check(!profile.CanPickUp(NpcWeapon.None, 1f, false, false), "Equipped unsupported object");
        Check(!profile.CanPickUp(NpcWeapon.Pipe, 5f, false, false), "Exceeded search radius");
        var restricted = new NpcCombatProfile { allowedWeapons = NpcWeapon.Pipe };
        Check(!restricted.CanPickUp(NpcWeapon.Bottle, 1f, false, false), "Ignored role restriction");
        Check(NpcWeaponStats.For(NpcWeapon.Bottle).Wear >= 4f, "Bottle survived first impact");
        Check(NpcWeaponStats.For(NpcWeapon.Pipe).ExtraReach > NpcWeaponStats.For(NpcWeapon.Bottle).ExtraReach, "Pipe reach");
        Check(NpcWeaponStats.For(NpcWeapon.None).ForceScale == 1f, "Changed fist damage");
        var fighter = new NpcCombatAI(profile);
        var other = new NpcCombatAI(profile);
        fighter.Provoke(7, 4f, 0f);
        Check(fighter.Target == 7 && fighter.Continue(1f, 4f, true), "Lost remote aggressor");
        Check(!other.Engaged, "Shared profile leaked encounter state");
        Check(fighter.CanFollowUp(1.4f, true, true, true), "Dropped close combination");
        Check(!fighter.CanFollowUp(2.2f, true, true, true), "Tracked retreating player");
        Check(!fighter.CanFollowUp(1f, true, true, false), "Tracked through wall");
        Check(!fighter.CanFollowUp(1f, false, true, true), "Tracked fallen player");
        Check(!fighter.CanFollowUp(1f, true, false, true), "Tracked behind fighter");
        fighter.Rest(1f);
        Check(!fighter.Ready(1.5f) && fighter.Ready(2f), "Recovery window");
        fighter.Provoke(0, 4f, 2f);
        Check(fighter.Target == 0 && fighter.Engaged, "Failed to retarget host");
        fighter.Provoke(7, 4f, 3f);
        Check(!fighter.Engaged && fighter.Scared(4f), "Repeated hits should break resolve");
        fighter.Provoke(7, 0f, 5f);
        Check(!fighter.Engaged && !fighter.Ready(5f), "Blocked punch interrupted retreat");
        fighter.Provoke(7, 0f, 16f);
        Check(fighter.Engaged && !fighter.Continue(17f, 13f, true), "Range limit");
        fighter.Provoke(7, 3f, 18f);
        Check(!fighter.Continue(19f, 1f, false), "Pursued fallen or disconnected target");
        fighter.Provoke(7, 3f, 20f);
        Check(!fighter.Continue(30f, 1f, true), "Pursuit never timed out");
        fighter.Provoke(7, 7f, 31f);
        Check(fighter.Engaged, "Old damage carried into new fight");
        var stubborn = new NpcCombatAI(new NpcCombatProfile { resolve = 30, pursuitRange = 25 });
        stubborn.Provoke(8, 15, 0);
        Check(stubborn.Continue(1, 20, true), "Ignored custom profile");
#if UNITY_EDITOR
        UnityEngine.Debug.Log("NPC combat decisions passed");
#endif
    }
}
