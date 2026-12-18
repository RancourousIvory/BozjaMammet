using System;
using System.Collections.Generic;
using System.Linq;
using Lumina.Excel;
using Lumina.Excel.Sheets;
#if !BOZJA_HARNESS
using Dalamud.Plugin.Services;
#endif

namespace BozjaMammet;

public interface ISheets
{
    ExcelSheet<T> Sheet<T>() where T : struct, IExcelRow<T>;
}

#if !BOZJA_HARNESS
public sealed class DalamudSheets(IDataManager data) : ISheets
{
    // The tables match rows by their English text, whatever language the client runs in.
    public ExcelSheet<T> Sheet<T>() where T : struct, IExcelRow<T> => data.GetExcelSheet<T>(Dalamud.Game.ClientLanguage.English);
}
#endif

/// <summary>A one-time Save the Queen quest in the order the story hands them out.</summary>
public sealed record StoryQuest(uint Id, string Name, string Chapter, int RankGate, string Hint);

/// <summary>Something to collect: an unlockable item (mount key, emote, minion, card...) or an achievement.</summary>
public sealed record Collectible(
    string Category, string Name, uint ItemId, uint AchievementId, string Source,
    uint CostItem = 0, int Cost = 0, uint RequiresQuest = 0, bool Verified = true);

/// <summary>One relic weapon at one stage, for one job.</summary>
public sealed record RelicItem(int Stage, string Job, uint ItemId, string Name, bool Shield);

/// <summary>A Lost Action row (MYCTemporaryItem) and the fragment that grants it.</summary>
public sealed record LostAction(uint Row, uint ActionId, string Name, int Category, int Weight, int Max, string Fragment);

/// <summary>A Forgotten Fragment and where to get it.</summary>
public sealed record Fragment(string Name, uint ItemId, string[] Grants, string Source, int ClusterCost);

/// <summary>A critical engagement (DynamicEvent row) in Bozja or Zadnor.</summary>
public sealed record CeInfo(uint Id, string Name, bool IsDuel, bool IsRaid, int MaxPlayers, uint UnlockQuest, bool Zadnor);

/// <summary>
/// Static Save the Queen tables. Quests, items, Lost Actions, CEs and shop prices come from the game data;
/// sources and advice text come from the Bozja guide (AkhMorning, Console Games Wiki, Icy Veins) and say so.
/// </summary>
public sealed class BozjaData
{
    // Territories (TerritoryType rows).
    public const uint Gangos = 915;
    public const uint SouthernFront = 920;
    public const uint Zadnor = 975;
    public const uint Delubrum = 936;
    public const uint DelubrumSavage = 937;

    // Quests used as gates.
    public const uint ShadowbringersMsq = 69190;      // "Shadowbringers" (5.0 finale)
    public const uint ReturnToIvaliceEnd = 68725;     // "The City of Lost Angels"
    public const uint Msq53End = 69218;               // "Vows of Virtue, Deeds of Cruelty"
    public const uint Msq55Part1 = 69552;             // "Futures Rewritten", needed for Zadnor
    public const uint FireInTheForge = 69380;
    public const uint ASoberProposal = 69505;
    public const uint TheLadyOfBlades = 69487;
    public const uint FitForAQueen = 69562;
    public const uint InTheQueensImage = 69573;
    public const uint ASeasideStory = 69563;
    public const uint TheResistanceRemembers = 69575;
    public const uint ANewPlayingField = 69620;
    public const uint MarchOfTheBloodyQueen = 69624;
    public const uint ADoneDeal = 69636;
    public const uint ARuinedOpportunity = 69631;

    // Achievements.
    public const uint AchNeverForgotten = 2883;
    public const uint AchSunsOfBozja = 2882;

    public const int MaxRankSouthernFront = 15;
    public const int MaxRank = 25;

    /// <summary>Mettle needed to go from rank N to N+1 (index N), AkhMorning's tables.</summary>
    public static readonly int[] MettleForNext =
    {
        0, 300, 800, 1_100, 1_600, 5_600, 8_600, 14_000, 19_300, 26_700, 28_000, 51_400, 94_600, 164_000, 287_200,
        420_800, 806_000, 860_000, 1_645_000, 1_728_000, 2_500_000, 2_808_000, 4_131_000, 4_914_000, 5_354_000,
    };

    /// <summary>Total mettle from rank 1 to reach rank N+1 (index N).</summary>
    public static readonly long[] MettleCap = BuildCaps();

    private static long[] BuildCaps()
    {
        var caps = new long[MettleForNext.Length];
        long sum = 0;
        for (var i = 1; i < caps.Length; i++)
            caps[i] = sum += MettleForNext[i];
        return caps;
    }

