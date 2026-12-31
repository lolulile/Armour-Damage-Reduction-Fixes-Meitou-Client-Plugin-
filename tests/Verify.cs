using System;
using System.Linq;
using System.IO;
using System.Globalization;
using HarmonyLib;
using Meitou.Content;
using Meitou.Modding;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
static void Near(float actual, double expected, string label, double tolerance = 0.000002) =>
    Check(Math.Abs(actual - expected) <= tolerance, $"{label}: {actual} vs {expected}");

static ArmourPiece Layer(string id, float cut, float fraction, int percent = 100, float? blunt = null) =>
    new(new ArmourData { StringId = id, Coverage = [new PartCoverage("chest", percent)] },
        1, cut, blunt ?? cut / 2, cut * 10, fraction);

// Independent double-precision oracle. Weight each stopped share by incoming damage,
// evaluate the cap in closed form and preserve stun per unit of cut stopped.
static ArmourEffect Reference(ArmourPiece[] gear, bool[] mask, float ap)
{
    var layers = gear.Where((_, i) => mask[i]).OrderBy(p => p.CutIntoStun).ToArray();
    double remaining = 1, bluntLeft = 1, pierce = 0, stun = 0;
    foreach (var p in layers)
    {
        stun += remaining * p.CutDefence * p.CutIntoStun;
        remaining *= 1d - p.CutDefence;
        bluntLeft *= 1d - p.BluntDefence;
        pierce += p.PierceDefence;
    }
    double raw = 1 - remaining;
    double cap = ap == 0 ? 1 : 1 - Math.Pow(.1, layers.Length);
    double cut = Math.Min(cap, raw * (1d - ap));
    double blunt = Math.Min(cap, (1 - bluntLeft) * (1d - ap));
    return new((float)cut, (float)blunt, (float)pierce, raw == 0 ? 0 : (float)(cut * stun / raw));
}

static void Compare(ArmourEffect a, ArmourEffect e, string tag)
{
    Near(a.CutReduction, e.CutReduction, tag + " cut");
    Near(a.BluntReduction, e.BluntReduction, tag + " blunt");
    Near(a.PierceFlat, e.PierceFlat, tag + " pierce", 0.00002);
    Near(a.StunFraction, e.StunFraction, tag + " stun");
}

static void Hit(string tag, ArmourPiece[] gear, float ap, double cutOut, double stunOut,
    float cut = 100, float pierce = 0, double pierceOut = 0, float blunt = 0, double bluntOut = 0)
{
    var medical = new MedicalState([new HealthPart(new BodyPartTemplate { StringId = "chest" }, 10, 500)]);
    var ctx = new MedicalContext(new GameConstants(), BodyOptions.Default, new RaceData());
    var h = HitResolver.Land(medical, ctx, new DamagePacket(cut, blunt, pierce, 0, 1, ap),
        gear, i => .5f, 50, false, false, new CombatConstants(), null);
    Check(h.Part == 0, tag + " part");
    var d = h.Damage;
    Console.WriteLine($"{tag,-24} AP={ap,5} cut={d.Cut:G8} blunt={d.Blunt:G8} pierce={d.Pierce:G8} stun={d.ExtraStun:G8}");
    Near(d.Cut, cutOut, tag + " cut", .0001);
    Near(d.ExtraStun, stunOut, tag + " stun", .0001);
    Near(d.Pierce, pierceOut, tag + " pierce", .0001);
    Near(d.Blunt, bluntOut, tag + " blunt", .0001);
}

var low = Layer("A", .5f, .6f);
var high = Layer("B", .8f, .1f);
var missA = Layer("A", .5f, .6f, 10);
var missB = Layer("B", .8f, .1f, 10);
ArmourPiece[] pair = [low, high];
Console.WriteLine($"Runtime {Environment.Version} | {typeof(ArmourStack).Assembly.GetName()}");
Hit("stock A+B", pair, 0, 10, 34);
Hit("stock B+A", [high, low], 0, 10, 14);
Hit("stock B+A", [high, low], .3f, 37, 14);
Hit("stock B+A", [high, low], -.3f, 10, 14);

