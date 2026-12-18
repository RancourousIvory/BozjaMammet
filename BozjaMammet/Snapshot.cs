using System;
using System.Collections.Generic;

namespace BozjaMammet;

public enum Zone { Elsewhere, Gangos, SouthernFront, Zadnor, Delubrum, DelubrumSavage }

/// <summary>A critical engagement as the game currently shows it.</summary>
public sealed record ActiveCe(uint Id, string Name, CeState State, int SecondsLeft, int Participants, int MaxParticipants);

public enum CeState { Inactive, Register, Warmup, Battle }

/// <summary>
/// Everything the advisor needs, read from the game (or made up by the harness). Null means "not known":
/// rank and mettle are only readable inside Bozja/Zadnor, achievements only after the achievement list is loaded,
/// and the Lost Finds Cache only after it has been opened once.
/// </summary>
public sealed class Snapshot
{
    public Zone Zone { get; init; }
    public uint ClassJobId { get; init; }
    public string Job { get; init; } = "";
    public Role Role { get; init; } = Role.Other;
    public int Level { get; init; }

    /// <summary>Jobs at level 80 or higher (abbreviations), for relic advice.</summary>
    public IReadOnlyCollection<string> Level80Jobs { get; init; } = Array.Empty<string>();

    public Func<uint, bool> QuestDone { get; init; } = _ => false;
    public Func<uint, int> ItemCount { get; init; } = _ => 0;
    public Func<uint, bool> ItemUnlocked { get; init; } = _ => false;
    public Func<uint, bool?> AchievementDone { get; init; } = _ => null;

    public int? Rank { get; init; }
    public long? Mettle { get; init; }
    public long? MettleNeeded { get; init; }

    /// <summary>When rank/mettle were last read in the field (null if never).</summary>
    public DateTime? RankSeenUtc { get; init; }

    /// <summary>Lost Finds Cache counts by MYCTemporaryItem row (null until the cache has been opened).</summary>
    public IReadOnlyDictionary<uint, int>? Cache { get; init; }

    /// <summary>Holster counts by MYCTemporaryItem row (only inside the field).</summary>
    public IReadOnlyDictionary<uint, int>? Holster { get; init; }

    public IReadOnlyList<ActiveCe> Ces { get; init; } = Array.Empty<ActiveCe>();

    public bool InField => Zone is Zone.SouthernFront or Zone.Zadnor;

    public int CacheCount(uint row) => Cache?.GetValueOrDefault(row) ?? 0;
    public int HolsterCount(uint row) => Holster?.GetValueOrDefault(row) ?? 0;
}
