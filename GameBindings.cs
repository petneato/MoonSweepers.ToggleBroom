using System;
using HarmonyLib;
using MoonCleaners;
using UnityEngine.InputSystem;
using Binding = MoonCleaners.MoonInput.Binding;

namespace ToggleBroom;

internal static class GameBindings
{
    const string SweepId = "togglebroom.sweep";
    const string WalkId = "togglebroom.walk";
    const string EdgeId = "togglebroom.edge";
    static Binding sweep, walk, edge;
    static int seenVersion = -1;
    static bool available;
    internal static string Summary => available
        ? $"Toggle Sweep = {sweep.KeyCode}, Toggle Walk / Drive = {walk.KeyCode}, Edge Lock = {edge.KeyCode}"
        : $"Legacy input (sweep VK {Plugin.sweepKey}, walk VK {Plugin.walkKey})";

    internal static void Install(Harmony harmony, int sweepVk, int walkVk)
    {
        available = false;
        try
        {
            // Register before the main and pause menus build their lists. The game
            // owns capture, conflict checks, resetting, and saving by stable ID.
            sweep = Register(SweepId, "Toggle Sweep", sweepVk, Key.Insert);
            walk = Register(WalkId, "Toggle Walk / Drive", walkVk, Key.Delete);
            edge = Register(EdgeId, "Edge Lock", 0, Key.PageUp, MoonInput.Section.Driving);
            available = true;
            Plugin.Logger.LogInfo($"Registered three actions in MoonInput ({MoonInput.Bindings.Count} bindings).");
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogWarning("In-game bindings unavailable. Using legacy keys. " + ex);
            return;
        }
        try
        {
            harmony.Patch(AccessTools.Method(typeof(MoonKeyBindingsView), "Build"),
                postfix: new HarmonyMethod(typeof(GameBindings), nameof(CheckRows)));
        }
        catch (Exception ex) { Plugin.Logger.LogWarning("Unable to verify menu layout: " + ex.Message); }
    }

    static Binding Register(string id, string label, int vk, Key fallback,
                            MoonInput.Section section = MoonInput.Section.OnFoot)
    {
        var all = MoonInput.Bindings;
        for (int i = 0; i < all.Count; i++)
            if (all.get_Item(i).Id == id) return all.get_Item(i);

        int count = all.Count;
        var binding = new Binding(id, label, section,
            DefaultKey(vk, fallback), MoonInput.PadButton.None, null);
        // Some versions register the binding from the constructor itself.
        if (all.Count == count) all.Add(binding);

        // If settings were loaded before the plugin, restore only our own actions.
        var saved = MoonUserSettings.current?.bindings;
        if (saved != null)
            for (int i = 0; i < saved.Count; i++)
            {
                var entry = saved.get_Item(i);
                if (entry == null || entry.id != id) continue;
                binding.Load(entry.key, entry.pad);
                break;
            }
        return binding;
    }

    static void CheckRows(MoonKeyBindingsView __instance)
    {
        try
        {
            var rows = __instance.lines;
            int found = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows.get_Item(i);
                var b = row.binding;
                if (b == null || (b.Id != SweepId && b.Id != WalkId && b.Id != EdgeId)) continue;
                Plugin.Logger.LogInfo($"Controls row {i}: {b.Name} ({b.KeyCode}), selectable = {row.Choosable}");
                found++;
            }
            if (found != 3) Plugin.Logger.LogWarning($"Expected three Toggle Broom rows, found {found}.");
        }
        catch (Exception ex) { Plugin.Logger.LogWarning("Could not inspect keybind rows: " + ex.Message); }
    }

    internal static bool Read(out bool walkPressed, out bool sweepPressed, out bool edgePressed)
    {
        walkPressed = sweepPressed = edgePressed = false;
        if (!available) return false;
        try
        {
            int version = MoonInput.BindingsVersion;
            if (version != seenVersion)
            {
                // Do not fire a newly captured key on the same frame.
                seenVersion = version;
                Plugin.Logger.LogInfo(Summary);
                return true;
            }
            walkPressed = walk.Pressed;
            sweepPressed = sweep.Pressed;
            edgePressed = edge.Pressed;
            return true;
        }
        catch (Exception ex)
        {
            available = false;
            Plugin.Logger.LogWarning("Native input unavailable. Using legacy keys. " + ex);
            return false;
        }
    }

    // Keep common custom virtual-key defaults from previous releases.
    static Key DefaultKey(int vk, Key fallback) => vk switch
    {
        >= 0x41 and <= 0x5A => Key.A + (vk - 0x41),
        >= 0x31 and <= 0x39 => Key.Digit1 + (vk - 0x31),
        >= 0x60 and <= 0x69 => Key.Numpad0 + (vk - 0x60),
        >= 0x70 and <= 0x7B => Key.F1 + (vk - 0x70),
        >= 0x7C and <= 0x87 => Key.F13 + (vk - 0x7C),
        0x30 => Key.Digit0, 0x08 => Key.Backspace, 0x09 => Key.Tab,
        0x0D => Key.Enter, 0x14 => Key.CapsLock, 0x20 => Key.Space,
        0x21 => Key.PageUp, 0x22 => Key.PageDown, 0x23 => Key.End, 0x24 => Key.Home,
        0x25 => Key.LeftArrow, 0x26 => Key.UpArrow, 0x27 => Key.RightArrow, 0x28 => Key.DownArrow,
        0x2D => Key.Insert, 0x2E => Key.Delete,
        _ => fallback
    };
}
