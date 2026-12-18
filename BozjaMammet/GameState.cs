using System;
using System.Collections.Generic;
using System.Linq;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel.Sheets;

namespace BozjaMammet;

/// <summary>
/// Read-only view of the character's Save the Queen state, refreshed about once a second.
/// Rank, mettle, holster and CEs only exist inside the field; the Lost Finds Cache only after its window was opened;
/// achievements only after the achievement list was loaded. Each is remembered per character in the config.
/// Nothing is sent to the server.
/// </summary>
public sealed unsafe class GameState
{
    private readonly BozjaData data;
    private readonly Configuration config;

    public bool Valid { get; private set; }
    public ulong ContentId { get; private set; }
    public uint Territory { get; private set; }
    public Zone Zone { get; private set; }
    public uint ClassJobId { get; private set; }
    public int Level { get; private set; }

    // Raw field reads, for the Checks tab.
    public bool FieldRead { get; private set; }
    public uint RawCurrentLevel { get; private set; }
    public uint RawMettle { get; private set; }
    public uint RawNeeded { get; private set; }
    public byte[] RawHolster { get; } = new byte[100];
    public int CacheEntriesRead { get; private set; }
    public List<ActiveCe> Ces { get; } = new();

    private readonly HashSet<uint> questsDone = new();
    private readonly Dictionary<uint, int> itemCounts = new();
    private readonly Dictionary<uint, bool> unlocked = new();
    private Dictionary<uint, int>? holster;
    private readonly List<string> level80 = new();
    private bool achievementListWasLoaded;
    private bool cacheWindowSeen;
    private CharacterMemory memory = new();

    /// <summary>The snapshot the advisor and windows use (rebuilt after every read).</summary>
    public Snapshot Snapshot { get; private set; } = new();

    /// <summary>What's remembered about this character. Only added to the config once there's Bozja data worth keeping.</summary>
    public CharacterMemory Memory => memory;

    public GameState(BozjaData data, Configuration config)
    {
        this.data = data;
        this.config = config;
    }

    /// <summary>True when the achievement list just became readable (it loads when the Achievements window opens).</summary>
    public bool AchievementListJustLoaded => Plugin.UnlockState.IsAchievementListLoaded && !achievementListWasLoaded;

    /// <summary>The Lost Finds Cache window opened, so its data belongs to the character that's logged in now.</summary>
    public void CacheWindowSeen() => cacheWindowSeen = true;

    /// <summary>Forgets the character on logout, so the next one never sees (or inherits) their data.</summary>
    public void Clear()
    {
        Valid = false;
        ContentId = 0;
        Territory = 0;
        Zone = Zone.Elsewhere;
        ClassJobId = 0;
        Level = 0;
        FieldRead = false;
        RawMettle = RawNeeded = RawCurrentLevel = 0;
        Array.Clear(RawHolster);
        CacheEntriesRead = 0;
        Ces.Clear();
        questsDone.Clear();
        itemCounts.Clear();
        unlocked.Clear();
        level80.Clear();
        holster = null;
        achievementListWasLoaded = false;
        cacheWindowSeen = false;
        memory = new CharacterMemory();
        Snapshot = new Snapshot();
    }

