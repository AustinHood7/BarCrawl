#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

/// <summary>
/// BarCrawl/Test/Skin Suit Review: solo host in The Village, about 90 s. Who wears a skin, what a drunk eye sees of it,
/// when one comes apart (walking past: no; standing about: yes; on the floor: yes), the hunt, the catch, being carried
/// and dropped, the flash, outrunning it, the open bar, and the many-player rule through the host's test switch.
/// Logs/skin_review.txt (look for "Finished: passed"), Logs/skin_*.png. Two machines: Check.exe ... -skins.
/// </summary>
public sealed class SkinReview : CityReviewBase
{
    protected override string LogName => "skin_review";

    [MenuItem("BarCrawl/Test/Skin Suit Review")]
    static void Run() => Begin<SkinReview>();

    NightManager.SkinState Skin(int i) => _night.SkinsNow[i];
    void Private(string field, object value) => typeof(NightManager).GetField(field, Hidden).SetValue(_night, value);
    void Forgive() => ((IDictionary)typeof(NightManager).GetField("_skinSpared", Hidden).GetValue(_night)).Clear();
    float Gap(int i) => Flat(_night.SkinBody(i).Position - _me.transform.position).magnitude;

    static float Arm(PedestrianBody b)
    {
        // Bone lengths, so the pose of the moment doesn't come into it.
        var a = b.GetComponentInChildren<Animator>();
        return (a.GetBoneTransform(HumanBodyBones.LeftLowerArm).localPosition.magnitude + a.GetBoneTransform(HumanBodyBones.LeftHand).localPosition.magnitude) * a.transform.lossyScale.y;
    }

    /// <summary>A place to stand in somebody's way, in their sight.</summary>
    bool Ahead(PedestrianBody b, float far, out Vector3 at)
    {
        Vector3 from = b.transform.position;
        foreach (float turn in new[] { 0f, 25f, -25f, 50f, -50f, 90f, -90f, 180f })
            if (CityNavMesh.Sample(from + Quaternion.Euler(0f, turn, 0f) * b.transform.forward * far, .5f, out at) &&
                NetworkPlayer.Clear(from + Vector3.up * 1.4f, at + Vector3.up * 1.4f) && Mathf.Abs(at.y - from.y) < .6f) return true;
        return Room(b, far, out at);
    }

