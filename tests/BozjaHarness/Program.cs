using System;
using System.Collections.Generic;
using System.Linq;
using BozjaMammet;
using Lumina;
using Lumina.Excel;

// Usage: BozjaHarness [sqpack dir]
// Prints what Bozja Mammet reads from the game data, then the advice it gives three made-up characters.
var sqpack = args.Length > 0 ? args[0] : @"C:\Program Files (x86)\SquareEnix\FINAL FANTASY XIV - A Realm Reborn\game\sqpack";
var data = new BozjaData(new LuminaSheets(new GameData(sqpack)));
var fails = 0;
void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine($"!! FAIL {what}"); } else Console.WriteLine($"   ok {what}"); }

Console.WriteLine($"Story quests: {data.Story.Count}");
foreach (var q in data.Story) Console.WriteLine($"  {q.Id} {q.Chapter,-17} {q.Name}{(q.RankGate > 0 ? $" (rank {q.RankGate})" : "")}");
Console.WriteLine($"Relic jobs ({data.RelicJobs.Count}): {string.Join(" ", data.RelicJobs)}");
foreach (var g in data.Relics.GroupBy(r => r.Stage)) Console.WriteLine($"  stage {g.Key} {BozjaData.StageNames[g.Key],-22} {g.Count()} items, e.g. {g.First().Name}");
Console.WriteLine($"Relic achievements: {data.RelicAchievements.Count} (expect 17 jobs x 4 = 68)");
foreach (var j in data.RelicJobs.Where(j => Enumerable.Range(0, 6).Count(st => data.RelicAchievements.ContainsKey((j, st))) != 4)) Console.WriteLine($"  !! {j} has {Enumerable.Range(0, 6).Count(st => data.RelicAchievements.ContainsKey((j, st)))}");
Console.WriteLine($"Lost Actions: {data.LostActions.Count}; without a fragment: {string.Join(", ", data.LostActions.Where(a => a.Fragment == "").Select(a => a.Name))}");
foreach (var f in data.Fragments) Console.WriteLine($"  {f.Name,-14} item {f.ItemId,6} {(f.ClusterCost > 0 ? $"{f.ClusterCost} cl" : "    ")} {string.Join(", ", f.Grants)}");
Console.WriteLine($"CEs: {data.Ces.Count} ({data.Ces.Count(c => c.IsDuel)} duels, {data.Ces.Count(c => c.IsRaid)} raids)");
Console.WriteLine("Collectibles:");
foreach (var g in data.Collectibles.GroupBy(c => c.Category)) Console.WriteLine($"  {g.Key,-14} {g.Count(),3}: {string.Join("; ", g.Take(5).Select(c => c.Name + (c.Cost > 0 ? $" [{c.Cost}]" : "") + (c.Verified ? "" : " (?)")))}{(g.Count() > 5 ? " …" : "")}");
var missingNames = new[] { "Timeworn Artifact", "Thavnairian Scalepowder", "Compact Axle", "Raw Emotion", "Southern Front Lockbox" }.Where(n => data.Id(n) == 0);
Console.WriteLine($"Item names not found: {string.Join(", ", missingNames)}");
Console.WriteLine($"Jobs: {string.Join(" ", data.JobAbbr.OrderBy(k => k.Key).Select(k => $"{k.Key}:{k.Value}/{data.JobRole[k.Key]}"))}");

Check(data.Story.Count > 0, $"story quests load ({data.Story.Count})");
Check(data.RelicJobs.Count == 17, $"17 relic jobs ({data.RelicJobs.Count})");
Check(data.RelicAchievements.Count == 68, $"relic achievements: 17 jobs x 4 ({data.RelicAchievements.Count})");
Check(!missingNames.Any(), "every item the advice names by text exists");
Check(data.LostActions.Count > 0 && data.LostActions.All(a => a.Fragment != ""), $"every Lost Action ({data.LostActions.Count}) has a fragment");
Check(data.Ces.Count > 0, $"critical engagements load ({data.Ces.Count})");
// The quests the advisor names by id (BozjaData constants) must still be those quests: a renumbered row fails here.
var pinned = new (uint Id, string Name)[]
{
    (BozjaData.ShadowbringersMsq, "Shadowbringers"), (BozjaData.ReturnToIvaliceEnd, "The City of Lost Angels"),
    (BozjaData.Msq53End, "Vows of Virtue, Deeds of Cruelty"), (BozjaData.Msq55Part1, "Futures Rewritten"),
};
foreach (var (id, name) in pinned)
    Check(data.QuestNames.GetValueOrDefault(id) == name, $"quest {id} is \"{name}\" ({data.QuestNames.GetValueOrDefault(id) ?? "missing"})");