    /// <summary>
    /// The ranks whose "mettle for next rank" or cumulative cap equals what the game says is needed.
    /// 1,100 fits two ranks: 300 + 800 to leave rank 2, or 1,100 to leave rank 3.
    /// </summary>
    public static List<int> RanksFromNeeded(uint needed)
    {
        var ranks = new List<int>();
        if (needed != 0)
            for (var r = 1; r < MettleForNext.Length; r++)
                if (MettleForNext[r] == needed || MettleCap[r] == needed)
                    ranks.Add(r);
        return ranks;
    }

    /// <summary>
    /// Resistance rank from the mettle needed, the director's level and the rank last remembered. One table match wins;
    /// with two, the level picks between them, then the remembered rank. Without a match it's the level.
    /// </summary>
    public static int? ResolveRank(uint needed, uint level, int? remembered)
    {
        int? fromLevel = level is >= 1 and <= MaxRank ? (int)level : null;
        var ranks = RanksFromNeeded(needed);
        return ranks.Count switch
        {
            0 => fromLevel,
            1 => ranks[0],
            _ when fromLevel is { } l && ranks.Contains(l) => l,
            _ when remembered is { } m && ranks.Contains(m) => m,
            _ => ranks[^1],
        };
    }

    public List<StoryQuest> Story { get; } = new();
    public Dictionary<uint, string> QuestNames { get; } = new();
    public List<Collectible> Collectibles { get; } = new();
    public List<RelicItem> Relics { get; } = new();
    public Dictionary<uint, RelicItem> RelicById { get; } = new();
    public List<string> RelicJobs { get; } = new();

    /// <summary>Weapons (no shields) by job, so a job's relic status doesn't scan every relic item.</summary>
    public ILookup<string, RelicItem> RelicWeaponsByJob { get; }

    /// <summary>Collectibles by category.</summary>
    public ILookup<string, Collectible> CollectiblesByCategory { get; }

    /// <summary>Combat jobs for the Loadout tab's list, by role then name.</summary>
    public List<(string Abbr, Role Role)> LoadoutJobs { get; }

    /// <summary>Every item id whose count matters, to skip inventory changes that don't concern Bozja.</summary>
    public HashSet<uint> TrackedItems { get; }

