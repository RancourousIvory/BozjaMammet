using System;
using System.Collections.Generic;
using System.Linq;

namespace BozjaMammet;

public enum AdviceKind { Unlock, Now, Story, Rank, Relic, LostActions, Collect, Achievement, Tip }

/// <summary>One recommendation. Lower priority numbers come first.</summary>
public sealed record Advice(int Priority, AdviceKind Kind, string Title, string Detail = "");

/// <summary>Progress in one collection category.</summary>
/// <param name="Counted">Part of the overall bar. Lost Action stock isn't: it goes down when you use them.</param>
public sealed record CategoryProgress(string Name, int Done, int Total, bool Known = true, bool Counted = true)
{
    public float Fraction => Total == 0 ? 1f : (float)Done / Total;
}

/// <summary>Where one job's relic stands.</summary>
public sealed record RelicStatus(string Job, int Stage, string? CurrentName, string? NextName);

/// <summary>
/// Turns a snapshot into an ordered "do this next" list, the relic status per job and collection progress.
/// Pure logic: the harness runs it on made-up characters.
/// </summary>
public static class Advisor
{
    public static List<Advice> Build(BozjaData data, Snapshot s)
    {
        var list = new List<Advice>();
        Unlocks(data, s, list);
        if (!s.QuestDone(BozjaData.ShadowbringersMsq) || !s.QuestDone(BozjaData.ReturnToIvaliceEnd))
            return list; // nothing else is reachable yet
        Field(data, s, list);
        Story(data, s, list);
        Rank(data, s, list);
        Relic(data, s, list);
        LostActionAdvice(data, s, list);
        Collect(data, s, list);
        Achievements(data, s, list);
        return list.OrderBy(a => a.Priority).ToList();
    }

    private static void Unlocks(BozjaData data, Snapshot s, List<Advice> list)
    {
        if (!s.QuestDone(BozjaData.ShadowbringersMsq))
            list.Add(new Advice(0, AdviceKind.Unlock, "Finish the Shadowbringers main story (5.0)",
                "Save the Queen starts after the 5.0 finale, \"Shadowbringers\"."));
        if (!s.QuestDone(BozjaData.ReturnToIvaliceEnd))
            list.Add(new Advice(0, AdviceKind.Unlock, "Finish the Return to Ivalice raids",
                "\"Hail to the Queen\" needs \"The City of Lost Angels\" (after The Orbonne Monastery)."));
        if (s.Job == "")
            list.Add(new Advice(1, AdviceKind.Unlock, "Switch to a combat job", "Bozja needs a combat job at level 71 or higher, and the relic quests need 80."));
        else if (s.Job == "BLU")
            list.Add(new Advice(1, AdviceKind.Unlock, "Switch off Blue Mage", "Blue Mage can't deploy to Bozja or Zadnor."));
        else if (s.Level is > 0 and < 71)
            list.Add(new Advice(1, AdviceKind.Unlock, $"{s.Job} is level {s.Level}", "Bozja needs level 71, and the relic quests need 80."));
    }