// Rank from the mettle the game asks for, read per rank or cumulative. 1,100 fits ranks 2 and 3, so the level decides.
Check(Enumerable.Range(1, 24).All(r => BozjaData.ResolveRank((uint)BozjaData.MettleForNext[r], (uint)r, null) == r), "rank resolves from per-rank mettle");
Check(Enumerable.Range(1, 24).All(r => BozjaData.ResolveRank((uint)BozjaData.MettleCap[r], (uint)r, null) == r), "rank resolves from cumulative mettle");
Check(BozjaData.ResolveRank(1_100, 0, 2) == 2 && BozjaData.ResolveRank(1_100, 0, 3) == 3, "an ambiguous rank falls back to the remembered one");
Check(BozjaData.ResolveRank(0, 25, null) == 25 && BozjaData.ResolveRank(0, 0, null) == null, "rank 25 comes from the level; nothing read gives no rank");

// Every Lost Action name the loadouts mention must exist in the game data.
var unknown = new SortedSet<string>();
foreach (var (jobId, abbr) in data.JobAbbr)
    foreach (var ctx in Enum.GetValues<LoadoutContext>())
        foreach (var rank in new[] { 1, 5, 8, 15 })
        {
            var lo = Loadouts.For(data, new Snapshot { Job = abbr, Role = data.JobRole[jobId], Rank = rank }, ctx);
            foreach (var e in lo.Slots.Concat(lo.Essence).Concat(lo.PreBuffs).Concat(lo.Carry))
                foreach (var n in Loadouts.Alternatives(e))
                    if (!data.LostByName.ContainsKey(n)) unknown.Add(n);
        }
Console.WriteLine($"Loadout names not in the Lost Action data: {(unknown.Count == 0 ? "none" : string.Join(", ", unknown))}");
Check(unknown.Count == 0, "every Lost Action a loadout names exists");
Console.WriteLine($"Lost Reraise fragment: {data.LostByName["Lost Reraise"].Fragment}; Hope grants {string.Join(", ", data.Fragments.First(f => f.Name == "Hope").Grants)}");
foreach (var ctx in Enum.GetValues<LoadoutContext>())
{
    var lo = Loadouts.For(data, new Snapshot { Job = "WHM", Role = Role.Healer, Rank = 18, Zone = Zone.Zadnor }, ctx);
    Console.WriteLine($"  WHM {lo.Stage,-26} slots {string.Join(" + ", lo.Slots)} | essence {string.Join(" / ", lo.Essence)} | {lo.Notes.Length} notes");
}

uint Job(string abbr) => data.JobAbbr.First(k => k.Value == abbr).Key;
void Scenario(string title, Snapshot s)
{
    Console.WriteLine();
    Console.WriteLine($"== {title} ({s.Job} {s.Level}, {s.Zone}, rank {s.Rank?.ToString() ?? "?"})");
    var advice = Advisor.Build(data, s);
    Check(advice.Count > 0, $"{title}: gives advice");
    foreach (var a in advice) Console.WriteLine($"  [{a.Priority}] {a.Kind,-11} {a.Title}{(a.Detail != "" ? "\n                 " + a.Detail.Replace("\n", "\n                 ") : "")}");
    var lo = Loadouts.For(data, s, Loadouts.ContextFor(s.Zone));
    Console.WriteLine($"  Loadout {Loadouts.ContextName(lo.Context)}: slots {string.Join(" + ", lo.Slots)}; essence {string.Join(" / ", lo.Essence)}; relic {(lo.HasRelic ? "yes" : "no")}");
    foreach (var n in lo.Notes) Console.WriteLine($"    note: {n}");
    foreach (var p in Advisor.Progress(data, s)) Console.WriteLine($"  {p.Name,-24} {p.Done,3}/{p.Total,-3} {(p.Known ? "" : "(unknown)")}");
}

var done1 = new HashSet<uint> { BozjaData.ShadowbringersMsq, BozjaData.ReturnToIvaliceEnd, BozjaData.Msq53End, 69370, 69371, 69372, 69380 };
Scenario("New: relic opener done, never deployed", new Snapshot
{
    Job = "DRK", ClassJobId = Job("DRK"), Role = Role.Tank, Level = 90, Zone = Zone.Gangos,
    QuestDone = done1.Contains, Level80Jobs = new[] { "DRK", "WHM" },
    ItemCount = id => data.RelicById.TryGetValue(id, out var r) && r.Job == "DRK" && r.Stage == 0 ? 1 : 0,
});