    /// <summary>(job, stage) → the achievement for owning that stage (stages 0, 2, 4, 5 have one).</summary>
    public Dictionary<(string Job, int Stage), uint> RelicAchievements { get; } = new();
    public List<LostAction> LostActions { get; } = new();
    public Dictionary<uint, LostAction> LostByAction { get; } = new();
    public Dictionary<string, LostAction> LostByName { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<Fragment> Fragments { get; } = new();
    public List<CeInfo> Ces { get; } = new();
    public Dictionary<uint, CeInfo> CeById { get; } = new();

    /// <summary>Item ids by exact name (only the names this plugin asks for).</summary>
    public Dictionary<string, uint> ItemIds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<uint, string> ItemNames { get; } = new();

    /// <summary>ClassJob row → abbreviation / role, for every combat job.</summary>
    public Dictionary<uint, string> JobAbbr { get; } = new();
    public Dictionary<uint, Role> JobRole { get; } = new();

    /// <summary>ClassJob row → index into PlayerState.ClassJobLevels.</summary>
    public Dictionary<uint, int> JobExpIndex { get; } = new();

    public uint Cluster => Id("Bozjan Cluster");

    public static readonly string[] StageNames =
        { "Resistance", "Augmented Resistance", "Recollection", "Law's Order", "Augmented Law's Order", "Blade's" };

    public BozjaData(ISheets sheets)
    {
        var items = sheets.Sheet<Item>();
        var wanted = new HashSet<string>(WantedItemNames(), StringComparer.OrdinalIgnoreCase);
        foreach (var it in items)
        {
            var n = it.Name.ExtractText();
            if (n.Length == 0)
                continue;
            if (wanted.Contains(n) || n.StartsWith("Forgotten Fragment of ", StringComparison.Ordinal) || n.StartsWith("Field Notes on ", StringComparison.Ordinal))
            {
                ItemIds.TryAdd(n, it.RowId);
                ItemNames[it.RowId] = n;
            }
        }

        LoadJobs(sheets);
        LoadQuests(sheets);
        LoadRelics(items);
        LoadLostActions(sheets);
        LoadCes(sheets);
        LoadCollectibles(sheets, items);

        RelicWeaponsByJob = Relics.Where(r => !r.Shield).ToLookup(r => r.Job);
        CollectiblesByCategory = Collectibles.ToLookup(c => c.Category);
        LoadoutJobs = JobAbbr.GroupBy(kv => kv.Value).Select(g => (Abbr: g.Key, Role: JobRole[g.First().Key]))
            .Where(j => j.Role != Role.Other).OrderBy(j => j.Role).ThenBy(j => j.Abbr).ToList();
        TrackedItems = ItemIds.Values.Concat(Relics.Select(r => r.ItemId)).ToHashSet();
    }

    public uint Id(string itemName) => ItemIds.GetValueOrDefault(itemName);
    public string ItemName(uint id) => ItemNames.GetValueOrDefault(id, $"item {id}");
    public string QuestName(uint id) => QuestNames.GetValueOrDefault(id, $"quest {id}");

    private void LoadJobs(ISheets sheets)
    {
        foreach (var c in sheets.Sheet<ClassJob>())
        {
            if (c.RowId == 0 || c.JobIndex == 0 || c.Role == 0)
                continue; // base classes (GLA, CNJ…) keep their job's advice through ClassJobParent below
            JobAbbr[c.RowId] = c.Abbreviation.ExtractText();
            JobRole[c.RowId] = RoleOf(c);
            JobExpIndex[c.RowId] = c.ExpArrayIndex;
        }
        // Base classes (Gladiator, Conjurer...) take their job's advice.
        foreach (var c in sheets.Sheet<ClassJob>())
            if (c.RowId != 0 && c.JobIndex == 0 && c.Role != 0 && !JobAbbr.ContainsKey(c.RowId))
            {
                var job = sheets.Sheet<ClassJob>().FirstOrDefault(j => j.JobIndex != 0 && j.ClassJobParent.RowId == c.RowId);
                JobAbbr[c.RowId] = job.RowId != 0 ? job.Abbreviation.ExtractText() : c.Abbreviation.ExtractText();
                JobRole[c.RowId] = RoleOf(c);
                JobExpIndex[c.RowId] = c.ExpArrayIndex;
            }
    }

    private static Role RoleOf(ClassJob c) => c.Role switch
    {
        1 => Role.Tank,
        2 => Role.Melee,
        3 => c.ClassJobCategory.RowId == 31 ? Role.Caster : Role.PhysicalRanged,
        4 => Role.Healer,
        _ => Role.Other,
    };

    private void LoadQuests(ISheets sheets)
    {
        var quests = sheets.Sheet<Quest>();
        foreach (var q in quests)
            if (q.JournalGenre.RowId != 0 && q.JournalGenre.Value.Name.ExtractText() == "Resistance Weapons" || IsGate(q.RowId))
                QuestNames[q.RowId] = Clean(q.Name.ExtractText());

        void Add(uint id, string chapter, int rank = 0, string hint = "")
        {
            if (QuestNames.ContainsKey(id))
                Story.Add(new StoryQuest(id, QuestNames[id], chapter, rank, hint));
        }

        const string Start = "Getting in", Bsf = "Southern Front", Relic = "Relic", Dr = "Delubrum Reginae", Zad = "Zadnor";
        Add(69370, Start, hint: "Needs the Shadowbringers 5.0 MSQ and the Return to Ivalice raid quests (The City of Lost Angels).");
        Add(69371, Start);
        Add(69372, Start);
        Add(FireInTheForge, Start, hint: "Gives your first Resistance weapon free.");
        Add(69477, Bsf, hint: "From Marsak in Gangos. Opens the Bozjan Southern Front.");
        Add(69478, Bsf);
        Add(69479, Bsf);
        Add(69480, Bsf, hint: "Lost Actions unlock around here; turn fragments in at the Appraiser.");
        Add(69481, Bsf);
        Add(69482, Bsf);
        Add(69483, Bsf);
        Add(69484, Bsf);
        Add(69485, Bsf, hint: "Gives a Fragment of Resolve (Banners).");
        Add(69486, Bsf);
        Add(TheLadyOfBlades, Bsf, 10, "Castrum Lacus Litore. Story ends at Resistance rank 10.");
        Add(ASoberProposal, Relic, hint: "Opens the Augmented Resistance and Recollection steps.");
        Add(69561, Dr);
        Add(FitForAQueen, Dr, hint: "Delubrum Reginae (Normal).");
        Add(69565, Dr);
        Add(ASeasideStory, "Savage (optional)", 15, "Unlocks Delubrum Reginae (Savage). Needs rank 15 and 700,000 mettle; groups form through data-center Discords.");
        Add(InTheQueensImage, Relic, hint: "Opens the Law's Order step.");
        Add(TheResistanceRemembers, Relic, hint: "One-time: 18 Haunting + 18 Vexatious Memories of the Dying.");
        Add(ANewPlayingField, Zad, 15, "Needs Patch 5.5 MSQ (Futures Rewritten). Opens Zadnor.");
        Add(69621, Zad, 16);
        Add(69628, Zad, 18, "Opens Zadnor zone 2.");
        Add(69622, Zad, 20);
        Add(69629, Zad, 22, "Opens Zadnor zone 3.");
        Add(69623, Zad, 23);
        Add(MarchOfTheBloodyQueen, Zad, 25, "Opens The Dalriada.");
        Add(69632, Relic, hint: "Final relic step. Needs A New Playing Field + A New Path of Resistance.");
        Add(69633, Relic, hint: "30 Compact Axles + 30 Compact Springs (Zadnor southern plateau).");
        Add(69634, Relic, hint: "30 Battles for the Realm + 30 Beyond the Rift (Zadnor western plateau).");
        Add(69635, Relic, hint: "30 Bleak + 30 Lurid Memories of the Dying (Zadnor northern plateau).");
        Add(ADoneDeal, Relic, hint: "Unlocks the Blade's step.");
    }

    /// <summary>Drops icon glyphs (private-use characters) and control characters the game puts in some names.</summary>
    public static string Clean(string s) =>
        new string(s.Where(ch => char.GetUnicodeCategory(ch) is not (System.Globalization.UnicodeCategory.PrivateUse
            or System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format)).ToArray()).Trim();

    private static bool IsGate(uint id) =>
        id is ShadowbringersMsq or ReturnToIvaliceEnd or Msq53End or Msq55Part1 or 69478 or ASeasideStory;

    private void LoadRelics(ExcelSheet<Item> items)
    {
        // Weapon/shield items: the ShB relic line by name pattern and item level; replicas are item level 1.
        var weapons = items.Where(i => i.EquipSlotCategory.RowId is 1 or 2 or 13 && i.LevelItem.RowId >= 485).ToList();
        string JobOf(Item i) => i.ClassJobCategory.Value.Name.ExtractText();
        var recollectionBases = weapons
            .Where(i => i.LevelItem.RowId == 500 && i.Name.ExtractText().EndsWith(" Recollection", StringComparison.Ordinal))
            .Select(i => i.Name.ExtractText()[..^" Recollection".Length]).ToHashSet();

        foreach (var i in weapons)
        {
            var n = i.Name.ExtractText();
            var il = i.LevelItem.RowId;
            int stage = -1;
            if (il == 485 && recollectionBases.Contains(n)) stage = 0;
            else if (il == 500 && n.StartsWith("Augmented ", StringComparison.Ordinal) && recollectionBases.Contains(n["Augmented ".Length..])) stage = 1;
            else if (il == 500 && n.EndsWith(" Recollection", StringComparison.Ordinal)) stage = 2;
            else if (il == 510 && n.StartsWith("Law's Order ", StringComparison.Ordinal)) stage = 3;
            else if (il == 515 && n.StartsWith("Augmented Law's Order ", StringComparison.Ordinal)) stage = 4;
            else if (il == 535 && n.StartsWith("Blade's ", StringComparison.Ordinal)) stage = 5;
            if (stage < 0)
                continue;
            var r = new RelicItem(stage, JobOf(i), i.RowId, n, i.ItemUICategory.RowId == 11);
            Relics.Add(r);
            RelicById[i.RowId] = r;
        }
        RelicJobs.AddRange(Relics.Where(r => r.Stage == 5 && !r.Shield).Select(r => r.Job).Distinct());
    }

    /// <summary>Fragment → actions and source, from the Console Games Wiki and AkhMorning (cluster prices from the shop data).</summary>
    private static readonly (string Fragment, string Source)[] FragmentSources =
    {
        ("Skill", "Quest Lost No Longer; Southern Front mobs (Nepenthes, Orobon, Mudpuppy, Korrigan, Matamata)"),
        ("Awakening", "Quest On the Offensive; Southern Front mobs (Doblyn, Sabotender, Tormentor, Worm, Antlion, Taipan…)"),
        ("Compassion", "Quest Signature Acquired; many Southern Front mobs (Elbst, Screamer, Ochu, Goobbue, Wadjet…)"),
        ("Care", "Quest On the Offensive; Lightning Sprite, Bozjan Dullahan, Wight"),
        ("Caution", "Quartermaster (1 cluster for 5); Ink Claw, Tideborn Angel, Fern Flower"),
        ("Support", "Quest Pressing Forward; Lightning and Wind Sprites"),
        ("Violence", "Quest Pressing Forward; Bird of Barathrum, Clingy Clare, Patty, Gravekeeper, Rider"),
        ("Preparation", "Quest Lost No Longer; Wind Sprite, Bozjan Wraith, Geshunpest"),
        ("Ingenuity", "Quartermaster (1 cluster for 4); Psoglav, Smok, Viy"),
        ("Resolve", "Quest Signature Acquired; CEs Metal Fox Chaos, Trampled under Hoof, Where Strode the Behemoth"),
        ("Mastery", "Castrum Lacus Litore prisoner chests"),
        ("Sagacity", "Castrum Lacus Litore prisoner chests"),
        ("Superstition", "Castrum Lacus Litore prisoner chests"),
        ("Transcendence", "Castrum Lacus Litore prisoner chests"),
        ("Becoming", "Castrum Lacus Litore prisoner chests"),
        ("Caprice", "Castrum Lacus Litore prisoner chests"),
        ("Clarity", "Delubrum Reginae, or 1 cluster"),
        ("Contention", "Delubrum Reginae (Trinity Seeker), or 1 cluster"),
        ("Deception", "Delubrum Reginae (Savage) only"),
        ("Divinity", "Delubrum Reginae (Queen's Guard), or 1 cluster"),
        ("Finesse", "Delubrum Reginae, or 1 cluster"),
        ("Fortitude", "Delubrum Reginae, or 1 cluster"),
        ("Loss", "Delubrum Reginae only"),
        ("Observation", "Delubrum Reginae, or 1 cluster"),
        ("Hope", "Quartermaster (5 clusters); quest Where Eagles Roost"),
        ("Artistry", "Quest Where Eagles Roost; Zadnor mobs (Aglaophotis, Earth Eater, Lord Ochu); The Dalriada"),
        ("Heroism", "The Dalriada"),
        ("Cunning", "The Dalriada"),
        ("Revelation", "The Dalriada"),
        ("Rage", "Quest Resolve Unshaken; Zadnor mobs"),
        ("Ferocity", "Quest Resolve Unshaken; Zadnor mobs"),
        ("Desperation", "Quest In Their Shadow; Zadnor mobs"),
        ("Tenacity", "Quest In Their Shadow; Zadnor FATE-style events"),
        ("Inspiration", "Quest In Their Shadow"),
        ("Moonlight", "Quest Where Eagles Roost; Zadnor Crawler"),
        ("History", "Quest Resolve Unshaken; Zadnor events and mobs"),
    };

    /// <summary>Lost Action name → fragment (Console Games Wiki). Lost Reraise's fragment wasn't on the pages read.</summary>
    private static readonly Dictionary<string, string> ActionFragment = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Essence of the Aetherweaver"] = "Skill", ["Essence of the Martialist"] = "Skill", ["Essence of the Platebearer"] = "Skill",
        ["Essence of the Savior"] = "Skill", ["Essence of the Veteran"] = "Skill",
        ["Essence of the Breathtaker"] = "Awakening", ["Essence of the Guardian"] = "Awakening", ["Essence of the Irregular"] = "Awakening",
        ["Essence of the Ordained"] = "Awakening", ["Essence of the Profane"] = "Awakening", ["Essence of the Skirmisher"] = "Awakening",
        ["Essence of the Watcher"] = "Awakening",
        ["Lost Arise"] = "Compassion", ["Lost Cure II"] = "Compassion", ["Lost Cure IV"] = "Compassion", ["Resistance Medikit"] = "Compassion",
        ["Resistance Ether Kit"] = "Care", ["Resistance Potion Kit"] = "Care", ["Resistance Reraiser"] = "Care",
        ["Lost Cure"] = "Caution", ["Lost Cure III"] = "Caution", ["Lost Incense"] = "Caution", ["Lost Manawall"] = "Caution",
        ["Lost Protect"] = "Caution", ["Lost Shell"] = "Caution", ["Lost Stealth"] = "Caution",
        ["Lost Bravery"] = "Support", ["Lost Reflect"] = "Support", ["Lost Stoneskin"] = "Support",
        ["Lost Death"] = "Violence", ["Lost Focus"] = "Violence", ["Lost Slash"] = "Violence",
        ["Resistance Phoenix"] = "Preparation", ["Resistance Potion"] = "Preparation",
        ["Lost Banish III"] = "Ingenuity", ["Lost Dispel"] = "Ingenuity", ["Lost Paralyze III"] = "Ingenuity",
        ["Lost Spellforge"] = "Ingenuity", ["Lost Steelsting"] = "Ingenuity", ["Lost Swift"] = "Ingenuity",
        ["Banner of Firm Resolve"] = "Resolve", ["Banner of Honed Acuity"] = "Resolve", ["Banner of Honored Sacrifice"] = "Resolve",
        ["Banner of Noble Ends"] = "Resolve", ["Banner of Solemn Clarity"] = "Resolve", ["Banner of Tireless Conviction"] = "Resolve",
        ["Lost Font of Magic"] = "Sagacity", ["Lost Font of Power"] = "Sagacity", ["Lost Font of Skill"] = "Sagacity",
        ["Essence of the Beast"] = "Superstition", ["Essence of the Bloodsucker"] = "Superstition", ["Essence of the Templar"] = "Superstition",
        ["Deep Essence of the Beast"] = "Transcendence", ["Deep Essence of the Bloodsucker"] = "Transcendence", ["Deep Essence of the Templar"] = "Transcendence",
        ["Dynamis Dice"] = "Caprice", ["Lost Fair Trade"] = "Caprice", ["Mimic"] = "Caprice",
        ["Pure Essence of the Elder"] = "Clarity", ["Lost Flare Star"] = "Clarity",
        ["Pure Essence of the Duelist"] = "Contention", ["Lost Rend Armor"] = "Contention",
        ["Pure Essence of the Gambler"] = "Deception",
        ["Pure Essence of the Divine"] = "Divinity", ["Lost Seraph Strike"] = "Divinity",
        ["Pure Essence of the Fiendhunter"] = "Finesse", ["Lost Dervish"] = "Finesse",
        ["Pure Essence of the Indomitable"] = "Fortitude", ["Lost Aethershield"] = "Fortitude",
        ["Lost Sacrifice"] = "Loss", ["Lost Perception"] = "Observation",
        ["Lost Chainspell"] = "Artistry", ["Lost Assassination"] = "Artistry",
        ["Lost Excellence"] = "Heroism", ["Lost Blood Rage"] = "Cunning", ["Lost Full Cure"] = "Revelation",
        ["Resistance Elixir"] = "Heroism",
        ["Lost Burst"] = "Rage", ["Lost Rampage"] = "Ferocity", ["Lost Stoneskin II"] = "Rage",
        ["Lost Protect II"] = "Desperation", ["Lost Shell II"] = "Desperation",
        ["Lost Reraise"] = "Hope",
        ["Lost Bubble"] = "Tenacity", ["Lost Impetus"] = "Inspiration", ["Light Curtain"] = "Moonlight", ["Lodestone"] = "History",
    };

