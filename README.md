# Bozja Mammet

> [!NOTE]
> **AI disclosure:** This plugin was created with the use of AI (Anthropic's Claude).

A Dalamud plugin (API 15) that guides you through Save the Queen: the Bozjan Southern Front, Zadnor, Castrum Lacus Litore, Delubrum Reginae and the Dalriada. It reads your progress, tells you what to do next, and tracks everything there is to collect. When you change jobs it shows the Lost Action loadout for that job.

Everything is read-only. It reads the game's own state and never sends anything to the server.

## Commands

- `/bozja`: open the window.
- `/bozja widget`: show or hide the widget.
- `/bozja loadout`: show the loadout card for your current job until you close it.

## What it reads

| What | Where it comes from | When it's available |
| --- | --- | --- |
| Story and relic quests | QuestManager (quest-complete flags) | always |
| Relic stage per job | weapons in your inventory, armoury and gear, plus the relic achievements (for weapons in the glamour dresser). Retainers, saddlebags and the armoire aren't read | always (achievements: see below) |
| Clusters, memories, fragments | InventoryManager | always |
| Mounts, minions, emotes, hairstyles, orchestrion, cards, bardings, field records | Dalamud `IUnlockState` | always |
| Resistance rank, mettle, holster, active CEs | `PublicContentBozja` | inside the Southern Front or Zadnor; rank and mettle are remembered per character |
| Lost Finds Cache | `AgentMycItemBox` | after you open the cache once; remembered per character |
| Achievements | Dalamud `IUnlockState` | after you open the Achievements window once; remembered per character |

Quest ids, relic items, Lost Actions, CEs, fragment items, shop prices and achievements all come from the game data (`tests\BozjaHarness` prints them). Sources for drops and advice come from the Bozja guide this plugin was built from (AkhMorning, Console Games Wiki, Icy Veins, Square Enix forum and Steam loadout threads).

## When it reads

It doesn't poll constantly. Each part of the game state is read when something that could change it happens:

| Part | Read when |
| --- | --- |
| Quests, item counts (clusters, memories, relic weapons), job levels | a tracked item, your zone, job or level changes; in a Bozja zone or with the window open, also when a quest event, cutscene or duty ends |
| Mounts, emotes and other unlocks | Dalamud reports an unlock |
| Lost Finds Cache | the cache or holster-set window opens or refreshes (`MYCItemBox`, `MYCItemMySet`) |
| Achievements | the achievement list loads, an unlock is reported, or a quest/duty ends |
| Rank, mettle, holster, CEs | every second, **only while you're in the Southern Front or Zadnor** (CE registration has no event and only lasts a minute) |
| Everything | when you open the `/bozja` window, at login, and a fallback: every 60 seconds in a Bozja zone or with the window open, every 10 minutes otherwise |

Inventory events are debounced by half a second. The recommendation list is only rebuilt after an event read, the fallback, or when a field poll saw something change (while a CE is active, that includes its countdown). The Checks tab shows how many reads ran and why the last non-routine one did.

## Widget

- `Bozja Mammet · Rank 12 · 60,000/94,600 mettle`. Click the title to open the window.
- The top recommendations (4 by default). Hover one for details. Green = do it now, amber = story or relic, red = something blocking you.
- A **loadout card** for 45 seconds after you change jobs or enter Bozja/Zadnor/Delubrum: duty action slots, essence, pre-buffs, what you're missing from your cache (hover for where to get it), and one job note. × closes it.
- By default only shown in Gangos, the Southern Front, Zadnor and Delubrum Reginae.

## What it recommends, in order

1. **Unlocks:** Shadowbringers MSQ, Return to Ivalice, the 5.3 and 5.5 MSQ gates, level 71/80, Blue Mage.
2. **Right now (in the field):** sign up for CEs that are open for registration (raid CEs first; it says which CEs can lead to a duel), duel requirements, rank up when you have the mettle, move to Zadnor at the Southern Front cap, no reraise in your holster, slot actions you own but didn't holster, otherwise run skirmishes.
3. **Story:** the next Save the Queen quest, with its rank gate.
4. **Rank:** mettle left to the next rank and where to earn it.
5. **Relic:** the next step for the job you're on, with materials on hand vs needed and where to farm them. When the job you're on has no relic (SGE, RPR, VPR, PCT), or it's finished, it points at your next level 80 job.
6. **Lost Actions:** cheap cluster fragments for actions you're out of, actions missing from your job's loadout, how many of the 99 you have in stock.
7. **Collection:** riding maps first, then the cheapest cluster purchase you can afford (or how many clusters you still need).
8. **Achievements:** the next one in order (Castrum, the three Southern Front duels, Delubrum, Dalriada, Zadnor duels, Delubrum Savage, Suns of Bozja, Never Forgotten…).

## Window tabs

- **Next:** every recommendation, plus a bar for everything in Save the Queen.
- **Roadmap:** all 34 one-time quests by chapter, with rank gates.
- **Relic:** the 17 relic jobs × 6 stages, and materials on hand.
- **Loadout:** pick a job (or follow yours) and a context: Field, Castrum, Delubrum, Dalriada, Delubrum Savage or Duels. Field advice changes with your rank (below 5, 5-7, 8-14, Zadnor).
- **Lost Actions:** all 99 with fragment, cache and holster counts, plus every fragment's source and cluster price.
- **Collection:** the checklist by category: mounts, minions, emotes, hairstyles, orchestrion, cards, bardings, other, 50 field records and 45 achievements.
- **CEs & duels:** active CEs, what each duel needs, every CE by zone.
- **Settings** and **Checks** (raw reads, useful in a bug report).

## Language support

English game clients only, for now. Want another language? [Open an issue](https://github.com/RancourousIvory/BozjaMammet/issues/new) and say which one you play in.

## Install

Bozja Mammet isn't in the official Dalamud plugin list. Add the Mammet Plugins custom repository instead, which lists all of my plugins:

1. In game, type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, paste this URL into an empty row, click **+**, tick **Enabled**, and **Save**:
   ```
   https://raw.githubusercontent.com/RancourousIvory/MammetPlugins/main/repo.json
   ```
3. Type `/xlplugins`, search for **Bozja Mammet** and install it. Updates arrive through the plugin installer like any other plugin.

Custom repositories aren't reviewed by the Dalamud team. Only add repositories you trust.

## Building from source

1. Build: `dotnet build BozjaMammet/BozjaMammet.csproj -c Release` from the root of your clone (needs the .NET 10 SDK and XIVLauncher installed).
2. In game: `/xlsettings` → **Experimental** → **Dev Plugin Locations** → add
   the full path to `BozjaMammet\bin\Release\BozjaMammet.dll` in your clone → Save.
3. `/xlplugins` → **Dev Tools** → **Installed Dev Plugins** → enable **Bozja Mammet**.

After a rebuild, disable and re-enable the plugin (or turn on auto-reload in the dev plugin list).

## Releasing

Push a version tag such as `v0.1.0.0`. The Release workflow builds the plugin with that version, attaches `latest.zip` to a GitHub release, and updates `repo.json` on `main`. [MammetPlugins](https://github.com/RancourousIvory/MammetPlugins) picks it up from there.

## Tests

- `tests\BozjaHarness`: builds the tables from the installed game and runs the advisor on five made-up characters (new, mid Southern Front, late Zadnor, Sage, Miner). `dotnet run` in that folder.
- `tests\Explore`: the game-data explorer used while designing (`dotnet run -- shops|find <name>|quest <name>|questlike <genre>|ce|lost|ach <text>`).

## Sources

Loadout and job advice, with what each source contributed. Most of these date from 2021-2022 (Shadowbringers and Endwalker); the 2026 guide confirms the field picks still hold.

- **AbsoluteEse, "Absolute guide to efficient Bozja ranking: solo or in a party (2026)"** (youtube.com/watch?v=j4QlaHIeHyk): rank-by-rank field essences and actions, no mettle loss below rank 5, Red Choctober with Lost Reflect, Castrum/Delubrum/Dalriada picks, Black Mage can't use Ordained, healer Spellforge/Steelsting in Dalriada, A Seaside Story unlocks Delubrum Savage, all 50 field notes → Al-iklil mount.
- **Cole Evyx, "Best Lost Actions and Essences combos"** (-eXvuZKce8w): Delubrum roles (two Rend Armor melee, one Flare Star, one Dervish per party, Elder + Cure IV party buff), White Mage Thin Air + Seraph Strike + Chainspell, Duelist + Honored Sacrifice, tank picks.
- **Mrhappy1227, "Essences & Actions to speed up Delubrum Reginae"** (WMA2YPVUAnA): 1-cluster fragments per role (Fortitude, Contention, Finesse, Clarity), Lost Impetus/Perception for tanks, Lost Slash timing for Warrior, Machinist and Dragoon, Banish III on the Phantom.
- **Mrhappy1227, "The Broken Blade duel guide"** (q1XxoE2GUkk): Beast + Assassination for physical jobs, Ordained + Chainspell for casters, Watcher for Black Mage, Paladin/Gunbreaker invuln for Dabog.
- **The Phookas, Sfia Pirion, Kage Blackthorn** duel guides (bybzBLT7nBo, ZGQPgT1gWuE, Ss5hMontac0, R3NQQ5MzzjE): caster duel burst (Flare Star, Excellence, Chainspell, Font of Magic, banner, two holster sets), Lost Dispel for Lyon, Light Curtain for Menenius.
- **Cole Evyx, mettle and leveling** (74f3U_ueORY, b1ap8gQxFq0): death costs ~60k mettle raised / 300k+ unraised in Zadnor, Delubrum and Castrum pay little mettle, Lost Burst/Rampage for gold ratings, Lodestones, Proof of Mettle costs.
- **Meoni, cluster farming** (8x2rAf8_gF8): rank III 4th Legion mobs drop clusters about half the time.
- **LiaAlir's Lost Actions overview** (ffxiv.kmiwl.de/bozja): Lost Reraise comes from the Fragment of Hope (5 clusters).

## License

Bozja Mammet is licensed under the [GNU Affero General Public License v3.0](LICENSE).
