using System;
using System.Runtime.InteropServices;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using BepInEx.Logging;
using MoonCleaners;
using UnityEngine;
using HarmonyLib;

namespace ToggleBroom;

[BepInPlugin(Id,"Toggle Broom",Version)]
public sealed class Plugin : BasePlugin
{
    const string Id = "local.moonsweepers.togglebroom";
    internal const string Version = "1.3.6";
    internal const float DefaultOverlap = .08f;
    internal static ManualLogSource Logger;
    internal static int sweepKey, walkKey;
    internal static float EdgeSpeed, EdgeOverlap;
    internal static bool EdgeFullSpeed;
    readonly Harmony harmony = new(Id);
    Driver driver;
    bool background;

    public override void Load()
    {
        Logger = Log;
        sweepKey = Config.Bind("Keys","Sweep",45,"Legacy default VK for Toggle Sweep. Rebind in the game's controls menu.").Value;
        walkKey = Config.Bind("Keys","Walk",46,"Legacy default VK for Toggle Walk / Drive. Rebind in the game's controls menu.").Value;
        EdgeFullSpeed = Config.Bind("Edge Lock", "FullSpeed", true, "Use full throttle and vehicle boost. Slow for crater hazards. Disable to use Speed.").Value;
        float speed = Config.Bind("Edge Lock", "Speed", 5.5f, "Cruising speed in m/s when FullSpeed is false (2 to 8).").Value;
        float overlap = Config.Bind("Edge Lock", "Overlap", DefaultOverlap, "Fraction of cleaning width on already swept ground (0.05 to 0.4).").Value;
        EdgeSpeed = float.IsFinite(speed) ? Math.Clamp(speed, 2f, 8f) : 5.5f;
        EdgeOverlap = float.IsFinite(overlap) ? Math.Clamp(overlap, .05f, .4f) : DefaultOverlap;
        Logger.LogInfo($"Edge Lock target {(EdgeFullSpeed ? "full throttle + boost" : $"{EdgeSpeed:F1} m/s")}, overlap {EdgeOverlap:P0}");
        GameBindings.Install(harmony, sweepKey, walkKey);
        background = Application.runInBackground;
        driver = AddComponent<Driver>();
        Application.runInBackground = true;
        try
        {
            harmony.Patch(AccessTools.PropertyGetter(typeof(MoonBrush),"SweepHeld"),
                postfix: new HarmonyMethod(typeof(Plugin),nameof(SweepHeld)));
        }
        catch (Exception ex) { Log.LogWarning("SweepHeld unavailable, using TestSweep only: " + ex.Message); }
        Log.LogInfo("Driver installed. " + GameBindings.Summary);
    }

    static void SweepHeld(MoonBrush __instance, ref bool __result)
    {
        if (Driver.Sweeping != IntPtr.Zero && Driver.Sweeping == __instance.Pointer) __result = true;
    }

    public override bool Unload()
    {
        if (driver) { driver.enabled = false; UnityEngine.Object.Destroy(driver); }
        harmony.UnpatchSelf();
        Application.runInBackground = background;
        return true;
    }
}

public sealed class Driver : MonoBehaviour
{
    public Driver(IntPtr ptr) : base(ptr) {}
    readonly Switches switches = new();
    readonly EdgeDrive edge = new();
    bool lastEdge;
    internal static IntPtr Sweeping;
    MoonWalker walker;
    MoonBrush brush;
    MoonPrototypeVehicle driving;
    bool driveLatched;
    bool previousFocus;
    bool first = true, forcedSweep, forcedWalk;
    float until;
    string notice;
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    static bool Down(int key) => (GetAsyncKeyState(key) & 0x8001) != 0;

    void Report(string message)
    {
        notice = message;
        until = Time.realtimeSinceStartup + 5f;
        Plugin.Logger.LogInfo(message);
    }

    void Release()
    {
        edge.Release();
        var previous = driving;
        driving = null;
        driveLatched = false;
        if (previous && previous.throttle > 0f) previous.throttle = 0f;
        Sweeping = IntPtr.Zero;
        if (forcedSweep && brush) brush.TestSweep = false;
        if (forcedWalk && walker && walker.movement.y > 0)
            walker.movement = new Vector2(walker.movement.x,0);
        forcedSweep = forcedWalk = false;
    }

    public void OnDisable()
    {
        switches.Stop();
        Release();
    }

    public void Update()
    {

        try { Poll(); }
        catch (Exception ex)
        {
            foundPlayer = true;
            Plugin.Logger.LogError(ex);
            Report("Toggle Broom error - check LogOutput.log");
            OnDisable();
        }
    }