// Keep the STEP 1-A samples and the original UI as oracles. Test all APs per mask.
var r = new Random(149);
var cases = Enumerable.Range(0, 2000).Select(i =>
{
    var a = Enumerable.Range(0, i % 13).Select(j =>
        Layer(j.ToString(), (float)r.NextDouble() * .9f, r.Next(5) * .25f, r.Next(101))).ToArray();
    var mask = a.Select(_ => r.Next(2) == 1).ToArray();
    var order = Enumerable.Range(0, a.Length).OrderBy(j => a[j].CutIntoStun).ToArray();
    var sorted = order.Select(j => a[j]).ToArray();
    return (a, mask, orig: a.ToArray(), flags: mask.ToArray(),
        zero: ArmourStack.Stack(sorted, order.Select(j => mask[j]).ToArray(), 0),
        preview: ArmourStack.ForPart(sorted, "chest"));
}).ToArray();
const string name = "ArmourDRFixes_Meitou";
var info = new ModInfo(name, Path.GetFullPath(Path.Combine(args[0], name + ".mod")), ModSource.Local);
Check(Meitou.Data.Fcs.FcsReader.ReadFile(info.Path).Records.Count == 0, "unexpected records");
Check(Meitou.Data.Fcs.FcsReader.ReadFile(info.Path).Description.StartsWith("[Meitou Client] Armour Damage Reduction Fixes"), "mod title");
Check(info.HasCode && info.Header?.Author == "Lolulile", "mod header");
var verifyFloaters = DisplayChecks.Capture();
var host = ModHost.Load(new ModHostOptions([info], null!, null!, () => null));
Check(host.Mods.Count == 1, "plugin load");
verifyFloaters();
foreach (var (ap, expected) in new (float, string)[] {
    (0, "胸部: 10 (-90) + 14"), (.3f, "胸部: 37 (-63) + 9"), (1, "胸部: 100") })
{
    var medical = new MedicalState([new HealthPart(new BodyPartTemplate { StringId = "chest" }, 10, 500)]);
    var ctx = new MedicalContext(new GameConstants(), BodyOptions.Default, new RaceData());
    var hit = HitResolver.LandDetailed(medical, ctx, new DamagePacket(100, 0, 0, 0, 1, ap),
        pair, new DisplayChecks.CoverRoll(), 50, false, false, new CombatConstants(), null);
    DisplayChecks.CheckHit(hit.Damage, hit.Absorbed, expected);
}
Hit("A+B", pair, 0, 10, 14);
Hit("B+A", [high, low], 0, 10, 14);
Hit("A+B", pair, .3f, 37, 9.8);
Hit("B+A", [high, low], .3f, 37, 9.8);
Hit("A+B", pair, -.3f, 1, 15.4);
Hit("B+A", [high, low], -.3f, 1, 15.4);
Hit("A+B", pair, 1, 100, 0);
Hit("A only", [low, missB], 0, 50, 30);
Hit("B only", [missA, high], 0, 20, 8);
Hit("B only", [missA, high], -.3f, 10, 9);
Hit("single B", [high], -.3f, 10, 9);
Hit("both miss", [missA, missB], -.3f, 100, 0);
Hit("no gear", [], .3f, 100, 0);
Hit("B + zero defence", [high, Layer("zero", 0, 0)], -.3f, 1, 9.9);
Hit("two B, tied", [high, high], 0, 4, 9.6);
Hit("two B, tied", [high, high], -.3f, 1, 9.9);
Hit("three B, tied", [high, high, high], -.3f, .1, 9.99);
var plate = Layer("blunt", .1f, .5f, blunt: .8f);
Hit("blunt cap only", [plate, plate], -.3f, 75.3, 12.35, blunt: 100, bluntOut: 1);
Hit("pierce partial", pair, .3f, 0, 1.274, cut: 0, pierce: 20, pierceOut: 7);
Hit("pierce full + cut", pair, -.3f, 1, 16.94, pierce: 10);
Hit("pierce AP=1", pair, 1, 0, 0, cut: 0, pierce: 20, pierceOut: 7);

float[] aps = [0, .3f, -.3f, 1, .01f, -.01f, 1.1f, -1];
foreach (var (c, index) in cases.Select((c, i) => (c, i)))
{
    foreach (float ap in aps)
    {
        var actual = ArmourStack.Stack(c.a, c.mask, ap);
        if (ap == 0) Check(actual == c.zero, "AP=0 regression");
        Compare(actual, Reference(c.orig, c.flags, ap), $"case {index}, AP {ap}");
        Check(c.a.SequenceEqual(c.orig) && c.mask.SequenceEqual(c.flags), "stack input mutation");
    }
    Check(ArmourStack.ForPart(c.a, "chest") == c.preview, "preview");
    Check(c.a.SequenceEqual(c.orig) && c.mask.SequenceEqual(c.flags), "preview input mutation");
}
Console.WriteLine($"PASS: {cases.Length * aps.Length} stacks (seed 149); 2000 exact AP=0 + UI checks; inputs unchanged");
Console.WriteLine("Absolute tolerances: fractions 2e-6, flat 2e-5, damage 1e-4");
bool[] all = [true, true];
float Loop(float ap)
{
    float sum = 0;
    for (int i = 0; i < 100000; i++) sum += ArmourStack.Stack(pair, all, ap).StunFraction;
    return sum;
}
foreach (float ap in new[] { 0, .3f, -.3f })
{
    Loop(ap);
    long start = GC.GetAllocatedBytesForCurrentThread();
    float value = Loop(ap);
    long size = GC.GetAllocatedBytesForCurrentThread() - start;
    Console.WriteLine($"100000 Stack calls after warmup AP={ap}: {size} allocated bytes");
    Near(value / 100000, Reference(pair, all, ap).StunFraction, "hot path", .001);
}

// Normal-priority patches should see the incoming AP and the corrected result.
var observer = new Harmony("test.acf.observer");
var method = AccessTools.Method(typeof(ArmourStack), nameof(ArmourStack.Stack));
observer.Patch(method, new HarmonyMethod(typeof(Probe), nameof(Probe.Before)),
    new HarmonyMethod(typeof(Probe), nameof(Probe.After)));
foreach (float ap in new[] { .3f, -.3f, 0f })
{
    ArmourStack.Stack(pair, all, ap);
    Check(Probe.In == ap && Probe.Out == ap, $"observer AP {Probe.In}/{Probe.Out}");
    Compare(Probe.Result, Reference(pair, all, ap), "observer");
}
Console.WriteLine("PASS: normal-priority Harmony prefix/postfix AP and result");
GC.KeepAlive(host);

static class Probe
{
    public static float In, Out;
    public static ArmourEffect Result;
    public static void Before(float __2) => In = __2;
    public static void After(float __2, ArmourEffect __result) { Out = __2; Result = __result; }
}
