using TMPro;
using UnityEngine;

/// <summary>
/// What people shout during a fight: words over their head and a voice. Local on every machine, picked from the event
/// everybody received, so nothing is sent for it. Throttled per person and for the whole street.
/// </summary>
public class CombatShouts : MonoBehaviour
{
    /// <summary>Duration a Pursue event carries when it's a friend stepping in.</summary>
    public const float Friend = 2f;
    /// <summary>The same for somebody whose moose (or jukebox) just walked out.</summary>
    public const float Robbed = 2.5f;
    /// <summary>And for somebody who heard you coming with it.</summary>
    public const float Loud = 3f;
    const int Voices = 8;

    static readonly string[] Join = { "OI! THAT'S MY MATE!", "TOUCH HIM AGAIN!", "HOLD MY PINT!", "YOU'RE DEAD, PAL!", "WE GOT A PROBLEM?!" };
    static readonly string[] Moose = { "OI! THAT'S OUR MOOSE!", "PUT GERALD BACK!", "MOOSE THIEF!", "NOT GERALD!" };
    static readonly string[] Jukebox = { "THAT'S OUR JUKEBOX!", "I HAD THREE SONGS LEFT!", "PUT THE MUSIC BACK!", "JUKEBOX THIEF!" };
    static readonly string[] TooLoud = { "TURN THAT OFF!", "PEOPLE ARE SLEEPING!", "NOT THIS SONG AGAIN!", "WHERE DID YOU GET THAT?!" };
    static readonly string[] Goose = { "UNHAND THAT GOOSE!", "THAT'S BRENDA!", "SHE BITES, YOU KNOW!", "GOOSE THIEF!" };
    static readonly string[] Chase = { "COME HERE!", "WHERE YOU GOING?!", "YOU WANT SOME?!", "GET BACK HERE!" };
    static readonly string[] Charge = { "RAAAAGH!", "TIMBERRR!", "HAVE IT!", "INCOMIIING!" };
    static readonly string[] Bail = { "NOPE! NOPE! NOPE!", "I'M TOO DRUNK FOR THIS!", "NOT THE FACE!", "I DON'T EVEN KNOW THEM!" };
    static readonly string[] Scream = { "AAAAH!", "RUN!", "SOMEBODY DO SOMETHING!", "I'M OUT!" };
    static readonly string[] Cheer = { "FIGHT! FIGHT! FIGHT!", "OHHHH!", "HIT 'EM BACK!", "GET UP!" };
    static readonly string[] Pockets = { "LET'S SEE THAT WALLET!", "WHAT HAVE WE GOT HERE?" };
    static readonly string[] Thief = { "DRINKS ARE ON YOU!", "THANKS FOR THE CASH!" };
    static readonly string[] Fell = { "OW! OW!", "I MEANT THAT!", "WHO PUT THAT THERE?!" };
    static readonly string[] Tough = { "THAT ALL YOU GOT?!", "I FELT NOTHING!" };
    static readonly string[] Gloat = { "STAY DOWN!", "NIGHT NIGHT!" };
    static readonly string[] BigOne = { "LIGHTS OUT!", "EAT THIS!", "SAY GOODNIGHT!" };
    static readonly string[] Boot = { "STAY DOWN!", "NOT SO TOUGH NOW!", "HAVE SOME BOOT!" };
    static readonly string[] Snap = { "THAT'S IT!!", "NOW YOU'VE DONE IT!", "I'LL BURY YOU!" };

    struct Line { public TextMeshPro text; public PedestrianBody who; public float born, life; }

    static CombatShouts _instance;
    static int _count;
    readonly Line[] _lines = new Line[Voices];
    float _budget;

    /// <summary>Lines shown so far (tests).</summary>
    public static int Shown { get; private set; }

    public static void React(PedestrianBody body, PedReaction reaction, ulong target, float duration)
    {
        if (body == null) return;
        int roll = body.Id * 31 + ++_count * 17;
        bool Chance(float p) => (roll * 7919 & 1023) / 1024f < p;
        switch (reaction)
        {
            case PedReaction.Pursue when Mathf.Approximately(duration, Friend): Say(body, Join, roll, CombatFX.Voice.Hey, true); break;
            case PedReaction.Pursue when Mathf.Approximately(duration, Robbed): Say(body, Steals == Trophy.Jukebox ? Jukebox : Moose, roll, CombatFX.Voice.Roar, true); break;
            case PedReaction.Pursue when Mathf.Approximately(duration, Loud): Say(body, Steals == Trophy.Goose ? Goose : TooLoud, roll, CombatFX.Voice.Roar, true); break;
            case PedReaction.Pursue: if (Chance(0.6f)) Say(body, Chase, roll, CombatFX.Voice.Hey); break;
            case PedReaction.Rush: Say(body, Charge, roll, CombatFX.Voice.Roar, true); break;
            case PedReaction.Counter when body.LoadingHeavy: Say(body, BigOne, roll, CombatFX.Voice.Roar, true); break;
            case PedReaction.Enrage: Say(body, Snap, roll, CombatFX.Voice.Roar, true); break;
            case PedReaction.Stomp: if (Chance(0.6f)) Say(body, Boot, roll, CombatFX.Voice.Laugh, true); break;
            case PedReaction.Retreat: Say(body, Bail, roll, CombatFX.Voice.Scream, true); break;
            case PedReaction.Scatter: if (Chance(0.5f)) Say(body, Scream, roll, CombatFX.Voice.Scream); break;
            case PedReaction.Watch: if (body.Combat == null && Chance(0.4f)) Say(body, Cheer, roll, CombatFX.Voice.Hey); break;
            case PedReaction.Frisk: Say(body, Pockets, roll, CombatFX.Voice.Laugh, true); break;
            case PedReaction.Steal: Say(body, Thief, roll, CombatFX.Voice.Laugh, true); break;
            case PedReaction.Trip: Say(body, Fell, roll, CombatFX.Voice.Grunt, true); break;
            case PedReaction.Brace: if (Chance(0.35f)) Say(body, Tough, roll, CombatFX.Voice.Laugh); break;
            case PedReaction.Disengage:
                foreach (var p in NetworkPlayer.All)
                    if (p != null && p.OwnerClientId == target && p.KnockedOut) Say(body, Gloat, roll, CombatFX.Voice.Laugh);
                break;
        }
    }