    private static void Field(BozjaData data, Snapshot s, List<Advice> list)
    {
        if (!s.InField)
            return;

        foreach (var ce in s.Ces.Where(c => c.State == CeState.Register).OrderBy(c => c.SecondsLeft))
        {
            var info = data.CeById.GetValueOrDefault(ce.Id);
            var big = info?.IsRaid == true;
            var detail = big
                ? "48-player raid CE. Buy priority (5 clusters) if you might not get picked."
                : $"Open Resistance Recruitment and apply. {ce.Participants}/{ce.MaxParticipants} signed up.";
            if (info != null && DuelFollowUp.TryGetValue(info.Name, out var duel))
                detail += $" Can lead to the duel {duel}: finish without dying or vulnerability stacks.";
            list.Add(new Advice(big ? 1 : 2, AdviceKind.Now, $"Sign up: {ce.Name} ({Fmt.Seconds(ce.SecondsLeft)} left)", detail));
        }
        foreach (var ce in s.Ces.Where(c => c.State is CeState.Warmup or CeState.Battle && data.CeById.TryGetValue(c.Id, out var i) && i.IsDuel))
            list.Add(new Advice(2, AdviceKind.Now, $"Duel up: {ce.Name}", DuelNeeds.GetValueOrDefault(ce.Name, "")));

        if (s.Mettle is { } m && s.MettleNeeded is > 0 and var need && m >= need && (s.Rank ?? 0) < BozjaData.MaxRank)
            list.Add(new Advice(1, AdviceKind.Now, "Rank up now", "You have the mettle for the next Resistance rank: talk to the Resistance Commander."));

        if (s.Zone == Zone.SouthernFront && (s.Rank ?? 0) >= BozjaData.MaxRankSouthernFront && s.QuestDone(BozjaData.ANewPlayingField))
            list.Add(new Advice(2, AdviceKind.Now, "Move to Zadnor", "You're at the Southern Front's rank cap. Zadnor pays far more mettle per skirmish and CE."));

        // Holster checks against the loadout for this job.
        if (s.Holster != null)
        {
            bool Have(string n) => data.LostByName.TryGetValue(n, out var a) && s.HolsterCount(a.Row) > 0;
            if (!Have("Lost Reraise") && !Have("Resistance Reraiser"))
                list.Add(new Advice(2, AdviceKind.Now, "No reraise in your holster",
                    (s.Rank ?? 0) < 5 ? "Below rank 5 deaths cost no mettle, but from rank 5 they do. Add Lost Reraise (Fragment of Hope, 5 clusters) or a Resistance Reraiser (Fragment of Care)."
                        : "Each knockout costs mettle: in Zadnor about 60k if raised and 300k+ if you return to base. Add Lost Reraise (Fragment of Hope, 5 clusters) or a Resistance Reraiser (Fragment of Care)."));
            var lo = Loadouts.For(data, s, LoadoutContext.Field);
            foreach (var slot in lo.Slots)
            {
                var alts = Loadouts.Alternatives(slot).ToList();
                if (alts.Any(Have))
                    continue;
                var inCache = alts.FirstOrDefault(a => data.LostByName.TryGetValue(a, out var la) && s.CacheCount(la.Row) > 0);
                if (inCache != null)
                    list.Add(new Advice(3, AdviceKind.Now, $"Holster {inCache}", $"It's in your Lost Finds Cache but not in this holster set ({s.Job} field loadout)."));
            }
        }

        var zoneTip = s.Zone == Zone.Zadnor
            ? (s.QuestDone(69629) ? "Zadnor zone 3 skirmishes are the best mettle in the game: stay central, sign up for CEs from where you are, and use Lodestones to teleport." : "Chain skirmishes in the highest Zadnor zone you've opened.")
            : (s.Rank ?? 0) >= 8 ? "Stay in zone 3: better mettle. Kill 4th Legion units between skirmishes; they spawn skirmishes and CEs and drop clusters."
            : "Chain skirmishes in the highest zone open to you. Ordinary mobs give no mettle, only clusters (4th Legion) and fragments.";
        if (!s.Ces.Any(c => c.State == CeState.Register))
            list.Add(new Advice(4, AdviceKind.Now, "Run skirmishes until a CE opens", zoneTip));
    }

    /// <summary>CE → the duel it can lead to (AkhMorning).</summary>
    private static readonly Dictionary<string, string> DuelFollowUp = new()
    {
        ["Vigil for the Lost"] = "Aces High (Gabriel)",
        ["The Hunt for Red Choctober"] = "Beast of Man (Lyon)",
        ["Metal Fox Chaos"] = "And the Flames Went Higher (Sartauvoir)",
        ["A Familiar Face"] = "The Broken Blade (Hypertuned Dabog)",
        ["Never Cry Wolf"] = "Head of the Snake (Menenius)",
        ["Feeling the Burn"] = "Taking the Lyon's Share (Lyon)",
    };

