#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Solo host, about 45 s: a night's worth of trouble in front of the hidden camera, the morning after, the fridge.
/// Logs/photo_review.txt ("Finished: passed"), every picture as Logs/photo_Moment.jpg, screens as Logs/photos_*.png.
/// </summary>
public sealed class PhotoReview : ReviewStage
{
    protected override string LogName => "photo_review";
    [MenuItem("BarCrawl/Test/Photo Review")]
    static void Run() => Begin<PhotoReview>();

    void PutHunter(Vector3 at)
    {
        var v = Var<NightManager.HunterState>("_hunter");
        var s = v.Value;
        s.Mode = HunterMode.Loose; s.Position = at; s.Victim = 0; s.Yaw = Quaternion.LookRotation(Flat(_me.transform.position - at)).eulerAngles.y;
        v.Value = s;
        if (_night.HunterBody) typeof(HunterView).GetField("_placed", Hidden).SetValue(_night.HunterBody, false);   // even if I was looking at the old place
        typeof(NightManager).GetField("_hunterStill", Hidden).SetValue(_night, 0f);
    }

    protected override IEnumerator Body()
    {
        yield return Go(ThemeOf(LootTable.IsVillage), 4711 + 2 * 7919);
        var roll = _night.GetComponent<CameraRoll>();
        _night.StartRun();
        yield return Until(() => _night.CurrentPhase == NightPhase.Run, 3f);
        _night.HunterWakesOverride = 9999f;
        yield return Until(() => roll.Has(Moment.Before), 6f);
        Expect(roll.Has(Moment.Before), "a picture at the taxi");
        Expect(Lane(_night.City.MeetingDoor.position + _night.City.MeetingDoor.forward * 3f, 14f, out var me, out var it), "a clear 14 m");
        Vector3 up = Vector3.up, mid = Vector3.Lerp(me, it, .5f), way = Flat(it - me).normalized;

        // Something from a wall, in my arms.
        var moose = GrabbableProp.All.FirstOrDefault(p => p.Kind == PropKind.MooseHead);
        if (moose == null) { moose = GrabbableProp.All.First(p => p.Kind == PropKind.TrafficCone); Bad("no moose in town"); }
        Stand(mid, it);
        moose.HangUp();
        moose.Body.position = moose.transform.position = mid + way * 1.4f + up * 1.2f;
        yield return Wait(.5f);
        Cursor.lockState = CursorLockMode.Locked;
        _in.GrabOverride = true; _in.GrabPressOverride = true; yield return null; yield return null; _in.GrabPressOverride = false;
        yield return Until(() => roll.Has(Moment.Theft), 4f);
        Note($"held {(_me.GetComponent<PlayerGrab>().Held != null)}, holder {moose.HolderId}, input blocked {_pc.InputBlocked}, moose {(moose.transform.position - _me.transform.position).magnitude:0.0} m");
        Expect(roll.Has(Moment.Theft), "caught with the moose");
        _in.GrabOverride = null;

        // The founder, right behind me.
        yield return Wait(2.6f);
        _night.HunterWatchedOverride = true;   // holds still for his picture
        _me.NoBlinking = true;
        Stand(mid, it);
        PutHunter(mid - way * 2.6f);
        yield return Until(() => roll.Has(Moment.Behind), 4f);
        Note($"statue {_night.Hunter.Mode}, seed {_night.Hunter.Seed == _night.Night.Seed}, view {_night.HunterBody != null}, {(_night.Hunter.Position - _me.transform.position).magnitude:0.0} m, shown {(_night.HunterBody ? (_night.HunterBody.Position - _me.transform.position).magnitude : -1f):0.0} m, seen {_me.SeesHunterNow}, out {_me.KnockedOut}, facing {Vector3.Dot(Camera.main.transform.forward, way):0.00}");
        Expect(roll.Has(Moment.Behind), "not alone");
        yield return Wait(2.6f);
        _night.HunterWatchedOverride = null;
        yield return Until(() => _me.KnockedOut, 5f);
        yield return Until(() => roll.Has(Moment.Caught), 5f);
        Expect(roll.Has(Moment.Caught), "and then he had me");
        PutHunter(me - way * 40f);
        typeof(NightManager).GetField("_hunterStill", Hidden).SetValue(_night, Time.time + 999f);
        _me.ServerResetHealth();
        yield return Until(() => !_me.KnockedOut && !_pc.IsFallen && !_pc.IsGettingUp, 12f);

        // Wasted, flat on my face, then a car.
        Stand(mid, it);
        _me.SetSobrietyRpc(.05f);
        yield return Until(() => roll.Has(Moment.Blackout), 6f);
        Expect(roll.Has(Moment.Blackout), "lights on, nobody home");
        yield return Wait(2.6f);
        _pc.Drunkness.ForceFall(way, false);
        yield return Until(() => roll.Has(Moment.Tumble), 4f);
        Expect(roll.Has(Moment.Tumble), "gravity");
        yield return Until(() => !_pc.IsFallen && !_pc.IsGettingUp, 8f);
        yield return Wait(1f);
        Stand(mid, it);
        yield return Wait(.3f);
        _me.ApplyHitLocal(Vector3.Cross(up, way) * 16f, true);
        CameraRoll.HitByCar();
        yield return Until(() => roll.Has(Moment.Car), 4f);
        Expect(roll.Has(Moment.Car), "right of way");
        yield return Until(() => !_pc.IsFallen && !_pc.IsGettingUp, 8f);

        // On purpose, with the camera.
        _me.SetSobrietyRpc(1f);
        yield return Wait(2.6f);
        _me.ServerTake(Loot.Camera);
        Stand(me, it);
        PutHunter(me + way * 4f);
        typeof(NightManager).GetField("_hunterStill", Hidden).SetValue(_night, Time.time + 999f);
        yield return Wait(.5f);
        Note($"hand {_me.Kit.Hand}, wait {_me.FlashWait:0.0}");
        yield return Use();
        Note($"wait {_me.FlashWait:0.0}");
        yield return Until(() => roll.Has(Moment.Snapped), 3f);
        Expect(roll.Has(Moment.Snapped), "say cheese");
        int kept = roll.Count;

        // Every picture out to disk, then home and the morning after.
        var all = (IDictionary)typeof(CameraRoll).GetField("_kept", Hidden).GetValue(roll);
        foreach (DictionaryEntry e in all) File.WriteAllBytes($"Logs/photo_{e.Key}.jpg", (byte[])e.Value.GetType().GetField("jpg").GetValue(e.Value));
        var results = _night.CurrentPhase;
        _night.ServerPlayerReachedHome(_me.OwnerClientId);
        yield return Until(() => _night.LastNight.Count > 0, 4f);
        Expect(_night.LastNight.Count == Mathf.Min(7, kept) && _night.RollReady, $"{kept} taken, {_night.LastNight.Count} handed in");
        Expect(_night.Fridge.Count == 1 && _night.Fridge[0].Info.Moment is Moment.Behind or Moment.Caught, "the best one is on the fridge: " + (_night.Fridge.Count > 0 ? _night.Fridge[0].Info.Caption.ToString() : "none"));
        yield return Wait(1f);
        _night.CompleteHome(); yield return Wait(.3f); _night.StartNextNight();
        var view = FindFirstObjectByType<PhotoView>(FindObjectsInactive.Include);
        yield return Until(() => _night.CurrentPhase == NightPhase.Briefing && _night.City.Seed == _night.Night.Seed && view.Open, 15f);
        Expect(view.Open && _pc.InputBlocked, "last night's photos are up");
        yield return Wait(.6f);
        Shot("photos_morning");
        yield return Press(); yield return Wait(.4f);
        Shot("photos_second");
        var second = view.Current;
        _night.PinPhoto(second);
        yield return Wait(.3f);
        Expect(_night.Fridge.Count == 1 && _night.Fridge[0] == second, "somebody liked another one better");
        int pages = 0;
        while (view.Open && pages++ < 12) { yield return Press(); yield return Wait(.1f); }
        yield return Wait(.2f);
        Expect(!view.Open && !_pc.InputBlocked && pages == _night.LastNight.Count - 1, $"through all of them in {pages} more presses");
        // A fridge with a few nights on it.
        var book = typeof(NightManager).GetMethod("ServerPin", Hidden);
        var saved = _night.LastNight.ToList();
        for (int i = 0; i < 5 && i < saved.Count; i++)
        {
            _night.GetType().GetMethod("ServerNewRoll", Hidden).Invoke(_night, null);
            _night.HandIn(saved[i].Info, saved[i].Jpg);
            yield return null;
        }
        yield return Wait(.6f);
        Expect(_night.Fridge.Count >= 4, $"{_night.Fridge.Count} on the fridge after a few nights");
        var f = _night.House.At(HouseSpot.Fridge);
        View("photos_fridge", f + new Vector3(.35f, 1.45f, -.25f), f + new Vector3(0f, 1.15f, 1.5f), 62f);
        View("photos_corner", f + new Vector3(2.4f, 1.7f, -3.4f), f + new Vector3(-.3f, 1.1f, 1.2f), 62f);
        yield return House(HouseSpot.Fridge, Vector3.forward);
        Expect(view.Open, "the fridge shows them again");
        view.Close();
    }
}
#endif
