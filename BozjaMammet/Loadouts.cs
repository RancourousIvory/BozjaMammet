using System;
using System.Collections.Generic;
using System.Linq;

namespace BozjaMammet;

public enum LoadoutContext { Field, Castrum, Delubrum, Dalriada, Savage, Duel }

/// <summary>A recommended loadout for one job in one kind of content, with what you're missing from your cache.</summary>
public sealed record Loadout(
    string Job, Role Role, LoadoutContext Context, string Stage,
    string[] Slots, string[] Essence, string[] PreBuffs, string[] Carry, string[] Notes,
    bool HasRelic, List<string> Missing, bool CacheKnown);

/// <summary>
/// Loadout advice by role, job, Resistance rank and content. Sources (see README "Sources"):
/// the 2026 "Absolute guide to efficient Bozja ranking" (AbsoluteEse) for the rank-by-rank field picks and Dalriada;
/// Mrhappy1227 and Cole Evyx for Delubrum Reginae; The Phookas, Sfia Pirion, Kage Blackthorn and Mrhappy1227 for duels;
/// Cole Evyx for mettle; forum/Steam threads and AkhMorning from the original guide. Lost Action names match the game data.
/// </summary>
public static class Loadouts
{
    public static string ContextName(LoadoutContext c) => c switch
    {
        LoadoutContext.Field => "Field (skirmishes and CEs)",
        LoadoutContext.Castrum => "Castrum Lacus Litore",
        LoadoutContext.Delubrum => "Delubrum Reginae",
        LoadoutContext.Dalriada => "The Dalriada",
        LoadoutContext.Savage => "Delubrum Reginae (Savage)",
        _ => "Duels",
    };

    /// <summary>The context that fits where the player is right now (Castrum and Dalriada happen inside the field zones).</summary>
    public static LoadoutContext ContextFor(Zone zone) => zone switch
    {
        Zone.DelubrumSavage => LoadoutContext.Savage,
        Zone.Delubrum => LoadoutContext.Delubrum,
        _ => LoadoutContext.Field,
    };

    private static readonly string[] Carry = { "Lost Reraise or Resistance Reraiser", "Resistance Potion", "Resistance Phoenix", "Lost Cure II", "Lost Swift", "Lost Stealth" };

    public static Loadout For(BozjaData data, Snapshot s, LoadoutContext ctx, string? jobOverride = null, Role? roleOverride = null)
    {
        var job = jobOverride ?? s.Job;
        var role = roleOverride ?? s.Role;
        var rank = s.Rank ?? 1;
        var zadnor = s.Zone == Zone.Zadnor || rank >= BozjaData.MaxRankSouthernFront;
        var p = Picks(job, role, ctx, rank, zadnor);

        var pre = ctx switch
        {
            LoadoutContext.Duel => new[] { "Lost Protect II or Lost Protect", "Lost Shell II or Lost Shell", "Lost Bravery", "Lost Bubble" },
            LoadoutContext.Savage => new[] { "Lost Protect II", "Lost Shell II", "Lost Bubble", "Lost Bravery" },
            _ when zadnor => new[] { "Lost Protect II", "Lost Shell II", "Lost Bravery", "Lost Bubble", "Lost Spellforge or Lost Steelsting" },
            _ => new[] { "Lost Protect", "Lost Shell", "Lost Bravery", "Lost Spellforge or Lost Steelsting" },
        };
        var carry = ctx == LoadoutContext.Duel
            ? new[] { "Resistance Potion Kit", "Resistance Ether Kit", "Resistance Reraiser", "Resistance Medikit (Sartauvoir's Bio IV)" }
            : Carry.Concat(p.Extra).ToArray();
        var notes = p.Notes.Concat(JobNotes(job, role, ctx)).ToArray();
        var hasRelic = data.RelicJobs.Contains(job);

        var missing = new List<string>();
        if (s.Cache != null)
            foreach (var want in p.Slots.Concat(p.Essence).Concat(pre).Concat(carry))
            {
                var alts = Alternatives(want).Where(data.LostByName.ContainsKey).Select(n => data.LostByName[n]).ToList();
                if (alts.Count == 0 || alts.Any(a => s.CacheCount(a.Row) > 0 || s.HolsterCount(a.Row) > 0))
                    continue;
                var la = alts[0];
                var frag = data.Fragments.FirstOrDefault(f => f.Name == la.Fragment);
                missing.Add(frag != null ? $"{la.Name}: Forgotten Fragment of {frag.Name} ({frag.Source})" : $"{la.Name}: source not on record");
            }

        return new Loadout(job, role, ctx, p.Stage, p.Slots, p.Essence, pre, carry, notes, hasRelic, missing.Distinct().ToList(), s.Cache != null);
    }