    /// <summary>Duel → what to bring (AkhMorning).</summary>
    public static readonly Dictionary<string, string> DuelNeeds = new()
    {
        ["Aces High"] = "Lost Manawall or a tank invulnerability. Physical jobs: Lost Spellforge.",
        ["Beast of Man"] = "Lost Dispel and Lost Manawall.",
        ["And the Flames Went Higher"] = "Lost Manawall or a tank invulnerability, plus a cleanse for Bio IV (Resistance Medikit, Esuna, The Warden's Paean).",
        ["The Broken Blade"] = "Lost Excellence, or Lost Impetus / gap closers.",
        ["Head of the Snake"] = "Light Curtain, plus Lost Excellence or Lost Manawall.",
        ["Taking the Lyon's Share"] = "Lost Dispel. Dying and reviving stops further auto-revives.",
    };

    private static void Story(BozjaData data, Snapshot s, List<Advice> list)
    {
        var main = data.Story.FirstOrDefault(q => q.Chapter is not ("Relic" or "Savage (optional)") && !s.QuestDone(q.Id));
        if (main != null)
        {
            string? block = null;
            if (main.Id == 69477 && !s.QuestDone(BozjaData.Msq53End))
                block = "Needs the Patch 5.3 main story finale, \"Vows of Virtue, Deeds of Cruelty\".";
            else if (main.Id == BozjaData.ANewPlayingField && !s.QuestDone(BozjaData.Msq55Part1))
                block = "Needs the Patch 5.5 main story quest \"Futures Rewritten\".";
            else if (main.RankGate > 0 && s.Rank is { } r && r < main.RankGate)
                block = $"Needs Resistance rank {main.RankGate} (you're {r}).";
            var detail = block ?? main.Hint;
            list.Add(new Advice(block == null ? 2 : 5, AdviceKind.Story, $"Next quest: {main.Name}", $"{main.Chapter}. {detail}".Trim()));
        }

        if (!s.QuestDone(BozjaData.ASeasideStory) && s.QuestDone(BozjaData.FitForAQueen) && (s.Rank ?? 0) >= BozjaData.MaxRankSouthernFront)
            list.Add(new Advice(7, AdviceKind.Story, "Optional: A Seaside Story (Gangos)",
                "Unlocks Delubrum Reginae (Savage): the Cerberus mount and the Gambler essence. Needs 700,000 mettle; groups form through data-center Discords."));

        var relicQuest = data.Story.FirstOrDefault(q => q.Chapter == "Relic" && !s.QuestDone(q.Id) && RelicQuestReady(q, s));
        if (relicQuest != null)
            list.Add(new Advice(4, AdviceKind.Story, $"Relic quest: {relicQuest.Name}", relicQuest.Hint));
    }

    private static bool RelicQuestReady(StoryQuest q, Snapshot s) => q.Id switch
    {
        BozjaData.ASoberProposal => s.QuestDone(69477),
        BozjaData.InTheQueensImage => s.QuestDone(BozjaData.FitForAQueen),
        BozjaData.TheResistanceRemembers => s.QuestDone(BozjaData.InTheQueensImage),
        69632 => s.QuestDone(BozjaData.ANewPlayingField) && s.QuestDone(BozjaData.TheResistanceRemembers),
        69633 or 69634 or 69635 => s.QuestDone(69632),
        BozjaData.ADoneDeal => s.QuestDone(69633) && s.QuestDone(69634) && s.QuestDone(69635),
        _ => true,
    };

