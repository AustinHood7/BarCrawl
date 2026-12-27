using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Drives the local player through scripted movement on a flat test pad high above the city (no walls in
/// the way unless a step adds one) at sober / tipsy / wasted, through PlayerInputReader's test overrides,
/// and writes the numbers to Logs/movement_test.txt: idle sway radius, run-up speed curve, lateral drift,
/// stopping distance (let go vs pull back), turn overshoot, and what a full-speed wall hit does.
/// BarCrawl → Test → Movement Play Test.
/// </summary>
[InitializeOnLoad]
static class MovementPlayTest
{
    const string StateKey = "BarCrawl.MovementPlayTest.State";
    const string LogPath = "Logs/movement_test.txt";
    static readonly float[] Sobriety = { 1f, 0.5f, 0.1f };
    static readonly Vector3 PadCentre = new(0f, 300f, 0f);

    class Step
    {
        public string name;
        public float duration;
        public Func<float, (Vector2 move, bool sprint)> input;
        public Func<float, bool> done;   // optional early end (t since start)
        public bool wall;
    }

    static List<Step> _steps;
    static int _level, _step, _phase;   // phase 0 = reset/settle, 1 = running
    static double _t0;
    static bool _running;
    static GameObject _pad, _wall;
    static NetworkPlayer _np;
    static PlayerController _pc;
    static DrunkPhysics _dp;
    static PlayerInputReader _in;
    static Quaternion _basis;
    static Vector3 _start;
    static readonly StringBuilder _log = new();

    // per-step measurements
    static float _maxSpeed, _maxLat, _maxDist, _maxLean, _leanSum, _releaseAt = -1f, _stopT = -1f, _stopDist = -1f, _alignedT = -1f;
    static int _leanN;
    static bool _fell, _ragdoll;
    static float _controlSpeed, _controlHeight, _height;
    static bool _jumped;
    static float _nextSample;
    static readonly StringBuilder _curve = new();

    static MovementPlayTest()
    {
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetInt(StateKey, 0) == 1 && !_running) Begin();
            if (s == PlayModeStateChange.EnteredEditMode) SessionState.SetInt(StateKey, 0);
        };
    }

    [MenuItem("BarCrawl/Test/Movement Play Test")]
    static void Run()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("MovementPlayTest: stop Play mode first."); return; }
        SessionState.SetInt(StateKey, 1);
        EditorApplication.EnterPlaymode();
    }

    static void Begin()
    {
        _running = true;
        _log.Clear();
        _log.AppendLine($"Movement play test {DateTime.Now}");
        BuildSteps();
        _level = 0; _step = -1; _phase = -1; _t0 = EditorApplication.timeSinceStartup;
        EditorApplication.update += Tick;
    }

    static void BuildSteps()
    {
        Vector2 fwd = new(0f, 1f), back = new(0f, -1f), right = new(1f, 0f);
        _steps = new List<Step>
        {
            new() { name = "idle 8 s", duration = 8f, input = t => (Vector2.zero, false) },
            new() { name = "walk 5 s (no sprint)", duration = 5f, input = t => (fwd, false) },
            new() { name = "sprint 8 s, then let go", duration = 14f, input = t => (t < 8f ? fwd : Vector2.zero, t < 8f),
                    done = t => t > 8f && _stopT >= 0f },
            new() { name = "sprint 6 s, then pull back", duration = 12f, input = t => (t < 6f ? fwd : back, t < 6f),
                    done = t => t > 6f && _stopT >= 0f },
            new() { name = "sprint 6 s, then hard right", duration = 10f, input = t => (t < 6f ? fwd : right, true),
                    done = t => t > 6f && _alignedT >= 0f && t > _alignedT + 1f },
            new() { name = "sprint into a wall 45 m ahead", duration = 14f, input = t => (fwd, true), wall = true },
        };
    }

    static double T => EditorApplication.timeSinceStartup - _t0;

    static void Tick()
    {
        if (!EditorApplication.isPlaying) { Finish("left Play mode early"); return; }
        try { Advance(); }
        catch (Exception e) { Finish("exception: " + e); }
    }

    static void Advance()
    {
        var nm = NetworkManager.Singleton;
        if (_phase == -1)
        {
            // Boot: solo host, wait for the local player and the city.
            if (nm == null || T < 2.0) return;
            if (!nm.IsListening)
            {
                var utp = nm.GetComponent<UnityTransport>();
                if (utp != null) utp.SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
                nm.StartHost();
                return;
            }
            _np = NetworkPlayer.Local;
            if (_np == null || CityGenerator.Instance == null || !CityGenerator.Instance.HasCity) { if (T > 60) Finish("no player / city"); return; }
            if (T < 6.0) return;
            _pc = _np.Controller; _dp = _np.GetComponent<DrunkPhysics>(); _in = _np.GetComponent<PlayerInputReader>();
            _dp.ShowDebugHud = true;
            _pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _pad.name = "MovementTestPad";
            _pad.transform.position = PadCentre - Vector3.up * 0.5f;
            _pad.transform.localScale = new Vector3(1200f, 1f, 1200f);
            NextStep();
            return;
        }

        float t = (float)T;
        if (_phase == 0)
        {
            // Reset: back to the pad centre, upright, still, and wait to settle (and to get up after a fall).
            _in.MoveOverride = Vector2.zero; _in.SprintOverride = false;
            if (_pc.IsFallen || _pc.IsGettingUp) { _t0 = EditorApplication.timeSinceStartup; return; }
            if (t < 0.1f) return;
            if (t < 0.2f)
            {
                _pc.Teleport(PadCentre + Vector3.up * 0.1f, Quaternion.identity);
                _dp.ResetBalance();
                return;
            }
            if (t < 1.5f) return;
            var cam = UnityEngine.Object.FindFirstObjectByType<ThirdPersonCamera>();
            _basis = cam != null ? cam.YawRotation : Quaternion.identity;
            _start = _np.transform.position;
            var s = _steps[_step];
            if (_wall != null) UnityEngine.Object.Destroy(_wall);
            if (s.wall)
            {
                _wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _wall.name = "MovementTestWall";
                _wall.transform.rotation = _basis;
                _wall.transform.position = _start + _basis * new Vector3(0f, 2f, 45f);
                _wall.transform.localScale = new Vector3(30f, 4f, 1f);
            }
            ResetMeasures();
            _phase = 1; _t0 = EditorApplication.timeSinceStartup;
            return;
        }

        // Running a step.
        var step = _steps[_step];
        var (move, sprint) = step.input(t);
        _in.MoveOverride = move; _in.SprintOverride = sprint;
        if (_level == Sobriety.Length)
        {
            if (!_jumped && t > 3f) { _in.JumpOverride = true; _jumped = true; }
            _height = Mathf.Max(_height, _np.transform.position.y - _start.y);
        }
        Measure(step, t, move);
        if (t >= step.duration || (step.done != null && step.done(t))) { Report(step, t); NextStep(); }
    }

    static void ResetMeasures()
    {
        _maxSpeed = _maxLat = _maxDist = _maxLean = _leanSum = 0f; _leanN = 0;
        _releaseAt = _stopT = _stopDist = _alignedT = -1f;
        _fell = _ragdoll = false; _nextSample = 0f; _curve.Clear(); _releaseZ = 0f;
    }

    static void Measure(Step step, float t, Vector2 move)
    {
        Vector3 rel = Quaternion.Inverse(_basis) * (_np.transform.position - _start);
        Vector3 v = _pc.Velocity; v.y = 0f;
        Vector3 vLocal = Quaternion.Inverse(_basis) * v;
        float speed = v.magnitude;
        _maxSpeed = Mathf.Max(_maxSpeed, speed);
        _maxDist = Mathf.Max(_maxDist, new Vector2(rel.x, rel.z).magnitude);
        if (move.x == 0f) _maxLat = Mathf.Max(_maxLat, Mathf.Abs(rel.x));
        _maxLean = Mathf.Max(_maxLean, _dp.LeanAmount);
        _leanSum += _dp.LeanAmount; _leanN++;
        if (_pc.IsFallen) { _fell = true; _ragdoll |= _pc.FallRagdolls; }
        if (step.wall && Mathf.Abs(_wall.transform.InverseTransformPoint(_np.transform.position).x) < 0.5f && rel.z >= 45f)
        {
            throw new InvalidOperationException($"Player crossed the test wall at {t:F2}s (forward {rel.z:F2} m, getting up {_pc.IsGettingUp})");
        }

        // After the input changes away from "forward": stopping (forward speed under 0.3) and alignment to the right.
        bool forwardInput = move == new Vector2(0f, 1f);
        bool tracks = step.done != null;   // only the "…, then …" steps change input partway
        if (tracks && !forwardInput && _releaseAt < 0f && t > 0.5f) _releaseAt = t;
        if (_releaseAt >= 0f && _stopT < 0f && move.x == 0f && vLocal.z < 0.3f) { _stopT = t - _releaseAt; _stopDist = rel.z - _releaseZ; }
        if (_releaseAt >= 0f && _alignedT < 0f && move.x > 0f && speed > 0.5f && Vector3.Angle(vLocal, Vector3.right) < 20f) _alignedT = t;
        if (_releaseAt < 0f) _releaseZ = rel.z;

        if (t >= _nextSample)
        {
            _nextSample += 1f;
            _curve.Append($"{t:0}s {speed:0.0}m/s{(_pc.RunUp > 0.01f ? $" ru{_pc.RunUp:0.00}" : "")} lean{_dp.LeanAmount:0.00}{(_dp.IsIdle ? " idle" : "")}{(_pc.IsFallen ? " FALLEN" : "")} | ");
        }
    }
    static float _releaseZ;

    static void Report(Step step, float t)
    {
        string extra = "";
        if (step.name.StartsWith("idle")) extra = $"  max distance from spot {_maxDist:0.00} m";
        if (_stopT >= 0f) extra += $"  stopped in {_stopT:0.00} s over {_stopDist:0.0} m";
        else if (step.name.Contains("let go") || step.name.Contains("pull back")) extra += "  DIDN'T STOP";
        if (_alignedT >= 0f) extra += $"  heading right after {_alignedT - _releaseAt:0.00} s, forward overshoot {_releaseOvershoot():0.0} m";
        Vector3 endRel = Quaternion.Inverse(_basis) * (_np.transform.position - _start);
        _log.AppendLine($"  [{step.name}] {t:0.0}s  forward progress {endRel.z:0.0} m  top {_maxSpeed:0.0} m/s  max lateral drift {_maxLat:0.00} m  lean max {_maxLean:0.00} avg {(_leanN > 0 ? _leanSum / _leanN : 0f):0.00}" +
                        $"{(_fell ? (_ragdoll ? "  FELL (ragdoll)" : "  FELL") : "")}{extra}");
        _log.AppendLine($"      {_curve}");
        File.WriteAllText(LogPath, _log.ToString());
    }

    static float _releaseOvershoot()
    {
        Vector3 rel = Quaternion.Inverse(_basis) * (_np.transform.position - _start);
        return rel.z - _releaseZ;
    }

    static void NextStep()
    {
        _step++;
        if (_step >= _steps.Count) { _step = 0; _level++; }
        // Hold intoxication constant and compare a plain sprint and jump with Parkour Disaster.
        if (_level == Sobriety.Length)
        {
            _steps = new List<Step> {
                new() { name="control sprint + jump", duration=4.6f, input=t=>(Vector2.up,true) },
                new() { name="mixed sprint + jump", duration=4.6f, input=t=>(Vector2.up,true) }
            };
            if (_step == 1)
            {
                _controlSpeed = _maxSpeed;
                _controlHeight = _height;
                var mix = default(DrinkMix).Pour(Drinks.Get(DrinkType.Vodka))
                    .Pour(Drinks.Get(DrinkType.EspressoMartini)).Pour(Drinks.Get(DrinkType.EnergyDrink));
                _np.ServerSetMix(mix);
            }
            _jumped = false;
            _height = 0;
            _dp.SetSobriety(.5f);
            _phase = 0; _t0 = EditorApplication.timeSinceStartup;
            return;
        }
        if (_level > Sobriety.Length)
        {
            _log.AppendLine($"Mix check speed {_controlSpeed:F2} -> {_maxSpeed:F2}, height {_controlHeight:F2} -> {_height:F2}");
            _np.ServerSetMix(default);
            if (_controlHeight <= 0f || _height <= _controlHeight || _maxSpeed <= _controlSpeed)
                throw new InvalidOperationException("Expected higher mixed sprint and jump");
            Finish("done");
            return;
        }
        if (_step == 0)
        {
            _dp.SetSobriety(Sobriety[_level]);
            _log.AppendLine($"\n== sobriety {Sobriety[_level]:0.0} (drunk {1f - Sobriety[_level]:0.0})");
        }
        _dp.SetSobriety(Sobriety[_level]);
        _phase = 0; _t0 = EditorApplication.timeSinceStartup;
    }

    static void Finish(string why)
    {
        EditorApplication.update -= Tick;
        _running = false;
        if (_in != null) { _in.MoveOverride = null; _in.SprintOverride = null; }
        _log.AppendLine($"\nFinished: {why}");
        File.WriteAllText(LogPath, _log.ToString());
        Debug.Log("MovementPlayTest: " + why + " → " + LogPath);
        SessionState.SetInt(StateKey, 0);
        if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
    }
}
