using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;

internal static class DisplayChecks
{
    private static readonly Type TextType = typeof(ModHost).Assembly.GetType("Meitou.Game.Effects.FloaterText", true)!;
    private static readonly MethodInfo Format = AccessTools.Method(TextType, "Format");
    private static readonly Type Mode = Format.GetParameters()[1].ParameterType;
    private static readonly object Off = Enum.Parse(Mode, "Off");
    private static readonly object Simple = Enum.Parse(Mode, "Simple");
    private static readonly object Full = Enum.Parse(Mode, "Full");

    private static string? Show(Floater f, object mode)
    {
        object[] args = [f, mode];
        var result = (string?)Format.Invoke(null, args);
        if (!f.Equals(args[0])) throw new Exception("Floater mutated");
        return result;
    }

    private static void Equal(string? actual, string? expected, string tag)
    {
        if (actual != expected) throw new Exception($"{tag}: expected '{expected}', got '{actual}'");
    }

    private static Floater Sample(HitDamage damage, ArmourAbsorbed absorbed) =>
        new(FloaterKind.Damage, default, default, false, false, "胸部", damage, absorbed);

    // Capture stock output before ModHost.Load. In Full, feeding the unmodified
    // game a pre-summed blunt value and zero stun gives the desired reference.
    internal static Action Capture()
    {
        var example = Sample(new HitDamage(10, 0, 0, 14), new ArmourAbsorbed(90, 0, 0));
        string? original = Show(example, Full);
        Equal(original, "胸部: 10 (-90)", "stock omission");

        float[] values = [0, .125f, .25f, .5f, .75f, float.BitDecrement(1), 1, float.BitIncrement(1), 1.25f, 14];
        var rows = (from b in values from s in values
                    from p in new[] { 0f, 1f, 1.125f, 4.75f }
                    from a in new ArmourAbsorbed[] { default, new(90, 0, 2), new(0, 3, 0), new(.5f, .25f, .75f) }
                    let f = Sample(new HitDamage(10.25f, b, p, s), a)
                    let summed = f with { Damage = f.Damage with { Blunt = b + s, ExtraStun = 0 } }
                    select (f, stock: Show(f, Full), expected: Show(summed, Full),
                        simple: Show(f, Simple), off: Show(f, Off))).ToArray();

        var others = (from kind in Enum.GetValues<FloaterKind>()
                      where kind != FloaterKind.Damage
                      from mode in new[] { Off, Simple, Full }
                      let f = example with { Kind = kind, Part = kind == FloaterKind.Price ? "125" : "Test" }
                      select (f, mode, stock: Show(f, mode))).ToArray();

        return () =>
        {
            string? patched = Show(example, Full);
            Equal(patched, "胸部: 10 (-90) + 14", "pure stun");
            Console.WriteLine($"Full: {original} -> {patched}");
            Equal(Show(example, Simple), "24 (-90)", "Simple");
            Equal(Show(example, Off), null, "Off");
            foreach (var (blunt, stun, expected) in new (float, float, string)[] {
                (0, float.BitDecrement(1), "胸部: 10"),
                (0, 1, "胸部: 10 + 1"),
                (.25f, .75f, "胸部: 10 + 1"),
                (.5f, .25f, "胸部: 10"),
                (.5f, 3.75f, "胸部: 10 + 4"),
                (1, 0, "胸部: 10 + 1"),
                (2, 14, "胸部: 10 + 16") })
            {
                var value = Show(Sample(new HitDamage(10, blunt, 0, stun), default), Full);
                Equal(value, expected, "threshold");
                Console.WriteLine($"Full blunt={blunt:R} stun={stun:R} -> {value}");
            }
            Equal(Show(Sample(new HitDamage(10, .5f, 2, 4), new ArmourAbsorbed(3, 2, 4)), Full),
                "胸部: 12 (-7) + 4 (-2)", "pierce and absorbed blunt");
            int changed = 0;
            foreach (var (f, stock, expected, simple, off) in rows)
            {
                string? current = Show(f, Full);
                Equal(current, expected, "Full");
                Equal(Show(f, Simple), simple, "Simple drift");
                Equal(Show(f, Off), off, "Off drift");
                var d = f.Damage;
                if ((current != stock) != (d.Blunt < 1 && d.Blunt + d.ExtraStun >= 1))
                    throw new Exception("unexpected change outside target condition");
                if (current != stock) changed++;
            }
            foreach (var (f, mode, stock) in others) Equal(Show(f, mode), stock, $"non-damage {f.Kind}");
            Console.WriteLine($"PASS: {rows.Length} Full ({changed} corrected), {rows.Length} Simple, {rows.Length} Off, {others.Length} non-damage; floater inputs unchanged");
        };
    }

    internal static void CheckHit(HitDamage damage, ArmourAbsorbed absorbed, string expected)
    {
        var value = Show(Sample(damage, absorbed), Full);
        Equal(value, expected, "LandDetailed -> Full");
        Console.WriteLine($"LandDetailed -> Full: {value}");
    }

    internal readonly struct CoverRoll : ICoverRoll
    {
        public float Roll(int piece) => .5f;
    }
}