    /// <summary>"Lost Spellforge or Lost Steelsting" → both names; "Resistance Medikit (…)" → the name.</summary>
    public static IEnumerable<string> Alternatives(string entry)
    {
        var bare = entry.Split(" (", 2)[0];
        return bare.Split(" or ", StringSplitOptions.TrimEntries);
    }

    private sealed record PickSet(string Stage, string[] Slots, string[] Essence, string[] Extra, string[] Notes);

    private static PickSet P(string stage, string[] slots, string[] essence, string[]? extra = null, params string[] notes) =>
        new(stage, slots, essence, extra ?? Array.Empty<string>(), notes);

    private static PickSet WithNote(PickSet p, string note) => p with { Notes = p.Notes.Append(note).ToArray() };

    private static PickSet Picks(string job, Role role, LoadoutContext ctx, int rank, bool zadnor)
    {
        var physical = role is Role.Tank or Role.Melee or Role.PhysicalRanged;
        var blm = job == "BLM";
        switch (ctx)
        {
            case LoadoutContext.Duel:
                if (role is Role.Caster or Role.Healer)
                    return P("Caster duel burst",
                        new[] { "Lost Flare Star", "Lost Excellence" },
                        new[] { blm ? "Deep Essence of the Watcher or Essence of the Watcher" : "Deep Essence of the Ordained or Essence of the Ordained" },
                        new[] { "Lost Chainspell", "Lost Font of Magic", "Banner of Honored Sacrifice or Banner of Noble Ends", "Lost Dispel", "Light Curtain" },
                        "Two holster sets: one with buffs and items to use before the duel, one with the damage actions you use inside.",
                        "In the last ~25 s before entering: Lost Excellence, then Chainspell; in the last ~10 s swap to the banner and enter. Inside: tincture, banner, Font of Magic, Flare Star, then your burst.",
                        "Red Mage and Summoner are the usual duel cheese jobs; Black Mage can't use Ordained (Watcher instead).",
                        "Lost Dispel is required for both Lyon duels; Light Curtain (reflect) is required for Menenius.");
                return P("Physical duel",
                    new[] { "Lost Excellence", "Lost Assassination or Banner of Noble Ends" },
                    new[] { "Deep Essence of the Beast or Essence of the Beast", "Deep Essence of the Bloodsucker or Essence of the Bloodsucker" },
                    new[] { "Lost Manawall", "Lost Spellforge", "Lost Dispel", "Light Curtain", "Lost Impetus" },
                    "Beast essence with Lost Assassination keeps a damage buff and heals you.",
                    "Lost Dispel is required for both Lyon duels; Light Curtain (reflect) is required for Menenius.");

            case LoadoutContext.Savage:
                return WithNote(role switch
                {
                    Role.Tank => P("Delubrum Savage", new[] { "Lost Aethershield", "Lost Font of Power" }, new[] { "Pure Essence of the Indomitable" },
                        new[] { "Lost Incense", "Resistance Reraiser" }, "Glory of Bozja needs heavy mitigation: at least one tank uses Lost Aethershield."),
                    Role.Healer => P("Delubrum Savage", new[] { "Lost Arise", "Lost Spellforge or Lost Steelsting" }, new[] { "Pure Essence of the Divine" },
                        new[] { "Lost Spellforge", "Lost Steelsting", "Lost Reraise", "Lost Sacrifice" },
                        "Healers carry Spellforge and Steelsting for the Queen's Guard, which go immune to physical or magical damage.",
                        "Normal raises don't work in Savage: only Lost Arise, reraise actions and Lost Sacrifice."),
                    Role.Caster => P("Delubrum Savage", new[] { "Lost Font of Magic or Lost Chainspell", "Banner of Noble Ends" }, new[] { "Pure Essence of the Elder" },
                        new[] { "Lost Cure IV", "Lost Flare Star", "Resistance Ether Kit" }),
                    Role.PhysicalRanged => P("Delubrum Savage", new[] { "Lost Dervish", "Lost Font of Power" }, new[] { "Pure Essence of the Fiendhunter" },
                        new[] { "Banner of Noble Ends", "Lost Cure II" }),
                    _ => P("Delubrum Savage", new[] { "Lost Rend Armor or Lost Font of Power", "Banner of Honored Sacrifice" }, new[] { "Pure Essence of the Duelist" }),
                }, "Delubrum Savage runs through Party Finder via a data-center Discord, and each Discord posts its own required holster per job: use theirs.");

            case LoadoutContext.Delubrum:
                return role switch
                {
                    Role.Tank => P("Delubrum Reginae", new[] { "Lost Font of Power", "Banner of Noble Ends or Lost Impetus" },
                        new[] { "Pure Essence of the Indomitable", "Deep Essence of the Martialist or Essence of the Martialist" },
                        new[] { "Lost Perception", "Lost Aethershield", "Resistance Medikit" },
                        "Pure essences come from fragments the Quartermaster sells for 1 cluster: Fortitude for tanks.",
                        "Lost Impetus speeds up the party between bosses; Lost Perception reveals traps.",
                        "Avoid Irregular in Duty Finder runs: the extra damage taken gets tanks killed."),
                    Role.Healer => P("Delubrum Reginae", new[] { "Lost Seraph Strike or Lost Font of Magic", "Lost Chainspell" },
                        new[] { "Deep Essence of the Aetherweaver or Essence of the Aetherweaver", "Pure Essence of the Divine" },
                        new[] { "Lost Banish III", "Resistance Ether Kit", "Lost Full Cure" },
                        "Aetherweaver beats Divine for damage. Profane does more but makes your heals nearly useless: premade groups only.",
                        "Lost Banish III makes the Bozjan Phantom take 25% more damage (one per alliance is enough)."),
                    Role.Caster => P("Delubrum Reginae", new[] { "Lost Font of Magic or Lost Chainspell", "Banner of Noble Ends" },
                        new[] { "Pure Essence of the Elder", "Deep Essence of the Skirmisher or Essence of the Skirmisher" },
                        new[] { "Lost Cure IV", "Lost Flare Star", "Resistance Ether Kit" },
                        "Lost Cure IV with Pure Essence of the Elder gives your party a 1-minute damage buff (overwrites Lost Bravery).",
                        "Only one Lost Flare Star counts per enemy: one caster per alliance brings it, usually a Black Mage. Ask first.",
                        "Clarity fragments (1 cluster) give the Elder essence and Flare Star."),
                    Role.PhysicalRanged => P("Delubrum Reginae", new[] { "Lost Dervish", "Lost Font of Power" },
                        new[] { "Pure Essence of the Fiendhunter", "Deep Essence of the Skirmisher or Essence of the Skirmisher" },
                        new[] { "Banner of Noble Ends", "Lost Impetus" },
                        "Lost Dervish is a strong party buff: aim for one per party. Finesse fragments (1 cluster) give Dervish and Fiendhunter."),
                    _ => P("Delubrum Reginae", new[] { "Lost Rend Armor or Lost Font of Power", "Banner of Honored Sacrifice" },
                        new[] { "Pure Essence of the Duelist", "Deep Essence of the Skirmisher or Essence of the Skirmisher" },
                        new[] { "Lost Assassination" },
                        "Two melee per alliance should alternate Lost Rend Armor (10% damage taken, 30 s on a 60 s recast) for full uptime.",
                        "Pure Essence of the Duelist cuts Honored Sacrifice's HP drain to 1 per tick; without Duelist, prefer Font of Power.",
                        "Contention fragments (1 cluster) give Duelist and Rend Armor."),
                };

            case LoadoutContext.Castrum:
                return physical
                    ? P("Castrum Lacus Litore", new[] { "Lost Spellforge", "Lost Cure III or Lost Cure II" },
                        new[] { role == Role.Tank ? "Essence of the Martialist" : "Deep Essence of the Skirmisher or Essence of the Skirmisher" },
                        null, "Spellforge turns your damage magical, which works on the mechanical enemies inside.",
                        "Free all six prisoners: each one adds a chest with Castrum-only fragments (Font of Power, Deep Essences).")
                    : P("Castrum Lacus Litore", new[] { "Lost Cure III or Lost Cure II", blm ? "Lost Death" : "Lost Font of Magic or Lost Death" },
                        new[] { role == Role.Healer ? "Essence of the Aetherweaver" : "Essence of the Ordained or Essence of the Veteran" },
                        new[] { "Lost Steelsting" },
                        "Lost Steelsting (from a physical player) helps on the boss after the prisoner rooms; it's the only one it affects.",
                        "Free all six prisoners: each one adds a chest with Castrum-only fragments (Font of Power, Deep Essences).");

            case LoadoutContext.Dalriada:
                if (role == Role.Healer)
                    return P("The Dalriada", new[] { "Lost Spellforge", "Lost Font of Magic or Lost Chainspell" }, new[] { "Deep Essence of the Ordained or Essence of the Ordained" },
                        new[] { "Lost Steelsting", "Lost Full Cure" }, "Spellforge works on the 1st and 3rd bosses, Steelsting on the 2nd.");
                if (role == Role.Caster)
                    return blm
                        ? P("The Dalriada", new[] { "Lost Chainspell", "Lost Font of Magic" }, new[] { "Deep Essence of the Watcher or Deep Essence of the Skirmisher" },
                            new[] { "Resistance Ether Kit" }, "Black Mage pairs Watcher with Chainspell (90 s of instant casts) or Skirmisher with Font of Magic.")
                        : P("The Dalriada", new[] { "Lost Font of Magic", "Lost Chainspell" }, new[] { "Deep Essence of the Ordained or Essence of the Ordained" },
                            new[] { "Resistance Ether Kit" }, "Ordained doubles Chainspell's Magic Burst and removes its extra MP cost.");
                return P("The Dalriada", new[] { "Lost Font of Power", role == Role.Tank ? "Lost Blood Rage or Lost Incense" : "Lost Assassination or Banner of Noble Ends" },
                    new[] { "Deep Essence of the Bloodsucker or Deep Essence of the Beast" },
                    new[] { "Lost Excellence" }, "Physical jobs: Bloodsucker or Beast with Font of Power. Beast plus Lost Assassination keeps a damage buff up and heals you.");
        }

        // Field: what you have changes with rank (2026 ranking guide).
        if (zadnor)
            return role switch
            {
                Role.Caster when blm => P("Zadnor", new[] { "Lost Chainspell", "Lost Burst or Lost Rampage" }, new[] { "Deep Essence of the Watcher or Essence of the Watcher" },
                    new[] { "Lost Font of Magic", "Lodestone" }, "Black Mage can't use Ordained. Watcher stretches Chainspell to 90 s, so you're never stuck casting while mobs die."),
                Role.Caster or Role.Healer => P("Zadnor", new[] { "Lost Font of Magic or Lost Chainspell", "Lost Burst or Lost Rampage" },
                    new[] { "Deep Essence of the Ordained or Essence of the Ordained" }, new[] { "Banner of Noble Ends", "Lodestone", "Resistance Ether Kit" },
                    "Lost Burst / Lost Rampage make gold ratings on skirmishes easy for casters who can't finish casts on moving mobs."),
                _ => P("Zadnor", new[] { "Lost Font of Power", role == Role.Tank ? "Lost Incense or Lost Rampage" : "Lost Burst or Lost Rampage" },
                    new[] { "Deep Essence of the Bloodsucker or Deep Essence of the Beast", "Essence of the Breathtaker (moving between skirmishes)" },
                    new[] { "Lost Assassination", "Banner of Noble Ends", "Lodestone" },
                    role == Role.Tank ? "Gold ratings follow enmity: tanks (or anyone with Lost Incense) get them easily in busy zone 3 skirmishes."
                        : "Beast with Lost Assassination is a steady damage buff with self-healing."),
            };
        if (rank >= 8)
            return physical
                ? P($"Rank {rank} (Southern Front)", new[] { "Lost Spellforge", "Lost Cure II or Lost Cure" },
                    new[] { role == Role.Tank ? "Essence of the Martialist" : "Essence of the Skirmisher" }, new[] { "Lost Reflect" },
                    "4th Legion enemies are weak to magic: Spellforge turns your physical damage magical.",
                    "Carry Lost Reflect for The Hunt for Red Choctober (reflect the meteors every 7-8 s) and for sprite fragment farming.")
                : P($"Rank {rank} (Southern Front)", new[] { "Lost Death", role == Role.Healer ? "Lost Cure IV" : "Lost Cure II" },
                    new[] { "Essence of the Ordained" }, new[] { "Lost Reflect" },
                    "Ordained raises Lost Death's chance; Death doesn't work on bosses or Ashkin enemies but clears trash and star mobs fast.",
                    "Carry Lost Reflect for The Hunt for Red Choctober and for sprite fragment farming.");
        if (rank >= 5)
            return physical
                ? P($"Rank {rank} (Southern Front)", new[] { "Lost Spellforge", "Lost Cure" },
                    new[] { role == Role.Tank ? "Essence of the Martialist" : "Essence of the Skirmisher or Essence of the Platebearer" }, null,
                    "Ingenuity, Care and Awakening fragments drop in zone 2: attune to Olana's Stand.")
                : P($"Rank {rank} (Southern Front)", new[] { "Lost Cure", "Lost Cure III" },
                    new[] { role == Role.Healer ? "Essence of the Aetherweaver" : "Essence of the Skirmisher or Essence of the Veteran" }, null,
                    "Casters and healers keep their essence until rank 8 (Ordained).");
        return P($"Rank {rank} (Southern Front)", new[] { "Lost Cure", "Lost Protect" },
            new[] { role switch { Role.Tank => "Essence of the Martialist", Role.Healer => "Essence of the Aetherweaver", Role.Caster => "Essence of the Veteran", _ => "Essence of the Platebearer" } },
            null, "Below rank 5 you lose no mettle when you die, so take risks and learn the skirmishes.",
            "Only Caution, Preparation and Skill fragments are usable yet; they drop in zone 1.");
    }

