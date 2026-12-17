using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// BarCrawl > Setup Character Animations
///
/// One-click (re-runnable) setup for the Mixamo clips in Assets/Characters/Mixamo/Animations:
///   1. Import settings (Humanoid like the walk; loops vs one-shots; jumps keep their vertical
///      motion out of the pose so physics owns the jump height).
///   2. Measures each clip: run speeds (relative to Run = 3.0 m/s), foot phase (so blends don't
///      scissor the legs), punch impact frames (hand extension), jump takeoff/landing (foot height).
///   3. Builds PlayerCharacter.controller: locomotion blend (walk → run → fast run; drunk run when
///      drunk), Jump / RunJump states, and an upper-body "Actions" layer (Jab, Haymaker, HitLight,
///      HitHeavy).
///   4. Writes the measured timings into Assets/Prefabs/Player.prefab.
/// Missing clips are skipped, so it's safe to run with a partial set.
/// </summary>
[InitializeOnLoad]
public static class CharacterAnimationSetup
{
    // Runs the setup automatically once per SetupVersion (bumped whenever the logic changes):
    // after a script reload in edit mode, or when leaving Play mode if the reload happened on the
    // way into Play mode.
    static CharacterAnimationSetup()
    {
        EditorApplication.delayCall += AutoRun;
        EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += AutoRun; };
    }

    static void AutoRun()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        const string stamp = "Library/CharacterAnimationSetup.version";
        if (File.Exists(stamp) && File.ReadAllText(stamp) == SetupVersion) return;
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) == null) return;
        File.WriteAllText(stamp, SetupVersion); // first, so a failure doesn't re-run every reload
        Menu();
    }

    const string SetupVersion = "7"; // 6: walk 3 / sprint 6 m/s · 7: Lanky walk clip
    const string Dir ="Assets/Characters/Mixamo/Animations/";
    const string ControllerPath = "Assets/Characters/Mixamo/PlayerCharacter.controller";
    const string ModelPath = "Assets/Characters/Mixamo/Ch36_nonPBR.fbx";
    const string PrefabPath = "Assets/Prefabs/Player.prefab";
    const string MaskPath = "Assets/Characters/Mixamo/UpperBody.mask";

    const float RunSpeed = 3.0f;   // tuned earlier against the planted foot
    const float WalkSpeed = 1.0f;
    const float DrunkWalkSpeed = 0.78f;

    enum Kind { Loop, OneShot, Jump }

    struct ClipDef
    {
        public string File, Name; public Kind Kind;
        public ClipDef(string file, string name, Kind kind) { File = file; Name = name; Kind = kind; }
    }

    static readonly ClipDef[] Defs =
    {
        // Run.fbx is already configured (earlier pass); left untouched.
        new ClipDef("Fast Run.fbx", "FastRun", Kind.Loop),
        new ClipDef("Drunk Run Forward.fbx", "DrunkRun", Kind.Loop),
        new ClipDef("Injured Run.fbx", "InjuredRun", Kind.Loop),
        new ClipDef("Jump.fbx", "Jump", Kind.Jump),
        new ClipDef("Standing Jump Running To Run Forward.fbx", "RunJump", Kind.Jump),
        new ClipDef("Mutant Punch.fbx", "Haymaker", Kind.OneShot),
        new ClipDef("Punching Bag.fbx", "PunchingBag", Kind.OneShot),
        new ClipDef("Taking Punch.fbx", "HitLight", Kind.OneShot),
        new ClipDef("Receive Uppercut To The Face.fbx", "HitHeavy", Kind.OneShot),
    };

    [MenuItem("BarCrawl/Setup Character Animations")]
    public static void Menu()
    {
        string report;
        try { report = Run(); }
        catch (System.Exception e) { report = "CharacterAnimationSetup FAILED: " + e; }
        Debug.Log(report);
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/CharacterAnimationSetup.txt", report);
    }

    /// <summary>Runs the whole setup and returns a report.</summary>
    public static string Run()
    {
        var log = new StringBuilder("CharacterAnimationSetup\n");
        var walkImp = (ModelImporter)AssetImporter.GetAtPath(Dir + "Unarmed Walk Forward.fbx");
        if (walkImp == null) return "Missing Unarmed Walk Forward.fbx (reference for import settings).";
        var walkSettings = (walkImp.clipAnimations.Length > 0 ? walkImp.clipAnimations : walkImp.defaultClipAnimations)[0];

        // ── 1. import settings (jumps temporarily with Y baked, so foot height is measurable) ──
        foreach (var def in Defs)
            if (File.Exists(Dir + def.File)) Configure(def, walkImp, walkSettings, measuring: true, extraClips: null);

        // ── 2. measure ──
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
        var m = new Dictionary<string, float>();
        Vector2 jumpWin = new Vector2(0.3f, 0.75f), runJumpWin = new Vector2(0.25f, 0.75f);
        float jumpLen = 1.5f, runJumpLen = 1.5f, jabEnd = -1f, jabImpact = 0.25f, hayImpact = 0.55f, hayLen = 1.1f, jabLen = 0.5f;
        try
        {
            var an = go.GetComponent<Animator>();
            var sampler = new Sampler(go, an);

            var walk = WalkClip();
            var run = Clip("Run.fbx");
            float walkPeak = sampler.LeadFootPeak(walk);
            float runRaw = run != null ? sampler.PlantedSpeed(run) : 1f;
            // The Mixamo walk's speed was tuned by hand; a replacement clip is measured like the runs.
            float walkSpeed = walk != Clip("Unarmed Walk Forward.fbx") && run != null
                ? RunSpeed * sampler.PlantedSpeed(walk) / Mathf.Max(0.01f, runRaw) : WalkSpeed;
            m["walk.speed"] = walkSpeed;
            log.AppendLine($"  Walk ({walk.name}): native ≈ {walkSpeed:F2} m/s");

            foreach (var name in new[] { "Run.fbx", "Fast Run.fbx", "Drunk Run Forward.fbx", "Injured Run.fbx", "Drunk Walk.fbx" })
            {
                var c = Clip(name);
                if (c == null) continue;
                float speed = name == "Run.fbx" ? RunSpeed
                            : name == "Drunk Walk.fbx" ? DrunkWalkSpeed
                            : RunSpeed * sampler.PlantedSpeed(c) / Mathf.Max(0.01f, runRaw);
                float offset = Mathf.Repeat(sampler.LeadFootPeak(c) - walkPeak, 1f);
                m[name + ".speed"] = speed;
                m[name + ".offset"] = offset;
                log.AppendLine($"  {name}: native ≈ {speed:F2} m/s, cycle offset {offset:F2}");
            }

            var jump = Clip("Jump.fbx");
            if (jump != null) { jumpWin = sampler.AirWindow(jump, jumpWin); jumpLen = jump.length; log.AppendLine($"  Jump: {jumpLen:F2}s, airborne {jumpWin.x:F2}–{jumpWin.y:F2}"); }
            var runJump = Clip("Standing Jump Running To Run Forward.fbx");
            if (runJump != null) { runJumpWin = sampler.AirWindow(runJump, runJumpWin); runJumpLen = runJump.length; log.AppendLine($"  RunJump: {runJumpLen:F2}s, airborne {runJumpWin.x:F2}–{runJumpWin.y:F2}"); }

            var hay = Clip("Mutant Punch.fbx");
            if (hay != null)
            {
                var peaks = sampler.PunchPeaks(hay, out _);
                hayImpact = peaks.Count > 0 ? peaks[0] * hay.length : hay.length * 0.45f;
                hayLen = hay.length;
                log.AppendLine($"  Haymaker: {hayLen:F2}s, impact at {hayImpact:F2}s");
            }
            var bag = Clip("Punching Bag.fbx");
            if (bag != null)
            {
                var peaks = sampler.PunchPeaks(bag, out var troughAfterFirst);
                jabImpact = peaks.Count > 0 ? peaks[0] * bag.length : 0.25f;
                jabEnd = troughAfterFirst > 0f ? troughAfterFirst : Mathf.Min(bag.length, jabImpact + 0.35f) / bag.length;
                jabLen = jabEnd * bag.length;
                log.AppendLine($"  Jab (from Punching Bag, {peaks.Count} punches found): {jabLen:F2}s, impact at {jabImpact:F2}s");
            }
        }
        finally { Object.DestroyImmediate(go); }

        // ── final import settings: jumps unbaked; Jab trimmed out of Punching Bag ──
        foreach (var def in Defs)
        {
            if (!File.Exists(Dir + def.File)) continue;
            if (def.Kind == Kind.Jump) Configure(def, walkImp, walkSettings, measuring: false, extraClips: null);
            if (def.Name == "PunchingBag" && jabEnd > 0f) Configure(def, walkImp, walkSettings, false, jabEnd);
        }

        // ── 3. controller ──
        bool useDrunkWalk = ReadPrefabBool("DrunkCharacterAnimator", "useDrunkWalkClip");
        log.Append(BuildController(m, useDrunkWalk));

        // ── 4. prefab values ──
        log.Append(WritePrefab(jumpWin, jumpLen, runJumpWin, runJumpLen, jabImpact, jabLen, hayImpact, hayLen));

        AssetDatabase.SaveAssets();
        return log.ToString();
    }

    // ─────────────────────────── import ───────────────────────────

    static void Configure(ClipDef def, ModelImporter walkImp, ModelImporterClipAnimation w, bool measuring, float? extraClips)
    {
        string path = Dir + def.File;
        var imp = (ModelImporter)AssetImporter.GetAtPath(path);
        if (imp == null) return;
        if (imp.animationType != walkImp.animationType || imp.avatarSetup != walkImp.avatarSetup || !imp.importAnimation)
        {
            imp.animationType = walkImp.animationType;
            imp.avatarSetup = walkImp.avatarSetup;
            imp.sourceAvatar = walkImp.sourceAvatar;
            imp.importAnimation = true;
            imp.SaveAndReimport();
            imp = (ModelImporter)AssetImporter.GetAtPath(path);
        }

        var c = imp.defaultClipAnimations[0];
        c.name = def.Name;
        c.loopTime = def.Kind == Kind.Loop;
        c.loopPose = false;
        c.lockRootRotation = true;
        // These clips travel forward (not "In Place"). NOT baking XZ puts that travel on the root,
        // and since the Animator has root motion off, it is discarded: the clip plays in place.
        c.lockRootPositionXZ = false;
        c.keepOriginalOrientation = w.keepOriginalOrientation;
        c.keepOriginalPositionXZ = false;
        // Vertical motion baked into the pose for everything, jumps included: feet stay planted
        // through the takeoff crouch and landing knee bend. DrunkCharacterAnimator.PlaceModel
        // removes a jump clip's own rise at runtime, since physics provides the real height.
        // (Un-baking Y instead left the body at an unreliable height: the model sank into boxes.)
        c.lockRootHeightY = true;
        c.keepOriginalPositionY = def.Kind == Kind.Jump ? true : w.keepOriginalPositionY;
        c.heightFromFeet = def.Kind == Kind.Jump ? false : w.heightFromFeet;

        var clips = new List<ModelImporterClipAnimation> { c };
        if (extraClips.HasValue)
        {
            var jab = imp.defaultClipAnimations[0];
            CopySettings(c, jab);
            jab.name = "Jab";
            jab.lastFrame = Mathf.Lerp(c.firstFrame, c.lastFrame, extraClips.Value);
            clips.Add(jab);
        }
        imp.clipAnimations = clips.ToArray();
        imp.SaveAndReimport();
    }

    static void CopySettings(ModelImporterClipAnimation from, ModelImporterClipAnimation to)
    {
        to.loopTime = from.loopTime; to.loopPose = from.loopPose;
        to.lockRootRotation = from.lockRootRotation; to.lockRootPositionXZ = from.lockRootPositionXZ;
        to.lockRootHeightY = from.lockRootHeightY; to.keepOriginalOrientation = from.keepOriginalOrientation;
        to.keepOriginalPositionXZ = from.keepOriginalPositionXZ; to.keepOriginalPositionY = from.keepOriginalPositionY;
        to.heightFromFeet = from.heightFromFeet;
    }

    /// <summary>The walk: the Blender character's own clip when present, else the Mixamo walk.</summary>
    static AnimationClip WalkClip() => LankySetup.LankyClip("Walk") ?? Clip("Unarmed Walk Forward.fbx");

    static AnimationClip Clip(string file, string clipName = null)
    {
        if (!File.Exists(Dir + file)) return null;
        AnimationClip found = null;
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Dir + file))
        {
            if (o is AnimationClip c && !c.name.StartsWith("__preview"))
            {
                if (clipName == null && found == null) found = c;
                if (clipName != null && c.name == clipName) return c;
            }
        }
        return clipName == null ? found : null;
    }

    // ─────────────────────────── measuring ───────────────────────────

    class Sampler
    {
        readonly GameObject _go;
        readonly Transform _lf, _rf, _lh, _rh, _hips;

        public Sampler(GameObject go, Animator an)
        {
            _go = go;
            _lf = an.GetBoneTransform(HumanBodyBones.LeftFoot);
            _rf = an.GetBoneTransform(HumanBodyBones.RightFoot);
            _lh = an.GetBoneTransform(HumanBodyBones.LeftHand);
            _rh = an.GetBoneTransform(HumanBodyBones.RightHand);
            _hips = an.GetBoneTransform(HumanBodyBones.Hips);
        }

        Vector3 Local(Transform t) => _go.transform.InverseTransformPoint(t.position);

        /// <summary>Average backward speed of the planted (lowest) foot, in model units/s.</summary>
        public float PlantedSpeed(AnimationClip clip, int n = 120)
        {
            var L = new Vector3[n + 1]; var R = new Vector3[n + 1];
            float minY = float.MaxValue, dt = clip.length / n;
            for (int i = 0; i <= n; i++)
            {
                clip.SampleAnimation(_go, i * dt);
                L[i] = Local(_lf); R[i] = Local(_rf);
                minY = Mathf.Min(minY, Mathf.Min(L[i].y, R[i].y));
            }
            float sum = 0f; int count = 0;
            for (int i = 1; i <= n; i++)
            {
                if (L[i].y < minY + 0.05f && L[i - 1].y < minY + 0.05f) { sum += (L[i - 1].z - L[i].z) / dt; count++; }
                if (R[i].y < minY + 0.05f && R[i - 1].y < minY + 0.05f) { sum += (R[i - 1].z - R[i].z) / dt; count++; }
            }
            return count > 0 ? Mathf.Max(0.01f, sum / count) : 0.01f;
        }

        /// <summary>Normalized time where the left foot is furthest ahead of the right.</summary>
        public float LeadFootPeak(AnimationClip clip, int n = 120)
        {
            float best = float.MinValue, at = 0f;
            for (int i = 0; i < n; i++)
            {
                clip.SampleAnimation(_go, clip.length * i / n);
                float dz = Local(_lf).z - Local(_rf).z;
                if (dz > best) { best = dz; at = (float)i / n; }
            }
            return at;
        }

        /// <summary>Normalized (takeoff, touchdown) from foot height; needs Y baked into the pose.</summary>
        public Vector2 AirWindow(AnimationClip clip, Vector2 fallback, int n = 150)
        {
            var low = new float[n + 1];
            float ground = float.MaxValue;
            for (int i = 0; i <= n; i++)
            {
                clip.SampleAnimation(_go, clip.length * i / n);
                low[i] = Mathf.Min(Local(_lf).y, Local(_rf).y);
                ground = Mathf.Min(ground, low[i]);
            }
            // The LONGEST airborne stretch is the jump: running strides also have brief moments
            // with both feet off the ground.
            int takeoff = -1, land = -1, start = -1;
            for (int i = 0; i <= n; i++)
            {
                bool air = low[i] > ground + 0.1f;
                if (air && start < 0) start = i;
                if ((!air || i == n) && start >= 0)
                {
                    if (i - start > land - takeoff) { takeoff = start; land = i; }
                    start = -1;
                }
            }
            if (takeoff < 0 || land - takeoff < n * 0.08f) return fallback; // implausibly short = bad measurement
            return new Vector2((float)takeoff / n, (float)land / n);
        }

        /// <summary>
        /// Normalized times where a fist reaches full forward extension (local maxima of the hands'
        /// forward distance from the hips). Also returns the trough after the first punch.
        /// </summary>
        public List<float> PunchPeaks(AnimationClip clip, out float troughAfterFirst, int n = 150)
        {
            var ext = new float[n + 1];
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i <= n; i++)
            {
                clip.SampleAnimation(_go, clip.length * i / n);
                float hz = Local(_hips).z;
                ext[i] = Mathf.Max(Local(_lh).z, Local(_rh).z) - hz;
                lo = Mathf.Min(lo, ext[i]); hi = Mathf.Max(hi, ext[i]);
            }
            float threshold = lo + (hi - lo) * 0.6f;
            var peaks = new List<int>();
            for (int i = 1; i < n; i++)
                if (ext[i] >= threshold && ext[i] >= ext[i - 1] && ext[i] > ext[i + 1])
                    if (peaks.Count == 0 || i - peaks[peaks.Count - 1] > n / 30) peaks.Add(i);

            troughAfterFirst = -1f;
            if (peaks.Count >= 2)
            {
                int best = peaks[0];
                for (int i = peaks[0]; i <= peaks[1]; i++) if (ext[i] < ext[best]) best = i;
                troughAfterFirst = (float)best / n;
            }
            var result = new List<float>();
            foreach (int p in peaks) result.Add((float)p / n);
            return result;
        }
    }

    // ─────────────────────────── controller ───────────────────────────

    static string BuildController(Dictionary<string, float> m, bool useDrunkWalk)
    {
        var log = new StringBuilder();
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (ctrl == null) return "  !! controller not found\n";

        EnsureParam(ctrl, "JumpSpeed", 1f);

        var sm = ctrl.layers[0].stateMachine;
        AnimatorState loco = null;
        foreach (var cs in sm.states) if (cs.state.name == "Locomotion") loco = cs.state;
        if (loco != null && loco.motion is BlendTree root)
        {
            var walk = WalkClip();
            var dwalk = Clip("Drunk Walk.fbx");
            var run = Clip("Run.fbx");
            var fast = Clip("Fast Run.fbx");
            var drunkRun = Clip("Drunk Run Forward.fbx");
            var idleS = AssetDatabase.LoadAssetAtPath<AnimationClip>(Dir + "Idle_SoberPose.anim");
            var idleD = AssetDatabase.LoadAssetAtPath<AnimationClip>(Dir + "Idle_DrunkPose.anim");

            float Get(string k, float d) => m.TryGetValue(k, out var v) ? v : d;
            float runOff = Get("Run.fbx.offset", 0.5f);
            float sprint = ReadPrefabFloat("PlayerController", "sprintSpeed", 6f);

            foreach (var rc in root.children)
            {
                if (!(rc.motion is BlendTree sub)) continue;
                bool drunk = rc.threshold > 0.5f;
                var kids = new List<ChildMotion>();
                bool drunkWalk = drunk && useDrunkWalk && dwalk != null;
                var w = drunkWalk ? dwalk : walk;
                float wSpeed = drunkWalk ? DrunkWalkSpeed : Get("walk.speed", WalkSpeed);
                float wOff = drunkWalk ? Get("Drunk Walk.fbx.offset", 0f) : 0f;

                kids.Add(new ChildMotion { motion = (drunk && idleD != null) ? idleD : idleS, threshold = 0f, timeScale = 1f });
                kids.Add(new ChildMotion { motion = w, threshold = wSpeed, timeScale = 1f, cycleOffset = wOff });
                kids.Add(new ChildMotion { motion = w, threshold = wSpeed * 1.7f, timeScale = 1.7f, cycleOffset = wOff });

                if (drunk && drunkRun != null)
                {
                    float ds = Get("Drunk Run Forward.fbx.speed", RunSpeed), dOff = Get("Drunk Run Forward.fbx.offset", 0f);
                    ds = Mathf.Max(ds, wSpeed * 1.7f + 0.3f);
                    kids.Add(new ChildMotion { motion = drunkRun, threshold = ds, timeScale = 1f, cycleOffset = dOff });
                    float dTop = Mathf.Max(ds * 1.5f, sprint);
                    kids.Add(new ChildMotion { motion = drunkRun, threshold = dTop, timeScale = dTop / ds, cycleOffset = dOff });
                }
                else if (run != null)
                {
                    kids.Add(new ChildMotion { motion = run, threshold = RunSpeed, timeScale = 1f, cycleOffset = runOff });
                    if (fast != null)
                    {
                        float fs = Mathf.Max(Get("Fast Run.fbx.speed", 5f), RunSpeed + 0.5f), fOff = Get("Fast Run.fbx.offset", runOff);
                        kids.Add(new ChildMotion { motion = fast, threshold = fs, timeScale = 1f, cycleOffset = fOff });
                        // Top child sits at the controller's sprint speed so the feet keep up.
                        float top = Mathf.Max(fs * 1.3f, sprint);
                        kids.Add(new ChildMotion { motion = fast, threshold = top, timeScale = top / fs, cycleOffset = fOff });
                    }
                    else kids.Add(new ChildMotion { motion = run, threshold = RunSpeed * 2f, timeScale = 2f, cycleOffset = runOff });
                }
                sub.useAutomaticThresholds = false;
                sub.children = kids.ToArray();
                EditorUtility.SetDirty(sub);

                var sb = new StringBuilder();
                foreach (var k in sub.children) sb.Append($"{(k.motion ? k.motion.name : "-")}@{k.threshold:F1} ");
                log.AppendLine($"  Locomotion/{sub.name}: {sb}");
            }
        }

        // Jumps on the base layer, driven from script (no transitions).
        SetJumpState(sm, "Jump", Clip("Jump.fbx"), log);
        SetJumpState(sm, "RunJump", Clip("Standing Jump Running To Run Forward.fbx"), log);

        // Upper-body actions layer.
        var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
        if (mask == null) { mask = new AvatarMask(); AssetDatabase.CreateAsset(mask, MaskPath); }
        for (var p = AvatarMaskBodyPart.Root; p < AvatarMaskBodyPart.LastBodyPart; p++)
        {
            bool upper = p == AvatarMaskBodyPart.Body || p == AvatarMaskBodyPart.Head ||
                         p == AvatarMaskBodyPart.LeftArm || p == AvatarMaskBodyPart.RightArm ||
                         p == AvatarMaskBodyPart.LeftFingers || p == AvatarMaskBodyPart.RightFingers ||
                         p == AvatarMaskBodyPart.LeftHandIK || p == AvatarMaskBodyPart.RightHandIK;
            mask.SetHumanoidBodyPartActive(p, upper);
        }
        EditorUtility.SetDirty(mask);

        int layerIndex = -1;
        for (int i = 0; i < ctrl.layers.Length; i++) if (ctrl.layers[i].name == "Actions") layerIndex = i;
        if (layerIndex < 0) { ctrl.AddLayer("Actions"); layerIndex = ctrl.layers.Length - 1; }
        var layers = ctrl.layers;
        layers[0].iKPass = true; // FootPlacement (OnAnimatorIK) keeps feet out of geometry
        layers[layerIndex].avatarMask = mask;
        layers[layerIndex].defaultWeight = 1f;
        layers[layerIndex].blendingMode = AnimatorLayerBlendingMode.Override;
        ctrl.layers = layers;

        var asm = ctrl.layers[layerIndex].stateMachine;
        foreach (var cs in asm.states) asm.RemoveState(cs.state);
        var empty = asm.AddState("Empty");
        asm.defaultState = empty;
        AddAction(asm, empty, "Jab", Clip("Punching Bag.fbx", "Jab"), 99f, log);
        AddAction(asm, empty, "Haymaker", Clip("Mutant Punch.fbx"), 99f, log);
        AddAction(asm, empty, "HitLight", Clip("Taking Punch.fbx"), 0.9f, log);
        AddAction(asm, empty, "HitHeavy", Clip("Receive Uppercut To The Face.fbx"), 1.3f, log);
        if (layerIndex != 1) log.AppendLine($"  !! Actions layer is index {layerIndex}; DrunkCharacterAnimator expects 1.");

        EditorUtility.SetDirty(ctrl);
        return log.ToString();
    }

    static void EnsureParam(AnimatorController ctrl, string name, float value)
    {
        foreach (var p in ctrl.parameters) if (p.name == name) return;
        ctrl.AddParameter(new AnimatorControllerParameter { name = name, type = AnimatorControllerParameterType.Float, defaultFloat = value });
    }

    static void SetJumpState(AnimatorStateMachine sm, string name, AnimationClip clip, StringBuilder log)
    {
        if (clip == null) return;
        AnimatorState state = null;
        foreach (var cs in sm.states) if (cs.state.name == name) state = cs.state;
        if (state == null) state = sm.AddState(name, new Vector3(500f, 120f * sm.states.Length, 0f));
        state.motion = clip;
        state.speedParameterActive = true;
        state.speedParameter = "JumpSpeed";
        log.AppendLine($"  State {name}: {clip.name}");
    }

    static void AddAction(AnimatorStateMachine asm, AnimatorState empty, string name, AnimationClip clip, float maxSeconds, StringBuilder log)
    {
        if (clip == null) { log.AppendLine($"  (no clip for {name})"); return; }
        var s = asm.AddState(name);
        s.motion = clip;
        var t = s.AddTransition(empty);
        t.hasExitTime = true;
        t.exitTime = Mathf.Min(0.9f, maxSeconds / clip.length); // long reactions (Taking Punch is 5.7 s) are cut short
        t.hasFixedDuration = true;
        t.duration = 0.15f;
        log.AppendLine($"  Action {name}: {clip.name} ({clip.length:F2}s)");
    }

    // ─────────────────────────── prefab ───────────────────────────

    static bool ReadPrefabBool(string component, string field)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var c = prefab != null ? prefab.GetComponent(component) : null;
        if (c == null) return false;
        var p = new SerializedObject(c).FindProperty(field);
        return p != null && p.boolValue;
    }

    static float ReadPrefabFloat(string component, string field, float fallback)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var c = prefab != null ? prefab.GetComponent(component) : null;
        if (c == null) return fallback;
        var p = new SerializedObject(c).FindProperty(field);
        return p != null ? p.floatValue : fallback;
    }

    static string WritePrefab(Vector2 jumpWin, float jumpLen, Vector2 runJumpWin, float runJumpLen,
                              float jabImpact, float jabLen, float hayImpact, float hayLen)
    {
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var anim = root.GetComponent<DrunkCharacterAnimator>();
            if (anim != null)
            {
                var so = new SerializedObject(anim);
                so.FindProperty("jumpAirWindow").vector2Value = jumpWin;
                so.FindProperty("jumpClipLength").floatValue = jumpLen;
                so.FindProperty("runJumpAirWindow").vector2Value = runJumpWin;
                so.FindProperty("runJumpClipLength").floatValue = runJumpLen;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            var combat = root.GetComponent<PlayerCombat>() ?? root.AddComponent<PlayerCombat>();
            var cso = new SerializedObject(combat);
            cso.FindProperty("jab.impactTime").floatValue = jabImpact;
            cso.FindProperty("jab.duration").floatValue = Mathf.Max(0.3f, jabLen * 0.9f);
            cso.FindProperty("haymaker.impactTime").floatValue = hayImpact;
            cso.FindProperty("haymaker.duration").floatValue = Mathf.Max(0.5f, hayLen * 0.9f);
            cso.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            return $"  Prefab: jump {jumpWin}, runJump {runJumpWin}, jab impact {jabImpact:F2}s, haymaker impact {hayImpact:F2}s\n";
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
}
