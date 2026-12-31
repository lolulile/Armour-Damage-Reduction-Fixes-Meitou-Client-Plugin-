using HarmonyLib;
using Meitou.Modding;
using Meitou.Simulation.Combat;

namespace Lolu.ArmourDRFixes;

public sealed class Plugin : IMod
{
    public void Initialize(ModContext context)
    {
        var harmony = context.Harmony;
        harmony.Patch(AccessTools.Method(typeof(ArmourStack), nameof(ArmourStack.Stack)),
            prefix: new HarmonyMethod(typeof(Plugin), nameof(BeforeStack)) { priority = Priority.Last },
            postfix: new HarmonyMethod(typeof(Plugin), nameof(AfterStack)) { priority = Priority.First });
        harmony.Patch(AccessTools.Method(typeof(ArmourStack), nameof(ArmourStack.ForPart)),
            prefix: new HarmonyMethod(typeof(Plugin), nameof(BeforePreview)));
        context.Log("Armour Damage Reduction Fixes v0.0.4 | efficiency order (Stack + ForPart) + KEP penetration (Stack)");
        DamageDisplay.Install(context);
    }

    // The client consumes both spans synchronously. Separate buffers keep ForPart's
    // input live through its nested Stack call. Never reorder Fighter's own array.
    [ThreadStatic] private static Buffer? hit;
    [ThreadStatic] private static Buffer? preview;

    // Keep AP visible to normal-priority patches before and after the original.
    // Harmony stores this value per invocation, including nested calls from ForPart.
    private readonly record struct Penetration(float Value, float Limit);

    private static void BeforeStack(ref ReadOnlySpan<ArmourPiece> __0, ref ReadOnlySpan<bool> __1,
        ref float __2, out Penetration __state)
    {
        if (!Ordered(__0))
        {
            var buffer = hit ??= new Buffer();
            buffer.Sort(__0, __1);
            __1 = buffer.Mask.AsSpan(0, __0.Length);
            __0 = buffer.Pieces.AsSpan(0, __0.Length);
        }

        __state = default;
        if (__2 == 0f) return;

        // Count even zero-defence layers when their coverage roll succeeded.
        // Accumulate as floats in KEP order, including for already sorted gear.
        float limit = 0f, term = 0.9f;
        for (int i = 0; i < __0.Length; i++)
        {
            if (!__1[i]) continue;
            limit += term;
            term *= 0.1f;
        }
        if (limit == 0f) return;

        __state = new Penetration(__2, limit);
        __2 = 0f; // Ask Stack for the unmodified totals, before its 90% cap.
    }

    private static void AfterStack(ref float __2, Penetration __state, bool __runOriginal,
        ref ArmourEffect __result)
    {
        float limit = __state.Limit;
        if (limit == 0f) return;
        float ap = __state.Value;
        __2 = ap;
        if (!__runOriginal) return;

        float cut = __result.CutReduction, blunt = __result.BluntReduction, stun = __result.StunFraction;
        cut -= ap * cut;
        blunt -= ap * blunt;
        stun -= ap * stun;
        if (cut > limit)
        {
            stun *= limit / cut;
            cut = limit;
        }
        if (blunt > limit) blunt = limit;
        __result = new ArmourEffect(cut, blunt, __result.PierceFlat, stun);
    }

    private static void BeforePreview(ref ReadOnlySpan<ArmourPiece> __0)
    {
        if (Ordered(__0)) return;
        var buffer = preview ??= new Buffer();
        buffer.Sort(__0, default);
        __0 = buffer.Pieces.AsSpan(0, __0.Length);
    }

    private static bool Ordered(ReadOnlySpan<ArmourPiece> pieces)
    {
        for (int i = 1; i < pieces.Length; i++)
            if (pieces[i].CutIntoStun < pieces[i - 1].CutIntoStun) return false;
        return true;
    }

    private sealed class Buffer
    {
        public ArmourPiece[] Pieces = [];
        public bool[] Mask = [];

        public void Sort(ReadOnlySpan<ArmourPiece> source, ReadOnlySpan<bool> covering)
        {
            int n = source.Length;
            if (Pieces.Length < n) Pieces = new ArmourPiece[Math.Max(n, 8)];
            bool paired = !covering.IsEmpty;
            if (paired && Mask.Length < n) Mask = new bool[Pieces.Length];

            // Efficiency = 1 - CutIntoStun. Strict comparison preserves ties.
            for (int i = 0; i < n; ++i)
            {
                var piece = source[i];
                int j = i;
                while (j > 0 && piece.CutIntoStun < Pieces[j - 1].CutIntoStun)
                {
                    Pieces[j] = Pieces[j - 1];
                    if (paired) Mask[j] = Mask[j - 1];
                    j--;
                }
                Pieces[j] = piece;
                if (paired) Mask[j] = covering[i];
            }
        }
    }
}
