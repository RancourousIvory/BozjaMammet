using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.Windowing;

namespace BozjaMammet;

/// <summary>
/// Small borderless widget: rank and mettle, the top few recommendations, and a loadout card after a job change.
/// </summary>
public sealed class Widget : Window
{
    public static readonly Vector4 Green = new(0.45f, 0.85f, 0.45f, 1f);
    public static readonly Vector4 Amber = new(1f, 0.75f, 0.3f, 1f);
    public static readonly Vector4 Red = new(1f, 0.45f, 0.4f, 1f);
    public static readonly Vector4 Grey = new(0.65f, 0.65f, 0.65f, 1f);
    public static readonly Vector4 Gold = new(0.95f, 0.8f, 0.45f, 1f);

    private const ImGuiWindowFlags BaseFlags =
        ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.AlwaysAutoResize |
        ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoCollapse |
        ImGuiWindowFlags.NoDocking;

    private readonly Plugin plugin;
    private readonly MainWindow mainWindow;

    private uint cardJob;
    private DateTime? cardUntilUtc;
    private bool cardSticky;

    public Widget(Plugin plugin, MainWindow mainWindow) : base("Bozja Mammet###BozjaMammetWidget", BaseFlags)
    {
        this.plugin = plugin;
        this.mainWindow = mainWindow;
        IsOpen = true;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        Position = new Vector2(80, 420);
        PositionCondition = ImGuiCond.FirstUseEver;
    }

    /// <summary>Shows the loadout card for a job (after a job change, entering the field, or '/bozja loadout').</summary>
    public void ShowLoadoutCard(uint classJobId, bool sticky = false)
    {
        cardJob = classJobId;
        cardSticky = sticky;
        var secs = plugin.Config.LoadoutCardSeconds;
        cardUntilUtc = sticky || secs <= 0 ? DateTime.MaxValue : DateTime.UtcNow.AddSeconds(secs);
    }

    private bool CardActive => cardUntilUtc is { } u && DateTime.UtcNow < u;

    public override bool DrawConditions()
    {
        var c = plugin.Config;
        var s = plugin.State;
        if (!Plugin.ClientState.IsLoggedIn || !s.Valid)
            return false;
        if (!c.ShowWidget && !(cardSticky && CardActive))
            return false;
        if (c.WidgetOnlyInBozja && s.Zone == Zone.Elsewhere && !(cardSticky && CardActive))
            return false;

        var cond = Plugin.Condition;
        if (c.HideInCombat && cond[ConditionFlag.InCombat])
            return false;
        if (c.HideInCutscene && (cond[ConditionFlag.OccupiedInCutSceneEvent] || cond[ConditionFlag.WatchingCutscene] || cond[ConditionFlag.WatchingCutscene78]))
            return false;
        return true;
    }

    public override void PreDraw()
    {
        Flags = BaseFlags;
        if (plugin.Config.WidgetLocked)
            Flags |= ImGuiWindowFlags.NoMove;
        BgAlpha = plugin.Config.WidgetOpacity;
    }

    public override void Draw()
    {
        var s = plugin.State.Snapshot;

        ImGui.TextColored(Gold, "Bozja Mammet");
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip("Click: open Bozja Mammet");
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                mainWindow.IsOpen = true;
        }
        if (s.Rank is { } r)
        {
            ImGui.SameLine();
            var mettle = s.Mettle is { } m && s.MettleNeeded is > 0 and var need ? $" · {m:N0}/{need:N0} mettle" : "";
            ImGui.TextColored(Grey, $"Rank {r}{mettle}");
        }

        if (CardActive)
        {
            ImGui.Separator();
            DrawCard(s);
        }

        var advice = plugin.Advice.Take(Math.Max(1, plugin.Config.WidgetAdviceCount)).ToList();
        if (advice.Count == 0)
            return;
        ImGui.Separator();
        foreach (var a in advice)
        {
            ImGui.TextColored(ColorOf(a), a.Title);
            if (a.Detail != "" && ImGui.IsItemHovered())
                ImGui.SetTooltip(a.Detail);
        }
    }

    private void DrawCard(Snapshot s)
    {
        var data = plugin.Data;
        var job = data.JobAbbr.GetValueOrDefault(cardJob, s.Job);
        var role = data.JobRole.GetValueOrDefault(cardJob, s.Role);
        var lo = Loadouts.For(data, s, Loadouts.ContextFor(s.Zone), job, role);

        ImGui.TextColored(Gold, $"{job} loadout · {lo.Stage}");
        ImGui.SameLine();
        if (ImGui.SmallButton("×##card"))
            cardUntilUtc = null;
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Close. '/bozja loadout' brings it back.");

        LoadoutView.DrawCompact(lo, data);
    }

    public static Vector4 ColorOf(Advice a) => a.Kind switch
    {
        AdviceKind.Unlock => Red,
        AdviceKind.Now => Green,
        AdviceKind.Relic when a.Title.EndsWith("ready to upgrade") => Green,
        AdviceKind.Story or AdviceKind.Relic => Amber,
        _ => new Vector4(1f, 1f, 1f, 1f),
    };
}