    static Trophy Steals => NightManager.Instance != null ? NightManager.Instance.TonightsTrophy : Trophy.Moose;

    static void Say(PedestrianBody body, string[] lines, int roll, CombatFX.Voice voice, bool urgent = false)
    {
        var cam = Camera.main;
        if (cam == null || (cam.transform.position - body.transform.position).sqrMagnitude > 35f * 35f) return;
        if (_instance == null) _instance = new GameObject("Combat Shouts").AddComponent<CombatShouts>();
        _instance.Show(body, lines[(roll & 0x7fffffff) % lines.Length], voice, urgent);
    }

    /// <summary>Somebody in the street says this to you (this machine only).</summary>
    public static void Tell(PedestrianBody body, string words) { if (body != null) Say(body, new[] { words }, 0, CombatFX.Voice.Hey, true); }

    void Show(PedestrianBody body, string words, CombatFX.Voice voice, bool urgent)
    {
        int slot = -1, crowded = 0;
        for (int i = 0; i < Voices; i++)
        {
            ref var l = ref _lines[i];
            bool busy = l.text != null && l.text.gameObject.activeSelf;
            if (busy) crowded++;
            if (busy && l.who == body)
            {
                if (!urgent) return;   // one thing at a time
                slot = i;
                break;
            }
            if (!busy && slot < 0) slot = i;
        }
        if (slot < 0 || !urgent && (_budget < 1f || crowded >= 2)) return;   // chatter never buries a warning
        _budget = Mathf.Max(0f, _budget - 1f);
        ref var line = ref _lines[slot];
        if (line.text == null) line.text = Make();
        line.who = body;
        line.born = Time.time;
        line.life = 1.1f + 0.045f * words.Length;
        line.text.text = words;
        line.text.color = voice switch
        {
            CombatFX.Voice.Roar => UIKit.Bad,
            CombatFX.Voice.Scream => UIKit.Cyan,
            CombatFX.Voice.Laugh => UIKit.Pink,
            CombatFX.Voice.Grunt => UIKit.Text,
            _ => UIKit.Amber,
        };
        line.text.gameObject.SetActive(true);
        Shown++;
        CombatFX.Shout(body.transform.position + Vector3.up * 1.6f, voice, 0.84f + 0.3f * ((body.Id * 37 & 63) / 63f));
    }

    TextMeshPro Make()
    {
        var go = new GameObject("Shout");
        go.transform.SetParent(transform, false);
        var t = go.AddComponent<TextMeshPro>();
        t.font = UIKit.Font(UIKit.Face.Display);
        var mat = UIKit.Shadowed(UIKit.Face.Display);
        if (mat != null) t.fontSharedMaterial = mat;
        t.fontSize = 2.6f;
        t.alignment = TextAlignmentOptions.Bottom;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.rectTransform.pivot = new Vector2(0.5f, 0f);
        t.rectTransform.sizeDelta = new Vector2(6f, 0.5f);
        return t;
    }

    void LateUpdate()
    {
        _budget = Mathf.Min(3f, _budget + Time.deltaTime * 1.5f);
        var cam = Camera.main;
        for (int i = 0; i < Voices; i++)
        {
            ref var l = ref _lines[i];
            if (l.text == null || !l.text.gameObject.activeSelf) continue;
            float age = Time.time - l.born;
            if (cam == null || l.who == null || age > l.life) { l.text.gameObject.SetActive(false); continue; }
            var t = l.text.transform;
            // On the floor, the words go down with them.
            float height = l.who.Current == PedestrianBody.State.Down ? 0.9f : 2.2f;
            Vector3 at = l.who.transform.position + Vector3.up * height;
            float distance = Vector3.Distance(cam.transform.position, at);
            if (height > 1f && distance < 3.4f)
            {
                // Right in your face: over the head is out of view, so shout it across the chest.
                float near = Mathf.InverseLerp(3.4f, 2f, distance);
                Vector3 toCam = cam.transform.position - at;
                toCam.y = 0f;
                at += Vector3.down * (0.95f * near) + toCam.normalized * (0.45f * near);
                distance = Vector3.Distance(cam.transform.position, at);
            }
            // Never behind the clock and the chaos meter.
            Vector3 view = cam.WorldToViewportPoint(at);
            if (view.z > 0.2f && view.y > 0.7f) at = cam.ViewportToWorldPoint(new Vector3(view.x, 0.7f, view.z));
            float size = Mathf.Clamp(distance / 5f, 0.3f, 2.6f);
            t.position = at;
            t.rotation = Quaternion.LookRotation(at - cam.transform.position, Vector3.up)
                * Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 34f) * 3.5f * Mathf.Exp(-age * 3f));
            t.localScale = Vector3.one * (size * (1f + 0.6f * Mathf.Exp(-age * 14f)));
            l.text.alpha = Mathf.Clamp01((l.life - age) * 4f);
        }
    }

    void OnDestroy() { if (_instance == this) _instance = null; }
}