var done2 = new HashSet<uint>(done1.Concat(data.Story.Where(q => q.Chapter == "Southern Front").Select(q => q.Id))) { 69478, BozjaData.ASoberProposal };
var lost = data.LostActions.Where(a => a.Fragment is "Caution" or "Compassion" or "Skill").ToDictionary(a => a.Row, _ => 3);
Scenario("Mid: rank 12 in the Southern Front on RDM, CE registering", new Snapshot
{
    Job = "RDM", ClassJobId = Job("RDM"), Role = Role.Caster, Level = 100, Zone = Zone.SouthernFront,
    QuestDone = done2.Contains, Level80Jobs = new[] { "RDM", "DRK" }, Rank = 12, Mettle = 60_000, MettleNeeded = 94_600, RankSeenUtc = DateTime.UtcNow,
    ItemCount = id => id == data.Cluster ? 40 : id == data.Id("Tortured Memory of the Dying") ? 20 : id == data.Id("Sorrowful Memory of the Dying") ? 12 : data.RelicById.TryGetValue(id, out var r) && r.Job == "RDM" && r.Stage == 0 ? 1 : 0,
    Cache = lost, Holster = new Dictionary<uint, int> { [data.LostByName["Lost Cure II"].Row] = 2 },
    Ces = new[] { new ActiveCe(13, "Metal Fox Chaos", CeState.Register, 45, 12, 48) },
    AchievementDone = _ => false,
});

var done3 = new HashSet<uint>(data.Story.Select(q => q.Id).Concat(done1)) { BozjaData.Msq55Part1 };
Scenario("Late: rank 25, PLD relic at Augmented Law's Order, no Raw Emotion", new Snapshot
{
    Job = "PLD", ClassJobId = Job("PLD"), Role = Role.Tank, Level = 100, Zone = Zone.Elsewhere,
    QuestDone = done3.Contains, Level80Jobs = new[] { "PLD", "SGE", "BLM" }, Rank = 25, RankSeenUtc = DateTime.UtcNow.AddDays(-3),
    ItemCount = id => id == data.Cluster ? 200 : data.RelicById.TryGetValue(id, out var r) && r.Job == "PLD" && r.Stage == 4 ? 1 : 0,
    ItemUnlocked = id => id == data.Id("Bozjan Southern Front Riding Map") || id == data.Id("Zadnor Riding Map"),
    Cache = data.LostActions.ToDictionary(a => a.Row, a => a.Name.Contains("Pure") ? 0 : 1),
    AchievementDone = id => id is 2680 or 2683,
});

Scenario("Sage at Gangos (no relic job)", new Snapshot
{
    Job = "SGE", ClassJobId = Job("SGE"), Role = Role.Healer, Level = 100, Zone = Zone.Gangos,
    QuestDone = done3.Contains, Level80Jobs = new[] { "PLD", "SGE", "BLM" }, Rank = 20,
    ItemCount = id => data.RelicById.TryGetValue(id, out var r) && r.Job == "PLD" && r.Stage == 5 ? 1 : 0,
});

var miner = new Snapshot
{
    Level = 60, Zone = Zone.Gangos, QuestDone = done3.Contains, Rank = 20, Level80Jobs = new[] { "PLD" },
    Cache = lost, AchievementDone = id => id == BozjaData.AchNeverForgotten,
};
Scenario("Miner at Gangos (no combat job)", miner);
var minerAdvice = Advisor.Build(data, miner);
Check(minerAdvice.All(a => !a.Title.StartsWith(' ') && !a.Title.Contains("  ")), "no blank job names on a gatherer");
Check(minerAdvice.All(a => !a.Title.StartsWith("Lost Actions in stock")), "Never Forgotten done: stock isn't presented as unfinished");
Check(Advisor.Progress(data, miner).Any(p => p.Name == "Lost Actions unlocked" && p.Done == p.Total), "Never Forgotten done: Lost Actions count as complete");

Console.WriteLine(fails == 0 ? "\nAll checks passed." : $"\n{fails} check(s) failed.");
Environment.ExitCode = fails == 0 ? 0 : 1;

public sealed class LuminaSheets(GameData gd) : ISheets
{
    public ExcelSheet<T> Sheet<T>() where T : struct, IExcelRow<T> => gd.GetExcelSheet<T>()!;
}