    private void LoadLostActions(ISheets sheets)
    {
        foreach (var m in sheets.Sheet<MYCTemporaryItem>())
        {
            if (m.Action.RowId == 0)
                continue;
            var name = m.Action.Value.Name.ExtractText().Trim();
            if (name.StartsWith("Deep Essence of the ", StringComparison.Ordinal) && !ActionFragment.ContainsKey(name))
                ActionFragment[name] = name.Contains("Breathtaker") || name.Contains("Guardian") || name.Contains("Irregular") || name.Contains("Ordained")
                    || name.Contains("Profane") || name.Contains("Skirmisher") || name.Contains("Watcher") ? "Becoming" : "Mastery";
            var frag = ActionFragment.GetValueOrDefault(name, "");
            var la = new LostAction(m.RowId, m.Action.RowId, name, (int)m.Category.RowId, m.Weight, m.Max, frag);
            LostActions.Add(la);
            LostByAction[la.ActionId] = la;
            LostByName[name] = la;
        }

        foreach (var (frag, source) in FragmentSources)
        {
            var name = "Forgotten Fragment of " + frag;
            var grants = LostActions.Where(a => a.Fragment == frag).Select(a => a.Name).ToArray();
            var cost = frag switch { "Caution" or "Ingenuity" or "Clarity" or "Contention" or "Divinity" or "Finesse" or "Fortitude" or "Observation" => 1, "Hope" => 5, _ => 0 };
            Fragments.Add(new Fragment(frag, Id(name), grants, source, cost));
        }
    }

