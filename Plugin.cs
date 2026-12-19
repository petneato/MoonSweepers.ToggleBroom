using System;
using System.Runtime.InteropServices;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using MoonCleaners;
using UnityEngine;

namespace ToggleBroom;

[BepInPlugin(Id,"Toggle Broom","1.0.0")]
[HarmonyPatch]
public sealed class Plugin : BasePlugin
{
    const string Id = "local.moonsweepers.togglebroom";
    readonly Harmony patches = new(Id);
    static readonly Switches state = new();
    static int sweepKey, walkKey;
    static bool originalBackground;
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;
    public override void Load()
    {
        sweepKey = Config.Bind("Keys","Sweep",45,"Windows virtual key in decimal. Insert = 45.").Value;
        walkKey = Config.Bind("Keys","Walk",46,"Windows virtual key in decimal. Delete = 46.").Value;
        originalBackground = Application.runInBackground;
        try
        {
            patches.PatchAll(typeof(Plugin));
            Application.runInBackground = true;
            Log.LogInfo($"Toggle Broom loaded. Sweep VK {sweepKey}, walk VK {walkKey}, Escape stops both.");
        }
        catch { Unload(); throw; }
    }
    public override bool Unload()
    {
        Stop();
        patches.UnpatchSelf();
        Application.runInBackground = originalBackground;
        return true;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(MoonWalker),"OnDisable")]
    static void Stop()
    {
        state.Stop();

    }

    [HarmonyPrefix, HarmonyPatch(typeof(MoonWalker),"Update")]
    static void Begin(MoonWalker __instance)
    {
        bool focus = Application.isFocused;
        bool blocked = MoonInput.Typing || __instance.MenuBlocked || __instance.UIBlocked ||
                       __instance.Mounted || __instance.Building || __instance.Overview || __instance.Survey;
        state.Tick(focus,blocked,focus && Down(27),focus && Down(walkKey),focus && Down(sweepKey));
    }

    // Apply forward movement after the game samples its keyboard and controller.
    [HarmonyPostfix, HarmonyPatch(typeof(MoonWalker),"Update")]
    static void Forward(MoonWalker __instance)
    {
        if (!state.Walk) return;
        var move = __instance.movement;
        if (move.y < 0) { state.Walk = false; return; }
        move.y = 1f;
        __instance.movement = move.normalized;
    }
    // Only assert sweep while this brush evaluates its own input.
    [HarmonyPrefix, HarmonyPatch(typeof(MoonBrush),"LateUpdate")]
    static void Brush(MoonBrush __instance, out bool __state)
    {
        __state = false;
        if (!state.Sweep) return;
        if (__instance.HoldingBuildTool || MoonInput.Typing) { state.Sweep = false; return; }
        if (!__instance.TestSweep) { __instance.TestSweep = true; __state = true; }
    }
    [HarmonyPostfix, HarmonyPatch(typeof(MoonBrush),"LateUpdate")]
    static void Release(MoonBrush __instance, bool __state)
    {
        if (__state) __instance.TestSweep = false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(MoonBrush),"OnGUI")]
    static void Status()
    {
        if (state.Walk || state.Sweep)
            GUI.Box(new Rect(20,80,235,32), (state.Sweep ? "SWEEP ON   " : "") +
                (state.Walk ? "WALK ON   " : "") + "[Esc] Stop");
    }
}