    void Picture(string name, Vector3 it, float back = 6.5f, float height = 2.2f, float aimAt = 1.6f)
    {
        Vector3 me = _me.transform.position - Vector3.up, to = Flat(it - me), mid = Vector3.Lerp(me, it, .6f);
        Vector3 side = Vector3.Cross(Vector3.up, to.normalized), from = mid + side * back + Vector3.up * height;
        float best = 0f;
        foreach (float sign in new[] { 1f, -1f })
            foreach (float lean in new[] { 0f, .5f, -.5f })
            {
                Vector3 d = (side * sign + to.normalized * lean).normalized;
                float room = Physics.SphereCast(mid + Vector3.up * 1.6f, .3f, d, out var hit, back, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : back;
                if (room > best) { best = room; from = mid + Vector3.up * height + d * (room - .3f); }
            }
        foreach (var a in FindObjectsByType<Animator>(FindObjectsSortMode.None)) a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        View(name, from, mid + Vector3.up * aimAt, 62f);
    }

    protected override IEnumerator Body()
    {
        yield return Go(ThemeOf(LootTable.IsVillage), 1636127572);   // a city with a clear sidewalk near where it drops you
        yield return Until(() => _night.SkinsNow.Count > 0, 10f);
        var skins = _night.SkinsNow;
        Expect(_night.SkinsTonight && skins.Count == 3, $"in {_night.Theme.displayName}, seed {_night.City.Seed}: {skins.Count} skin suits");
        if (skins.Count < 3) yield break;
        bool walkers = true;
        for (int i = 0; i < skins.Count; i++) walkers &= skins[i].Mode == SkinMode.Wearing && skins[i].Ped < 10000 && Crowd.Find(skins[i].Ped) != null;
        Expect(walkers && skins[0].Ped != skins[1].Ped && skins[1].Ped != skins[2].Ped, $"three different walkers wear them ({skins[0].Ped}, {skins[1].Ped}, {skins[2].Ped})");
        int turned = 0; bool onePlayer = false;
        _night.SkinTurned += (s, one) => { turned++; onePlayer = one; };

        _night.SkinGraceOverride = 9999f; _night.HunterWakesOverride = 9999f;
        Private("skinCarries", 14f);
        _night.StartRun();
        yield return Until(() => _night.CurrentPhase == NightPhase.Run, 3f);
        yield return Wait(.5f);

        // ── what you can see of it ──
        var person = Crowd.Find(skins[0].Ped);
        _me.SetSobrietyRpc(1f);
        Expect(Ahead(person, 4f, out var spot), "room in front of the first one");
        Stand(spot, person.transform.position);
        yield return Wait(1.2f);
        float sober = Arm(person);
        Expect(_night.SkinBody(0) != null && _night.SkinBody(0).Seam < .01f, $"sober: just somebody walking (seam {_night.SkinBody(0).Seam:0.00}, arm {sober:0.00} m)");
        Picture("skin_seam_sober", person.transform.position, 2.6f, 1.4f, 1.1f);
        _me.SetSobrietyRpc(.3f);
        yield return Wait(1.5f);
        float drunk = Arm(person);
        Expect(_night.SkinBody(0).Seam > .9f && drunk > sober * 1.2f, $"drunk: the arms are too long (seam {_night.SkinBody(0).Seam:0.00}, arm {drunk:0.00} m)");
        Picture("skin_seam_drunk", person.transform.position, 2.6f, 1.4f, 1.1f);
        var other = Crowd.Bodies.FirstOrDefault(b => b && b.Id < 10000 && b.Id != skins[0].Ped && b.Id != skins[1].Ped && b.Id != skins[2].Ped);
        Expect(other != null && other.GetComponentInChildren<SkinTell>() == null, "and only theirs: other walkers are untouched");
        _me.SetSobrietyRpc(1f);
        yield return Wait(1f);
        Expect(Mathf.Abs(Arm(person) - sober) < sober * .01f, $"sober again: nothing to see ({Arm(person):0.00} m)");

        // ── one player out: don't stop ──
        _night.SkinGraceOverride = 0f;
        for (int k = 0; k < 11; k++)
        {
            if (Ahead(person, k % 2 == 0 ? 4f : 6.8f, out spot)) Stand(spot, person.transform.position);
            yield return Wait(.45f);
        }
        Expect(Skin(0).Mode == SkinMode.Wearing, "five seconds beside it, never standing still: nothing happens");
        if (Ahead(person, 4.5f, out spot)) Stand(spot, person.transform.position);
        yield return Until(() => Skin(0).Mode == SkinMode.Turning, 8f);
        Expect(Skin(0).Mode == SkinMode.Turning && Skin(0).Prey == _me.OwnerClientId + 1, "stood about in front of it: it comes apart");
        Vector3 there = Skin(0).Position;
        yield return Wait(NightManager.SkinSplit * .85f);
        Picture("skin_split", there, 4f, 1.6f, 1.3f);
        yield return Wait(NightManager.SkinSplit * .15f + 1.1f);
        Picture("skin_unfold", there, 6f);
        yield return Wait(NightManager.SkinUnfold - 1.1f + .2f);
        var view = _night.SkinBody(0);
        Expect(turned == 1 && onePlayer, "every machine is told, with the one-player rule");
        Expect(view.Body != null && view.Husk != null && Crowd.Find(skins[0].Ped) == null, "an alien, an empty skin on the floor, and one walker fewer");
        Expect(view.Body.Height > 2.6f, $"it stands {view.Body.Height:0.00} m");
        Picture("skin_risen", view.Position, 6.5f, 2.2f, 1.9f);

        // ── the hunt and the catch ──
        yield return Until(() => Skin(0).Mode == SkinMode.Hunting, 5f);
        Expect(Skin(0).Mode == SkinMode.Hunting && Skin(0).Prey == _me.OwnerClientId + 1, "still standing there: it comes for me");
        float from = Gap(0);
        bool shot = false;
        float limit = Time.time + 12f;
        while (!_me.KnockedOut && Time.time < limit)
        {
            if (!shot && Gap(0) < 2.5f) { shot = true; yield return Wait(.25f); Shot("skin_reach"); Picture("skin_reach_side", view.Position, 5.5f, 2f, 1.7f); }
            yield return null;
        }
        Expect(_me.KnockedOut && Skin(0).Mode == SkinMode.Carrying, $"caught standing still (it came from {from:0.0} m)");
        Vector3 fell = _me.transform.position;
        yield return Wait(3.2f);
        var hips = _me.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips).position;
        Expect(_night.MonsterHand(_me).HasValue && (hips - view.Hand).magnitude < 1.7f, $"carried by the claw (body {(hips - view.Hand).magnitude:0.0} m from it, {Flat(hips - _me.transform.position).magnitude:0.0} m from my own place, which is {Gap(0):0.0} m behind it)");
        Picture("skin_carried", view.Position, 6f, 2f, 1f);
        yield return Until(() => Skin(0).Mode != SkinMode.Carrying, 20f);
        float carried = Flat(_me.transform.position - fell).magnitude;
        Expect(Skin(0).Mode == SkinMode.Loose && carried > 7f, $"carried {carried:0} m and dropped");
        yield return Until(() => !_me.KnockedOut && !_pc.IsFallen && !_pc.IsGettingUp, 14f);
        Expect(!_me.KnockedOut, "on my feet again");
        yield return Wait(4f);
        Expect(Skin(0).Mode == SkinMode.Loose, "and left alone for a while, standing right next to it");

        // ── a flash ──
        Expect(Lane(_me.transform.position, 30f, out var a, out var b), "a clear 30 m");
        Vector3 along = (b - a).normalized;
        _night.SkinPut(0, a);
        Forgive();
        Hold(Loot.Camera);
        Stand(a + along * 6f, a);
        yield return Until(() => Skin(0).Mode == SkinMode.Hunting, 6f);
        Expect(Skin(0).Mode == SkinMode.Hunting, "stood still again: hunted again");
        yield return Use();
        yield return Wait(.3f);
        Expect(Skin(0).Mode == SkinMode.Cowed, "a flash in its eyes: it cowers");
        yield return Wait(1.2f);
        Expect(view.Body.Height < 2.3f, $"down to {view.Body.Height:0.00} m");
        Picture("skin_cowed", view.Position, 5f, 1.8f, 1f);
        _me.ServerLoseKit();

        // ── outrunning it ──
        _night.SkinPut(0, a);
        Forgive();
        Stand(a + along * 5f, b);
        yield return Until(() => Skin(0).Mode == SkinMode.Hunting, 6f);
        yield return Wait(.3f);
        from = Gap(0);
        _in.MoveOverride = Vector2.up; _in.SprintOverride = true;
        yield return Wait(3.2f);
        float ran = Gap(0);
        _in.MoveOverride = Vector2.zero; _in.SprintOverride = null;
        Expect(Skin(0).Mode == SkinMode.Hunting && ran > from + 1.5f, $"sprinting: the gap went from {from:0.0} to {ran:0.0} m");
        Vector3 away = _night.City.SpawnPoints[0].position;
        foreach (var bar in _night.City.Bars) if (Flat(bar.transform.position - a).magnitude > Flat(away - a).magnitude) away = bar.transform.position + bar.transform.forward * 5f;
        CityNavMesh.Sample(away, 3f, out away);
        Stand(away, a);
        yield return Wait(.6f);
        Expect(Skin(0).Mode == SkinMode.Loose, $"{Flat(away - a).magnitude:0} m away: it gives up");

        // ── more than one player out: don't be alone (the host's test switch stands in for the friend) ──
        _night.SkinPut(0, a);
        Forgive();
        _night.SkinAloneOverride = false;
        Stand(a + along * 12f, a);
        yield return Wait(4.5f);
        Expect(Skin(0).Mode == SkinMode.Loose, "with company: standing about is fine");
        Stand(a + along * 4f, a);
        yield return Wait(2.5f);
        Expect(Skin(0).Mode == SkinMode.Loose && Gap(0) > 5.5f, $"walk up to it together and it backs off ({Gap(0):0.0} m)");
        Stand(a + along * 16f, a);
        _in.MoveOverride = Vector2.up;   // walking away, not standing: alone is enough
        _night.SkinAloneOverride = true;
        yield return Wait(1f);
        _in.MoveOverride = Vector2.zero;
        Expect(Skin(0).Mode == SkinMode.Hunting, "alone: it comes at once");
        _night.SkinAloneOverride = false;
        yield return Wait(1.2f);
        Expect(Skin(0).Mode == SkinMode.Loose, "a friend turns up: it stops");

        // ── an open bar ──
        var door = _night.City.Bars[0].transform;
        var counter = _night.OrderPoint(0);
        if (CityNavMesh.Sample(door.position + door.forward * 9f, 3f, out var outside)) _night.SkinPut(0, outside);
        _pc.Teleport(counter.position + Vector3.up * .2f, counter.rotation);
        _night.SkinAloneOverride = true;
        yield return Wait(2f);
        Expect(_night.BarsOpen && Skin(0).Mode == SkinMode.Loose, "alone at the counter of an open bar: safe");
        _night.SkinAloneOverride = null;

        // ── on the floor next to one ──
        _night.SkinPut(0, a, 999f);
        var second = Crowd.Find(skins[1].Ped);
        Expect(Ahead(second, 5f, out spot), "room in front of the second one");
        Stand(spot, second.transform.position);
        yield return Wait(.3f);
        Forgive();
        _me.ServerGoDown();
        yield return Until(() => Skin(1).Mode == SkinMode.Turning, 6f);
        Expect(Skin(1).Mode == SkinMode.Turning, "knocked out in front of another: it comes apart too");
        yield return Until(() => Skin(1).Mode == SkinMode.Carrying, 14f);
        Expect(Skin(1).Mode == SkinMode.Carrying && _me.KnockedOut, "and takes me off the floor");
        yield return Wait(1.5f);
        _night.FlashSkins(_night.SkinBody(1).Position + Vector3.up * 1.8f - Vector3.forward * 3f, Vector3.forward, 0);
        yield return Wait(.2f);
        Expect(Skin(1).Mode == SkinMode.Cowed && !_night.Taken(_me), "a flash makes it drop me");
        yield return Until(() => !_me.KnockedOut && !_pc.IsFallen && !_pc.IsGettingUp, 14f);
        Expect(Skin(2).Mode == SkinMode.Wearing, "the third one never noticed");

        // ── a new city ──
        yield return Go(ThemeOf(LootTable.IsVillage), _night.Night.Seed + 1);
        yield return Until(() => _night.SkinsNow.Count == 3, 10f);
        yield return Wait(.5f);
        bool fresh = _night.SkinsNow.Count == 3;
        for (int i = 0; fresh && i < 3; i++) fresh &= Skin(i).Mode == SkinMode.Wearing && Skin(i).Seed == _night.City.Seed;
        Expect(fresh && FindObjectsByType<AlienBody>(FindObjectsSortMode.None).Length == 0, "a new city: three new suits, no aliens left over");
    }
}
#endif
