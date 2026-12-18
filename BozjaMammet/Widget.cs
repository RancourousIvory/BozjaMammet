using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.Windowing;
using RancourousIvory.Theme;

namespace BozjaMammet;

/// <summary>
/// Small borderless widget: rank and mettle, the top few recommendations, and a loadout card after a job change.
/// </summary>
public sealed class Widget : ThemedWindow
{
    public static readonly Vector4 Green = MammetTheme.Good;
    public static readonly Vector4 Amber = MammetTheme.Warn;
    public static readonly Vector4 Red = MammetTheme.Bad;
    public static readonly Vector4 Grey = MammetTheme.Muted;
    public static readonly Vector4 Gold = MammetTheme.Accent;

    private const ImGuiWindowFlags BaseFlags =
        ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.AlwaysAutoResize |
        ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoCollapse |
        ImGuiWindowFlags.NoDocking;

    private readonly Plugin plugin;
    private readonly MainWindow mainWindow;

    private uint cardJob;
    private DateTime? cardUntilUtc;
    private bool cardSticky;
    private bool cardCountdownPending;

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
        if (!plugin.Data.JobAbbr.ContainsKey(classJobId))
        {
            cardUntilUtc = null; // crafters and gatherers have no loadout
            return;
        }
        cardJob = classJobId;
        if (!sticky && cardSticky && CardActive)
            return; // '/bozja loadout' stays up until closed, now for the new job
        cardSticky = sticky;
        cardUntilUtc = DateTime.MaxValue;
        // The countdown starts when the card is first seen, not during a loading screen or cutscene.
        cardCountdownPending = !sticky && plugin.Config.LoadoutCardSeconds > 0;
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
        base.PreDraw();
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
            // On release and only without a drag, so moving the widget by its title doesn't open the window.
            if (ImGui.IsMouseReleased(ImGuiMouseButton.Left) && ImGui.GetMouseDragDelta(ImGuiMouseButton.Left) == Vector2.Zero)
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
            if (cardCountdownPending && !Plugin.Condition[ConditionFlag.BetweenAreas] && !Plugin.Condition[ConditionFlag.BetweenAreas51])
            {
                cardCountdownPending = false;
                cardUntilUtc = DateTime.UtcNow.AddSeconds(plugin.Config.LoadoutCardSeconds);
            }
            ImGui.Separator();
            DrawCard(s);
        }

        var count = Math.Min(plugin.Advice.Count, Math.Max(1, plugin.Config.WidgetAdviceCount));
        if (count == 0)
            return;
        ImGui.Separator();
        for (var i = 0; i < count; i++)
        {
            var a = plugin.Advice[i];
            ImGui.TextColored(ColorOf(a), a.Title);
            Ui.Tooltip(a.Detail);
        }
    }

    private void DrawCard(Snapshot s)
    {
        var data = plugin.Data;
        var job = data.JobAbbr.GetValueOrDefault(cardJob, s.Job);
        var role = data.JobRole.GetValueOrDefault(cardJob, s.Role);
        var lo = plugin.Derived.Loadout(Loadouts.ContextFor(s.Zone), job, role);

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
        _ => MammetTheme.Text,
    };
}
