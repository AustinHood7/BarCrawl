#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Tuning = PlayerCombat.ArmTuning;

// This component only exists for a dedicated editor play session. Never save the pad in a scene.
public sealed class CombatPlayground : MonoBehaviour
{
    const string KeyRoot = "BarCrawl.CombatLab.v1.";
    const string Menu = "BarCrawl/Test/Combat Playground";
    static readonly Vector3 Origin = new(0, 300, 0);
    static readonly string[] Modes = { "Manual", "Momentum", "Assisted" };
    readonly Tuning[] profiles = new Tuning[3];
    readonly List<NetworkObject> props = new();
    NetworkPlayer player;
    PlayerCombat combat;
    PlayerInputReader input;
    DrunkPhysics drunk;
    ThirdPersonCamera view;
    PedestrianBody fighter;
    Rigidbody bag;
    Collider[] dummyParts;
    float nearest, nearestLive, lastSample;
    Vector3 closestWrist;
    TrailRenderer trail;
    bool ready, panel, slow, traces = true, spar, checking, rating, knocking, lastRight;
    int mode;
    float oldTime, peak, nextChallenge;
    string last = "No contact yet";
    Vector3 fighterStart, fighterHome;
    Quaternion fighterRotation;
    bool fromMenu;
    static readonly Color[] Accents = { new(1f,0.78f,0.37f), new(0.35f,0.9f,1f), new(1f,0.52f,0.78f) };
    static readonly string[] Descriptions = { "Direct grip", "Heavy fist   /   longer follow-through", "Guided elbow   /   extra reach" };

    public static void AttachToSolo()
    {
        new GameObject("Combat Playground").AddComponent<CombatPlayground>().fromMenu = true;
    }

    [MenuItem(Menu)]
    static void Launch() => Enter(false);

    [MenuItem(Menu + " Check")]
    static void Check() => Enter(true);

    // Hit rates over repeated identical input. One pass of the full check can't tell a regression from noise.
    [MenuItem(Menu + " Hit Rate")]
    static void Rate() => Enter(true, true);

    // Real fists on real people: how many punches until they go down?
    [MenuItem(Menu + " Knockdowns")]
    static void Knock() => Enter(true, true, true);

