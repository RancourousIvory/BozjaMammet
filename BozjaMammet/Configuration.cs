using System;
using System.Collections.Generic;
using Dalamud.Configuration;

namespace BozjaMammet;

/// <summary>What Bozja Mammet remembers about one character between sessions (things only readable in certain places).</summary>
[Serializable]
public class CharacterMemory
{
    public string Name { get; set; } = "";
    public int? Rank { get; set; }
    public long? Mettle { get; set; }
    public long? MettleNeeded { get; set; }
    public DateTime? RankSeenUtc { get; set; }

    /// <summary>Lost Finds Cache counts by MYCTemporaryItem row, from the last time the cache window had data.</summary>
    public Dictionary<uint, int>? Cache { get; set; }
    public DateTime? CacheSeenUtc { get; set; }

    /// <summary>Completed Bozja achievements, from the last time the achievement list was loaded.</summary>
    public HashSet<uint>? Achievements { get; set; }
    public DateTime? AchievementsSeenUtc { get; set; }
}

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    // Widget (small borderless window, like the other Mammets).
    public bool ShowWidget = true;
    public bool WidgetLocked = false;
    public float WidgetOpacity { get; set; } = 0.6f;
    public bool HideInCombat = false;
    public bool HideInCutscene = true;

    /// <summary>Only show the widget in Gangos, the Southern Front, Zadnor and Delubrum Reginae.</summary>
    public bool WidgetOnlyInBozja = true;

    /// <summary>How many recommendations the widget lists.</summary>
    public int WidgetAdviceCount { get; set; } = 4;

    /// <summary>Show the loadout card in the widget when you change jobs.</summary>
    public bool LoadoutOnJobChange = true;

    /// <summary>Seconds the loadout card stays up after a job change (0 = until closed).</summary>
    public int LoadoutCardSeconds { get; set; } = 45;

    public bool ShowServerInfoBar = true;

    /// <summary>Collection tab: hide what's already done.</summary>
    public bool HideCollected = false;

    public Dictionary<ulong, CharacterMemory> Characters { get; set; } = new();

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
