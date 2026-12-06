# Local Kaleidoscope achievements

The War of Dawn account-scoped cloud integration is documented separately in
[WoD-Achievements.md](WoD-Achievements.md). The local-only behavior below remains
the default when `CloudSync` is absent or disabled.

The client reads Kaleidoscope's schema 1 achievement files. The engine owns all
achievement decisions, counters, best records and deduplication receipts. The
client displays those values without changing the engine's files.

## Enable the first version

1. Use a game package with a Kaleidoscope build containing the Achievements module.
2. Merge [the example engine rules](../AdditionalFiles/Achievements/rules-example.ini)
   into the game's `rulesmd.ini`, or include them through the mod's existing rules
   include mechanism. Preserve existing registry entries when merging. The client
   does not automatically inject rules into maps or alter gameplay configuration.
3. Install [the display catalog](../DXMainClient/Resources/DTA/Achievements.ini) as
   `Resources/Achievements.ini` in the game package. A theme may provide its own
   `Achievements.ini`; the base resource directory is the fallback. The optional
   `AchievementsWindow.ini` supplied alongside the catalog adds dark panels to
   the example client's existing window theme.
4. Match `Directory`, `ModID`, `Profile` and `File` in the client catalog to the
   engine's effective `[AchievementSystem]` settings. Map overrides also need to
   use the selected local profile. The example uses the engine's default path,
   `Achievements/default/default/records.ini`, relative to the game executable.
5. Open **Statistics → Achievements**. Initially, the four example achievements are
   locked and no records exist. Start a new supported game and finish a battle.
   On returning to the client, newly unlocked achievements appear in a clickable
   notification. Open the page or select **Refresh** to see the current progress.

The example includes First Victory, a ten-minute skirmish victory, ten cumulative
wins, one thousand cumulative kills, and the fastest skirmish victory. Timing uses
the engine's logical clock: 15 frames per second. The ten-minute limit is 9000
logical frames, not ten minutes of real time at every game-speed setting.

## Display catalog

`[Settings] Enabled=yes` enables the client page. An absent/disabled catalog leaves
the existing client interface unchanged. This does not enable the engine module.

`[Achievements]` maps arbitrary registry keys to definition section IDs. Each
definition supports:

- `Name`, `Description`: player-facing text. `@` separates description lines.
- `Icon`: optional texture from the client's asset search paths. Without one, the
  page uses the existing favorite-map active/inactive icons.
- `Hidden`: defaults to `no`. Hidden entries and their contribution to the panel's
  total remain absent until unlocked.
- `File`: optional record file, relative to the configured engine profile. Defaults
  to `[Settings] File`. Custom engine record files are supported.
- `Section`, `Key`: the engine's unlock flag. A value of exactly `1` means unlocked.
- `ProgressSection`, `ProgressKey`, `Target`: optional counter and positive target.
  The client displays this counter without granting an achievement when it reaches
  the target; the unlock flag remains authoritative.
- `RecordSection`, `RecordKey`, `RecordFormat`: optional best record. Formats are
  `Number`, `Frames`, and `Seconds`. Missing records are distinct from a valid zero.

Names and descriptions can be translated with keys
`INI:Achievements:<ID>:Name` and `INI:Achievements:<ID>:Description`.
Window controls can be themed through `AchievementsWindow.ini`.

The optional engine `UnlockedAt` section uses `Section.Key` to store Unix seconds
for the first unlock. The details panel displays the completion date in China
Standard Time. Missing historical timestamps remain unknown; they are not replaced
with the date the page was opened. Cloud integration can also supply dates and
account-wide cumulative progress without writing the engine archive.

All paths follow the engine's restricted, case-normalized local profile layout.
Section and key names retain case. Values are signed 64-bit integers. The reader
accepts strict UTF-8 with an optional UTF-8 BOM and rejects malformed or oversized
records, duplicate keys and unsupported schema versions. It never evaluates INI
includes from achievement records. Records are opened briefly with replacement
sharing, and paths through reparse points below the game directory are rejected.

## Notification behavior and limitations

- Opening the page or restarting the client does not announce old achievements.
  The pre-game snapshot is compared with the post-game snapshot once per launch.
- A missing file before the first game is valid: achievements created in that
  game can still be announced. A failed read suppresses notifications rather than
  treating existing achievements as new. Previously displayed progress is kept
  on read failure.
- The game-start/exit events cover campaign, skirmish, multiplayer and loaded-game
  launches. The engine decides which games qualify. Its documented restrictions
  on old saves, foreign multiplayer saves, observers and special hosts still apply.
- Notifications appear after returning to the client. There is no in-game HUD
  overlay, cloud synchronization, account binding, leaderboard or reward service.
- This version uses a configured **local profile**. It does not derive a profile
  from the current nickname or session token, and does not write a profile into
  `spawn.ini` or modify the engine's `__Receipts`.
- There is no client reset/delete button. A malformed record is not overwritten
  or silently treated as a new empty engine archive.

## Game verification

Verify with the actual game package: first victory and ten-minute victory; progress
below a cumulative target; no repeated notification after reopening/restarting;
loading an old save and winning twice; campaign and multiplayer recording; and a
busy/unavailable record file. Building the client or using synthetic record files
does not establish that the target game successfully loaded the engine module or
that every engine hook is compatible with that package.
