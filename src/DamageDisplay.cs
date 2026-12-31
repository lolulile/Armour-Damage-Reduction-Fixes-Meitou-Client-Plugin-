using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;

namespace Lolu.ArmourDRFixes;

internal static class DamageDisplay
{
    // Harmony can rebuild the method when another patch is added. An unknown
    // or already-fixed implementation should pass through without an exception.
    private static bool matched;

    // FloaterText and FloaterMode are internal to MeitouClient. Only target
    // Format(in Floater, FloaterMode), leaving the armour patches independent.
    internal static void Install(ModContext context)
    {
        var assembly = typeof(ModHost).Assembly;
        var text = assembly.GetType("Meitou.Game.Effects.FloaterText");
        var mode = assembly.GetType("Meitou.Game.Effects.FloaterMode");
        var format = mode == null ? null : text?.GetMethod("Format",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
            null, [typeof(Floater).MakeByRefType(), mode], null);
        if (format?.ReturnType != typeof(string))
        {
            context.Log("STEP 1-C skipped: unrecognised FloaterText.Format signature.");
            return;
        }

        try
        {
            matched = false;
            context.Harmony.Patch(format,
                transpiler: new HarmonyMethod(typeof(DamageDisplay), nameof(IncludeStun)));
            context.Log(matched
                ? "STEP 1-C | Full damage display: Blunt + ExtraStun >= 1"
                : "STEP 1-C skipped: expected one unmodified Full damage threshold.");
        }
        catch (Exception e)
        {
            context.Log($"STEP 1-C display patch failed: {e.GetBaseException().Message}");
        }
    }

    // The original getter takes a managed pointer to HitDamage. Keep its stack
    // signature and change only the operand of the call used for the threshold.
    // The value printed in Full mode already includes stun. Never add it twice.
    private static float Combined(in HitDamage damage) => damage.Blunt + damage.ExtraStun;

    private static IEnumerable<CodeInstruction> IncludeStun(IEnumerable<CodeInstruction> instructions)
    {
        matched = false;
        var code = instructions.ToList();
        var blunt = AccessTools.PropertyGetter(typeof(HitDamage), nameof(HitDamage.Blunt));
        int match = -1;
        for (int i = 1; i + 2 < code.Count; i++)
        {
            var load = code[i - 1].opcode;
            var branch = code[i + 2].opcode;
            if ((load != OpCodes.Ldloca_S && load != OpCodes.Ldloca) ||
                code[i].opcode != OpCodes.Call || !code[i].Calls(blunt) ||
                code[i + 1].opcode != OpCodes.Ldc_R4 || code[i + 1].operand is not 1f ||
                (branch != OpCodes.Blt_Un_S && branch != OpCodes.Blt_Un)) continue;
            if (match >= 0) return code;
            match = i;
        }
        if (match < 0) return code;
        code[match].operand = AccessTools.Method(typeof(DamageDisplay), nameof(Combined));
        matched = true;
        return code;
    }
}
