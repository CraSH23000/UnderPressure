// Simulated input for driving Play mode from the Unity CLI (`unity cmd script run --file AgentScripts/Sim.cs --entry Sim.Down --args '["Space"]'`).
// Lives outside Assets/ so Unity never imports it. The CLI's own `runtime simulate_key` forces an input update outside
// the frame, so the game's wasPressedThisFrame never sees the press; these only queue events, and the game's normal
// frame picks them up.
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

public static class Sim
{
    /// <summary>Hold a key down (until Up).</summary>
    public static string Down(string key) => Set(key, true);

    /// <summary>Let a key go.</summary>
    public static string Up(string key) => Set(key, false);

    /// <summary>Let every key go.</summary>
    public static string ReleaseAll()
    {
        var kb = Keyboard.current;
        if (kb == null) return "no keyboard";
        using (StateEvent.From(kb, out var e))
        {
            foreach (var k in kb.allKeys) if (k != null) k.WriteValueIntoEvent(0f, e);
            InputSystem.QueueEvent(e);
        }
        return "released all";
    }

    static string Set(string key, bool down)
    {
        var kb = Keyboard.current;
        if (kb == null) return "no keyboard";
        if (!System.Enum.TryParse<Key>(key, true, out var k) || k == Key.None) return "unknown key " + key;
        KeyControl c = kb[k];
        using (StateEvent.From(kb, out var e))
        {
            c.WriteValueIntoEvent(down ? 1f : 0f, e);
            InputSystem.QueueEvent(e); // no InputSystem.Update(): the game's next frame processes it
        }
        return $"{k} {(down ? "down" : "up")}";
    }

    /// <summary>Move P1 (or player n, 1-based) to "x,z" on the floor (tests skip the walk; ShiftBy keeps the controller happy).</summary>
    public static string Teleport(string xz) => TeleportPlayer("1;" + xz);

    public static string TeleportPlayer(string spec)
    {
        var parts = spec.Split(';');
        int n = int.Parse(parts[0]);
        var xz = parts[1].Split(',');
        var target = new Vector3(float.Parse(xz[0], System.Globalization.CultureInfo.InvariantCulture), 0f, float.Parse(xz[1], System.Globalization.CultureInfo.InvariantCulture));
        foreach (var p in UnderPressure.Game.Players)
            if (p != null && p.Index == n - 1)
            {
                var d = target - p.transform.position; d.y = 0f;
                p.ShiftBy(d);
                return $"P{n} now at {p.transform.position:F2}";
            }
        return "no such player";
    }

    /// <summary>Where every player is, and what's in their hands (for checking a test).</summary>
    public static string Players()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var p in UnderPressure.Game.Players)
            if (p != null) sb.Append($"P{p.Index + 1} at {p.transform.position:F2} holding {(p.Held != null ? p.Held.Type.ToString() : "nothing")}\n");
        return sb.Length > 0 ? sb.ToString() : "no players";
    }
}