    /// <summary>
    /// Reads the parts asked for, then rebuilds the snapshot. Returns false when not logged in.
    /// Basics (character, zone, job, level) are read every time; they're a handful of fields.
    /// </summary>
    public bool Read(ReadParts parts, DateTime nowUtc)
    {
        var ps = PlayerState.Instance();
        if (ps == null || ps->ContentId == 0)
        {
            Valid = false;
            return false;
        }
        if (ps->ContentId != ContentId)
        {
            ContentId = ps->ContentId;
            memory = config.Characters.GetValueOrDefault(ContentId) ?? new CharacterMemory();
            parts = ReadParts.All; // another character: nothing read so far is theirs
        }
        var mem = Memory;
        if (mem.Name == "" && Plugin.PlayerState.IsLoaded)
            mem.Name = Plugin.PlayerState.CharacterName;

        Territory = Plugin.ClientState.TerritoryType;
        Zone = Territory switch
        {
            BozjaData.Gangos => Zone.Gangos,
            BozjaData.SouthernFront => Zone.SouthernFront,
            BozjaData.Zadnor => Zone.Zadnor,
            BozjaData.Delubrum => Zone.Delubrum,
            BozjaData.DelubrumSavage => Zone.DelubrumSavage,
            _ => Zone.Elsewhere,
        };
        ClassJobId = Plugin.PlayerState.ClassJob.RowId;
        Level = Plugin.PlayerState.Level;

        var save = false;
        if (parts.HasFlag(ReadParts.Progress))
            ReadProgress(ps);
        if (parts.HasFlag(ReadParts.Unlocks))
            ReadUnlocks();
        if (parts.HasFlag(ReadParts.Field))
            save |= ReadField(mem, nowUtc);
        // Elsewhere the agent may still hold an earlier character's cache, so it needs the window to have opened first.
        if (parts.HasFlag(ReadParts.Cache) && (cacheWindowSeen || Zone != Zone.Elsewhere))
            save |= ReadCache(mem, nowUtc);
        var readAchievements = parts.HasFlag(ReadParts.Achievements) || AchievementListJustLoaded;
        // Updated before the read, so a read that throws isn't retried every frame.
        achievementListWasLoaded = Plugin.UnlockState.IsAchievementListLoaded;
        if (readAchievements)
            save |= ReadAchievements(mem, nowUtc);
        if (save)
        {
            config.Characters[ContentId] = mem;
            config.Save();
        }

        Snapshot = new Snapshot
        {
            Zone = Zone,
            ClassJobId = ClassJobId,
            Job = data.JobAbbr.GetValueOrDefault(ClassJobId, ""),
            Role = data.JobRole.GetValueOrDefault(ClassJobId, Role.Other),
            Level = Level,
            Level80Jobs = level80.ToArray(),
            QuestDone = questsDone.Contains,
            ItemCount = id => itemCounts.GetValueOrDefault(id),
            ItemUnlocked = id => unlocked.GetValueOrDefault(id),
            AchievementDone = id => mem.Achievements == null ? null : mem.Achievements.Contains(id),
            Rank = mem.Rank,
            Mettle = mem.Mettle,
            MettleNeeded = mem.MettleNeeded,
            RankSeenUtc = mem.RankSeenUtc,
            Cache = mem.Cache,
            Holster = FieldRead && Zone is Zone.SouthernFront or Zone.Zadnor ? holster : null,
            Ces = Zone is Zone.SouthernFront or Zone.Zadnor ? Ces.ToArray() : Array.Empty<ActiveCe>(),
        };
        Valid = true;
        return true;
    }

    /// <summary>What the field read saw, to tell whether the advice needs rebuilding.</summary>
    public string FieldSignature =>
        $"{RawMettle}/{RawNeeded}/{string.Join(",", Ces.Select(c => $"{c.Id}:{c.State}:{c.SecondsLeft}:{c.Participants}"))}/{string.Join(",", holster?.Select(kv => $"{kv.Key}:{kv.Value}") ?? Enumerable.Empty<string>())}";

    private void ReadUnlocks()
    {
        var items = Plugin.DataManager.GetExcelSheet<Item>();
        unlocked.Clear();
        foreach (var c in data.Collectibles.Where(c => c.ItemId != 0))
            if (items.TryGetRow(c.ItemId, out var row))
                unlocked[c.ItemId] = Plugin.UnlockState.IsItemUnlocked(row);
    }

    /// <summary>Quests, item counts and job levels: read when the inventory, a quest, the zone or the job changes.</summary>
    private void ReadProgress(PlayerState* ps)
    {
        questsDone.Clear();
        foreach (var id in data.QuestNames.Keys)
            if (QuestManager.IsQuestComplete((ushort)(id & 0xFFFF)))
                questsDone.Add(id);

        var inv = InventoryManager.Instance();
        itemCounts.Clear();
        if (inv != null)
        {
            foreach (var id in data.TrackedItems)
            {
                var n = inv->GetInventoryItemCount(id, false, true, true, 0); // none of these can be high quality
                if (n > 0)
                    itemCounts[id] = n;
            }
        }

        level80.Clear();
        var levels = ps->ClassJobLevels;
        foreach (var (job, idx) in data.JobExpIndex)
            if (idx >= 0 && idx < levels.Length && levels[idx] >= 80)
            {
                var abbr = data.JobAbbr[job];
                if (!level80.Contains(abbr))
                    level80.Add(abbr);
            }
    }