    private void LoadCes(ISheets sheets)
    {
        foreach (var d in sheets.Sheet<DynamicEvent>())
        {
            // Rows 1-32 are Bozja and Zadnor; later rows are Occult Crescent (no unlock quest, 72 players).
            if (d.RowId == 0 || d.RowId > 32)
                continue;
            var name = d.Name.ExtractText();
            var ce = new CeInfo(d.RowId, name, d.SingleBattle.RowId != 0, d.EventType.RowId == 4, d.MaxParticipants, d.Quest.RowId,
                d.Quest.RowId >= ANewPlayingField);
            Ces.Add(ce);
            CeById[ce.Id] = ce;
        }
    }

    private static IEnumerable<string> WantedItemNames() => new[]
    {
        "Bozjan Cluster",
        "Tortured Memory of the Dying", "Sorrowful Memory of the Dying", "Harrowing Memory of the Dying", "Bitter Memory of the Dying",
        "Loathsome Memory of the Dying", "Haunting Memory of the Dying", "Vexatious Memory of the Dying", "Timeworn Artifact",
        "Raw Emotion", "Compact Axle", "Compact Spring", "Battles for the Realm", "Beyond the Rift",
        "Bleak Memory of the Dying", "Lurid Memory of the Dying", "Thavnairian Scalepowder", "Zadnor Lockbox",
        "Southern Front Lockbox", "Bozjan Southern Front Riding Map", "Zadnor Riding Map",
        "Construct 14 Identification Key", "Gabriel α Identification Key", "Gabriel Mark III Identification Key", "Cerberus Horn",
        "Bozjan Barding", "Queen's Guard Barding", "Al-iklil Identification Key", "Lodestone", "Magitek Helldiver F1", "Wind-up Gunnhildr",
        "Ballroom Etiquette - Pointed Misgivings", "Ballroom Etiquette - Dark Entreaty", "Ballroom Etiquette - Good Will Seeking",
        "Modern Aesthetics - Wind Caller", "Modern Aesthetics - Early to Rise", "Modern Aesthetics - Both Ways",
        "Blood on the Wind Orchestrion Roll", "Discord: Imperial (Zodiac Age Version) Orchestrion Roll", "Pleasant Dot Parasol",
        "Trinity Seeker Card", "Trinity Avowed Card", "Diablo Armament Card", "Bozjan Earring",
    };