    private static void Rank(BozjaData data, Snapshot s, List<Advice> list)
    {
        if (!s.QuestDone(69477))
            return;
        if (s.Rank is not { } r)
        {
            list.Add(new Advice(3, AdviceKind.Rank, "Deploy once to read your rank",
                "Your Resistance rank and mettle are only visible inside the Southern Front or Zadnor."));
            return;
        }
        if (r >= BozjaData.MaxRank)
            return;
        var cap = s.QuestDone(BozjaData.ANewPlayingField) ? BozjaData.MaxRank : BozjaData.MaxRankSouthernFront;
        if (r >= cap)
        {
            list.Add(new Advice(5, AdviceKind.Rank, $"Rank {r}: Southern Front cap reached", "Finish Delubrum Reginae and \"A New Playing Field\" to keep ranking in Zadnor."));
            return;
        }
        var left = s.MettleNeeded is > 0 and var need ? Math.Max(0, need - (s.Mettle ?? 0)) : BozjaData.MettleForNext[r];
        var where = r >= BozjaData.MaxRankSouthernFront || s.QuestDone(BozjaData.ANewPlayingField) ? "Zadnor" : "the Southern Front";
        var stale = s.RankSeenUtc is { } t ? $" (read {Fmt.Ago(t)})" : "";
        list.Add(new Advice(s.InField ? 6 : 3, AdviceKind.Rank, $"Rank {r} → {r + 1}: {left:N0} mettle to go{stale}",
            $"Skirmishes and CEs in {where}. Don't wait idle for CEs: fit skirmishes in between. Stand near a duel: a win gives everyone nearby a mettle buff. Delubrum and Castrum pay little mettle; don't run them for rank."));
    }

    /// <summary>Highest relic stage the character has for a job (-1 none), from items held or achievements.</summary>
    public static RelicStatus RelicFor(BozjaData data, Snapshot s, string job)
    {
        var stage = -1;
        foreach (var r in data.RelicWeaponsByJob[job])
            if (r.Stage > stage && s.ItemCount(r.ItemId) > 0)
                stage = r.Stage;
        foreach (var ((j, st), ach) in data.RelicAchievements)
            if (j == job && st > stage && s.AchievementDone(ach) == true)
                stage = st;
        string? Name(int st) => data.RelicWeaponsByJob[job].FirstOrDefault(r => r.Stage == st)?.Name;
        return new RelicStatus(job, stage, stage >= 0 ? Name(stage) : null, stage < 5 ? Name(stage + 1) : null);
    }

    private static void Relic(BozjaData data, Snapshot s, List<Advice> list)
    {
        if (!s.QuestDone(BozjaData.FireInTheForge) && s.QuestDone(69372))
            return; // the story list already says "Fire in the Forge"
        if (!data.RelicJobs.Contains(s.Job))
        {
            var other = s.Level80Jobs.Where(j => data.RelicJobs.Contains(j)).Select(j => RelicFor(data, s, j)).Where(r => r.Stage < 5)
                .OrderByDescending(r => r.Stage).FirstOrDefault();
            if (other != null && s.Job != "")
                list.Add(new Advice(6, AdviceKind.Relic, $"{s.Job} has no relic weapon",
                    $"Relic materials drop on any job. Next relic to work on: {other.Job} ({(other.Stage < 0 ? "not started" : BozjaData.StageNames[other.Stage])})."));
            return;
        }

        var status = RelicFor(data, s, s.Job);
        if (status.Stage >= 5)
        {
            var next = s.Level80Jobs.Where(j => j != s.Job && data.RelicJobs.Contains(j)).Select(j => RelicFor(data, s, j))
                .Where(r => r.Stage < 5).OrderByDescending(r => r.Stage).FirstOrDefault();
            list.Add(new Advice(8, AdviceKind.Relic, $"{s.Job} relic finished ({status.CurrentName})",
                next != null ? $"Next: {next.Job} ({(next.Stage < 0 ? "not started" : BozjaData.StageNames[next.Stage])})." : "Every level 80 job you have is done."));
            return;
        }
        var nextStage = status.Stage + 1;
        var gate = BozjaData.StepUnlockQuest(nextStage);
        var title = $"{s.Job} relic: {BozjaData.StageNames[nextStage]} ({status.NextName})";
        if (s.Level is > 0 and < 80)
        {
            list.Add(new Advice(7, AdviceKind.Relic, title, $"Needs level 80 ({s.Job} is {s.Level})."));
            return;
        }
        if (gate != 0 && !s.QuestDone(gate))
        {
            list.Add(new Advice(6, AdviceKind.Relic, title, $"Unlocks with \"{data.QuestName(gate)}\"."));
            return;
        }
        var needs = data.StepNeeds(nextStage).Select(n => (n, have: s.ItemCount(data.Id(n.Item)))).ToList();
        var ready = needs.All(x => x.have >= x.n.Need);
        var parts = string.Join("; ", needs.Select(x => $"{x.n.Item} {x.have}/{x.n.Need}"));
        var where = ready ? $"Turn in \"{BozjaData.StepQuest(nextStage)}\"." : string.Join(" ", needs.Where(x => x.have < x.n.Need).Select(x => x.n.Where + "."));
        list.Add(new Advice(ready ? 2 : 5, AdviceKind.Relic, title + (ready ? ": ready to upgrade" : ""), $"{parts}. {where}"));
    }

