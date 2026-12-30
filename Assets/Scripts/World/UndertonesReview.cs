#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>The small wrong things before the blackout, looked at one by one from where a player would stand. Logs/undertones_*.png, Logs/undertones_review.txt.</summary>
public class UndertonesReview : ReviewStage
{
    protected override string LogName => "undertones_review";

    [MenuItem("BarCrawl/Test/Undertones Review")]
    static void Run() => Begin<UndertonesReview>();

    protected override IEnumerator Body()
    {
        string pick = System.IO.File.Exists("Temp/Blackout.city") ? System.IO.File.ReadAllText("Temp/Blackout.city").Trim() : "Village";
        Undertones.WrongOverride = 0f;
        var tv = _night.GetComponentInChildren<HouseTV>(true) ?? FindFirstObjectByType<HouseTV>(FindObjectsInactive.Include);
        Expect(tv != null, "a TV at home");
        if (tv != null)
        {
            Vector3 face = tv.transform.TransformPoint(new Vector3(-.06f, 0f, .25f)), way = tv.transform.forward;
            Expect(!tv.Snowing, "with something on");
            View("undertones_tv", face + way * 2.4f + Vector3.down * .9f, face, 50f);
            HouseTV.Forced = true; yield return Wait(.4f);
            Expect(tv.Snowing, "and only snow after a bad night");
            View("undertones_tv_snow", face + way * 2.4f + Vector3.down * .9f, face, 50f);
            View("undertones_tv_room", face + way * 5.5f + Vector3.down * 1f, face, 70f);
            HouseTV.Forced = false;
        }
        yield return Go(ThemeOf(t => t.displayName.Contains(pick)), 1636127572);
        float end = Time.realtimeSinceStartup + 12f;
        while (_night.HidesNow.Count == 0 && Time.realtimeSinceStartup < end) yield return null;
        _night.SkinGraceOverride = 9999f; _night.HunterWakesOverride = 9999f;
        _night.StartRun();
        yield return Wait(2f);
        var u = _night.GetComponent<Undertones>();
        Expect(u.Posters >= 4, $"{u.Posters} missing-person posters");
        Expect(u.Marks == 0 && u.Skin == null && u.Watcher == null, "and nothing else yet");
        for (int i = 0; i < Mathf.Min(3, u.Posters); i++) View("undertones_poster" + i, u.PosterAt(i) + u.PosterWay(i) * 1.1f, u.PosterAt(i), 45f);
        if (u.Posters > 0) View("undertones_poster_far", u.PosterAt(0) + u.PosterWay(0) * 5f, u.PosterAt(0) + Vector3.up * .2f, 60f);

        Undertones.WrongOverride = .99f;
        Vector3 away = _night.City.MeetingDoor.position + _night.City.MeetingDoor.forward * 5f;
        Stand(away - Vector3.up, away + _night.City.MeetingDoor.forward * 5f);
        end = Time.realtimeSinceStartup + 6f;
        while ((u.Watcher == null || u.Marks == 0) && Time.realtimeSinceStartup < end) yield return null;
        Expect(u.Marks > 0, $"claw marks on {u.Marks} skips");
        for (int i = 0; i < u.Marks; i++) { var c = u.MarkAt(i); View("undertones_claws" + i, c.position - c.forward * 1.9f + Vector3.up * .8f, c.position, 55f); }
        Expect(u.Skin != null, "an empty skin by the bins");
        yield return Wait(1f);
        if (u.Skin != null)
        {
            // From wherever there's most room to stand.
            Vector3 at = u.Skin.position + Vector3.up * 1.5f, from = at; float best = 0f;
            for (int i = 0; i < 12; i++)
            {
                Vector3 d = Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward;
                float room = Physics.SphereCast(at, .25f, d, out var hit, 2.8f, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : 2.8f;
                if (room > best) { best = room; from = at + d * (room - .2f); }
            }
            View("undertones_skin", from, u.Skin.position, 60f);
        }
        if (u.Posters > 0) View("undertones_poster0_late", u.PosterAt(0) + u.PosterWay(0) * 1.1f, u.PosterAt(0), 45f);

        Expect(u.Watcher != null, "somebody behind me");
        if (u.Watcher != null)
        {
            var w = u.Watcher;
            Vector3 there = w.position;
            Stand(_me.transform.position - Vector3.up * 1.05f, there);
            yield return Wait(.7f);
            Shot("undertones_watcher");
            Expect(u.Watcher == w, "who is still there when I turn round");
            Vector3 to = Flat(there - _me.transform.position).normalized;
            Stand(there - to * 3.6f, there);
            yield return Wait(.8f);
            Expect(u.Watcher == null && w != null, "up close: nobody in there");
            yield return Wait(.8f);
            Shot("undertones_empty");
        }
        yield return null;
        u.WatchNow();
        end = Time.realtimeSinceStartup + 7f;
        while (u.Watcher == null && Time.realtimeSinceStartup < end) yield return null;
        if (u.Watcher != null)
        {
            Vector3 there = u.Watcher.position, here = _me.transform.position - Vector3.up * 1.05f;
            Stand(here, there); yield return Wait(1.8f);
            Stand(here, here * 2f - there); yield return Wait(.6f);
            Expect(u.Watcher == null, "looked at, looked away: gone");
        }
        var said = Enumerable.Range(0, 60).Select(_ => Undertones.Overheard()).Where(x => x != null).Distinct().ToArray();
        Expect(said.Length >= 2, $"the barkeep: \"{said.FirstOrDefault()}\"");
        Undertones.WrongOverride = -1f;
    }
}
#endif