    private void LoadCollectibles(ISheets sheets, ExcelSheet<Item> items)
    {
        void Item(string cat, string name, string source, int cost = 0, uint quest = 0, bool verified = true, uint costItem = 0)
        {
            var id = Id(name);
            if (id != 0)
                Collectibles.Add(new Collectible(cat, name, id, 0, source, cost > 0 ? (costItem != 0 ? costItem : Cluster) : 0, cost, quest, verified));
        }

        // Quartermaster (cluster) shop: prices from SpecialShop 1770087.
        Item("Mounts", "Construct 14 Identification Key", "Resistance Quartermaster", 180);
        Item("Mounts", "Gabriel Mark III Identification Key", "Rare drop from The Queen, Delubrum Reginae");
        Item("Mounts", "Cerberus Horn", "Achievement Savage Queen of Swords I (clear Delubrum Reginae Savage)");
        Item("Mounts", "Gabriel α Identification Key", "Castrum Lacus Litore (rare)", verified: false);
        Item("Mounts", "Al-iklil Identification Key", "Achievement A Complete History: finish all three field record sections (all 50 field notes)");
        Item("Minions", "Wind-up Gunnhildr", "Resistance Quartermaster", 100, TheLadyOfBlades);
        Item("Minions", "Magitek Helldiver F1", "Castrum Lacus Litore (possible drop)");
        Item("Emotes", "Ballroom Etiquette - Pointed Misgivings", "Resistance Quartermaster", 50);
        Item("Emotes", "Ballroom Etiquette - Dark Entreaty", "Resistance Quartermaster", 50);
        Item("Emotes", "Ballroom Etiquette - Good Will Seeking", "Bozja lockboxes", verified: false);
        Item("Hairstyles", "Modern Aesthetics - Wind Caller", "Resistance Quartermaster", 150);
        Item("Hairstyles", "Modern Aesthetics - Early to Rise", "Rare drop in Delubrum Reginae, or Blade's Gear Exchange (5 gold + 30 platinum coins)");
        Item("Hairstyles", "Modern Aesthetics - Both Ways", "Zadnor lockboxes", verified: false);
        Item("Orchestrion", "Blood on the Wind Orchestrion Roll", "Resistance Quartermaster", 25);
        Item("Orchestrion", "Discord: Imperial (Zodiac Age Version) Orchestrion Roll", "Resistance Quartermaster", 25);
        Item("Cards", "Trinity Seeker Card", "Resistance Quartermaster", 3, FitForAQueen);
        Item("Cards", "Trinity Avowed Card", "Resistance Quartermaster", 3, FitForAQueen);
        Item("Cards", "Diablo Armament Card", "Resistance Quartermaster", 7, MarchOfTheBloodyQueen);
        Item("Bardings", "Bozjan Barding", "Save the Queen content (source not confirmed)", verified: false);
        Item("Bardings", "Queen's Guard Barding", "Save the Queen content (source not confirmed)", verified: false);
        Item("Other", "Pleasant Dot Parasol", "Resistance Quartermaster", 25);
        Item("Other", "Bozjan Southern Front Riding Map", "Resistance Quartermaster", 25);
        Item("Other", "Zadnor Riding Map", "Resistance Quartermaster", 25, ANewPlayingField);

        // Field records: every "Field Notes on …" that unlocks something.
        foreach (var (name, id) in ItemIds.Where(kv => kv.Key.StartsWith("Field Notes on ", StringComparison.Ordinal)).OrderBy(kv => kv.Value))
            if (items.GetRow(id).ItemAction.RowId != 0)
                Collectibles.Add(new Collectible("Field Records", name, id, 0, "Skirmishes, CEs, duels, quests, Castrum, Delubrum and Dalriada (some mostly from duels). Duplicates trade for lockboxes at the Resistance Historian; all 50 unlock the Al-iklil mount."));

        // Relic achievements ("Pièce de Résistance", "Quick to Judge", "Fit for a Queen") by the weapon name they mention.
        var ach = sheets.Sheet<Achievement>();
        foreach (var a in ach)
        {
            var n = a.Name.ExtractText();
            var (stage, nameStage) = n switch
            {
                _ when n.StartsWith("Pièce de Résistance: ", StringComparison.Ordinal) && n.Contains("Recollection") => (2, 0),
                _ when n.StartsWith("Pièce de Résistance: ", StringComparison.Ordinal) => (0, 0),
                _ when n.StartsWith("Quick to Judge: ", StringComparison.Ordinal) => (4, 3),
                _ when n.StartsWith("Fit for a Queen: ", StringComparison.Ordinal) => (5, 5),
                _ => (-1, -1),
            };
            if (stage < 0)
                continue;
            var rest = n[(n.IndexOf(": ", StringComparison.Ordinal) + 2)..];
            foreach (var r in Relics.Where(r => r.Stage == nameStage && !r.Shield))
                if (rest.StartsWith(r.Name, StringComparison.OrdinalIgnoreCase))
                    RelicAchievements[(r.Job, stage)] = a.RowId;
        }

        // Achievements (with their titles).
        foreach (var a in ach)
        {
            var id = a.RowId;
            var bozja = id is >= 2671 and <= 2693 or >= 2761 and <= 2767 or >= 2874 and <= 2886 || id == 2620 || id == 2891;
            if (!bozja)
                continue;
            var title = a.Title.RowId != 0 ? $"Title: {a.Title.Value.Masculine.ExtractText()}. " : "";
            var reward = a.Item.RowId != 0 ? $"Reward: {a.Item.Value.Name.ExtractText()}. " : "";
            Collectibles.Add(new Collectible("Achievements", a.Name.ExtractText(), 0, id, title + reward + a.Description.ExtractText()));
        }
    }