    private static void LostActionAdvice(BozjaData data, Snapshot s, List<Advice> list)
    {
        if (!s.QuestDone(69480))
            return;
        if (s.Cache == null)
        {
            list.Add(new Advice(7, AdviceKind.LostActions, "Open your Lost Finds Cache once",
                "Bozja Mammet reads the cache window to know which Lost Actions you have."));
            return;
        }
        var have = data.LostActions.Count(a => s.CacheCount(a.Row) > 0);
        var cheap = data.Fragments.Where(f => f.ClusterCost > 0 && f.Grants.Any(g => data.LostByName.TryGetValue(g, out var a) && s.CacheCount(a.Row) == 0))
            .OrderBy(f => f.ClusterCost).FirstOrDefault();
        if (cheap != null && s.ItemCount(data.Cluster) >= cheap.ClusterCost)
            list.Add(new Advice(5, AdviceKind.LostActions, $"Buy a Forgotten Fragment of {cheap.Name} ({cheap.ClusterCost} cluster{(cheap.ClusterCost == 1 ? "" : "s")})",
                $"You're out of {string.Join(", ", cheap.Grants.Where(g => data.LostByName.TryGetValue(g, out var a) && s.CacheCount(a.Row) == 0))}."));
        if (s.Job != "")
        {
            var lo = Loadouts.For(data, s, Loadouts.ContextFor(s.Zone));
            if (lo.Missing.Count > 0)
                list.Add(new Advice(6, AdviceKind.LostActions, $"{lo.Missing.Count} Lost Action{(lo.Missing.Count == 1 ? "" : "s")} missing for your {s.Job} loadout",
                    string.Join("\n", lo.Missing.Take(4))));
        }
        if (have < data.LostActions.Count && s.AchievementDone(BozjaData.AchNeverForgotten) != true)
            list.Add(new Advice(9, AdviceKind.LostActions, $"Lost Actions in stock: {have}/{data.LostActions.Count}",
                "The kinds in your cache right now. The achievement Never Forgotten counts every kind you've ever unlocked, so you may be further along than this. See the Lost Actions tab for where each fragment drops."));
    }

    private static void Collect(BozjaData data, Snapshot s, List<Advice> list)
    {
        if (!s.QuestDone(69477))
            return;
        var clusters = s.ItemCount(data.Cluster);
        var shop = data.Collectibles.Where(c => c.CostItem == data.Cluster && c.ItemId != 0 && !s.ItemUnlocked(c.ItemId)
            && (c.RequiresQuest == 0 || s.QuestDone(c.RequiresQuest))).ToList();
        // Riding maps first (they speed up everything else), then cheapest first.
        var next = shop.OrderBy(c => c.Name.Contains("Riding Map") ? 0 : 1).ThenBy(c => c.Cost).FirstOrDefault();
        if (next == null)
            return;
        if (clusters >= next.Cost)
            list.Add(new Advice(next.Name.Contains("Riding Map") ? 2 : 5, AdviceKind.Collect, $"Buy {next.Name} ({next.Cost} clusters)",
                $"You have {clusters} clusters. Resistance Quartermaster."));
        else
            list.Add(new Advice(8, AdviceKind.Collect, $"Clusters {clusters}/{next.Cost} for {next.Name}",
                "Clusters drop only from 4th Legion mobs: about 20-25% from rank I-II, about 50% from rank III (three bars before the name), e.g. 4th Legion Deathclaws and Roadsters in the middle of zone 1. A group gets 180 in about 90 minutes."));
    }