    static MoonWalker LocalWalker()
    {
        var local = MoonRunOver.LocalWalker;
        if (local && local.isActiveAndEnabled) return local;
        var found = UnityEngine.Object.FindAnyObjectByType(
            Il2CppInterop.Runtime.Il2CppType.Of<MoonWalker>(), FindObjectsInactive.Exclude);
        return found ? found.TryCast<MoonWalker>() : null;
    }

    // Older game profiles lack the direct broom property.
    static readonly System.Reflection.PropertyInfo BrushProperty = typeof(MoonWalker).GetProperty("sweepBrush");
    static MoonBrush LocalBrush(MoonWalker owner)
    {
        var equipped = BrushProperty?.GetValue(owner) as MoonBrush;
        if (equipped) return equipped;
        var candidates = UnityEngine.Object.FindObjectsByType(
            Il2CppInterop.Runtime.Il2CppType.Of<MoonBrush>(), FindObjectsInactive.Exclude);
        foreach (var obj in candidates)
        {
            var candidate = obj.TryCast<MoonBrush>();
            if (candidate && candidate.walker == owner && candidate.isActiveAndEnabled) return candidate;
        }
        return null;
    }

    float probeAt, sampleAt;
    bool foundPlayer;
    void Poll()
    {
        if (first)
        {
            first = false;
            Report($"Toggle Broom {Plugin.Version} ready");
        }
        bool focus = Application.isFocused;
        bool accepting = focus && previousFocus;
        if (previousFocus != focus)
        {
            previousFocus = focus; sampleAt = Time.realtimeSinceStartup + 1;
            Plugin.Logger.LogInfo($"Game focus {focus}, walk {switches.Walk}, sweep {switches.Sweep}");
        }
        bool walk = false, sweep = false, lockKey = false;
        if (focus && !GameBindings.Read(out walk, out sweep, out lockKey))
        {
            walk = Down(Plugin.walkKey);
            sweep = Down(Plugin.sweepKey);
            lockKey = Down(0x21); // Page Up
        }
        bool lockPressed = accepting && lockKey && !lastEdge;
        lastEdge = lockKey;
        bool escape = focus && Down(27);
        if (edge.Active)
        {
            switches.Tick(focus, true, escape, walk, sweep);
            if (lockPressed || escape || (accepting && (walk || sweep)))
            {
                Release();
                Report("Edge Lock off");
            }
            return;
        }
        if (lockPressed && !escape && !walk && !sweep)
        {
            switches.Tick(focus, true, false, walk, sweep);
            Release();
            var local = MoonRunOver.LocalWalker;
            if (!local)
            {
                var candidate = LocalWalker();
                if (candidate && candidate.world) local = candidate.world.LocalEquipment()?.Player;
            }
            string problem = edge.Start(local);
            if (problem != null) Report(problem);
            return;
        }
        if (!foundPlayer && Time.realtimeSinceStartup > probeAt)
        {
            probeAt = Time.realtimeSinceStartup + 3;
            var player = LocalWalker();
            if (player && player.isActiveAndEnabled)
            {
                var tool = LocalBrush(player);
                Plugin.Logger.LogInfo($"Player found. Broom available: {(bool)tool}, menu {player.MenuBlocked}, UI {player.UIBlocked}");
                foundPlayer = true;
            }
        }
        bool wasWalk = switches.Walk, wasSweep = switches.Sweep;
        switches.Tick(focus,false,escape,walk,sweep);
        if (!switches.Walk && !switches.Sweep)
        {
            if (wasWalk || wasSweep) { Release(); Report("Toggles off"); }
            return;
        }
        if (!walker || !walker.isActiveAndEnabled)
        {
            if (wasWalk || wasSweep) { OnDisable(); Report("Player changed - stopped"); return; }
            walker = LocalWalker();
        }
        string reason = !walker || !walker.isActiveAndEnabled ? "No active walker" :
            MoonInput.Typing ? "Typing" : walker.Passenger ? "Passenger" :
            walker.Building ? "Building" : walker.Overview || walker.Survey ? "Map" :
            walker.MenuBlocked || walker.UIBlocked ? "Menu open" : null;
        if (reason != null) { OnDisable(); Report(reason + " - toggles off"); return; }
        if (driveLatched && (!walker.Mounted || !driving || walker.mountedVehicle != driving))
        {
            OnDisable(); Report("Vehicle changed - drive off"); return;
        }
        if (walker.Mounted)
        {
            if (!driveLatched && (wasWalk || wasSweep))
            {
                OnDisable(); Report("Mounted - use Toggle Walk / Drive"); return;
            }
            if (switches.Sweep)
            {
                switches.Sweep = false;
                Report("Sweep is on foot only");
            }
            if (!switches.Walk) { Release(); return; }
            if (!driveLatched)
            {
                driving = walker.mountedVehicle;
                if (!driving || !driving.IsDriven)
                {
                    driving = null;
                    switches.Stop(); Report("No active driver"); return;
                }
                driveLatched = true;
                sampleAt = Time.realtimeSinceStartup + 1.25f;
                Report("DRIVE ON    [Esc] Stop");
            }
            if (sampleAt > 0 && Time.realtimeSinceStartup >= sampleAt)
            {
                sampleAt = 0;
                Plugin.Logger.LogInfo($"Drive sample: forward speed {driving.ForwardSpeed:F2}, focused {focus}");
            }
            return;
        }
        if (wasWalk && !switches.Walk || wasSweep && !switches.Sweep) Release();
        if (switches.Sweep)
        {
            if (!brush || !brush.isActiveAndEnabled)
            {
                if (forcedSweep) Release();
                brush = LocalBrush(walker);
            }
            if (!brush || !brush.isActiveAndEnabled || brush.HoldingBuildTool)
            {
                Release();
                switches.Sweep = false;
                Report("Equip a broom first");
            }
            else
            {
                Sweeping = brush.Pointer;
                if (!brush.TestSweep) { brush.TestSweep = true; forcedSweep = true; }
            }
        }
        if (wasWalk != switches.Walk || wasSweep != switches.Sweep)
            sampleAt = Time.realtimeSinceStartup + 0.75f;
        if (sampleAt > 0 && Time.realtimeSinceStartup >= sampleAt)
        {
            sampleAt = 0;
            var v = walker.OwnVelocity;
            Plugin.Logger.LogInfo($"Movement sample: speed squared {v.x*v.x+v.y*v.y+v.z*v.z:F2}, sweeping {brush && brush.Sweeping}, target {brush && brush.HasTarget}, focused {focus}");
        }
        if (wasWalk != switches.Walk || wasSweep != switches.Sweep)
            Report($"Walk {(switches.Walk ? "ON" : "off")}   Sweep {(switches.Sweep ? "ON" : "off")}");
    }

