using System;
using System.Collections.Generic;

namespace BozjaMammet;

/// <summary>
/// Progress, relic status and loadouts for the current snapshot. The windows draw every frame but a snapshot only
/// changes on a read, so each result is worked out once per snapshot.
/// </summary>
public sealed class Derived(BozjaData data, Func<Snapshot> current)
{
    private Snapshot? builtFor;
    private List<CategoryProgress>? progress;
    private readonly Dictionary<string, RelicStatus> relics = new();
    private readonly Dictionary<(string Job, Role Role, LoadoutContext Context), Loadout> loadouts = new();

    public List<CategoryProgress> Progress
    {
        get
        {
            var s = Refresh();
            return progress ??= Advisor.Progress(data, s);
        }
    }

    public RelicStatus Relic(string job)
    {
        var s = Refresh();
        return relics.TryGetValue(job, out var r) ? r : relics[job] = Advisor.RelicFor(data, s, job);
    }

    public Loadout Loadout(LoadoutContext context, string job, Role role)
    {
        var s = Refresh();
        var key = (job, role, context);
        return loadouts.TryGetValue(key, out var l) ? l : loadouts[key] = Loadouts.For(data, s, context, job, role);
    }

    private Snapshot Refresh()
    {
        var s = current();
        if (ReferenceEquals(s, builtFor))
            return s;
        builtFor = s;
        progress = null;
        relics.Clear();
        loadouts.Clear();
        return s;
    }
}
