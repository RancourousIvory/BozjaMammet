using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using RancourousIvory.Theme;

namespace BozjaMammet;

/// <summary>/bozja window: what to do next, the story roadmap, relics, Lost Actions, loadouts, the collection checklist and settings.</summary>
public sealed class MainWindow : ThemedWindow
{
    private readonly Plugin plugin;
    private bool openSettings;
    private bool missingOnly;
    private string loadoutJob = "";
    private Role loadoutRole = Role.Other;
    private bool followJob = true;
    private LoadoutContext? loadoutContext;
    private static readonly LoadoutContext[] Contexts = Enum.GetValues<LoadoutContext>();

    public MainWindow(Plugin plugin) : base("Bozja Mammet###BozjaMammetMain")
    {
        this.plugin = plugin;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(480, 320), MaximumSize = new Vector2(1600, 1400) };
        Size = new Vector2(680, 600);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    /// <summary>Opening the window refreshes everything, so it never shows stale numbers.</summary>
    public override void OnOpen() => plugin.Request(ReadParts.All);

    public void OpenSettings()
    {
        IsOpen = true;
        openSettings = true;
    }

    /// <summary>The Loadout tab follows your job unless you picked another one there.</summary>
    public void FollowJob() => followJob = true;

    public override void Draw()
    {
        if (!plugin.State.Valid)
        {
            ImGui.TextColored(Widget.Grey, "Log in to a character to see your Save the Queen progress.");
        }
        if (!ImGui.BeginTabBar("tabs"))
            return;
        if (plugin.State.Valid)
        {
            Tab("Next", DrawNext);
            Tab("Roadmap", DrawRoadmap);
            Tab("Relic", DrawRelic);
            Tab("Loadout", DrawLoadout);
            Tab("Lost Actions", DrawLostActions);
            Tab("Collection", DrawCollection);
            Tab("CEs & duels", DrawCes);
        }
        var flags = openSettings ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
        openSettings = false;
        if (ImGui.BeginTabItem("Settings", flags))
        {
            DrawSettings();
            ImGui.EndTabItem();
        }
        if (plugin.State.Valid)
            Tab("Checks", DrawChecks);
        ImGui.EndTabBar();
    }

    private static void Tab(string name, Action draw)
    {
        if (!ImGui.BeginTabItem(name))
            return;
        if (ImGui.BeginChild($"##{name}", Vector2.Zero))
            draw();
        ImGui.EndChild();
        ImGui.EndTabItem();
    }

    private Snapshot S => plugin.State.Snapshot;

    private void DrawNext()
    {
        DrawOverall(plugin.Derived.Progress);
        ImGui.Separator();
        if (plugin.Advice.Count == 0)
        {
            ImGui.TextColored(Widget.Green, "Nothing left to recommend. Everything Bozja Mammet tracks is done.");
            return;
        }
        foreach (var a in plugin.Advice)
        {
            ImGui.TextColored(Widget.ColorOf(a), a.Title);
            ImGui.SameLine();
            ImGui.TextColored(Widget.Grey, $"[{a.Kind}]");
            if (a.Detail != "")
            {
                ImGui.Indent();
                ImGui.PushStyleColor(ImGuiCol.Text, Widget.Grey);
                ImGui.TextWrapped(a.Detail);
                ImGui.PopStyleColor();
                ImGui.Unindent();
            }
            ImGui.Spacing();
        }
    }

    private static void DrawOverall(System.Collections.Generic.List<CategoryProgress> p)
    {
        var known = p.Where(c => c.Known && c.Counted).ToList();
        var done = known.Sum(c => c.Done);
        var total = known.Sum(c => c.Total);
        ImGui.TextUnformatted("Everything in Save the Queen");
        ImGui.ProgressBar(total == 0 ? 0 : (float)done / total, new Vector2(-1, 0), $"{done}/{total}");
        if (p.Any(c => !c.Known && c.Counted))
            Ui.Wrapped(Widget.Grey, $"Not counted yet: {string.Join(", ", p.Where(c => !c.Known && c.Counted).Select(c => c.Name))}");
    }

    private void DrawRoadmap()
    {
        var s = S;
        string? chapter = null;
        foreach (var q in plugin.Data.Story)
        {
            if (q.Chapter != chapter)
            {
                chapter = q.Chapter;
                ImGui.Spacing();
                ImGui.TextColored(Widget.Gold, chapter);
            }
            var done = s.QuestDone(q.Id);
            ImGui.TextColored(done ? Widget.Green : Widget.Grey, done ? "done" : "  -  ");
            ImGui.SameLine(50);
            ImGui.TextUnformatted(q.Name + (q.RankGate > 0 ? $"  (rank {q.RankGate})" : ""));
            Ui.Tooltip(q.Hint);
        }
        ImGui.Spacing();
        ImGui.TextColored(Widget.Gold, "Repeatable");
        ImGui.TextWrapped("\"A Ruined Opportunity\" (weekly, after March of the Bloody Queen) and the relic upgrade quests in the Relic tab.");
    }