    static void Enter(bool test, bool rate = false, bool knock = false)
    {
        var scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || scene.isDirty ||
            scene.path != "Assets/Scenes/Night_Greybox.unity" || SceneManager.sceneCount != 1)
        {
            Debug.LogWarning("Combat Playground needs only the saved Night_Greybox scene open in Edit Mode.");
            return;
        }
        SessionState.SetInt(KeyRoot, knock ? 4 : rate ? 3 : test ? 2 : 1);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Install()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode) SessionState.EraseInt(KeyRoot);
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            int request = SessionState.GetInt(KeyRoot, 0);
            SessionState.EraseInt(KeyRoot);
            if (request == 0) return;
            var lab = new GameObject("Combat Playground").AddComponent<CombatPlayground>();
            lab.checking = request >= 2;
            lab.rating = request == 3;
            lab.knocking = request == 4;
        };
    }

    IEnumerator Start()
    {
        oldTime = Time.timeScale;
        PedestrianNet.Calm = true;   // sparring is one on one
        if (!fromMenu) yield return new WaitForSecondsRealtime(2);
        var net = NetworkManager.Singleton;
        if (!fromMenu)
        {
            if (net == null || net.IsListening || !net.TryGetComponent(out UnityTransport transport))
            {
                Fail("Expected an idle local network manager");
                yield break;
            }
            transport.SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
            if (!net.StartHost()) { Fail("Could not start solo host"); yield break; }
        }
        float end = Time.realtimeSinceStartup + 60;
        while (NetworkPlayer.Local == null && Time.realtimeSinceStartup < end) yield return null;
        yield return new WaitForSecondsRealtime(4);
        player = NetworkPlayer.Local;
        view = FindAnyObjectByType<ThirdPersonCamera>();
        if (!player || !view) { Fail("Missing player or camera"); yield break; }
        input = player.GetComponent<PlayerInputReader>();
        combat = player.GetComponent<PlayerCombat>();
        drunk = player.GetComponent<DrunkPhysics>();
        var hud = FindAnyObjectByType<CrawlHUD>();
        if (hud) hud.enabled = false;
        drunk.ShowDebugHud = false;
        var connection = FindAnyObjectByType<ConnectionMenu>();
        if (connection) connection.enabled = false;
        var menu = FindAnyObjectByType<MenuView>();
        if (menu) menu.ShowSession(false, null, "", 0);
        for (int i = 0; i < profiles.Length; i++)
        {
            profiles[i] = Defaults(i);
            if (!checking && EditorPrefs.HasKey(KeyRoot + i))
                JsonUtility.FromJsonOverwrite(EditorPrefs.GetString(KeyRoot + i), profiles[i]);
        }
        Build();
        SelectMode(checking ? 0 : 2);
        combat.PracticeHit += Record;
        drunk.SetSobriety(1f);
        ready = true;
        ResetPad();
        Open(false);
        Debug.Log("Combat Playground ready. Tab opens tuning.");
        if (knocking) yield return Knockdowns();
        else if (rating) yield return HitRate();
        else if (checking) yield return Exercise();
    }

    bool checkFailed;
    bool? originalView;
    void Fail(string reason)
    {
        if (originalView.HasValue && view) view.FirstPerson = originalView.Value;
        checkFailed = true;
        Debug.LogError("Combat Playground failed: " + reason);
        EditorApplication.ExitPlaymode();
    }

    static Tuning Defaults(int i) => i switch
    {
        1 => new Tuning { mass = 1.16f, spring = 385, damping = 17, rotation = 1 },
        2 => PlayerCombat.Assisted(),
        _ => new Tuning()
    };

    void SelectMode(int i)
    {
        mode = i;
        combat.Tuning = profiles[i];
        trail.sharedMaterial.color = Accents[i];
        peak = 0;
        last = "No contact yet";
        trail.Clear();
    }

    void Record(string target, float speed, float power)
    {
        last = $"{target}   /   {speed:0.0} m/s   /   {power:0.0} power";
    }

    void Open(bool value)
    {
        panel = value;
        player.Controller.InputBlocked = value;
        Cursor.lockState = value ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = value;
        Clock();
    }

    void Clock() => Time.timeScale = panel ? 0f : slow ? oldTime * 0.3f : oldTime;

    void OnDestroy()
    {
        if (combat) { combat.PracticeHit -= Record; combat.Tuning = null; }
        Time.timeScale = oldTime;
        foreach (var material in finishes.Values) Destroy(material);
        if (trail) Destroy(trail.sharedMaterial);
    }

    void Update()
    {
        if (!ready || !combat || !player || !input) return;
        if (NetworkManager.Singleton.ConnectedClientsIds.Count > 1) { Fail("Solo host only"); return; }
        if (input.LabPressed(Key.Tab)) Open(!panel);
        if (input.LabPressed(Key.Digit1) || input.LabPressed(Key.Numpad1)) SelectMode(0);
        if (input.LabPressed(Key.Digit2) || input.LabPressed(Key.Numpad2)) SelectMode(1);
        if (input.LabPressed(Key.Digit3) || input.LabPressed(Key.Numpad3)) SelectMode(2);
        if (input.LabPressed(Key.F6)) { slow = !slow; Clock(); }
        if (input.LabPressed(Key.F7)) traces = !traces;
        if (input.LabPressed(Key.F8) || player.transform.position.y < Origin.y - 3) ResetPad();
        if (input.LabPressed(Key.F9)) Spar(!spar);
        if (spar && fighter && !fighter.Hurt && !fighter.Combat.Engaged && !fighter.Combat.Scared(Time.time) &&
            !player.Controller.IsFallen && !player.Controller.IsGettingUp && Time.time >= nextChallenge)
        {
            if (fighter.transform.position.y < Origin.y - 2) fighter.transform.position = SparPoint;
            fighter.Combat.Provoke(player.OwnerClientId, 0, Time.time);
            fighter.Play(PedReaction.Pursue, Vector3.zero, player.transform.position, player.OwnerClientId, 0, 0);
            nextChallenge = Time.time + 1;
        }
    }

    void LateUpdate()
    {
        if (!ready || !combat || !trail || !player) return;
        peak = Mathf.Max(peak, combat.WristSpeed);
        if (dummyParts != null && combat.PhysicalFists && lastSample != Time.fixedTime)
        {
            lastSample = Time.fixedTime;
            var wrist = combat.FistWorld;
            foreach (var part in dummyParts)
            {
                float gap = Vector3.Distance(part.ClosestPoint(wrist), wrist);
                if (gap < nearest)
                {
                    nearest = gap;
                    closestWrist = wrist - part.attachedRigidbody.position;
                }
                if (combat.Swinging) nearestLive = Mathf.Min(nearestLive, gap);
            }
        }
        if (lastRight != combat.FistRight || !traces) trail.Clear();
        lastRight = combat.FistRight;
        trail.transform.position = combat.FistWorld;
        trail.emitting = traces && combat.PhysicalFists && combat.WristSpeed > 0.6f;
    }

    static readonly Vector3 SparPoint = Origin + new Vector3(-1.55f, 0, 1.55f);

    void Spar(bool active)
    {
        if (!fighter && PedestrianSystem.Instance != null)
        {
            foreach (var p in PedestrianSystem.Instance.Bodies)
                if (p && p.Id < 10000 && p.Personality == PedPersonality.Grumpy && p.Combat != null && !p.Busy && p.IK != null)
                {
                    fighter = p;
                    fighterStart = p.transform.position;
                    fighterHome = p.HomeWorld;
                    fighterRotation = p.transform.rotation;
                    break;
                }
        }
        if (!fighter) { last = "No free sparring partner"; return; }
        spar = active;
        if (fighter.Current == PedestrianBody.State.Shove)
            PedestrianNet.Instance.SendCombatAction(fighter, PedReaction.StopCombo, player.OwnerClientId, player.transform.position);
        fighter.HomeWorld = active ? SparPoint : fighterHome;
        fighter.ResetNow();
        fighter.transform.SetPositionAndRotation(active ? fighter.HomeWorld : fighterStart,
            active ? Quaternion.LookRotation(Vector3.right + Vector3.back) : fighterRotation);
        nextChallenge = 0;
        if (active)
        {
            fighter.Combat.Provoke(player.OwnerClientId, 0, Time.time);
            fighter.Play(PedReaction.Pursue, Vector3.zero, player.transform.position, player.OwnerClientId, 0, 0);
        }
    }


    static readonly Vector3 BagPoint = Origin + new Vector3(0, 1.39f, 1.2f);
    readonly Dictionary<Color, Material> finishes = new();
    static readonly Color Red = new(0.62f, 0.065f, 0.038f), Dark = new(0.07f, 0.085f, 0.11f),
        Gold = new(0.96f, 0.65f, 0.23f), Cream = new(0.93f, 0.84f, 0.67f);

    GameObject Part(string label, Vector3 position, Vector3 scale, Color color,
        PrimitiveType shape = PrimitiveType.Cube, Transform parent = null, bool solid = true)
    {
        var go = GameObject.CreatePrimitive(shape);
        go.name = label;
        go.transform.SetPositionAndRotation(Origin + position, Quaternion.identity);
        go.transform.localScale = scale;
        go.transform.SetParent(parent ? parent : transform, true);
        if (!solid) go.GetComponent<Collider>().enabled = false;
        if (!finishes.TryGetValue(color, out var mat))
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
            finishes.Add(color, mat);
        }
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    void Build()
    {
        Part("Mat", new(0,-0.15f,0), new(16,0.3f,14), new Color(0.19f,0.23f,0.26f));
        for (int i = 0; i < 4; i++)
        {
            var wall = Quaternion.Euler(0, 90*i, 0);
            float z = i % 2 == 0 ? 7 : 8, width = i % 2 == 0 ? 16 : 14;
            Part("Wall", wall * new Vector3(0,1.8f,z), new(width,3.6f,0.2f), Dark).transform.rotation = wall;
            Part("Rail", wall * new Vector3(0,1.1f,z-0.11f), new(width,0.18f,0.03f), Red).transform.rotation = wall;
            Part("Boundary", wall * new Vector3(0,0.002f,z-1), new(width-2,0.003f,0.065f), Gold,
                solid:false).transform.rotation = wall;
        }
        for (int i = -1; i <= 1; i++)
            Part("Distance", new(0,0.002f,i*0.5f), new(1.3f,0.003f,0.04f), Cream, solid:false);
        var lamp = new GameObject("Ring light").AddComponent<Light>();
        lamp.transform.position = Origin + new Vector3(-1,4,-1);
        lamp.type = LightType.Point;
        lamp.range = 15;
        lamp.intensity = 11;
        lamp.color = new Color(1,0.85f,0.72f);
        var fill = new GameObject("Cool fill").AddComponent<Light>();
        fill.transform.position = Origin + new Vector3(3,3,2);
        fill.type = LightType.Point;
        fill.range = 12;
        fill.intensity = 7;
        fill.color = new Color(0.57f,0.76f,1);

        var sack = Part("Heavy bag", BagPoint-Origin, new(0.49f,0.64f,0.49f), Red, PrimitiveType.Cylinder);
        bag = sack.AddComponent<Rigidbody>();
        bag.mass = 9;
        bag.angularDamping = 1.6f;
        var joint = sack.AddComponent<ConfigurableJoint>();
        joint.autoConfigureConnectedAnchor = false;
        joint.anchor = new Vector3(0, 1.5f/0.64f, 0);
        joint.connectedAnchor = BagPoint + Vector3.up*1.5f;
        joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
        Part("Strap", new(0,2.45f,1.2f), new(0.055f,0.86f,0.055f), Dark, parent:sack.transform, solid:false);
        Part("Beam", new(0,3,4), new(0.15f,0.18f,6), Dark);
        foreach (float y in new[]{0.83f,1.43f,1.92f})
            Part("Band", new(0,y,1.2f), new(0.5f,0.035f,0.5f), y == 1.43f ? Cream : Dark,
                PrimitiveType.Cylinder, sack.transform, false);

        var dummy = new GameObject("Dummy").AddComponent<Rigidbody>();
        dummy.transform.position = Origin + new Vector3(-2.8f,0,1.2f);
        dummy.constraints = RigidbodyConstraints.FreezeAll;
        dummy.useGravity = false;
        Part("Head", new(-2.8f,1.67f,1.2f), new(0.31f,0.38f,0.32f), Gold, PrimitiveType.Sphere, dummy.transform);
        Part("Chest", new(-2.8f,1.17f,1.2f), new(0.52f,0.37f,0.36f), Red, PrimitiveType.Cylinder, dummy.transform);
        Part("Stand", new(-2.8f,0.41f,1.2f), new(0.17f,0.43f,0.17f), Dark, PrimitiveType.Cylinder, dummy.transform);
        Part("Base", new(-2.8f,0.07f,1.2f), new(0.68f,0.07f,0.68f), Dark, PrimitiveType.Cylinder, dummy.transform);
        if (rating) dummyParts = dummy.GetComponentsInChildren<Collider>();

        Part("Table", new(3,0.8f,2), new(2,0.1f,1), new Color(0.38f,0.19f,0.11f));
        foreach (float x in new[]{2.2f,3.8f})
            Part("Leg", new(x,0.38f,2), new(0.14f,0.76f,0.72f), Dark);
        trail = new GameObject("Wrist path").AddComponent<TrailRenderer>();
        trail.emitting = false;
        trail.time = 0.4f;
        trail.minVertexDistance = 0.035f;
        trail.startWidth = 0.019f;
        trail.endWidth = 0;
        trail.sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = Gold };
    }

    void ResetPad()
    {
        if (spar) Spar(false);
        player.Controller.Teleport(Origin + Vector3.up*0.05f, Quaternion.identity);
        bag.position = BagPoint;
        bag.rotation = Quaternion.identity;
        bag.linearVelocity = bag.angularVelocity = Vector3.zero;
        foreach (var prop in props) if (prop && prop.IsSpawned) prop.Despawn();
        props.Clear();
        foreach (var entry in NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs)
        {
            if (!entry.Prefab || !entry.Prefab.GetComponent<GrabbableProp>()) continue;
            void Spawn(PropKind kind, Vector3 at)
            {
                var go = Instantiate(entry.Prefab, Origin + at, Quaternion.identity);
                go.GetComponent<GrabbableProp>().Setup(kind);
                var obj = go.GetComponent<NetworkObject>();
                obj.Spawn(true);
                props.Add(obj);
            }
            Spawn(PropKind.Stool, new(2,0.56f,0.8f));
            Spawn(PropKind.Stool, new(4,0.56f,0.8f));
            Spawn(PropKind.Bottle, new(2.5f,1.13f,2));
            Spawn(PropKind.Bottle, new(3.4f,1.13f,2));
            break;
        }
        SelectMode(mode);
    }


    static readonly Color Ink = new(0.045f, 0.052f, 0.075f, 0.96f);
    static void Fill(Rect rect, Color c)
    {
        GUI.color = c;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    static void Label(float x, float y, string text, Color color, int size = 14)
    {
        GUI.color = color;
        var font = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = FontStyle.Bold };
        GUI.Label(new Rect(x,y,740,28), text, font);
        GUI.color = Color.white;
    }

    static float Slider(int y, string name, float v, float lo, float hi, string unit = "")
    {
        Label(34,y,name,Cream);
        float result = GUI.HorizontalSlider(new Rect(190,y+6,168,18), v, lo, hi);
        Label(372,y,result.ToString(hi > 100 ? "0" : "0.00") + unit,Gold);
        return result;
    }

    void OnGUI()
    {
        if (ready && (!combat || !drunk)) return;
        if (!ready)
        {
            Fill(new(0,0,Screen.width,Screen.height), Ink);
            Label(Screen.width/2-160,Screen.height/2-14,"Loading combat playground…",Gold,20);
            return;
        }
        var before = GUI.matrix;
        float scale = Mathf.Min(Screen.width/780f, Screen.height/636f, 1.6f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
        float height = Screen.height/scale, width = Screen.width/scale;
        if (!panel)
        {
            Fill(new(16,16,370,139), Ink);
            Fill(new(16,16,4,139),Accents[mode]);
            Label(32,23,$"MODE  /  {mode+1}    {Modes[mode].ToUpperInvariant()}    {(slow ? "0.3x" : "")}",Accents[mode],18);
            Label(32,124,$"{combat.Tuning.mass:0.00} kg   •   {Descriptions[mode]}",Accents[mode],13);
            Label(32,54,$"Wrist  {combat.WristSpeed:0.0} m/s       Peak  {peak:0.0} m/s",Color.white);
            Label(32,78,last,Cream);
            Label(32,100,$"Drunk  {drunk.Drunk:P0}     •     {(spar ? "Sparring" : "Practice")}     •     Tab  Tune",Gold,13);
            Fill(new(16,155,370,29),Ink);
            string read = player.Controller.Dashing ? "DASH" :
                combat.JumpPunchReady ? "Superman   /   Sweep down" :
                combat.SpinCharge > 0f ? $"Windup  {combat.SpinCharge:P0}    /    Swing through" : combat.Chain > 0 ?
                $"{combat.LastContact}    /    {combat.Chain}x chain" : "Shift twice  Dash      Ctrl  Dodge";
            Label(32,155,read,Gold);
            Fill(new(16,height-48,748,34),Ink);
            Label(30,height-43,"1–3  Mode      Tab  Tune      V  View      F6  Slow      F7  Trail      F8  Reset      F9  Spar",Cream,14);
            Fill(new(width/2-1.5f,height/2-1.5f,3,3), Cream);
        }
        else
        {
            Fill(new(16,16,468,604),Ink);
            Fill(new(16,16,468,4),Gold);
            Label(34,32,"COMBAT  /  PLAYGROUND",Gold,20);
            Label(381,36,"PAUSED",Cream);
            for (int i = 0; i < 3; i++)
            {
                GUI.backgroundColor = mode == i ? Accents[i] : Color.white;
                if (mode == i) Fill(new(34+i*146,110,140,3),Accents[i]);
                if (GUI.Button(new Rect(34+i*146,75,140,34), $"{i+1}   {Modes[i]}")) SelectMode(i);
            }
            GUI.backgroundColor = Color.white;
            var p = profiles[mode];
            p.mass = Slider(122,"Fist mass",p.mass,0.42f,1.4f," kg");
            p.spring = Slider(157,"Stiffness",p.spring,300,760);
            p.damping = Slider(192,"Damping",p.damping,14,42);
            p.extension = Slider(227,"Extra reach",p.extension,0.1f,0.68f," m");
            p.sensitivity = Slider(262,"Hand sensitivity",p.sensitivity,0.45f,2,"x");
            p.recovery = Slider(297,"Hit recovery",p.recovery,0.25f,0.85f," s");
            p.rotation = Slider(332,"Shoulder turn",p.rotation,0,1);
            p.assist = Slider(367,"Elbow assist",p.assist,0,1);
            Fill(new(34,401,430,1),Color.gray);
            drunk.SetSobriety(1-Slider(415,"Drunkenness",drunk.Drunk,0,1));
            slow = GUI.Toggle(new Rect(34,455,135,24),slow," Slow motion");
            traces = GUI.Toggle(new Rect(190,455,155,24),traces," Wrist trail");
            bool fight = GUI.Toggle(new Rect(345,455,120,24),spar," Sparring");
            if (fight != spar) Spar(fight);
            if (GUI.Button(new(34,490,140,32),"Reset arena")) ResetPad();
            if (GUI.Button(new(180,490,140,32),"Mode defaults"))
            {
                profiles[mode] = Defaults(mode);
                SelectMode(mode);
                EditorPrefs.DeleteKey(KeyRoot + mode);
            }
            if (GUI.Button(new(326,490,140,32),"Save mode"))
            {
                EditorPrefs.SetString(KeyRoot + mode, JsonUtility.ToJson(profiles[mode]));
                last = Modes[mode] + " saved locally";
            }
            Label(34,530,"Saved modes apply only to this editor’s playground.",Cream,13);
            GUI.backgroundColor = Gold;
            if (GUI.Button(new(34,565,432,36),"Resume     [ Tab ]")) Open(false);
            GUI.backgroundColor = Color.white;
        }
        GUI.matrix = before;
    }

    // Drive the same sprint edges, movement and hand deltas used in play.
    // The chase camera foreshortens a shoulder circle. Review the same four phases in profile.
    void CaptureProfile(int phase)
    {
        var camera = new GameObject("Windup profile").AddComponent<Camera>();
        var rt = RenderTexture.GetTemporary(480, 540, 24);
        var previous = RenderTexture.active;
        var image = new Texture2D(480, 540, TextureFormat.RGB24, false);
        try
        {
            Vector3 centre = player.transform.position + Vector3.up * 0.28f;
            camera.transform.position = centre + new Vector3(3.1f, 0.15f, -0.5f);
            camera.transform.LookAt(centre);
            camera.fieldOfView = 51f;
            camera.targetTexture = rt;
            camera.Render();
            RenderTexture.active = rt;
            image.ReadPixels(new Rect(0, 0, 480, 540), 0, 0);
            System.IO.File.WriteAllBytes($"Logs/lab-profile{phase}.png", image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previous;
            camera.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            Destroy(image);
            Destroy(camera.gameObject);
        }
    }

    IEnumerator MissCheck()
    {
        var pc = player.Controller;
        foreach (float d in new[] { 0f, 0.6f, 0.95f })
        {
            // The preceding stumble can turn into a fall after the initial
            // sample. Teleporting a limp player won't restore their hands.
            float readyBy = Time.time + 12f;
            while ((pc.IsFallen || pc.IsGettingUp || drunk.InGrace) && Time.time < readyBy) yield return null;
            if (pc.IsFallen || pc.IsGettingUp || drunk.InGrace) { Fail("Windup recovery"); yield break; }
            view.FirstPerson = d < 0.5f;
            pc.Teleport(Origin + new Vector3(-5,0.04f,-4), Quaternion.identity);
            drunk.SetSobriety(1f - d);
            yield return new WaitForSeconds(0.4f);
            int before = combat.SpinMisses;
            input.RightPunchOverride = true;
            yield return new WaitForSeconds(0.25f);
            int capture = 0;
            Bounds arc = new Bounds();
            bool measured = false;
            Vector2 prev = Vector2.zero;
            for (float t = 0; t < 1.8f; t += Time.deltaTime)
            {
                if (t > 0.9f)
                {
                    Vector3 wrist = pc.transform.InverseTransformPoint(combat.FistWorld);
                    if (!measured) { arc = new Bounds(wrist, Vector3.zero); measured = true; }
                    arc.Encapsulate(wrist);
                }
                if (capture < 4 && t > 1.14f + 0.2f * capture)
                {
                    string suffix = capture == 0 ? "" : "-" + capture;
                    ScreenCapture.CaptureScreenshot($"Logs/lab-wheel{before}{suffix}.png");
                    if (before == 1) CaptureProfile(capture);
                    capture++;
                }
                float angle = t * 4f * Mathf.PI / 1.8f;
                Vector2 point = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 17f;
                input.LookDegreesOverride = point - prev;
                prev = point;
                yield return null;
            }
            Debug.Log($"Windup arc min={arc.min} max={arc.max}");
            if (arc.min.z > -0.42f || arc.max.z < 0.42f || arc.size.y < 1.2f)
            { Fail("Incomplete shoulder circle"); yield break; }
            if (combat.SpinMisses != before) { Fail("Circling counted as miss"); yield break; }
            float start = pc.transform.position.z;
            yield return Drag(-46f,0.18f);
            input.LookDegreesOverride = Vector2.zero;
            yield return new WaitForSeconds(0.55f);
            float distance = pc.transform.position.z - start;
            Debug.Log($"Windup miss drunk={d} carry={distance:F2} stagger={drunk.IsStaggering} fallen={pc.IsFallen} rag={pc.IsFallen && pc.FallRagdolls} misses={combat.SpinMisses}");
            ScreenCapture.CaptureScreenshot($"Logs/lab-miss{before}.png");
            input.RightPunchOverride = false;
            if (combat.SpinMisses != before + 1 || (d == 0 && distance < 0.06f) ||
                (d > 0.9f && !(pc.IsFallen && pc.FallRagdolls)))
            { Fail("Windup miss response"); yield break; }
            yield return new WaitForSeconds(1f);
        }
    }

    IEnumerator JumpPunchCheck()
    {
        var pc = player.Controller;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            bool miss = attempt >= 2;
            bool right = attempt % 2 == 0;
            float d = attempt == 4 ? 0.95f : attempt == 3 ? 0.6f : 0f;
            view.FirstPerson = right && d == 0f;
            drunk.SetSobriety(1f - d);
            int before = combat.SupermanMisses;
            string shot = miss ? "miss" + attempt : right.ToString();
            Vector3 start = miss ? new Vector3(-5,1.01f,-4) : new Vector3(-2.8f,1.01f,-0.13f);
            pc.Teleport(Origin + start, Quaternion.identity);
            yield return new WaitForSeconds(0.55f);
            input.RightPunchOverride = right;
            input.PunchOverride = !right;
            yield return new WaitForSeconds(0.25f);
            float side = right ? 1f : -1f;
            for (float t = 0; t < 0.3f; t += Time.deltaTime)
            {
                input.LookDegreesOverride = new Vector2(side * 70, 65) * Time.deltaTime;
                yield return null;
            }
            input.LookDegreesOverride = Vector2.zero;
            yield return new WaitForSeconds(0.18f);
            input.JumpOverride = true;
            yield return new WaitForSeconds(0.13f);
            Debug.Log($"Superman ready={combat.JumpPunchReady} available={pc.CanJumpPunch} airborne={!pc.IsGrounded} recovery={combat.RecoveryRemaining(right)}");
            ScreenCapture.CaptureScreenshot($"Logs/superman-load-{shot}.png");
            last = "";
            for (float t = 0; t < 0.15f; t += Time.deltaTime)
            {
                input.LookDegreesOverride = new Vector2(-side * 140, -285) * Time.deltaTime;
                yield return null;
            }
            input.LookDegreesOverride = Vector2.zero;
            yield return new WaitForSeconds(0.055f);
            ScreenCapture.CaptureScreenshot($"Logs/superman-hit-{shot}.png");
            yield return new WaitForSeconds(0.085f);
            Debug.Log($"Superman right={right} swing={combat.LastHook} hit={last} z={pc.transform.position.z:F2}");
            input.RightPunchOverride = input.PunchOverride = false;
            // The whip turned the view down. Look level again.
            yield return null;
            input.LookDegreesOverride = new Vector2(0f, Mathf.DeltaAngle(0f, view.transform.eulerAngles.x));
            yield return null;
            input.LookDegreesOverride = Vector2.zero;
            if (miss)
            {
                yield return new WaitForSeconds(0.45f);   // the dive has to land first
                bool rag = pc.IsFallen && pc.FallRagdolls && player.GetComponentInChildren<CharacterRagdoll>().Active;
                Debug.Log($"Superman miss d={d} count={combat.SupermanMisses-before} stagger={drunk.IsStaggering} rag={rag}");
                ScreenCapture.CaptureScreenshot($"Logs/superman-{shot}.png");
                if (combat.SupermanMisses != before + 1 || (d < 0.85f && pc.IsFallen) ||
                    (d > 0.85f && !rag))
                { Fail("Superman miss balance"); yield break; }
                if (rag)
                {
                    yield return new WaitForSeconds(0.55f);
                    ScreenCapture.CaptureScreenshot("Logs/superman-faceplant.png");
                    if (pc.FallDirection.z < 0.7f) { Fail("Superman fall direction"); yield break; }
                }
                // A stagger may still turn into a fall after the contact window ends.
                // Finish recovery before changing sobriety or teleporting for the next attempt.
                yield return new WaitForSeconds(.9f);
                float until = Time.time + 12f;
                while ((drunk.IsStaggering || pc.IsFallen || pc.IsGettingUp || !pc.IsGrounded) && Time.time < until)
                    yield return null;
                if (pc.IsFallen || pc.IsGettingUp || drunk.IsStaggering || !pc.IsGrounded)
                { Fail("Superman recovery"); yield break; }
                yield return new WaitForSeconds(.25f);
                continue;
            }
            if (combat.SupermanMisses != before || combat.LastHook != PlayerCombat.HookStyle.Superman || !last.StartsWith("Dummy") ||
                combat.LastContact != PlayerCombat.HookStyle.Superman)
            { Fail("Superman contact"); yield break; }
            yield return new WaitForSeconds(0.9f);
        }
        drunk.SetSobriety(1f);
        view.FirstPerson = true;
    }

    IEnumerator MobilityCheck()
    {
        var pc = player.Controller;
        input.MoveOverride = Vector2.zero;
        input.SprintOverride = false;
        input.RightPunchOverride = false;
        input.LookDegreesOverride = Vector2.zero;
        pc.Teleport(Origin + new Vector3(-5,0.03f,-4), Quaternion.identity);
        yield return new WaitForSeconds(0.4f);
        input.MoveOverride = Vector2.up;
        input.SprintOverride = true;
        input.RightPunchOverride = true;
        yield return new WaitForSeconds(0.7f);
        if (pc.Dodging || pc.Velocity.z < 3f) { Fail("Held sprint"); yield break; }
        yield return Drag(-36,0.14f);
        Debug.Log($"Playground sprint swing {combat.LastHook}, {pc.Velocity.z:F1} m/s");
        if (combat.LastHook != PlayerCombat.HookStyle.Running) { Fail("Running attack"); yield break; }
        input.SprintOverride = false;
        input.MoveOverride = Vector2.zero;
        input.RightPunchOverride = false;
        yield return new WaitForSeconds(0.6f);
        input.RightPunchOverride = true;
        yield return Drag(20,0.4f);
        input.JumpOverride = true;
        yield return new WaitForSeconds(0.12f);
        yield return Drag(-40,0.15f);
        Debug.Log($"Playground airborne swing {combat.LastHook}, y={pc.transform.position.y:F2}");
        if (combat.LastHook != PlayerCombat.HookStyle.Jumping || combat.SupermanMisses != 3)
        { Fail("Air attack"); yield break; }
        input.RightPunchOverride = false;
        yield return new WaitForSeconds(1);
    }

    IEnumerator DashCheck()
    {
        var pc = player.Controller;
        input.MoveOverride = Vector2.zero;
        input.LookDegreesOverride = Vector2.zero;
        var wait = new WaitForSeconds(0.07f);
        IEnumerator TapTwice()
        {
            input.SprintOverride = true;
            yield return wait;
            input.SprintOverride = false;
            yield return wait;
            input.SprintOverride = true;
            yield return wait;
            input.SprintOverride = false;
        }

        pc.Teleport(Origin + new Vector3(-5,1.01f,-4), Quaternion.identity);
        yield return new WaitForSeconds(.35f);
        input.SprintOverride = true;
        input.MoveOverride = Vector2.up;
        yield return new WaitForSeconds(.5f);
        if (pc.Dodging || pc.Velocity.z < 3f) { Fail("Single press sprint"); yield break; }
        input.SprintOverride = false;
        input.MoveOverride = Vector2.zero;
        pc.Teleport(Origin + new Vector3(-5,1.01f,-4), Quaternion.identity);
        yield return new WaitForSeconds(0.35f);
        yield return TapTwice();
        var arms = player.GetComponentInChildren<FirstPersonBody>();
        if (!pc.Dashing || !arms.Active) { Fail("First person dash"); yield break; }
        ScreenCapture.CaptureScreenshot("Logs/dash-first.png");
        yield return new WaitForSeconds(.45f);
        float distance = pc.transform.position.z + 4;
        Debug.Log($"Playground forward dash {distance:F2} m");
        if (pc.Dodging || pc.IsFallen || Mathf.Abs(distance-1.8f)>.25f) { Fail("Dash distance"); yield break; }

        pc.Teleport(Origin + new Vector3(-5,1.01f,-4), Quaternion.identity);
        yield return new WaitForSeconds(.35f);
        Vector3 startStep = pc.transform.position;
        Vector3 back = view.YawRotation * Vector3.back;
        input.DodgeOverride = true;
        yield return null;
        input.DodgeOverride = false;
        yield return new WaitForSeconds(.23f);
        float retreat = Vector3.Dot(pc.transform.position - startStep, back);
        if (pc.Dodging || pc.IsFallen || Mathf.Abs(retreat - 1.35f) > .18f) { Fail("Quick backstep"); yield break; }
        Debug.Log($"Playground quick backstep {retreat:F2} m");

        view.FirstPerson = false;
        foreach (var move in new[]{Vector2.left,Vector2.down,new Vector2(1,1)})
        {
            pc.Teleport(Origin + new Vector3(-5,1.01f,-4),Quaternion.identity);
            yield return new WaitForSeconds(.4f);
            Vector3 expected = view.YawRotation * new Vector3(move.x,0,move.y).normalized;
            input.MoveOverride = move;
            yield return TapTwice();
            input.MoveOverride = Vector2.zero;
            if (!pc.Dashing || Vector3.Dot(pc.DashDirection,expected)<.99f || arms.Active)
            { Fail("Directional dash "+move); yield break; }
            ScreenCapture.CaptureScreenshot($"Logs/dash-{move.x}-{move.y}.png");
            yield return new WaitForSeconds(.45f);
            if (pc.IsFallen || pc.Dodging) { Fail("Dash recovery"); yield break; }
        }
        pc.Teleport(Origin + new Vector3(-6.6f,1.01f,-1),Quaternion.identity);
        yield return new WaitForSeconds(.45f);
        input.MoveOverride = Vector2.left;
        yield return TapTwice();
        input.MoveOverride = Vector2.zero;
        yield return new WaitForSeconds(.4f);
        ScreenCapture.CaptureScreenshot("Logs/dash-wall.png");
        yield return null;
        if (pc.IsFallen || pc.transform.position.x < -8 || pc.transform.position.x > -7)
        { Fail("Dash wall stop"); yield break; }
        view.FirstPerson = true;
        Debug.Log("Playground directional dash and wall stop passed");
    }

    IEnumerator Drag(float degrees, float duration)
    {
        float elapsed = 0;
        while (elapsed < duration)
        {
            float step = Mathf.Min(Time.deltaTime,duration-elapsed);
            input.LookDegreesOverride = Vector2.right * (degrees * step / duration);
            elapsed += step;
            yield return null;
        }
    }

    IEnumerator CombinationCheck()
    {
        // Allow 6 cm of margin for wrist position between physics ticks.
        player.Controller.Teleport(Origin + new Vector3(-2.8f,0.04f,0.22f), Quaternion.identity);
        yield return new WaitForSeconds(0.4f);
        input.PunchOverride = input.RightPunchOverride = true;
        yield return new WaitForSeconds(0.3f);
        yield return Drag(21,0.55f);
        for (int i = 0; i < 3; i++)
        {
            yield return Drag(i == 1 ? 42 : -42, 0.18f);
            yield return new WaitForSeconds(0.19f);
            Debug.Log($"Playground combo {i+1} hand={combat.FistRight} chain={combat.Chain} hit={last}");
            if (combat.Chain != i+1 || !last.StartsWith("Dummy")) { Fail("Alternating hands"); yield break; }
        }
        ScreenCapture.CaptureScreenshot("Logs/lab-combo.png");
        input.PunchOverride = input.RightPunchOverride = false;
        yield return new WaitForSeconds(0.9f);
        if (combat.Chain != 0) Fail("Expired chain");
    }

    IEnumerator Knockdowns()
    {
        originalView = view.FirstPerson;
        view.FirstPerson = true;
        SelectMode(2);
        // Hold every attack so the count only depends on the punches.
        var turns = (Dictionary<ulong, float>)typeof(PedestrianNet).GetField("_nextCounter",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(PedestrianNet.Instance);
        var powers = new List<float>();
        PedestrianBody target = null;
        string answers = "";
        void Landed(string name, float speed, float power) { if (target && name == target.name) powers.Add(combat.LastHitPower); }
        void Answer(PedestrianBody b, PedReaction r)
        {
            if (b == target && r is PedReaction.Stagger or PedReaction.Brace or PedReaction.Block or PedReaction.Down && b == target) answers += r + " ";
        }
        combat.PracticeHit += Landed;
        PedestrianNet.Played += Answer;
        var tried = new HashSet<PedestrianBody>();
        for (int n = 0; n < 6; n++)
        {
            target = null;
            bool fights = n >= 3;
            foreach (var p in PedestrianSystem.Instance.Bodies)
                if (p && !p.Busy && !tried.Contains(p) && p.Id < 10000 && p.IK != null && p.Combat != null == fights && p.Drunk < 0.3f) { target = p; break; }
            if (!target) { Fail("No free person"); yield break; }
            tried.Add(target);
            powers.Clear();
            answers = "";
            Vector3 home = target.HomeWorld;
            player.Controller.Teleport(Origin + new Vector3(-5, 0.04f, -4), Quaternion.identity);
            input.PunchOverride = input.RightPunchOverride = false;
            input.LookDegreesOverride = Vector2.zero;
            yield return new WaitForSeconds(0.4f);
            input.PunchOverride = input.RightPunchOverride = true;
            yield return new WaitForSeconds(0.3f);
            yield return Drag(21, 0.4f);
            for (int i = 0; i < 10 && target.Current != PedestrianBody.State.Down; i++)
            {
                turns[player.OwnerClientId] = Time.time + 60;
                // Idle people belong to the crowd clock. Watching frees them, and they stay put until the punch lands.
                if (!target.Busy) target.Play(PedReaction.Watch, Vector3.zero, player.transform.position, player.OwnerClientId, 60, 60);
                int before = powers.Count;
                float swing = i % 2 == 0 ? -42 : 42;
                for (float t = 0; t < 0.18f; t += Time.deltaTime)
                {
                    if (powers.Count == before && target.Current != PedestrianBody.State.Down)
                    {
                        Vector3 at = player.transform.position + player.transform.forward * 1.02f;
                        at.y = Origin.y;
                        target.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-player.transform.forward));
                        Physics.SyncTransforms();
                    }
                    input.LookDegreesOverride = Vector2.right * (swing * Mathf.Min(Time.deltaTime, 0.18f - t) / 0.18f);
                    yield return null;
                }
                input.LookDegreesOverride = Vector2.zero;
                if (i == 1) ScreenCapture.CaptureScreenshot($"Logs/knock-{n}.png");
                yield return new WaitForSeconds(0.19f);
            }
            Debug.Log($"Playground knockdown {(fights ? "fighter" : "bystander")} {target.Personality}: down={target.Current == PedestrianBody.State.Down} after {powers.Count} hits, power {string.Join(" ", powers.ConvertAll(p => p.ToString("0.0")))} | {answers}");
            target.HomeWorld = home;
            yield return null;
        }
        combat.PracticeHit -= Landed;
        PedestrianNet.Played -= Answer;
        view.FirstPerson = originalView.Value;
        Debug.Log("Playground knockdowns done");
        EditorApplication.ExitPlaymode();
    }

    IEnumerator HitRate()
    {
        originalView = view.FirstPerson;
        view.FirstPerson = true;
        SelectMode(2);
        const int Combos = 8, Launches = 6;
        int landed = 0, full = 0, charged = 0, contacts = 0;
        void Count(string target, float speed, float power) => contacts++;
        combat.PracticeHit += Count;
        IEnumerator SetUpHook(float z)
        {
            player.Controller.Teleport(Origin + new Vector3(-2.8f, 0.04f, z), Quaternion.identity);
            yield return new WaitForSeconds(0.4f);
            input.PunchOverride = input.RightPunchOverride = true;
            yield return new WaitForSeconds(0.3f);
            yield return Drag(21,0.55f);
            contacts = 0;
        }
        for (int n = 0; n < Combos; n++)
        {
            yield return SetUpHook(0.22f);
            for (int i = 0; i < 3; i++)
            {
                nearest = nearestLive = float.PositiveInfinity;
                int before = contacts;
                yield return Drag(i == 1 ? 42 : -42, 0.18f);
                yield return new WaitForSeconds(0.19f);
                if (contacts == before)
                    Debug.Log($"Playground miss trial={n+1} punch={i+1} nearest={nearest:F3} live={nearestLive:F3} wrist={closestWrist:F3}");
            }
            landed += contacts;
            if (combat.Chain == 3) full++;
            input.PunchOverride = input.RightPunchOverride = false;
            input.LookDegreesOverride = Vector2.zero;
            yield return new WaitForSeconds(0.9f);
        }
        dummyParts = null;
        // Reuse the combo's first hook, changing only speed or distance.
        for (int i = 0; i < 2; i++)
        {
            bool slowHook = i == 0;
            yield return SetUpHook(slowHook ? 0.22f : -0.8f);
            yield return Drag(-42, slowHook ? 1f : 0.18f);
            yield return new WaitForSeconds(0.19f);
            input.PunchOverride = input.RightPunchOverride = false;
            if (contacts != 0)
            {
                combat.PracticeHit -= Count;
                Fail(slowHook ? "Slow hand movement scored a hit" : "Out-of-range hook scored a hit");
                yield break;
            }
            yield return new WaitForSeconds(0.9f);
        }
        Debug.Log("Playground slow and out-of-range hooks missed");
        for (int n = 0; n < Launches; n++)
        {
            ResetPad();
            player.Controller.Teleport(Origin + new Vector3(0,0.04f,0.14f), Quaternion.identity);
            bag.gameObject.SetActive(false);
            yield return new WaitForSeconds(0.4f);
            input.RightPunchOverride = true;
            yield return new WaitForSeconds(0.2f);
            Vector2 prev = Vector2.zero;
            for (float t = 0; t < 1.65f; t += Time.deltaTime)
            {
                float angle = t * (4f * Mathf.PI / 1.65f);
                Vector2 point = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 16f;
                input.LookDegreesOverride = point - prev;
                prev = point;
                yield return null;
            }
            input.LookDegreesOverride = new Vector2(23f,0f) - prev;
            yield return null;
            input.LookDegreesOverride = Vector2.zero;
            yield return new WaitForSeconds(0.35f);
            bag.gameObject.SetActive(true);
            contacts = 0;
            yield return Drag(-46f,0.18f);
            input.LookDegreesOverride = Vector2.zero;
            yield return new WaitForSeconds(0.15f);
            if (contacts > 0) charged++;
            input.RightPunchOverride = false;
            yield return new WaitForSeconds(0.5f);
        }
        combat.PracticeHit -= Count;
        view.FirstPerson = originalView.Value;
        Debug.Log($"Playground hit rate: combo contacts {landed}/{Combos * 3}, full chains {full}/{Combos}, charged launches {charged}/{Launches}, {1f / Time.smoothDeltaTime:0} fps");
        EditorApplication.ExitPlaymode();
    }

    IEnumerator Exercise()
    {
        bool first = view.FirstPerson;
        originalView = first;
        view.FirstPerson = true;
        yield return new WaitForSeconds(1);
        if (props.Count != 4 || props[0].GetComponent<GrabbableProp>().Kind != PropKind.Stool ||
            props[2].GetComponent<GrabbableProp>().Kind != PropKind.Bottle)
        { Fail("Missing training props"); yield break; }
        profiles[1].mass = 1.1f;
        SelectMode(1);
        SelectMode(2);
        if (combat.Tuning.mass == 1.1f || profiles[1].mass != 1.1f) { Fail("Mode isolation"); yield break; }
        profiles[1] = Defaults(1);
        SelectMode(0);
        Open(true);
        ScreenCapture.CaptureScreenshot("Logs/lab-panel.png");
        yield return new WaitForSecondsRealtime(0.35f);
        slow = true;
        Open(false);
        yield return new WaitForSecondsRealtime(0.25f);
        if (!Mathf.Approximately(Time.timeScale,0.3f)) { Fail("Slow motion"); yield break; }
        slow = false;
        Clock();
        SelectMode(2);
        yield return DashCheck();
        if (checkFailed) yield break;
        ResetPad();
        yield return JumpPunchCheck();
        if (checkFailed) yield break;
        for (int i = 0; i < 3; i++)
        {
            ResetPad();
            SelectMode(i);
            yield return new WaitForSeconds(0.5f);
            input.RightPunchOverride = true;
            input.LookDegreesOverride = Vector2.zero;
            yield return new WaitForSeconds(0.3f);
            for (float t = 0; t < 0.5f; t += Time.deltaTime)
            {
                input.LookDegreesOverride = Vector2.right * (46f * Time.deltaTime);
                yield return null;
            }
            yield return new WaitForSeconds(0.25f);
            ScreenCapture.CaptureScreenshot($"Logs/lab-{i}.png");
            for (float t = 0; t < 0.18f; t += Time.deltaTime)
            {
                input.LookDegreesOverride = Vector2.left * (255f * Time.deltaTime);
                yield return null;
            }
            yield return new WaitForSeconds(0.3f);
            Debug.Log($"Combat Playground {Modes[i]} peak={peak:F2} hit={last} bag={(bag.position-BagPoint).magnitude:F2}");
            if (peak < 1 || !last.StartsWith("Heavy bag")) { Fail(Modes[i] + " bag contact"); yield break; }
            input.RightPunchOverride = false;
            yield return new WaitForSeconds(0.55f);
        }
        ResetPad();
        // Keep the bag out of the windup arc until the final sweep.
        player.Controller.Teleport(Origin + new Vector3(0,0.04f,0.14f), Quaternion.identity);
        bag.gameObject.SetActive(false);
        yield return new WaitForSeconds(0.4f);
        input.RightPunchOverride = true;
        input.LookDegreesOverride = Vector2.zero;
        yield return new WaitForSeconds(0.2f);
        for (int direction = -1; direction <= 1; direction += 2)
        {
            Vector2 prev = Vector2.zero;
            for (float t = 0; t < 1.65f; t += Time.deltaTime)
            {
                float angle = direction * t * (4f * Mathf.PI / 1.65f);
                Vector2 point = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 16f;
                input.LookDegreesOverride = point - prev;
                prev = point;
                yield return null;
            }
            input.LookDegreesOverride = Vector2.zero;
            Debug.Log($"Windup direction={direction} charge={combat.SpinCharge:F2}");
            if (combat.SpinCharge < 0.75f) { Fail("Circular windup"); yield break; }
            ScreenCapture.CaptureScreenshot($"Logs/lab-spin{direction}.png");
            if (direction > 0)
            {
                input.LookDegreesOverride = new Vector2(23f,0f) - prev;
                yield return null;
                input.LookDegreesOverride = Vector2.zero;
                yield return new WaitForSeconds(0.35f);
                bag.gameObject.SetActive(true);
                Debug.Log($"Windup at launch={combat.SpinCharge:F2} recovery={combat.RecoveryRemaining(true)}");
                yield return Drag(-46f,0.18f);
                yield return new WaitForSeconds(0.15f);
                Debug.Log($"Windup hit={last} remaining={combat.SpinCharge:F2}");
                if (!last.StartsWith("Heavy bag") || combat.SpinCharge > 0f)
                { Fail("Windup impact"); yield break; }
                break;
            }
            yield return new WaitForSeconds(1.45f);
            if (combat.SpinCharge > 0f) { Fail("Windup decay"); yield break; }
            input.RightPunchOverride = false;
            yield return new WaitForSeconds(0.25f);
            input.RightPunchOverride = true;
            yield return new WaitForSeconds(0.2f);
        }
        input.RightPunchOverride = false;
        yield return new WaitForSeconds(0.35f);
        yield return MobilityCheck();
        if (checkFailed) yield break;
        yield return CombinationCheck();
        if (checkFailed) yield break;
        ResetPad();
        view.FirstPerson = false;
        Spar(true);
        float deadline = Time.time + 5;
        while (fighter && !fighter.Committed && Time.time < deadline) yield return null;
        if (!fighter || !fighter.Committed) { Fail("Sparring partner never attacked"); yield break; }
        ScreenCapture.CaptureScreenshot("Logs/lab-third.png");
        // Wait until the punch is lined up, then step out. A miss should
        // terminate even a multi-punch plan and open the recovery window.
        int taken = 0;
        void Track(PedestrianBody b) { if (b == fighter) taken++; }
        PedestrianBody.Shoved += Track;
        yield return new WaitForSeconds(.16f);
        input.MoveOverride = Vector2.zero;
        input.DodgeOverride = true;
        yield return null;
        input.DodgeOverride = false;
        yield return new WaitForSeconds(.64f);
        PedestrianBody.Shoved -= Track;
        view.FirstPerson = first;
        if (taken != 0 || !fighter.Exposed || fighter.Current == PedestrianBody.State.Shove)
        { Fail($"Dodge punish hits={taken} state={fighter.Current}"); yield break; }
        Debug.Log("Playground evaded a committed attack and opened recovery");
        ResetPad();
        yield return MissCheck();
        if (checkFailed) yield break;
        view.FirstPerson = first;
        if (combat.SpinMisses != 3) { Fail("Windup miss count"); yield break; }
        Debug.Log("Combat Playground check passed");
        EditorApplication.ExitPlaymode();
    }
}
#endif
