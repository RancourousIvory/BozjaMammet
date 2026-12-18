using System.Linq;
using Dalamud.Bindings.ImGui;

namespace BozjaMammet;

/// <summary>Draws a loadout: compact (widget card) or full (Loadout tab).</summary>
public static class LoadoutView
{
    public static void DrawCompact(Loadout lo, BozjaData data)
    {
        if (lo.Slots.Length == 0)
        {
            foreach (var n in lo.Notes)
                ImGui.TextWrapped(n);
            return;
        }
        Line("Slots", string.Join("  +  ", lo.Slots));
        Line("Essence", string.Join("  /  ", lo.Essence));
        Line("Pre-buff", string.Join(", ", lo.PreBuffs));
        if (!lo.HasRelic)
            ImGui.TextColored(Widget.Grey, Loadouts.RelicNote(data, lo.Job));
        if (lo.Missing.Count > 0)
        {
            ImGui.TextColored(Widget.Amber, $"Missing {lo.Missing.Count}: {string.Join(", ", lo.Missing.Take(3).Select(m => m.Split(':')[0]))}{(lo.Missing.Count > 3 ? "…" : "")}");
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(string.Join("\n", lo.Missing));
        }
        else if (!lo.CacheKnown)
            ImGui.TextColored(Widget.Grey, "Open the Lost Finds Cache once to check what you're missing.");
        if (lo.Notes.Length > 0)
        {
            ImGui.TextColored(Widget.Grey, lo.Notes[0]);
            if (lo.Notes.Length > 1 && ImGui.IsItemHovered())
                ImGui.SetTooltip(string.Join("\n", lo.Notes));
        }
    }

    public static void DrawFull(Loadout lo, BozjaData data, Snapshot s)
    {
        ImGui.TextColored(Widget.Grey, $"For: {lo.Stage}");
        if (!lo.HasRelic && Loadouts.RelicNote(data, lo.Job) is { Length: > 0 } rn)
            ImGui.TextColored(Widget.Grey, rn);
        Section("Duty action slots", lo.Slots, data, s);
        Section("Essence (one at a time)", lo.Essence, data, s);
        Section("Pre-buffs from the holster", lo.PreBuffs, data, s);
        Section("Also carry", lo.Carry, data, s);
        if (lo.Notes.Length > 0)
        {
            ImGui.Spacing();
            ImGui.TextColored(Widget.Gold, "Notes");
            foreach (var n in lo.Notes)
                ImGui.BulletText(n);
        }
        if (lo.Missing.Count > 0)
        {
            ImGui.Spacing();
            ImGui.TextColored(Widget.Amber, "Missing from your cache");
            foreach (var m in lo.Missing)
                ImGui.BulletText(m);
        }
        else if (!lo.CacheKnown)
            ImGui.TextColored(Widget.Grey, "Open the Lost Finds Cache once and Bozja Mammet will mark what you're missing.");
    }

    private static void Section(string title, string[] entries, BozjaData data, Snapshot s)
    {
        if (entries.Length == 0)
            return;
        ImGui.Spacing();
        ImGui.TextColored(Widget.Gold, title);
        foreach (var e in entries)
        {
            var alts = Loadouts.Alternatives(e).Where(data.LostByName.ContainsKey).Select(n => data.LostByName[n]).ToList();
            var owned = alts.Sum(a => s.CacheCount(a.Row) + s.HolsterCount(a.Row));
            var color = s.Cache == null || alts.Count == 0 ? Widget.Grey : owned > 0 ? Widget.Green : Widget.Amber;
            var tag = s.Cache == null || alts.Count == 0 ? "" : owned > 0 ? $"  ({owned})" : "  (none)";
            ImGui.Bullet();
            ImGui.SameLine();
            ImGui.TextColored(color, e + tag);
            if (alts.Count > 0 && ImGui.IsItemHovered())
                ImGui.SetTooltip(string.Join("\n", alts.Select(a => $"{a.Name}: Fragment of {(a.Fragment == "" ? "?" : a.Fragment)}, weight {a.Weight}")));
        }
    }

    private static void Line(string label, string text)
    {
        ImGui.TextColored(Widget.Grey, label);
        ImGui.SameLine(70);
        ImGui.TextUnformatted(text);
    }
}