    private bool ReadField(CharacterMemory mem, DateTime nowUtc)
    {
        FieldRead = false;
        Ces.Clear();
        holster = null;
        RawMettle = RawNeeded = RawCurrentLevel = 0;
        if (Zone is not (Zone.SouthernFront or Zone.Zadnor))
            return false;
        var pc = PublicContentBozja.GetInstance();
        if (pc == null || !pc->StateInitialized)
            return false;
        var st = PublicContentBozja.GetState();
        if (st == null)
            return false;

        if (st->NeededExperience == 0 && st->CurrentExperience == 0 && pc->GetCurrentLevel() == 0)
            return false; // not filled in yet: keep what's remembered

        FieldRead = true;
        RawMettle = st->CurrentExperience;
        RawNeeded = st->NeededExperience;
        RawCurrentLevel = pc->GetCurrentLevel();
        var hs = st->HolsterActions;
        holster = new Dictionary<uint, int>();
        for (var i = 0; i < hs.Length && i < RawHolster.Length; i++)
        {
            RawHolster[i] = hs[i];
            if (hs[i] > 0)
                holster[(uint)i] = hs[i];
        }

        foreach (ref var e in pc->DynamicEventContainer.Events)
        {
            if (e.DynamicEventId == 0 || e.State == DynamicEventState.Inactive)
                continue;
            var state = e.State switch
            {
                DynamicEventState.Register => CeState.Register,
                DynamicEventState.Warmup => CeState.Warmup,
                DynamicEventState.Battle => CeState.Battle,
                _ => CeState.Inactive,
            };
            var name = data.CeById.TryGetValue(e.DynamicEventId, out var ce) ? ce.Name : e.Name.ToString();
            Ces.Add(new ActiveCe(e.DynamicEventId, name, state, (int)e.SecondsLeft, e.Participants, e.MaxParticipants));
        }

        var rank = BozjaData.ResolveRank(RawNeeded, RawCurrentLevel, mem.Rank);
        // Save on rank changes only; mettle ticks constantly in the field and is saved when you leave the zone.
        var save = (rank != null && rank != mem.Rank) || mem.MettleNeeded != RawNeeded;
        if (rank != null)
            mem.Rank = rank;
        mem.Mettle = RawMettle;
        mem.MettleNeeded = RawNeeded;
        mem.RankSeenUtc = nowUtc;
        return save;
    }

    private bool ReadCache(CharacterMemory mem, DateTime nowUtc)
    {
        CacheEntriesRead = 0;
        var agent = AgentMycItemBox.Instance();
        if (agent == null || agent->ItemBoxData == null)
            return false;
        var counts = new Dictionary<uint, int>();
        foreach (ref var cat in agent->ItemBoxData->ItemCaches)
        {
            var n = Math.Clamp(cat.ItemCount, 0, cat.Items.Length);
            for (var i = 0; i < n; i++)
            {
                var it = cat.Items[i];
                if (it.ActionId <= 0)
                    continue;
                CacheEntriesRead++;
                if (data.LostByAction.TryGetValue((uint)it.ActionId, out var la))
                    counts[la.Row] = counts.GetValueOrDefault(la.Row) + Math.Max(0, it.Count);
            }
        }
        if (CacheEntriesRead == 0)
            return false; // window never opened this session: keep what we remembered
        var changed = mem.Cache == null || mem.Cache.Count != counts.Count || counts.Any(kv => mem.Cache.GetValueOrDefault(kv.Key) != kv.Value);
        if (changed)
        {
            mem.Cache = counts;
            mem.CacheSeenUtc = nowUtc;
        }
        return changed;
    }

    private bool ReadAchievements(CharacterMemory mem, DateTime nowUtc)
    {
        if (!Plugin.UnlockState.IsAchievementListLoaded)
            return false;
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Achievement>();
        var ids = data.Collectibles.Where(c => c.AchievementId != 0).Select(c => c.AchievementId).Concat(data.RelicAchievements.Values);
        var done = new HashSet<uint>();
        foreach (var id in ids)
            if (sheet.TryGetRow(id, out var row) && Plugin.UnlockState.IsAchievementComplete(row))
                done.Add(id);
        if (mem.Achievements != null && mem.Achievements.SetEquals(done))
            return false;
        mem.Achievements = done;
        mem.AchievementsSeenUtc = nowUtc;
        return done.Count > 0 || config.Characters.ContainsKey(ContentId);
    }
}

/// <summary>Which parts of the game state a read should refresh.</summary>
[Flags]
public enum ReadParts
{
    None = 0,
    Progress = 1,      // quests, item counts, job levels
    Unlocks = 2,       // mounts, minions, emotes… (IUnlockState)
    Field = 4,         // rank, mettle, holster, CEs (Southern Front / Zadnor only)
    Cache = 8,         // Lost Finds Cache
    Achievements = 16, // when the achievement list is loaded
    All = Progress | Unlocks | Field | Cache | Achievements,
}