    public static IEnumerable<string> CollectibleCategories => new[]
    {
        "Mounts", "Minions", "Emotes", "Hairstyles", "Orchestrion", "Cards", "Bardings", "Other", "Field Records", "Achievements",
    };

    /// <summary>Material needs per relic step (per weapon), from the Console Games Wiki.</summary>
    public IEnumerable<(string Item, int Need, string Where)> StepNeeds(int nextStage) => nextStage switch
    {
        0 => new[] { ("Thavnairian Scalepowder", 4, "250 Allagan Tomestones of Poetics each (Rhalgr's Reach / Sundry Splendors). Your first one is free.") },
        1 => new[]
        {
            ("Tortured Memory of the Dying", 20, "Gold Heavensward FATEs in Sea of Clouds / Coerthas Western Highlands; Southern Front zone 1"),
            ("Sorrowful Memory of the Dying", 20, "Gold FATEs in Dravanian Forelands / Churning Mists; Southern Front zone 2"),
            ("Harrowing Memory of the Dying", 20, "Gold FATEs in Dravanian Hinterlands / Azys Lla; Southern Front zone 3"),
        },
        2 => new[] { ("Bitter Memory of the Dying", 6, "Level 60 Heavensward dungeons, synced; daily Leveling roulette; CEs") },
        3 => new[] { ("Loathsome Memory of the Dying", 15, "Castrum Lacus Litore (5 per clear); Southern Front CEs") },
        4 => new[] { ("Timeworn Artifact", 15, "Delubrum Reginae (3 per clear); Palace of the Dead") },
        5 => new[] { ("Raw Emotion", 15, "The Dalriada (3 per clear); Delubrum Reginae Normal (2); level 70 dungeons (1)") },
        _ => Array.Empty<(string, int, string)>(),
    };

    /// <summary>The repeatable quest that upgrades a weapon to this stage.</summary>
    public static string StepQuest(int stage) => stage switch
    {
        0 => "Resistance Is (Not) Futile",
        1 => "For Want of a Memory",
        2 => "The Will to Resist",
        3 => "Change of Arms",
        4 => "A New Path of Resistance",
        5 => "Irresistible",
        _ => "",
    };

    /// <summary>The one-time quest that must be done before a stage can be made at all.</summary>
    public static uint StepUnlockQuest(int stage) => stage switch
    {
        0 => FireInTheForge,
        1 or 2 => ASoberProposal,
        3 => InTheQueensImage,
        4 => TheResistanceRemembers,
        5 => ADoneDeal,
        _ => 0,
    };
}

public enum Role { Tank, Healer, Melee, PhysicalRanged, Caster, Other }