    private static IEnumerable<string> JobNotes(string job, Role role, LoadoutContext ctx)
    {
        switch (job)
        {
            case "BLU":
                yield return "Blue Mage can't deploy to the Southern Front or Zadnor. Switch to another job.";
                yield break;
            case "PLD":
                yield return "Hallowed Ground covers the duels that ask for Lost Manawall or an invulnerability, including Dabog's arm ray.";
                yield return "Your relic is a pair: sword and shield upgrade together at every step.";
                break;
            case "GNB":
                yield return "Superbolide covers the duel invulnerability, including Dabog's arm ray.";
                break;
            case "WAR":
                yield return "Holmgang covers the duel invulnerability (bring a Potion Kit to heal after). Use Lost Slash inside Inner Release. Best self-sustain for pulling 4th Legion packs.";
                break;
            case "DRK":
                yield return "Living Dead covers the duel invulnerability, but you need healing during Walking Dead: bring a Potion Kit or Lost Cure II.";
                break;
            case "WHM":
                yield return "Thin Air removes Lost Seraph Strike's 5,000 MP cost; with Chainspell and Presence of Mind, White Mage out-damages most of a raid.";
                yield return "Holy and Assize make White Mage good at sprite and mob fragment farming.";
                break;
            case "SCH" or "AST" or "SGE":
                yield return "Seraph Strike and Chainspell work for you too, but bring Resistance Ether Kits for the MP.";
                break;
            case "RDM":
                yield return "Verraise with Dualcast makes you the best raiser in CEs (counts toward No Need for Triage).";
                yield return "Red Mage is the usual duel cheese job: Ordained, Chainspell, Font of Magic and Lost Flare Star.";
                break;
            case "SMN":
                yield return "You have your own raise; pick up downed players for No Need for Triage.";
                yield return "Summoner is the other easy duel cheese job (same kit as Red Mage).";
                break;
            case "BLM":
                yield return "Black Mage can't use Ordained: use Watcher with Chainspell, or Skirmisher with Font of Magic.";
                yield return "Lost Flare Star drains MP hard; Black Mage is usually the one who brings it to Delubrum.";
                break;
            case "MCH":
                yield return "Lost Slash after Reassemble hits very hard; Lost Focus on your opener works too.";
                break;
            case "DRG":
                yield return "Line Lost Slash up with Life Surge.";
                break;
            case "NIN":
                yield return "Trick Attack is a debuff the whole 24/48-player raid benefits from; Lost Assassination can instantly defeat normal enemies from behind.";
                break;
            case "SAM":
                yield return "Snapshot Higanbana with Font of Power and a banner for a very strong 60-second DoT.";
                break;
            case "BRD" or "DNC":
                yield return "Lost Dervish is your group role in raids; keep it up for your party.";
                break;
        }

        if (role == Role.Healer)
            yield return "Raising other players counts toward No Need for Triage I-III (10/100/500 raises, title at 500).";
        if (ctx == LoadoutContext.Field)
            yield return "Pop Font of Power with a banner together, and only when nothing big is about to hit you. Noble Ends blocks healing on you; Honored Sacrifice drains your HP.";
    }

    /// <summary>Relic note for the job: no Shadowbringers relic for jobs added later.</summary>
    public static string RelicNote(BozjaData data, string job) =>
        data.RelicJobs.Contains(job)
            ? ""
            : job == "BLU" ? "" : $"{job} has no Shadowbringers relic weapon. Bozja on this job is for mettle, Lost Actions, collectibles and achievements.";
}
