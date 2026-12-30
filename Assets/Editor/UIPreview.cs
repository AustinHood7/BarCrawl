using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// BarCrawl → UI → Preview UI: generates a city in edit mode (not saved into the scene), puts the
/// camera at the taxi drop-off, and renders the real HUD / menu (HudView, MenuView) over it with sample
/// data into Logs/ui_&lt;state&gt;.png at 1920×1080: title, menu, briefing, house, run, drinks menu, last call, results.
/// Runs once automatically per Version.
/// </summary>
[InitializeOnLoad]
public static class UIPreview
{
    const string Version = "3";
    const string Stamp = "Library/UIPreview.version";
    const int W = 1920, H = 1080;

    static UIPreview()
    {
        EditorApplication.delayCall += AutoRun;
    }

    static void AutoRun()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        if (File.Exists(Stamp) && File.ReadAllText(Stamp) == Version) return;
        File.WriteAllText(Stamp, Version);
        Preview();
    }

    [MenuItem("BarCrawl/UI/Preview UI")]
    public static void Preview()
    {
        var log = new StringBuilder("UIPreview\n");
        Directory.CreateDirectory("Logs");
        var temp = new List<GameObject>();
        RenderTexture rt = null;
        CityGenerator gen = null;
        try
        {
            var genGo = new GameObject("UIPreview City (temp)") { hideFlags = HideFlags.HideAndDontSave };
            temp.Add(genGo);
            gen = genGo.AddComponent<CityGenerator>();
            var so = new SerializedObject(gen);
            so.FindProperty("hideObjectNames").arraySize = 0;
            so.ApplyModifiedPropertiesWithoutUndo();
            gen.Generate(24680, 0, 7);
            log.AppendLine("  " + gen.LastReport);

            var camGo = new GameObject("UIPreview Cam") { hideFlags = HideFlags.HideAndDontSave };
            temp.Add(camGo);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 500f;
            rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            if (gen.SpawnPoints.Count > 0)
            {
                var sp = gen.SpawnPoints[Mathf.Min(1, gen.SpawnPoints.Count - 1)];
                cam.transform.SetPositionAndRotation(sp.position + Vector3.up * 2.1f - sp.forward * 4.5f + sp.right * 0.8f,
                    Quaternion.LookRotation(sp.forward + Vector3.down * 0.08f));
            }

            string city = gen.Theme != null ? gen.Theme.displayName.ToUpperInvariant() : "THE CITY";
            string tagline = gen.Theme != null ? gen.Theme.tagline : "";
            string meeting = !string.IsNullOrEmpty(gen.MeetingBarName) ? gen.MeetingBarName : "The Meeting Bar";
            string bar0 = gen.Bars.Count > 0 ? gen.Bars[0].BarName : "The Rusty Anchor";
            string bar1 = gen.Bars.Count > 1 ? gen.Bars[1].BarName : "Neon Lizard";
            Color c0 = gen.Bars.Count > 0 ? gen.Bars[0].NeonColor : UIKit.Pink;
            Color c1 = gen.Bars.Count > 1 ? gen.Bars[1].NeonColor : UIKit.Cyan;

            // ── Title ──
            var title = TitleView.Create(cam);
            temp.Add(title.gameObject);
            title.SetReady(true);
            Shot(cam, rt, "ui_title", log);
            title.gameObject.SetActive(false);

            // ── Connection menu ──
            var menu = MenuView.Create(cam);
            temp.Add(menu.gameObject);
            menu.NameField.text = "Austin";
            menu.SetLanPort(7777);
            menu.ShowMenu(true);
            menu.Snap();
            Shot(cam, rt, "ui_menu", log);

            // In-game: the session bar stays up.
            menu.ShowMenu(false);
            menu.ShowSession(true, "K7QX2M", "Host", 3);
            menu.Snap();

            var hud = HudView.Create(cam);
            temp.Add(hud.gameObject);

            // ── Briefing ──
            hud.SetMode(HudMode.Briefing);
            hud.SetBriefing(new HudView.BriefingData
            {
                night = 2, cash = 50, barsInTown = 7, city = city, tagline = tagline, lastCall = "2:00 AM", sunrise = "5:00 AM",
                meetingBar = meeting, isHost = true, cursorLocked = false,
            });
            hud.SetCash(40);
            hud.SetCompass(true, -24f, meeting.ToUpperInvariant(), 18f, false);
            hud.SetPrompt(null, Color.white);
            hud.Snap();
            Shot(cam, rt, "ui_briefing", log);

            // ── At home ──
            hud.SetHouse(true, "NIGHT 3   ·   BROOKLYN   ·   CREW MONEY $640", "Next: steal the goose", "TAB frees the mouse");
            hud.Snap();
            Shot(cam, rt, "ui_house", log);
            hud.SetHouse(false, "", "", "");

            // ── Run ──
            hud.SetMode(HudMode.Run);
            hud.SetRun(new HudView.RunData
            {
                night = 2, city = city, bars = 2, drinks = 3, crew = 325, carried = 225, drunk = .74f, chaos = 47, chaosLevel = 3, chaosName = "PUBLIC MENACE", clock = "11:48 PM", next = "LAST CALL AT 2:00 AM",
                progress = 0.3f, lastCallMark = 4f / 7f,
            });
            hud.SetFeed(new[]
            {
                new HudView.FeedItem { text = $"<b>You</b> bought a shot at {bar0}", color = c0, drink = DrinkType.Tequila, alpha = 1f },
                new HudView.FeedItem { text = $"<b>Mags</b> bought a cocktail at {bar0}", color = c0, drink = DrinkType.EspressoMartini, alpha = 1f },
                new HudView.FeedItem { text = $"<b>Theo</b> bought water at {meeting}", color = new Color(1f, 0.8f, 0.5f), drink = DrinkType.Water, alpha = 0.6f },
            });
            hud.SetCash(31);
            hud.SetCompass(true, 38f, bar1.ToUpperInvariant(), 84f, false);
            hud.SetPrompt($"Order at {bar0}", c0);
            hud.SetToast("Shot! Down it goes.", UIKit.Good, 1f);
            hud.Snap();
            Shot(cam, rt, "ui_run", log);

            // ── Drinks menu ──
            hud.SetPrompt(null, Color.white);
            hud.SetToast(null, Color.white, 0f);
            hud.SetCompass(false, 0f, null, 0f, false);
            var rows = new List<HudView.MenuRow>();
            for(int i=0;i<Drinks.Shelf.Length;i++)
            {
                var d = Drinks.Shelf[i];
                var info = Drinks.Get(d);
                rows.Add(new HudView.MenuRow { drink = d, name = info.Name, blurb = info.MenuText, price = info.Price, reason = info.Price > 7 ? $"Not enough cash (${info.Price})." : null });
            }
            hud.SetCash(7);
            hud.SetMenu(true, bar0, c0, rows);
            hud.Snap();
            Shot(cam, rt, "ui_drinks", log);

            // ── Last call ──
            hud.SetMenu(false, null, Color.white, null);
            hud.SetRun(new HudView.RunData
            {
                night = 2, city = city, bars = 4, drinks = 6, crew = 700, carried = 450, drunk = .95f, chaos = 93, chaosLevel = 5, chaosName = "CITY EMERGENCY", clock = "2:41 AM", next = "LAST CALL!  HOME BY 5:00 AM",
                lastCallPassed = true, progress = 0.67f, lastCallMark = 4f / 7f,
            });
            hud.SetFeed(new HudView.FeedItem[0]);
            hud.SetCash(4);
            hud.SetCompass(true, -71f, "HOME", 212f, true);
            UIKit.TintPanel((RectTransform)hud.transform.Find("Root/Clock"), UIKit.Bad, 0.35f);
            hud.Snap();
            Shot(cam, rt, "ui_lastcall", log);

            // ── Results ──
            hud.SetMode(HudMode.Results);
            hud.SetResults(new HudView.ResultsData
            {
                night = 2, city = city, bars = 3, playersHome = 2, tier = 3, carried = 450, secured = 450, kept = "Low gravity, Hammer hands", title = "THE MORNING AFTER", button = "NEXT NIGHT",
                rows = new[]
                {
                    new HudView.ResultRow { name = "Austin", drinks = 6, home = true },
                    new HudView.ResultRow { name = "Mags", drinks = 8, home = true },
                    new HudView.ResultRow { name = "Theo", drinks = 3, home = false },
                },
            });
            hud.Snap();
            Shot(cam, rt, "ui_results", log);

            log.AppendLine("Snapshots: Logs/ui_*.png");
        }
        catch (System.Exception e) { log.AppendLine("FAILED: " + e); }
        finally
        {
            if (gen) gen.Clear();
            for (int i = temp.Count - 1; i >= 0; i--) if (temp[i] != null) Object.DestroyImmediate(temp[i]);
            if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
            RenderTexture.active = null;
        }
        Debug.Log(log.ToString());
        File.WriteAllText("Logs/UIPreview.txt", log.ToString());
    }

    static void Shot(Camera cam, RenderTexture rt, string file, StringBuilder log)
    {
        foreach (var t in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) t.ForceMeshUpdate(true, true);
        Canvas.ForceUpdateCanvases();
        var req = new RenderPipeline.StandardRequest { destination = rt };
        if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
        else cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        File.WriteAllBytes($"Logs/{file}.png", tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        RenderTexture.active = null;
        log.AppendLine("  wrote Logs/" + file + ".png");
    }
}