    // Unity runs LateUpdate after all Update callbacks and before the next physics step.
    public void LateUpdate()
    {
        if (edge.Active)
        {
            try
            {
                string reason = edge.Step();
                if (reason != null) { edge.Release(); Report(reason); }
            }
            catch (Exception ex)
            {
                Plugin.Logger.LogError(ex);
                OnDisable();
                Report("Edge Lock off - check log");
            }
            return;
        }
        if (!switches.Walk || !walker || !walker.isActiveAndEnabled) return;
        if (driveLatched)
        {
            try
            {
                if (!driving || !walker.Mounted || walker.Passenger || walker.mountedVehicle != driving ||
                    !driving.IsDriven || driving.brake || driving.throttle < -0.05f ||
                    driving.CruiseOn || driving.Autopilot || driving.Flipped || driving.Flipping ||
                    walker.MenuBlocked || walker.UIBlocked || MoonInput.Typing)
                {
                    OnDisable(); Report("Drive off"); return;
                }
                // Supply only forward input for the current driver. Steering stays manual.
                driving.throttle = 1f;
            }
            catch (Exception ex)
            {
                Plugin.Logger.LogError(ex);
                OnDisable(); Report("Drive stopped - check log");
            }
            return;
        }
        if (walker.Mounted) { OnDisable(); Report("Mounted - toggles off"); return; }
        var move = walker.movement;
        if (move.y < 0) { switches.Walk = forcedWalk = false; Report("Walk off"); return; }
        move.y = 1f;
        walker.movement = move.normalized;
        forcedWalk = true;
    }

    bool hudFailed;
    public void OnGUI()
    {
        if (hudFailed) return;
        string text = edge.Active ? edge.Status + "    [Esc] Stop" :
            Time.realtimeSinceStartup < until && notice != null ? notice :
            (switches.Walk || switches.Sweep) ? (switches.Sweep ? "SWEEP ON   " : "") +
            (driveLatched ? "DRIVE ON   " : switches.Walk ? "WALK ON   " : "") + "[Esc] Stop" : null;
        if (text == null) return;
        try
        {
            GUI.Label(new Rect(20,80,650,32), text, GUI.skin.label);
        }
        catch (Exception ex)
        {
            hudFailed = true;
            Plugin.Logger.LogWarning("HUD disabled: " + ex);
        }
    }
}
