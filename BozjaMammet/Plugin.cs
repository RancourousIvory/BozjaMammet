using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace BozjaMammet;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IPlayerState PlayerState { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IDtrBar DtrBar { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IUnlockState UnlockState { get; private set; } = null!;
    [PluginService] internal static IGameInventory GameInventory { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IAddonLifecycle AddonLifecycle { get; private set; } = null!;

    /// <summary>Lost Finds Cache windows (ui/uld/MYCItemBox.uld, MYCItemMySet.uld).</summary>
    private static readonly string[] CacheAddons = { "MYCItemBox", "MYCItemMySet" };

    /// <summary>Field data (CEs, mettle, holster) changes second to second and has no event, so it's polled, but only in the field.</summary>
    private static readonly TimeSpan FieldInterval = TimeSpan.FromSeconds(1);

    /// <summary>Catches anything no event reported.</summary>
    private static readonly TimeSpan FallbackInterval = TimeSpan.FromSeconds(60);

    /// <summary>The fallback while you're outside the Bozja zones with nothing but the server info bar showing.</summary>
    private static readonly TimeSpan IdleFallbackInterval = TimeSpan.FromMinutes(10);

    /// <summary>Inventory events come in bursts; wait this long after the first before reading.</summary>
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(500);

    private const string Command = "/bozja";

    public Configuration Config { get; }
    public BozjaData Data { get; }
    public GameState State { get; }

    /// <summary>Recommendations from the latest read, best first.</summary>
    public List<Advice> Advice { get; private set; } = new();

    /// <summary>Progress, relic status and loadouts worked out from the latest read.</summary>
    public Derived Derived { get; }

    private readonly WindowSystem windows = new("BozjaMammet");
    private readonly MainWindow mainWindow;
    private readonly Widget widget;
    private readonly IDtrBarEntry dtrEntry;
    private ReadParts pending = ReadParts.All;
    private DateTime pendingSince = DateTime.MinValue;
    private DateTime lastField = DateTime.MinValue;
    private DateTime lastFull = DateTime.MinValue;
    private string lastFieldSignature = "";
    private bool readFailed;

    /// <summary>Reads, for the Checks tab: how many happened and why the last non-routine one ran.</summary>
    public int ReadCount { get; private set; }
    public string LastReadReason { get; private set; } = "";

    public Plugin()
    {
        Config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Data = new BozjaData(new DalamudSheets(DataManager));
        State = new GameState(Data, Config);
        Derived = new Derived(Data, () => State.Snapshot);
        Log.Information($"Bozja Mammet: {Data.Story.Count} story quests, {Data.Relics.Count} relic items, {Data.LostActions.Count} Lost Actions, {Data.Collectibles.Count} collectibles");

        mainWindow = new MainWindow(this);
        widget = new Widget(this, mainWindow);
        windows.AddWindow(mainWindow);
        windows.AddWindow(widget);

        CommandManager.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open Bozja Mammet. '/bozja widget' shows or hides the widget; '/bozja loadout' shows the loadout card for your job.",
        });

        dtrEntry = DtrBar.Get("Bozja Mammet");
        dtrEntry.OnClick = _ => mainWindow.Toggle();

        PluginInterface.UiBuilder.Draw += windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi += mainWindow.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi += mainWindow.OpenSettings;
        Framework.Update += OnUpdate;
        ClientState.ClassJobChanged += OnClassJobChanged;
        ClientState.TerritoryChanged += OnTerritoryChanged;
        ClientState.LevelChanged += OnLevelChanged;
        ClientState.Login += OnLogin;
        UnlockState.Unlock += OnUnlock;
        GameInventory.InventoryChanged += OnInventoryChanged;
        Condition.ConditionChange += OnConditionChange;
        AddonLifecycle.RegisterListener(AddonEvent.PostSetup, CacheAddons, OnCacheAddon);
        AddonLifecycle.RegisterListener(AddonEvent.PostRefresh, CacheAddons, OnCacheAddon);
        AddonLifecycle.RegisterListener(AddonEvent.PostRequestedUpdate, CacheAddons, OnCacheAddon);
    }

    public void Dispose()
    {
        AddonLifecycle.UnregisterListener(OnCacheAddon);
        Condition.ConditionChange -= OnConditionChange;
        GameInventory.InventoryChanged -= OnInventoryChanged;
        UnlockState.Unlock -= OnUnlock;
        ClientState.Login -= OnLogin;
        ClientState.LevelChanged -= OnLevelChanged;
        ClientState.TerritoryChanged -= OnTerritoryChanged;
        ClientState.ClassJobChanged -= OnClassJobChanged;
        Framework.Update -= OnUpdate;
        PluginInterface.UiBuilder.Draw -= windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= mainWindow.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi -= mainWindow.OpenSettings;
        CommandManager.RemoveHandler(Command);
        dtrEntry.Remove();
        windows.RemoveAllWindows();
        Config.Save();
    }

    /// <summary>Asks for a read of these parts on a coming frame (after the debounce).</summary>
    public void Request(ReadParts parts)
    {
        if (pending == ReadParts.None)
            pendingSince = DateTime.UtcNow;
        pending |= parts;
    }

    private void OnLogin() => Request(ReadParts.All);
    private void OnUnlock(Lumina.Excel.RowRef rowRef) => Request(ReadParts.Unlocks | ReadParts.Achievements);
    private void OnLevelChanged(uint classJobId, uint level) => Request(ReadParts.Progress);
    private void OnInventoryChanged(IReadOnlyCollection<Dalamud.Game.Inventory.InventoryEventArgTypes.InventoryEventArgs> events)
    {
        foreach (var e in events)
            if (Data.TrackedItems.Contains(e.Item.BaseItemId))
            {
                Request(ReadParts.Progress);
                return;
            }
    }

    private void OnCacheAddon(AddonEvent type, AddonArgs args)
    {
        State.CacheWindowSeen();
        Request(ReadParts.Cache);
    }

    /// <summary>In a Bozja zone, or showing something that needs current numbers. Otherwise reads are kept rare.</summary>
    private bool Active => State.Zone != Zone.Elsewhere || mainWindow.IsOpen || (Config.ShowWidget && !Config.WidgetOnlyInBozja);

    /// <summary>Quests complete at the end of a quest event or cutscene, and Dalamud has no quest-complete event.</summary>
    private void OnConditionChange(ConditionFlag flag, bool value)
    {
        if (!value && Active && flag is ConditionFlag.OccupiedInQuestEvent or ConditionFlag.OccupiedInCutSceneEvent
                or ConditionFlag.WatchingCutscene or ConditionFlag.OccupiedInEvent or ConditionFlag.BoundByDuty)
            Request(ReadParts.Progress | ReadParts.Achievements);
    }

    private void OnClassJobChanged(uint classJobId)
    {
        Request(ReadParts.Progress);
        if (Config.LoadoutOnJobChange)
            widget.ShowLoadoutCard(classJobId);
        mainWindow.FollowJob();
    }

    private void OnTerritoryChanged(uint territory)
    {
        Request(ReadParts.Progress | ReadParts.Field);
        // State.Zone is still the zone you're leaving: keep the last mettle read there.
        if (State.Zone is Zone.SouthernFront or Zone.Zadnor)
            Config.Save();
        if (Config.LoadoutOnJobChange && territory is BozjaData.SouthernFront or BozjaData.Zadnor
                or BozjaData.Delubrum or BozjaData.DelubrumSavage)
            widget.ShowLoadoutCard(PlayerState.ClassJob.RowId);
    }

    private void OnUpdate(IFramework framework)
    {
        if (!ClientState.IsLoggedIn)
        {
            dtrEntry.Shown = false;
            if (State.ContentId != 0)
            {
                State.Clear();
                Advice = new();
                lastFieldSignature = "";
                lastFull = DateTime.MinValue;
            }
            return;
        }

        var now = DateTime.UtcNow;
        var parts = ReadParts.None;
        var fromEvents = pending != ReadParts.None && now - pendingSince >= Debounce ? pending : ReadParts.None;
        parts |= fromEvents;
        var inField = State.Zone is Zone.SouthernFront or Zone.Zadnor;
        if (inField && now - lastField >= FieldInterval)
            parts |= ReadParts.Field | ReadParts.Cache;
        var fallback = now - lastFull >= (Active ? FallbackInterval : IdleFallbackInterval);
        if (fallback)
            parts |= ReadParts.All;
        var achievementsLoaded = State.AchievementListJustLoaded;
        if (achievementsLoaded)
            parts |= ReadParts.Achievements;
        if (parts == ReadParts.None)
            return;

        var reasons = new List<string>();
        if (fromEvents != ReadParts.None)
            reasons.Add($"event ({fromEvents})");
        if (fallback)
            reasons.Add("fallback");
        if (achievementsLoaded)
            reasons.Add("achievement list loaded");

        // Anything other than the routine field poll rebuilds the advice; the field poll only when what it saw changed.
        var rebuild = reasons.Count > 0;
        if (parts.HasFlag(ReadParts.Field))
            lastField = now;
        if (parts == ReadParts.All)
            lastFull = now;
        if (fromEvents != ReadParts.None)
            pending = ReadParts.None;

        try
        {
            if (!State.Read(parts, now))
            {
                Request(parts); // the character isn't loaded yet: ask again shortly
                return;
            }
            ReadCount++;
            if (reasons.Count > 0)
                LastReadReason = string.Join(", ", reasons);
            var cache = State.Memory.Cache;
            var sig = State.FieldSignature + "|" + (cache == null ? "-" : string.Join(",", cache.Select(kv => kv.Key * 1000 + kv.Value)));
            if (sig != lastFieldSignature)
            {
                lastFieldSignature = sig;
                rebuild = true;
            }
            if (rebuild)
                Advice = Advisor.Build(Data, State.Snapshot);
            readFailed = false;
        }
        catch (Exception e)
        {
            // Log once per failure streak, not every read.
            if (!readFailed)
                Log.Error(e, "Failed to read Save the Queen state");
            readFailed = true;
        }

        UpdateServerInfoBar();
    }

    /// <summary>Redraws the server info bar entry from the latest read (after a read, or when its setting changes).</summary>
    public void UpdateServerInfoBar()
    {
        var s = State.Snapshot;
        dtrEntry.Shown = Config.ShowServerInfoBar && State.Valid && (s.Rank != null || s.QuestDone(69370));
        if (dtrEntry.Shown)
        {
            dtrEntry.Text = s.Rank is { } r ? $"Bozja R{r}" : "Bozja";
            var top = Advice.FirstOrDefault();
            dtrEntry.Tooltip = (s.Rank is { } rr && s.MettleNeeded is > 0 and var need && s.Mettle is { } m
                    ? $"Resistance rank {rr}: {m:N0}/{need:N0} mettle\n" : "")
                + (top != null ? $"Next: {top.Title}" : "Nothing left to recommend")
                + "\nClick: open Bozja Mammet";
        }
    }

    private void OnCommand(string command, string args)
    {
        var a = args.Trim();
        if (a.Equals("widget", StringComparison.OrdinalIgnoreCase))
        {
            Config.ShowWidget = !Config.ShowWidget;
            Config.Save();
            ChatGui.Print(!Config.ShowWidget ? "Widget hidden."
                : Config.WidgetOnlyInBozja && State.Zone == Zone.Elsewhere ? "Widget on. It shows in Gangos, the Southern Front, Zadnor and Delubrum Reginae; you can change that in /bozja, Settings."
                : "Widget on.", "Bozja Mammet");
            return;
        }
        if (a.Equals("loadout", StringComparison.OrdinalIgnoreCase))
        {
            if (!Data.JobAbbr.ContainsKey(PlayerState.ClassJob.RowId))
            {
                ChatGui.Print("Switch to a combat job to see its loadout.", "Bozja Mammet");
                return;
            }
            widget.ShowLoadoutCard(PlayerState.ClassJob.RowId, sticky: true);
            return;
        }
        mainWindow.Toggle();
    }
}