    private static readonly uint[] AchievementOrder =
    {
        2680, 2683, 2684, 2685, 2762, 2874, 2877, 2878, 2879, 2765, 2882, 2883, 2672, 2676, 2687,
    };

    private static void Achievements(BozjaData data, Snapshot s, List<Advice> list)
    {
        if (!s.QuestDone(69477))
            return;
        if (s.AchievementDone(2680) == null)
        {
            list.Add(new Advice(9, AdviceKind.Achievement, "Open the Achievements window once",
                "Achievement progress (duels, raids, relic stages) only loads after that."));
            return;
        }
        var achs = data.Collectibles.Where(c => c.AchievementId != 0).ToDictionary(c => c.AchievementId);
        foreach (var id in AchievementOrder)
            if (achs.TryGetValue(id, out var c) && s.AchievementDone(id) == false && AchievementReachable(id, s))
            {
                list.Add(new Advice(7, AdviceKind.Achievement, $"Achievement: {c.Name}", c.Source));
                break;
            }
    }

    private static bool AchievementReachable(uint id, Snapshot s) => id switch
    {
        2680 or 2683 or 2684 or 2685 => s.QuestDone(69486),
        2762 => s.QuestDone(69561),
        2765 => s.QuestDone(BozjaData.FitForAQueen) && (s.Rank ?? 0) >= 15,
        2874 => s.QuestDone(BozjaData.MarchOfTheBloodyQueen),
        2877 or 2878 or 2879 or 2882 => s.QuestDone(BozjaData.ANewPlayingField),
        _ => true,
    };

    /// <summary>Progress per collection category, for the Collection tab and the overall bar.</summary>
    public static List<CategoryProgress> Progress(BozjaData data, Snapshot s)
    {
        var p = new List<CategoryProgress>
        {
            new("Story quests", data.Story.Count(q => s.QuestDone(q.Id)), data.Story.Count),
        };
        var relics = data.RelicJobs.Select(j => RelicFor(data, s, j)).ToList();
        p.Add(new("Relic steps (all jobs)", relics.Sum(r => r.Stage + 1), relics.Count * 6));
        p.Add(s.AchievementDone(BozjaData.AchNeverForgotten) == true
            ? new("Lost Actions unlocked", data.LostActions.Count, data.LostActions.Count)
            : new("Lost Actions in stock", s.Cache == null ? 0 : data.LostActions.Count(a => s.CacheCount(a.Row) > 0), data.LostActions.Count, s.Cache != null, Counted: false));
        p.Add(new("Resistance rank", s.Rank ?? 0, BozjaData.MaxRank, s.Rank != null));
        foreach (var cat in BozjaData.CollectibleCategories)
        {
            var total = data.CollectiblesByCategory[cat].Count();
            if (total == 0)
                continue;
            var known = cat != "Achievements" || s.AchievementDone(2680) != null;
            p.Add(new(cat, data.CollectiblesByCategory[cat].Count(c => IsDone(s, c)), total, known));
        }
        return p;
    }

    public static bool IsDone(Snapshot s, Collectible c) =>
        c.AchievementId != 0 ? s.AchievementDone(c.AchievementId) == true : s.ItemUnlocked(c.ItemId);
}

public static class Fmt
{
    public static string Seconds(int secs) => secs <= 0 ? "0:00" : $"{secs / 60}:{secs % 60:00}";

    public static string Ago(DateTime utc)
    {
        var t = DateTime.UtcNow - utc;
        if (t.TotalMinutes < 2) return "just now";
        if (t.TotalHours < 2) return $"{(int)t.TotalMinutes} min ago";
        if (t.TotalDays < 2) return $"{(int)t.TotalHours} h ago";
        return $"{(int)t.TotalDays} days ago";
    }
}