    private void DrawRelic()
    {
        var data = plugin.Data;
        var s = S;
        ImGui.TextWrapped("Relic materials drop on any job; the weapon doesn't need to be equipped. Stages read from items in your inventory, armoury and gear, plus relic achievements (for weapons in the glamour dresser). A weapon on a retainer, in your saddlebag or in the armoire isn't seen, so its job can show an earlier stage than you have.");
        if (ImGui.BeginTable("relic", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("Job", ImGuiTableColumnFlags.WidthFixed, 50);
            ImGui.TableSetupColumn("Stage");
            ImGui.TableSetupColumn("Current");
            ImGui.TableSetupColumn("Next");
            ImGui.TableHeadersRow();
            foreach (var job in data.RelicJobs)
            {
                var r = plugin.Derived.Relic(job);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                var mine = job == s.Job;
                ImGui.TextColored(mine ? Widget.Gold : s.Level80Jobs.Contains(job) ? MammetTheme.Text : Widget.Grey, job);
                ImGui.TableNextColumn();
                ImGui.ProgressBar((r.Stage + 1) / 6f, new Vector2(-1, 0), $"{r.Stage + 1}/6");
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(r.CurrentName ?? "-");
                ImGui.TableNextColumn();
                ImGui.TextColored(r.Stage >= 5 ? Widget.Green : Widget.Grey, r.Stage >= 5 ? "finished" : $"{BozjaData.StageNames[r.Stage + 1]}");
            }
            ImGui.EndTable();
        }

        ImGui.Spacing();
        ImGui.TextColored(Widget.Gold, "Materials on hand");
        for (var stage = 0; stage < 6; stage++)
        {
            var needs = data.StepNeeds(stage).ToList();
            ImGui.TextUnformatted($"{BozjaData.StageNames[stage]} — \"{BozjaData.StepQuest(stage)}\"");
            foreach (var n in needs)
            {
                var have = s.ItemCount(data.Id(n.Item));
                ImGui.BulletText($"{n.Item}: {have}/{n.Need} per weapon ({have / Math.Max(1, n.Need)} weapon{(have / Math.Max(1, n.Need) == 1 ? "" : "s")} worth)");
                Ui.Tooltip(n.Where);
            }
        }
        Ui.Bullet($"Final step one-time items: Compact Axle {Have("Compact Axle")}/30, Compact Spring {Have("Compact Spring")}/30, Battles for the Realm {Have("Battles for the Realm")}/30, Beyond the Rift {Have("Beyond the Rift")}/30, Bleak {Have("Bleak Memory of the Dying")}/30, Lurid {Have("Lurid Memory of the Dying")}/30");
        ImGui.BulletText($"The Resistance Remembers: Haunting {Have("Haunting Memory of the Dying")}/18, Vexatious {Have("Vexatious Memory of the Dying")}/18");
    }

    private int Have(string item) => S.ItemCount(plugin.Data.Id(item));

    private void DrawLoadout()
    {
        var data = plugin.Data;
        var s = S;
        if (followJob || loadoutJob == "")
        {
            loadoutJob = s.Job;
            loadoutRole = s.Role;
        }
        ImGui.SetNextItemWidth(120);
        if (ImGui.BeginCombo("Job", loadoutJob))
        {
            foreach (var j in data.LoadoutJobs)
                if (ImGui.Selectable($"{j.Abbr}  ({j.Role})", j.Abbr == loadoutJob))
                {
                    loadoutJob = j.Abbr;
                    loadoutRole = j.Role;
                    followJob = j.Abbr == s.Job;
                }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        if (ImGui.Checkbox("Follow my job", ref followJob) && followJob)
        {
            loadoutJob = s.Job;
            loadoutRole = s.Role;
        }

        var ctx = loadoutContext ?? Loadouts.ContextFor(s.Zone);
        ImGui.SetNextItemWidth(300);
        if (ImGui.BeginCombo("Content", loadoutContext == null ? $"Where I am: {Loadouts.ContextName(ctx)}" : Loadouts.ContextName(ctx)))
        {
            if (ImGui.Selectable("Where I am", loadoutContext == null))
                loadoutContext = null;
            foreach (var c in Contexts)
                if (ImGui.Selectable(Loadouts.ContextName(c), loadoutContext == c))
                    loadoutContext = c;
            ImGui.EndCombo();
        }
        ImGui.Separator();

        if (loadoutJob == "")
        {
            ImGui.TextColored(Widget.Grey, "Switch to a combat job, or pick one above.");
            return;
        }
        var lo = plugin.Derived.Loadout(ctx, loadoutJob, loadoutRole);
        LoadoutView.DrawFull(lo, data, s);
    }

    private void DrawLostActions()
    {
        var data = plugin.Data;
        var s = S;
        var mem = plugin.State.Memory;
        if (s.Cache == null)
            ImGui.TextColored(Widget.Amber, "Open the Lost Finds Cache once (in Bozja or Zadnor) so Bozja Mammet can read it.");
        else
        {
            var have = data.LostActions.Count(a => s.CacheCount(a.Row) > 0);
            ImGui.TextUnformatted($"In your cache: {have}/{data.LostActions.Count}  (read {(mem.CacheSeenUtc is { } t ? Fmt.Ago(t) : "?")})");
        }
        ImGui.SameLine();
        ImGui.Checkbox("Missing only", ref missingOnly);

        if (ImGui.BeginTable("lost", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.ScrollY, new Vector2(0, 300)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Lost Action");
            ImGui.TableSetupColumn("Fragment");
            ImGui.TableSetupColumn("Cache", ImGuiTableColumnFlags.WidthFixed, 45);
            ImGui.TableSetupColumn("Holster", ImGuiTableColumnFlags.WidthFixed, 50);
            ImGui.TableSetupColumn("Weight", ImGuiTableColumnFlags.WidthFixed, 50);
            ImGui.TableHeadersRow();
            foreach (var a in data.LostActions)
            {
                var n = s.CacheCount(a.Row);
                if (missingOnly && (s.Cache == null || n > 0))
                    continue;
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextColored(s.Cache == null ? MammetTheme.Text : n > 0 ? Widget.Green : Widget.Amber, a.Name);
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(a.Fragment == "" ? "?" : a.Fragment);
                if (ImGui.IsItemHovered())
                    Ui.Tooltip(data.Fragments.FirstOrDefault(f => f.Name == a.Fragment)?.Source ?? "Source not on record.");
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(s.Cache == null ? "?" : n.ToString());
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(s.Holster == null ? "" : s.HolsterCount(a.Row).ToString());
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(a.Weight.ToString());
            }
            ImGui.EndTable();
        }

        ImGui.Spacing();
        ImGui.TextColored(Widget.Gold, "Fragments");
        foreach (var f in data.Fragments)
        {
            var have = s.ItemCount(f.ItemId);
            Ui.Bullet($"{f.Name}{(f.ClusterCost > 0 ? $" ({f.ClusterCost} cl)" : "")}{(have > 0 ? $" — {have} unappraised" : "")}: {f.Source}");
            if (f.Grants.Length > 0 && ImGui.IsItemHovered())
                Ui.Tooltip(string.Join("\n", f.Grants));
        }
    }

    private void DrawCollection()
    {
        var data = plugin.Data;
        var s = S;
        var progress = plugin.Derived.Progress;
        DrawOverall(progress);
        if (ImGui.Checkbox("Hide collected", ref plugin.Config.HideCollected))
            plugin.Config.Save();
        ImGui.SameLine();
        ImGui.TextColored(Widget.Grey, $"Clusters: {s.ItemCount(data.Cluster)}");
        ImGui.Separator();

        foreach (var p in progress)
        {
            var label = $"{p.Name}: {(p.Known ? $"{p.Done}/{p.Total}" : "not read yet")}###{p.Name}";
            var items = data.CollectiblesByCategory[p.Name];
            if (!items.Any())
            {
                ImGui.TextUnformatted(label.Split("###")[0]);
                continue;
            }
            if (!ImGui.CollapsingHeader(label))
                continue;
            foreach (var c in items)
            {
                var done = Advisor.IsDone(s, c);
                if (done && plugin.Config.HideCollected)
                    continue;
                ImGui.TextColored(done ? Widget.Green : Widget.Grey, done ? "done" : "  -  ");
                ImGui.SameLine(50);
                var cost = c.Cost > 0 ? $"  [{c.Cost} {(c.CostItem == data.Cluster ? "clusters" : data.ItemName(c.CostItem))}]" : "";
                ImGui.TextUnformatted(c.Name + cost + (c.Verified ? "" : "  (source unconfirmed)"));
                Ui.Tooltip(c.Source);
            }
        }
    }

    private void DrawCes()
    {
        var data = plugin.Data;
        var s = S;
        if (!s.InField)
            ImGui.TextColored(Widget.Grey, "Active CEs show here while you're in the Southern Front or Zadnor.");
        foreach (var ce in s.Ces)
            ImGui.TextColored(ce.State == CeState.Register ? Widget.Green : Widget.Grey,
                $"{ce.Name}: {ce.State} ({Fmt.Seconds(ce.SecondsLeft)}), {ce.Participants}/{ce.MaxParticipants}");
        ImGui.Spacing();
        ImGui.TextColored(Widget.Gold, "Duels");
        foreach (var (duel, needs) in Advisor.DuelNeeds)
            Ui.Bullet($"{duel}: {needs}");
        ImGui.Spacing();
        ImGui.TextColored(Widget.Gold, "Critical engagements");
        foreach (var g in data.Ces.GroupBy(c => c.Zadnor ? "Zadnor" : "Southern Front"))
        {
            ImGui.TextUnformatted(g.Key);
            foreach (var c in g)
                ImGui.BulletText($"{c.Name}{(c.IsDuel ? " (duel)" : c.IsRaid ? " (raid)" : "")}{(c.UnlockQuest != 0 ? $" — after {data.QuestName(c.UnlockQuest)}" : "")}");
        }
    }

    private void DrawSettings()
    {
        var c = plugin.Config;
        var changed = false;
        changed |= ImGui.Checkbox("Show the widget", ref c.ShowWidget);
        changed |= ImGui.Checkbox("Only in Gangos, the Southern Front, Zadnor and Delubrum Reginae", ref c.WidgetOnlyInBozja);
        changed |= ImGui.Checkbox("Lock widget position", ref c.WidgetLocked);
        changed |= ImGui.Checkbox("Hide in combat", ref c.HideInCombat);
        changed |= ImGui.Checkbox("Hide in cutscenes", ref c.HideInCutscene);
        var op = c.WidgetOpacity;
        if (ImGui.SliderFloat("Widget background", ref op, 0f, 1f))
        {
            c.WidgetOpacity = op;
            changed = true;
        }
        var n = c.WidgetAdviceCount;
        if (ImGui.SliderInt("Recommendations in the widget", ref n, 1, 8))
        {
            c.WidgetAdviceCount = n;
            changed = true;
        }
        ImGui.Separator();
        changed |= ImGui.Checkbox("Show the loadout card when I change jobs or enter Bozja", ref c.LoadoutOnJobChange);
        var secs = c.LoadoutCardSeconds;
        if (ImGui.SliderInt("Card seconds (0 = until closed)", ref secs, 0, 300))
        {
            c.LoadoutCardSeconds = secs;
            changed = true;
        }
        changed |= ImGui.Checkbox("Server info bar entry", ref c.ShowServerInfoBar);
        if (changed)
        {
            c.Save();
            plugin.UpdateServerInfoBar();
        }
    }

    private void DrawChecks()
    {
        var st = plugin.State;
        var s = st.Snapshot;
        var mem = st.Memory;
        ImGui.TextWrapped("Raw reads, useful in a bug report.");
        ImGui.BulletText($"Character {mem.Name} ({st.ContentId:X}), territory {st.Territory} → {st.Zone}");
        ImGui.BulletText($"Job {s.Job} (ClassJob {s.ClassJobId}, {s.Role}) level {s.Level}; level 80+: {string.Join(" ", s.Level80Jobs)}");
        ImGui.BulletText($"Field read: {st.FieldRead}. Mettle {st.RawMettle:N0}, needed {st.RawNeeded:N0}, director level {st.RawCurrentLevel}");
        ImGui.BulletText($"Rank from table match: {(BozjaData.RanksFromNeeded(st.RawNeeded) is { Count: > 0 } ranks ? string.Join(" or ", ranks) : "-")}; remembered rank {mem.Rank?.ToString() ?? "-"} (seen {(mem.RankSeenUtc is { } t ? Fmt.Ago(t) : "never")})");
        ImGui.BulletText($"Holster bytes (index = Lost Action row): {string.Join(" ", st.RawHolster.Select((b, i) => (b, i)).Where(x => x.b > 0).Select(x => $"{x.i}:{x.b}"))}");
        ImGui.BulletText($"Cache entries read now: {st.CacheEntriesRead}; remembered {mem.Cache?.Count.ToString() ?? "none"} (seen {(mem.CacheSeenUtc is { } ct ? Fmt.Ago(ct) : "never")})");
        ImGui.BulletText($"Achievement list loaded: {Plugin.UnlockState.IsAchievementListLoaded}; remembered {mem.Achievements?.Count.ToString() ?? "none"} done");
        ImGui.BulletText($"Story quests done: {plugin.Data.Story.Count(q => s.QuestDone(q.Id))}/{plugin.Data.Story.Count}; clusters {s.ItemCount(plugin.Data.Cluster)}");
        ImGui.BulletText($"Reads this session: {plugin.ReadCount}; last non-routine read: {plugin.LastReadReason}");
        ImGui.BulletText($"CEs active: {s.Ces.Count}");
        foreach (var ce in s.Ces)
            ImGui.BulletText($"  #{ce.Id} {ce.Name} {ce.State} {ce.SecondsLeft}s {ce.Participants}/{ce.MaxParticipants}");
    }
}
