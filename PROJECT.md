# Loikka — Project Technical Reference

Loikka is a Finnish-language Windows desktop application for recording athletes, athletics results, competitions, goals, medals, and photographs. Its primary workflows are local and work without a network connection. Optional Google Drive integration provides manual backup and restoration. An optional encrypted journal synchronizes linked devices. The native application also imports selected JSON data and migrates supported legacy SQLite data directories.

The implementation is a WinUI 3 application with programmatically constructed pages, a pure C# domain library, and a SQLite/file/network infrastructure library. It uses direct service composition and event handlers. It does not use MVVM, a dependency injection container or a web frontend. The optional journal service runs separately on Cloudflare.

## Quick reference

| Item | Verified repository state |
| --- | --- |
| Solution | [Loikka.slnx](Loikka.slnx), five C# projects |
| Application | [native/Loikka.App/Loikka.App.csproj](native/Loikka.App/Loikka.App.csproj), executable namespace `Loikka_App` |
| Platform | Windows 11, minimum build 22000; x64 and `win-x64` only |
| Target | App and codec tests: `net10.0-windows10.0.26100.0`; other projects: `net10.0` |
| SDK | [global.json](global.json): 10.0.401, `rollForward: latestPatch` |
| UI SDK | Microsoft.WindowsAppSDK 2.7.2 |
| Persistence | Microsoft.Data.Sqlite 11.0.1; schema baseline 20; managed media files and JSON preferences |
| Deployment | Unpackaged, self-contained .NET and Windows App SDK; per-user NSIS installer |
| App version | 1.0.0 in the app project; the user-visible name is Loikka. `Loikka.Native.Beta` remains only as the internal identifier of the program directory, data directory and registry keys |
| Runtime data | Release default: `%LOCALAPPDATA%/Loikka.Native.Beta`; explicit absolute `--data-root` supported |
| Development safety | Debug requires an explicit data root; use a new synthetic directory for tests |
| Entry points | `App.OnLaunched` → `MainWindow.WindowLoaded` → `AppSession` |
| Main services | `LocalDatabase`, `JournalSync`, `NativeFiles`, `GoogleOAuthClient`, `DriveClient`, `DriveBackupService`, `LegacyMigrationService`, `SnapshotRestoreService` |
| Verification | [Dated build, test and user interface results](docs/TEST_RESULTS.md) |

## Table of contents

1. [Scope, product status, and evidence](#1-scope-product-status-and-evidence)
2. [Technology stack and dependencies](#2-technology-stack-and-dependencies)
3. [Architecture and application lifecycle](#3-architecture-and-application-lifecycle)
4. [Complete feature inventory](#4-complete-feature-inventory)
5. [Domain rules and result processing](#5-domain-rules-and-result-processing)
6. [UI and UX implementation](#6-ui-and-ux-implementation)
7. [Models, database, and local files](#7-models-database-and-local-files)
8. [Import, migration, and restoration](#8-import-migration-and-restoration)
9. [Google authentication and Drive integration](#9-google-authentication-and-drive-integration)
10. [Security and privacy architecture](#10-security-and-privacy-architecture)
11. [Performance, reliability, and resource ownership](#11-performance-reliability-and-resource-ownership)
12. [Development, build, packaging, and release](#12-development-build-packaging-and-release)
13. [Tests and code quality](#13-tests-and-code-quality)
14. [Annotated repository structure](#14-annotated-repository-structure)
15. [Implementation conventions](#15-implementation-conventions)
16. [Guidelines for AI Coding Agents](#16-guidelines-for-ai-coding-agents)
17. [Known gaps and unresolved questions](#17-known-gaps-and-unresolved-questions)
18. [Technical debt and potential improvements](#18-technical-debt-and-potential-improvements)
19. [Recommended verification procedures](#19-recommended-verification-procedures)
20. [Documentation maintenance checklist](#20-documentation-maintenance-checklist)
21. [Revision and documentation provenance](#21-revision-and-documentation-provenance)

## 1. Scope, product status, and evidence

### Purpose and supported use

The data model and Finnish UI support maintaining athletes, entering competition and training results, comparing performances, planning competitions, tracking targets, and keeping photographs. Parents, coaches, and athletes maintaining a local athletics history are plausible users; this audience is inferred from the workflows, not an independently verified product requirement.

Implemented features include eight navigation destinations, athlete detail tabs, combined-event entry, automatic personal/season record flags, result-derived medals, goal achievement dialogs, a native calendar, custom charts, multi-selection operations, image viewing, local JSON exchange, legacy migration, and optional Drive backup/restore.

See [test results](docs/TEST_RESULTS.md) for verified builds and acceptance limits.

### Deliberate boundaries and incomplete surfaces

| Area | Actual state |
| --- | --- |
| Cloud behavior | Manual Drive backups and a separate, optional device sync service. |
| Notifications | In-app goal dialogs. Competition reminder fields exist, but no reminder scheduler or Windows toast implementation was found. |
| Themes and languages | Monochrome dark and light UI, and Finnish application text. Settings offers the theme choices Laitteen mukaan (default, follows the Windows app theme), Vaalea and Tumma. No language selector. |
| Athlete gender | Schema supports T/P; the editor creates T and preserves an existing P, without a gender selection control. Age and skill rules use the stored gender. |
| Goals | Add, view, filter, and delete; no goal edit or abandon workflow in the main page. |
| Combined events | New parent/child creation and read-only breakdown of existing combined events; no complete sub-event editor for an existing combined result. |
| Skill limits | Year-specific T/P limits for ages 9–15 in 2014–2024, 8–15 in 2025 and 8–13 from 2026. |
| Legacy data | Dedicated migration supports versions 17–20 under its validation rules. Earlier fixture schemas are useful negative cases, not a promise of migration support. |
| Notes and sync state | Notes and legacy sync_status are preserved. Device sync uses loikka_sync. |
| JSON backup | Five entity collections; excludes media, photo rows, participants, preferences, and other database tables. |
| Installation/update | NSIS installation and uninstall; no in-app updater or repository-defined signing pipeline. |

### Evidence hierarchy

Runtime implementation and project files take precedence over prose documentation. Relevant existing references are [README.md](README.md), [CLAUDE.md](CLAUDE.md), [docs/WINUI3_NATIVE_RUNBOOK.md](docs/WINUI3_NATIVE_RUNBOOK.md), and the READMEs beside domain rules, Drive, migration fixtures, and UI tests.

## 2. Technology stack and dependencies

### Projects and references

| Project | References | Responsibility |
| --- | --- | --- |
| `Loikka.App` | Core, Infrastructure, Windows App SDK, Windows SDK build tools, QRCoder | WinUI application, pages, dialogs, charting, image integration, window lifecycle |
| `Loikka.Core` | Framework libraries only | Models, embedded event/skill data, formatting, age/record/goal/statistics rules |
| `Loikka.Infrastructure` | Core, SQLite, ProtectedData | Database, migration, restoration, managed file cleanup, OAuth, Drive, encrypted journal |
| `Loikka.Tests` | Core, Infrastructure, MSTest | Domain and infrastructure tests with synthetic data |
| `Loikka.UiTests` | MSTest; links the app's `NativeImageCodec.cs` | Windows codec tests; does not reference or launch the WinUI app as part of `dotnet test` |

Package versions are centralized in [Directory.Packages.props](Directory.Packages.props):

| Package | Version | Use |
| --- | --- | --- |
| Microsoft.WindowsAppSDK | 2.7.2 | WinUI controls, windowing, modern pickers, Windows App SDK runtime |
| Microsoft.Windows.SDK.BuildTools | 10.0.28000.3231 | Windows build tooling for the app |
| Microsoft.Data.Sqlite | 11.0.1 | Parameterized SQL, transactions, SQLite backup API |
| System.Security.Cryptography.ProtectedData | 11.0.1 | Windows current-user DPAPI token protection |
| QRCoder | 1.10.0 | Phone pairing QR code |
| MSTest | 4.5.3 | Both .NET test projects |

The declared Windows build-tools package version and target Windows API version are different settings. The minimum supported OS is separately declared as `10.0.22000.0`. No ARM64 or x86 build configuration is defined.

All projects enable nullable reference types and implicit usings. The main test project explicitly sets `LangVersion` to `latest`; other project files do not pin a language version. Do not turn the currently installed compiler's default into an undocumented permanent requirement. The app permits unsafe code, but its native integration primarily uses WinRT/Windows App SDK APIs.

### Framework facilities and intentionally absent frameworks

| Concern | Implementation |
| --- | --- |
| UI state | Page fields, local closures, control values, and materialized model lists |
| Binding | A small number of XAML data templates with ordinary `Binding`; most content built in C# |
| Composition | Constructors and `AppSession`; no DI container |
| Database mapping | Handwritten SQL and row readers; no Entity Framework |
| Networking | `HttpClient`, HTTP request/response objects, JSON; no Google client SDK |
| Serialization | `System.Text.Json`; `LegacyJson.Options` centralizes domain JSON behavior |
| Cryptography | DPAPI, SHA-256, random bytes, constant-time OAuth state comparison |
| Charts | Custom `NativeChart` using WinUI drawing primitives and text |
| Images | `Windows.Graphics.Imaging`, `BitmapImage`, native file pickers |
| Logging | Local UI errors, test evidence, migration reports; no centralized logging or telemetry library |
| Interop | WinRT windowing/imaging; no production application P/Invoke declarations found |

There are no CommunityToolkit, MVVM Toolkit, messaging-bus, third-party chart, WebView2 application, or backend SDK integrations in the examined implementation. User32 P/Invoke occurs in the PowerShell acceptance harness's inline C#, for owned-window geometry, DPI, focus, and input validation.

### Development-only tools

[.config/dotnet-tools.json](.config/dotnet-tools.json) pins `dotnet-sonarscanner` 12.0.0 and `dotnet-coverage` 18.12.0. Node runs independent synthetic SQLite fixture tests and acceptance-harness probes; no npm application or package dependency tree is present. NSIS compiles the installer. Several quality wrappers delegate to an external Windows-check checkout and are not self-contained.

Self-contained publishing supplies the .NET/Windows App SDK runtime files and native SQLite dependency such as `e_sqlite3.dll`. Supported image decoding still depends on Windows codec behavior. Successful fixture decoding does not establish support for every possible image of the same extension.

## 3. Architecture and application lifecycle

### Component relationships

```mermaid
flowchart TD
    App["App.OnLaunched"] --> Window["MainWindow"]
    Window --> Session["AppSession: operation and dialog gates"]
    Window --> Pages["Eight pages + AthleteDetailPage"]
    Pages --> Controls["Ui helpers / ResultInput / NativeChart / PhotoViewer"]
    Pages --> Session
    Pages --> Rules["Loikka.Core rules and models"]
    Session --> DB["LocalDatabase"]
    Pages --> Files["NativeFiles + NativeImageCodec"]
    Files --> Media["Managed originals and thumbnails"]
    DB --> SQLite["loikka.db"]
    Session --> Preferences["native-preferences.json"]
    Pages --> Cloud["SettingsPage cloud commands"]
    Cloud --> Backup["DriveBackupService"]
    Backup --> Drive["DriveClient"]
    Drive --> OAuth["GoogleOAuthClient"]
    OAuth --> Tokens["WindowsTokenStore / DPAPI"]
    Drive --> Google["Google HTTPS APIs"]
    Backup --> Restore["SnapshotRestoreService"]
    Pages --> Migration["LegacyMigrationService"]
    Migration --> Restore
    Restore --> SQLite
```

### Startup and activation

Sources: [App.xaml.cs](native/Loikka.App/App.xaml.cs), [MainWindow.xaml.cs](native/Loikka.App/MainWindow.xaml.cs), [AppSession.cs](native/Loikka.App/Services/AppSession.cs).

1. `App` sets the primary language override to Finnish and initializes application resources.
2. `App.OnLaunched` obtains the first matching `--data-root` argument. Release builds may fall back to `%LOCALAPPDATA%/Loikka.Native.Beta`; Debug builds require an explicit root.
3. It creates and activates one `MainWindow`. The window contains a custom native title bar, navigation, startup status, and a page host.
4. `WindowLoaded` establishes initial window sizing and subscribes to XAML-root scaling changes.
5. It requires a fully qualified root and rejects using the legacy `%APPDATA%/com.loikka.app` directory or a descendant directly.
6. It acquires an exclusive sibling `<data-root>.instance.lock` file. This protects a root even when restoration renames the root itself. It is not a global single-instance activation service: different roots can have separate processes.
7. `SnapshotRestoreService.RecoverAsync` resolves an interrupted restore journal before normal data access.
8. The window creates an AppSession. LocalDatabase.InitializeAsync creates the root if needed and checks or initializes the database.
9. The session loads preferences, initializes goal celebrations and starts the sync timer. The window enables navigation and opens the dashboard.

A startup exception stops the progress indicator and displays an error. There is no implemented global crash reporter or dedicated startup retry workflow. No custom protocol activation, file-association activation, secondary-window manager, or activation forwarding was found.

### Navigation and application state

`MainWindow.Navigate` assigns a newly constructed page to `RootFrame.Content`. It does not use a cached navigation stack or `Frame.Navigate`. The destinations are Dashboard, Athletes, Results, Calendar, Statistics, Goals, Photos, and Settings.

`AthleteDetailPage` is implemented in `AthletesPage.cs`. Navigation may pass an athlete and an optional discipline selection. It has explicit return navigation. Switching away and back generally recreates pages and resets page-local filters. Selecting the already-selected Athletes navigation item can still return from a detail view.

There are no view-model classes or observable entity collections. Domain records are mutable data carriers. Pages request lists, assign control sources, and rebuild content after actions. A new feature should fit this architecture unless a broader change is expressly authorized.

### Operations, dialogs, and threading

`AppSession.Run<T>` serializes application data operations with a semaphore and executes the delegate through `Task.Run`. This keeps SQLite and file work off the UI thread and provides a single local operation queue for the window. Awaiting page methods normally resume on the WinUI synchronization context; there is no explicit `DispatcherQueue` orchestration layer. Journal synchronization works outside this queue. It uses `AppSession.HoldDataRoot<T>`, and a restore or a migration activation uses `AppSession.ReplaceDataRoot<T>`, so the data root is never replaced during a synchronization.

A separate modal semaphore serializes `Edit`, `Confirm`, `Notify`, and `ShowContent`. `Edit` uses a dialog deferral during asynchronous save, disables the primary action while saving, and leaves validation failures in an inline error state. Confirmation defaults to cancel. `DialogOpen` prevents window shortcuts from firing through a dialog.

`NativePage` provides a header, command bar, body, error InfoBar, `Load`, `Refresh`, and action/error helpers. Loaded/unloaded events set `Active`; a refresh generation counter suppresses obsolete error handling. Individual page loaders check `Active` before drawing, but successful draws are not generally guarded by the refresh generation. This distinction matters for overlapping refreshes.

The session lifetime token cancels queued operations and preference I/O, but cancellation is not passed into every database delegate. Navigation does not cancel all local work. Settings owns a cloud cancellation source and HTTP client; leaving that page cancels its cloud work.

### Save flow

```mermaid
sequenceDiagram
    actor User
    participant Form as ResultEditor / ResultForm
    participant Session as AppSession
    participant DB as LocalDatabase
    participant Rules as Domain rules
    participant Disk as SQLite
    User->>Form: Edit fields and save
    Form->>Form: Parse, validate, confirm destructive status change
    Form->>Session: Run database operation
    Session->>DB: SaveResultAsync or SaveCombinedResultAsync
    DB->>Disk: Begin transaction
    DB->>DB: Validate relationships and persist rows
    DB->>Rules: Recalculate affected record groups
    DB->>Disk: Update medal links and goal achievement
    DB->>Disk: Commit
    DB-->>Form: Saved
    Form->>Session: Close dialog / check new goal celebrations
    Form-->>User: Refresh current view or show error
```

### Shutdown and recovery ownership

AppSession.DisposeAsync cancels queued work and waits for tracked operations to finish before the window releases the instance lock.

Database connections are operation-scoped with pooling disabled. The Drive restore flow therefore has no long-lived database connection to close and passes no release/reopen callbacks; `SnapshotRestoreService.RestoreSnapshotAsync` still accepts them for callers that own persistent handles. Restoration has its own journal and retained-root recovery; ordinary exceptions do not automatically trigger database rollback beyond the transaction containing the failed write.

### Device synchronization

[AppSession.Sync.cs](native/Loikka.App/Services/AppSession.Sync.cs) schedules synchronization on local writes and every ten seconds while linked and active. Pausing, a pending conflict or an open dialog prevents automatic sync. [JournalSync.cs](native/Loikka.Infrastructure/Database/JournalSync.cs) checks the remote revision even while idle. After a settled read it can skip rebuilding the journal if the local generation, database timestamp and cached media metadata still match and no WAL is present. A missing profile file prevents this shortcut.

[LocalDatabase.Sync.cs](native/Loikka.Infrastructure/Database/LocalDatabase.Sync.cs) maps local IDs to shared keys and merges changes against the last shared state. It rechecks local edits before committing. The [Worker](sync/worker.mjs) stores encrypted versions and media parts. A media HEAD request checks existence without reading the payload.

## 4. Complete feature inventory

### Dashboard

Source: [DashboardPage.cs](native/Loikka.App/Pages/DashboardPage.cs).

The dashboard previews up to two athletes, four recent results, two upcoming competitions and two active goals. An empty database opens with options to add an athlete or import data.

Navigation buttons open the full pages; a recent result opens the relevant athlete detail and discipline. A competition that began before today is not considered upcoming even when its end date is still in the future.

### Athletes and athlete details

Source: [AthletesPage.cs](native/Loikka.App/Pages/AthletesPage.cs), including `AthletesPage`, `AthleteEditor`, and `AthleteDetailPage`.

The athlete list shows a native portrait, name, age/series, club, and result count. Add/edit dialogs require trimmed names, provide existing club suggestions, and select a birth year. The ordinary year range starts at 2005 and ends at the current year; an existing out-of-range value is retained in the editor. New athletes default to a birth year corresponding to age ten and gender T. Existing gender values are preserved.

Profile image selection supports JPEG, PNG, GIF, and WebP extensions. The editor supports preview, cancel, and clear. A new original is staged under managed profile storage and removed if saving fails. Replacing a profile does not delete the previous original.

The detail screen provides:

| Tab/surface | Behavior |
| --- | --- |
| Header | Portrait, athlete metadata, result/event/record/medal summaries; edit and confirmed delete |
| Records | Personal and season record rows; event links open the result view |
| Results | Athlete-specific results, discipline and season filtering, result editing |
| Medals | Medal history with discipline/season/competition filtering |
| Progress | Event-specific progress chart and comparisons, created when needed |
| Goals | Athlete goals and add-goal action |
| Portrait viewer | Uses the shared viewer with a synthetic non-deletable photo model |

Deleting an athlete removes related database entities according to foreign keys and explicit photo-row cleanup. Physical original images are intentionally retained; deletion is not complete erasure of that athlete's historical media.

### Results, editing, and combined events

Source: [ResultsPage.cs](native/Loikka.App/Pages/ResultsPage.cs), `ResultEditor`, and its `ResultForm`; [ResultInput.cs](native/Loikka.App/Controls/ResultInput.cs).

The list filters by athlete, event, result type, season and age category in the result year. The default order is descending date then descending ID. Other column sorts retain this tie order. Paging selects seven results before formatting their rows. A confirmed bulk deletion runs in one transaction.

Rows expose OE/KE/SE record markers, skill marks when available, wind, placement/medal information, training status, combined-event linkage, breakdown, and notes. OE means personal best, KE season best, and SE national record in the Finnish UI. SE is a manually stored flag, not a live federation check.

The result editor filters disciplines by age and preserves existing selections. RecordRules.MeasuresWind controls wind input for current and legacy event names. Throws show equipment weight. Hurdles show height and spacing.

Statuses are `valid`, `nm`, `dns`, `dnf`, and `dq`; legacy null status is supported. Normal valid entry requires a positive value. Optional numbers are parsed with Finnish decimal conventions and invariant alternatives; finite values and relationship/date constraints are checked again by infrastructure. Record and skill previews update from the editor's current values.

Changing a previously valid result to an invalid status requires an inline confirmation before clearing its numeric result and placement. Stored invalid values become zero. Canceling that confirmation preserves the original values.

New combined events use event IDs 31–34 and 63 for three-, four-, five-, seven- and ten-event forms. Users supply sub-event performances and points; there is no official points calculator. The parent contains the summed entered points and a serialized `SubResults` string. Child result rows separately reference the parent through `CombinedEventId`. `SaveCombinedResultAsync` saves the family transactionally.

Existing combined parents and children open read-only. The ordinary save path rejects changes to them. Family updates use SaveCombinedResultAsync.

### Calendar and competition planning

Source: [CalendarPage.cs](native/Loikka.App/Pages/CalendarPage.cs).

The calendar uses WinUI `CalendarView`, Finnish presentation, and Monday as the first day of the week. Each covered day of a multi-day competition receives density information, capped at ten indicators per day. The adjacent list can show upcoming competitions or the selected day. Selecting a day switches away from the upcoming-only mode.

Competition dialogs require a name and valid start date; an end date cannot precede the start. Location, address, level, custom level, and notes are optional. Athletes can be selected as participants, with planned disciplines filtered by age in the competition year. Existing selections and supported legacy values are preserved through editing.

SaveCompetitionAsync updates the participant list in the same transaction and preserves retained participant IDs for synchronization. Planned disciplines use a JSON array. Reminder fields are stored without scheduling a notification.

### Statistics and athlete progress

Source: [StatisticsPage.cs](native/Loikka.App/Pages/StatisticsPage.cs), [StatisticsRules.cs](native/Loikka.Core/Rules/StatisticsRules.cs), and the progress tab in `AthleteDetailPage`.

Statistics selects an athlete, then an event for which eligible results exist, then a season. It shows best, average, count of competition-result rows, improvement relative to the immediately preceding calendar year, a chronological chart with a personal-best reference, and up to four years of season comparison. The competition count is not a count of distinct competition names.

The athlete progress tab has separate legacy-compatible eligibility rules, including empty status values and positive values for its plotted series. Its improvement is the directional difference between first and last chronological results, not the difference between first and personal best.

Statistics separate comparable series by training, equipment and hurdle settings. Goals use discipline-wide targets. Absolute change uses the previous season best. A zero previous best leaves percentage change undefined.

### Goals and celebrations

Sources: [GoalsPage.cs](native/Loikka.App/Pages/GoalsPage.cs), [GoalRules.cs](native/Loikka.Core/Rules/GoalRules.cs), [GoalCelebrations.cs](native/Loikka.App/Services/GoalCelebrations.cs).

The goals page filters by athlete and status, ranks goals by progress and supports confirmed bulk deletion. The all view includes active, achieved and abandoned goals.

The main page has no edit or abandon command. Saving an active goal checks existing results for the earliest qualifying date. Deadlines do not restrict eligibility. A recorded achievement survives deletion of a supporting result.

GoalCelebrations records acknowledged IDs in preferences. Initialization marks historical achievements as seen. A qualifying result or a new goal already met by existing results can trigger an in-app dialog.

### Gallery and photo viewer

Sources: [PhotosPage.cs](native/Loikka.App/Pages/PhotosPage.cs), [NativeFiles.cs](native/Loikka.App/Services/NativeFiles.cs), [PhotoViewer.cs](native/Loikka.App/Controls/PhotoViewer.cs).

The gallery supports adding images, owner selection, event captions, filtering, extended selection, reassignment, and confirmed deletion. The database supports athlete, result, and competition owners. The current add/reassign UI offers athlete and competition ownership.

Athlete filtering includes directly owned photos and competition photos for competitions that list the athlete as a participant. It does not infer athlete ownership through a result-owned photo. Other filters include competition and creation year. Selection is retained by photo ID while the filtered list is rebuilt.

Original image bytes are copied unchanged. A PNG thumbnail with a maximum side of 300 pixels is generated using native decoding with orientation and color management. Stored metadata includes source dimensions and size. The viewer attempts the original; gallery presentation can fall back appropriately when thumbnails are unavailable.

`PhotoViewer` overlays the main window, provides previous/next with wrapping, a clamped numeric position input, captions, keyboard handling, and optional deletion. Escape or clicking the backdrop closes it. Navigation and the title bar are disabled while open; focus is cycled within the viewer and restored afterward. Profile viewing disables deletion. There is no custom zoom, crop, rotation, or image editor.

A gallery deletion commits all selected rows together, then checks the remaining gallery and profile references before removing any managed files. File deletion happens outside the database transaction.

### Settings, help, and secondary actions

Source: [SettingsPage.cs](native/Loikka.App/Pages/SettingsPage.cs).

Settings provides JSON export/import, legacy migration and activation, searchable offline help, phone pairing and sync controls, Google account connection/disconnection, selectable Drive upload/restore, backup listing/deletion, and application version information. See the dedicated data and Drive sections for the exact scopes of each operation.

[Assets/Help.json](native/Loikka.App/Assets/Help.json) contains twelve help topics. Search weights title, description, keywords, paragraphs, and list/table content. Matching excerpts and a no-results state are shown. Rendering uses native text controls rather than HTML.

Window shortcuts use keys 1–8 for destinations and Ctrl+U for the current page's add action. Shortcuts are guarded for dialogs, the viewer, and common text/selection/date input controls. There is no general command-routing framework or user-configurable shortcut editor.

## 5. Domain rules and result processing

### Event catalogue and age classification

[DisciplineCatalog.cs](native/Loikka.Core/Data/DisciplineCatalog.cs) loads embedded [DisciplineData.json](native/Loikka.Core/Data/DisciplineData.json). The database seeds the original 54 identities in `DatabaseSchema.Sql`. IDs 55–63 are available in memory and inserted when first referenced by a result, goal or medal. The original 54 are listed below.

| Category key | IDs | Count |
| --- | --- | --- |
| `sprints` | 1–7 | 7 |
| `middleDistance` | 8–12 | 5 |
| `longDistance` | 13–15 | 3 |
| `hurdles` | 16–21 | 6 |
| `jumps` | 22–25 | 4 |
| `throws` | 26–30 | 5 |
| `combined` | 31–34 | 4 |
| `walking` | 35–41 | 7 |
| `crossCountry` | 42–46 | 5 |
| `relays` | 47–53 | 7 |
| `other` | 54, Cooper | 1 |

IDs 55–63 include new hurdles, steeplechase, cross-country, relay and road events plus the ten-event combined form. IDs remain stable. Combined values display as points. Cooper distances and changes display in whole metres.

[AgeRules.cs](native/Loikka.Core/Rules/AgeRules.cs) uses the event year minus the birth year. Profiles use the current year. Each T/P age through 15 has its own category. At ages 16–17, 18–19, 20–22 and 23+ the categories are N/M17, N/M19, N/M22 and N/M respectively.

### Personal and season records

[RecordRules.cs](native/Loikka.Core/Rules/RecordRules.cs) provides validity, grouping, recalculation, and new-best checks. Eligible rows have null or valid status and valid numeric/date data. Only positive competition results qualify. The UI recalculates personal and season flags in memory, including historical records.

For the wind-sensitive sprint/hurdle/long/triple-jump events, wind over 2 m/s disqualifies a record when the athlete is at least fourteen in the result year. The implementation matches current and legacy event-name spellings. From 2027 this also applies to younger athletes, and outdoor wind-sensitive events at ages 12–13 require a reading.

Record groups distinguish athlete and discipline, plus nullable equipment weight for throws and nullable hurdle height for hurdles. Hurdle spacing is also part of the grouping. Null equipment/height is distinct from a concrete value.

Recalculation chooses the direction specified by the discipline, then breaks ties by earliest date and lowest ID. It assigns one personal-best flag per group and one season-best flag per group/year. A tied value is not a strictly new best in the preview path. Model copying preserves other fields and extension data.

Database writes recalculate the old and new affected groups, rather than rewriting every athlete's flags. JSON import and legacy migration intentionally preserve imported historical flags instead of recomputing them.

### Skill marks

[SkillLimits.cs](native/Loikka.Core/Data/SkillLimits.cs) loads [SkillData.json](native/Loikka.Core/Data/SkillData.json). It selects the legacy table for years before 2026 and the newer table for 2026 onward. The newer table covers 94 events per gender across ages 8–13. An unavailable threshold produces no mark; it does not fall back to an older year's table.

Sources and time interpretations are in [SKILL_LIMITS.md](docs/SKILL_LIMITS.md).

### Goals, statistics, and formatting

`GoalRules` calculates progress in the discipline's better direction. Higher-is-better progress uses best/target; lower-is-better uses an estimated starting value of target × 1.2. Progress is clamped, and remaining distance is directional and non-negative. Zero targets are handled by the rule. Wind, equipment groups, and deadline dates are not achievement constraints.

`StatisticsRules.Season` uses valid results for best/average/count and compares the previous calendar year. `Comparison` returns up to the last four eligible years. `Progress` and `ProgressComparison` retain distinct legacy-compatible rules: the positive-value series accepts empty status, and the all-time badge uses a nonzero-value condition. Consequently malformed negative legacy data may affect that badge even though it is excluded from the plotted series.

[ResultFormatter.cs](native/Loikka.Core/Formatting/ResultFormatter.cs) formats time as seconds/minutes/hours with hundredths, distances according to event/display needs, and combined values as points. Invalid or negative values have defensive display fallbacks. [SegmentedInput.cs](native/Loikka.Core/Formatting/SegmentedInput.cs) handles conversion between integer input segments and stored doubles. Hundredths/centimetres are scaled by 100 except whole-unit forms such as Cooper/points. Fractional input is padded on blur; seconds are bounded when a minutes segment exists. `ResultInput` adds focus movement and keyboard behavior.

## 6. UI and UX implementation

### Shell and visual structure

[MainWindow.xaml](native/Loikka.App/MainWindow.xaml) defines the shell: root grid, native title bar, startup progress/error surface, `NavigationView`, and `Frame`. [App.xaml](native/Loikka.App/App.xaml) supplies WinUI resources, text styles and the reusable data templates. [Monochrome.xaml](native/Loikka.App/Themes/Monochrome.xaml) holds the colour tokens and the control brushes for the Dark, Light and HighContrast themes.

Most pages and forms are built in C#, through the shared `Ui` helper in [NativePage.cs](native/Loikka.App/Pages/NativePage.cs). There is no separate page-XAML/view-model pair for each feature and no additional design-system package.

| Element | Source-defined convention |
| --- | --- |
| Page structure | Heading and command bar above a scrollable stack of content |
| Main spacing | Page padding 16/12/8/0 with an 8–16 content margin; content spacing 16 |
| Forms | Stacked labelled fields; common minimum width 280 and maximum width 600 |
| Typography | System font; body 16, supporting text 14, row title 16 semibold, section heading 20, page heading 28 bold; results bold with tabular figures |
| Athlete portrait | Square photo tile (236 in lists, 176 in the profile, radius 16); the logo's track curves when there is no photo |
| Gallery template | Square image of 208 with radius 12 |
| Lists | Extended selection where bulk actions exist; common maximum height 600 |
| Charts | Canvas-based drawing, initial height 260 and minimum width 200; accessible text/details alongside the plot |
| Icons | Native symbol icons and catalogue metadata; no bundled custom font family |

The look matches the Android app (`ui/theme/Theme.kt` there): black and white surfaces without cards, a hairline below each row, inverted primary buttons and selections, and colour only in medals and errors. All values live in `Themes/Monochrome.xaml`. Code reads them with `Ui.Brush`, which uses the theme of the main window; the open page is redrawn when the theme changes, except Settings. `MainWindow.ApplyTheme` is the only place that sets the theme. The saved choice is read once without locking before the window opens and again with the other preferences. The WinUI `TitleBar` colours the caption buttons for the Windows theme, so `ColorCaptionButtons` sets them again after it. Dialogs must be created with `Ui.Dialog`, because a popup resolves control resources outside the page tree. The high-contrast dictionary maps every token to a system colour, but that mode has not been verified at runtime. Metadata is separated by layout or a comma, never by a middle dot, bullet or vertical bar. The existing visual language should be preserved unless visual changes are requested.

### Window size, scaling, and adaptation

`MainWindow.ApplyWindowSize` requests an initial effective client area of 1200 × 800 and a preferred minimum of 800 × 600. It converts through `XamlRoot.RasterizationScale`, accounts for non-client frame size, and clamps to the display work area. A small work area can constrain those preferred dimensions. Scaling changes update sizing constraints; they are not a persisted window-position system.

WinUI navigation adapts through its native control behavior. Pages rely on native layout, scroll viewers, form width bounds, and list sizing rather than custom responsive breakpoints. No saved window bounds, per-monitor layout preference, or mobile layout was found. DPI correctness needs the owned-window acceptance harness and visual checks; it was not demonstrated by the documentation run.

### Accessibility, keyboard, and focus

The code assigns automation IDs to navigation, page headings, lists/items, editor fields, dialog actions, and chart labels. Headings use an accessibility heading level. Charts expose descriptions/values through native text rather than relying solely on painted geometry.

Content dialogs are tied to the current XAML root. The viewer has a dedicated automation peer, restores focus on close, and cycles Tab focus inside the overlay. Navigation/title-bar interaction is disabled while it is open. Extended-selection lists distinguish modified clicks from normal item opening; Escape and background interactions clear selection in supported lists.

The shell's shortcut filter excludes common editing controls and active modal/viewer states. Modifier handling is implemented directly in the key handler rather than by a general accelerator registry; do not infer all combinations are suppressed without checking that handler.

These are accessibility mechanisms, not proof of spoken Narrator output, full keyboard reachability, correct contrast, or large-text usability. Those checks remain unrun for this revision.

### Custom controls and state surfaces

| Component | Implementation details |
| --- | --- |
| `ResultInput` | Native segmented numeric fields; discipline-dependent unit/value interpretation and keyboard focus movement |
| `NativeChart` | Line/bar modes, labels, point descriptions, record flags, optional personal-best reference; redraws on load/size changes |
| `PhotoViewer` | Window-root overlay, original image, toolbar, focus management, error caption and delete integration |
| `NativePage` | Shared error InfoBar, empty-state helpers, refresh/action exception handling |
| `AppSession.Edit` | Save deferral, disabled save during work, inline validation error, optional deletion |

Startup has an explicit progress indicator. Pages provide empty states for absent data and local errors for failed actions. Cloud operations expose status/failure information, including partial transfer information. There is no uniform global skeleton-loading layer.

No custom storyboard/animation system was found. Built-in WinUI control transitions may still occur.

### Localization

The application selects Finnish. [Strings/fi-FI/Resources.resw](native/Loikka.App/Strings/fi-FI/Resources.resw) contains the eight navigation labels, while most remaining UI text is hardcoded Finnish in C#. `Ui.Finnish` controls relevant display formatting; persisted dates and SQL/JSON values use stable formats. There is no runtime locale selector or complete multi-language resource set.

The NSIS installer has Finnish and English language support independently of the application's language. Translation work would require inspecting both resource-based and code-based strings.

## 7. Models, database, and local files

### Domain models and DTOs

All principal domain types live in [native/Loikka.Core/Models](native/Loikka.Core/Models). They are mutable sealed records with long IDs. Dates and timestamps are strings; optional metadata uses nullable properties. Records that JSON export and import use carry `JsonExtensionData` through `AdditionalData`.

| Type | Principal fields and meaning |
| --- | --- |
| `Athlete` | Names, birth year, gender, club, profile photo path, created/updated timestamps |
| `Discipline` | Stable ID, short/full name, category, unit, better direction |
| `Result` | Athlete/event/date/value/type; competition metadata; placement/notes; three record flags; wind/status/equipment/hurdles; serialized sub-results and optional parent ID |
| `Competition` | Name, inclusive start/end dates, location/address/level/notes, reminder metadata |
| `CompetitionParticipant` | Competition and athlete IDs; optional list of planned event IDs |
| `Goal` | Athlete/event target, optional deadline, status, achieved/created timestamps |
| `Medal` | Athlete, medal type, optional result/competition/event links, denormalized event/competition/location/date text |
| `Photo` | Polymorphic owner, original/thumbnail paths, original filename, dimensions/size, caption and creation time |
| `ExportData` | Version, export timestamp, athletes/results/competitions/goals/medals, extension data |

Additional transfer types include `SeasonStatistics`, `SeasonComparison`, and `ProgressStatistics` in `StatisticsRules.cs`; `ChartPoint` in `NativeChart.cs`; `NativeImageInfo` in `NativeImageCodec.cs`; and `MigrationReport` in `LegacyMigrationService.cs`.

[DriveModels.cs](native/Loikka.Infrastructure/GoogleDrive/DriveModels.cs) defines `StoredTokens`, `AuthStatus`, `OAuthClientConfiguration`, `ITokenStore`, `DriveBackup`, `CloudPhoto`, `LocalPhoto`, `DriveSelection`, `DriveTransferReport`, `DriveException`, and `DriveTransferException`. Internal `DriveManifest`/`DriveManifestEntry` records describe snapshot integrity and media membership. `StoredTokens.ToString` deliberately hides credential values.

### Database schema and relationships

The authoritative fresh schema is [DatabaseSchema.cs](native/Loikka.Infrastructure/Database/DatabaseSchema.cs). It creates eleven application tables, plus SQLite's internal sequence table:

| Table | Key structure, constraints, and lifecycle |
| --- | --- |
| `athletes` | Auto-increment ID, required names/birth year, gender T/P; timestamp update trigger |
| `disciplines` | Stable ID, unique name, eleven allowed categories, time/distance unit, better direction |
| `results` | Athlete CASCADE, discipline RESTRICT; optional combined parent CASCADE; type/status/competition-level checks |
| `competitions` | Dates, descriptive metadata and inactive reminder settings |
| `competition_participants` | Athlete/competition CASCADE; unique athlete/competition pair; planned event IDs as JSON TEXT |
| `goals` | Athlete CASCADE, discipline RESTRICT; active/achieved/abandoned status |
| `medals` | Athlete CASCADE; result/competition/discipline SET NULL, retaining denormalized history |
| `photos` | Owner type check and numeric owner ID; no polymorphic foreign key |
| `sync_status` | Singleton ID 1; notConfigured/synced/pending/error; currently dormant |
| loikka_sync | Created on first sync. Stores the revision, ID mapping and baseline. |
| `notes` | Content, optional athlete SET NULL, pinned and timestamps; retained compatibility data |
| `_migrations` | Version primary key, description, applied timestamp |

```mermaid
erDiagram
    ATHLETES ||--o{ RESULTS : owns
    DISCIPLINES ||--o{ RESULTS : classifies
    RESULTS o|--o{ RESULTS : combined_parent
    ATHLETES ||--o{ GOALS : owns
    DISCIPLINES ||--o{ GOALS : targets
    ATHLETES ||--o{ COMPETITION_PARTICIPANTS : participates
    COMPETITIONS ||--o{ COMPETITION_PARTICIPANTS : contains
    ATHLETES ||--o{ MEDALS : owns
    RESULTS o|--o{ MEDALS : optional_link
    COMPETITIONS o|--o{ MEDALS : optional_link
    DISCIPLINES o|--o{ MEDALS : optional_link
    ATHLETES o|--o{ NOTES : optional_link
```

Photos are omitted from the FK diagram because their owner relationship is application-enforced. `SavePhotoAsync` checks that the owner exists. Deletion methods explicitly clean associated photo rows.

Indexes cover result athlete/event/date, combined athlete/event and personal-best lookups, combined parents, goals by athlete/status, medals by athlete, competition dates, both participant relationships, photo owner, and note athlete/pinned fields.

A new database records one `_migrations` row: version 20 with `native_schema20_baseline`. It does not manufacture a history of migrations 1–19. Normalized historical databases retain their original migration history and receive a separate `_native_migrations` marker.

### Data access and validation

`LocalDatabase` is split across [LocalDatabase.cs](native/Loikka.Infrastructure/Database/LocalDatabase.cs), [LocalDatabase.Rows.cs](native/Loikka.Infrastructure/Database/LocalDatabase.Rows.cs), and [LocalDatabase.ImportExport.cs](native/Loikka.Infrastructure/Database/LocalDatabase.ImportExport.cs).

Each operation opens a connection with foreign keys enabled and pooling disabled. There is no explicitly configured WAL strategy or custom busy timeout. SQL values are parameterized. Dynamic table/column identifiers come from internal code-defined call sites, not arbitrary UI strings.

Private upsert code uses `ON CONFLICT DO UPDATE` rather than delete/reinsert semantics. This preserves dependent rows and excludes `created_at` from normal updates. Row readers map snake_case columns to model properties. Timestamps use UTC-compatible stable text; dates use ISO calendar form.

`InitializeAsync` creates a fresh database transactionally or validates an existing database. `VerifySchemaAsync` checks supported version/normalization markers, expected column type/nullability/key signatures, foreign-key signatures, required discipline-category compatibility, absence of recognizable incomplete migration tables, and SQLite integrity.

Startup and restore both run integrity_check and foreign_key_check. Schema validation does not compare every index, trigger, default or CHECK expression.

### Write consistency

`SaveResultAsync` validates combined-parent relationships, persists the result, maintains linked medal behavior, recalculates affected record groups, and evaluates active goals in one transaction.

Valid competition placements 1–3 create/update an automatic medal. A later ineligible placement/status detaches the medal from the result instead of necessarily erasing historical medal data. Deleting a result similarly uses SET NULL for medal links.

`SaveCombinedResultAsync` validates the parent and same-athlete children, removes missing children, writes the family, and updates related derived state transactionally. Cycles and invalid parent/athlete relationships are rejected.

Bulk deletion of results, goals, competitions or photos and reassignment of photos each use one transaction per selection. Deleting a competition removes its participant and photo rows and retains medal history. Only explicit gallery deletion checks and removes unreferenced managed files after commit.

### Files and preferences

Typical active-root contents:

```text
<data-root>/
  loikka.db
  native-preferences.json
  google-tokens.dpapi
  loikka-owner.dpapi                # Local device identity when linked
  sync-paused                       # Presence pauses automatic sync
  photos/<owner-type>/<owner-id>/<generated-name>.<extension>
  photos/thumbnails/<generated-name>.png
  profile_photos/athlete_<id>_<generated-name>.<extension>
  backups/pre-import-<timestamp-and-unique-id>.db
  migration-snapshot/                 # When this root was migrated
  migration-report.json               # When this root was migrated
```

Sibling paths may include `.instance.lock`, `.restore-journal.json`, retained `.rollback-<id>` roots, migration staging/legacy roots, and temporary Drive upload/restore roots. Exact names are generated by the relevant service; these directories must not be deleted based solely on their suffix before checking their recovery role.

`AppSession` reads preferences as `Dictionary<string, JsonElement>`. Writes use a temporary file followed by replacement.

| Preference key | Stored value and use |
| --- | --- |
| `loikka-celebrated-goals` | Array of goal IDs already acknowledged by celebration handling |
| `loikka-backups-expanded` | Boolean controlling backup-section expansion |
| `loikka-theme` | `device`, `light` or `dark`; missing or unknown means `device` |
| autoSyncEnabled | Preserved legacy preference. The journal uses the separate sync-paused file. |

[NativePreferences.cs](native/Loikka.Infrastructure/Preferences/NativePreferences.cs) preserves a recovery copy when repairing malformed preferences.

Managed images preserve originals. Native thumbnails are derived PNG files. Explicit photo deletion checks remaining references and managed path containment, including reparse-point ancestors, through [ManagedPhotoFiles.cs](native/Loikka.Infrastructure/Photos/ManagedPhotoFiles.cs).

Profile replacement, owner deletion, pre-import snapshots, and retained restore roots do not have an automatic retention/pruning policy. Drive's local media inventory enumerates managed physical files, including retained/orphaned originals, rather than only rows currently visible in the database.

### Caching and serialization

Embedded catalogue/skill data is reused in memory. Pages keep loaded snapshots for filtering and charting, and the session keeps preference/celebration state. There is no persistent query cache or HTTP response cache.

`LegacyJson.Options` uses camelCase output, case-insensitive property matching, and indented serialization. Model extension data preserves unknown JSON during model-level round trips. The database import boundary deliberately rejects unknown extension data because it cannot persist arbitrary fields safely. These are different guarantees.

## 8. Import, migration, and restoration

### Choose the correct mechanism

| Mechanism | Contents | Merge/replace behavior | Important exclusions |
| --- | --- | --- | --- |
| JSON export/import | Athletes, results, competitions, goals, medals | ID-based upsert; omitted rows remain | Participants, photo rows/files, notes, settings, sync state, catalogue, arbitrary extra tables |
| SQLite snapshot | Complete database through SQLite backup API | Snapshot file; activation is separate | External media/preferences unless separately copied |
| Legacy migration | Validated legacy database, managed media, supported preference bridge | Builds a separate destination, then optional activation | Unsupported versions/structures and arbitrary credential files |
| Drive backup/restore | Selected database and/or selected managed media plus integrity manifest | Staged database replacement and selected file overlay | No two-way reconciliation or automatic settings cloud backup |

### JSON flow

`ExportAsync` reads the five collections in a transaction and emits format version `1.0.0` and an export timestamp. `ExportFileAsync` serializes that data to a selected file. Profile path strings may appear, but image bytes do not.

Settings previews entity counts and asks for confirmation before importing. `ImportFileAsync` requires the expected top-level collections, and `ImportAsync` validates the data before writing: supported version, positive/unique identities, known enum/status values, finite numeric/date data, entity references, combined-event parent relationships/cycles, and unsupported extension data.

Reference checks account for both imported rows and valid existing database rows. Import creates a SQLite pre-import snapshot under `backups/`, then performs the upserts in one transaction with deferred foreign-key checking. It does not empty the database, delete omitted rows, or recompute historical record flags. An imported athlete without a photo path keeps the current photo of the same person, because the Android app exports no photo paths. `AthleteIdentity` decides who the person is, both here and in synchronization. A failed transaction leaves the earlier database state and the pre-import safety snapshot.

Settings imports the validated preview even if the source file changes after confirmation.

### Legacy migration flow

Sources: [LegacyMigrationService.cs](native/Loikka.Infrastructure/Migration/LegacyMigrationService.cs), [HistoricalSchemaNormalizer.cs](native/Loikka.Infrastructure/Migration/HistoricalSchemaNormalizer.cs).

1. Require fully qualified, separate, non-nested source and destination roots. Do not overwrite an unrelated destination.
2. Open the source database read-only and create a SQLite backup for validation/normalization.
3. Reject unsupported old/future schemas, partial migration remnants, incompatible catalogue identities, and invalid foreign keys.
4. For recognized versions 17–19, normalize supported historical schema differences, broaden the recognized category constraint, and seed missing canonical events. Preserve historical migration rows and record the native normalization separately.
5. Fingerprint table contents, including unknown tables/BLOB values and `sqlite_sequence`, with canonical typed data and SHA-256. Track source `data_version` and before/after data/media evidence.
6. Estimate staging space, create a sibling migration stage, and retain an original database snapshot.
7. Copy managed media without flattening nested paths; reject reparse points and verify media hashes.
8. Remap only the known athlete profile/photo original/photo thumbnail path columns when the corresponding file exists. Retain unresolved paths with report exceptions. Preserve timestamps when remapping by handling affected triggers.
9. Import the optional preference bridge `loikka-preferences.json` with format `loikka-preferences`, version 1, and the supported keys. Its values encode JSON. A missing bridge or malformed individual preference yields a report warning; malformed top-level JSON or an unsupported bridge format/version aborts migration. Arbitrary credentials are not copied.
10. Verify the destination against expected normalized fingerprints, schema, integrity, foreign keys, and media evidence. Write `migration-report.json`.
11. Close source access and promote the validated stage to the destination.

The normalizer preserves extra columns, unrelated tables, historical rows, sequence values, and applicable index/trigger definitions. It does not re-run modern record calculations against old results.

The source must remain quiescent. The implementation detects observed changes through snapshots/fingerprints; it does not hold an exclusive lock against every external legacy writer. The UI/runbook's instruction to close the old application remains material.

A validated stage can be resumed after verification. An unvalidated stage is retained for inspection instead of being trusted blindly. A completed matching destination is checked rather than overwritten. The UI separately confirms activation; declining activation retains the migrated copy.

### Journaled activation and rollback

Source: [SnapshotRestoreService.cs](native/Loikka.Infrastructure/Migration/SnapshotRestoreService.cs).

```mermaid
flowchart LR
    Stage["Validate staged DB, schema, integrity, FKs"] --> Prepared["Write prepared journal"]
    Prepared --> Retain["Release handles; rename active root to retained root"]
    Retain --> Journal["Record previous-retained state"]
    Journal --> Activate["Rename stage to active root"]
    Activate --> Reopen["Record activated state; reopen"]
    Reopen --> Complete["Delete journal; retain old root"]
    Prepared -. interruption .-> Recover["RecoverAsync at startup"]
    Journal -. interruption .-> Recover
    Activate -. interruption .-> Recover
```

`RestoreSnapshotAsync` requires absolute, separate roots on the same volume, an existing active root, an acceptable stage, and no competing journal. It validates before releasing handles. Cancellation is honored before the switch; the critical rename sequence is not interrupted at arbitrary cancellation points.

The old root becomes a uniquely named retained sibling. If activation fails, the service attempts rollback. `RecoverAsync` validates journal paths, restores the retained root when the active root is absent, or verifies the existing active database before clearing a journal. It does not silently pick an alternate root when an existing active database fails validation.

Drive restore keeps the local sync identity and pause state. Activating a legacy migration also pauses automatic sync for a linked installation so the user can check the imported data first. The session clears previous conflict choices and reloads the device state under the data root lock.

## 9. Google authentication and Drive integration

### Scope and configuration

Google Drive provides optional manual backup and restore through Google OAuth. Linked devices synchronize encrypted journal data and media through a separate Cloudflare Worker at `loikka.finnvek.com`. The two services use separate credentials.

`SettingsPage` constructs the cloud services lazily. `OAuthClientConfiguration.LoadFromDeploymentDirectory` reads `oauth-client.json` from `AppContext.BaseDirectory`, using Google's installed-application configuration shape: required client ID and optional client secret. The document intentionally includes no credential values. The local token store is under the selected data root.

The requested scopes are:

- `https://www.googleapis.com/auth/drive.file`
- `https://www.googleapis.com/auth/userinfo.email`

These are implementation facts, not proof that a particular Google project, consent screen, or production deployment is configured correctly. Live provider authorization was not exercised.

### Endpoint map

| Endpoint/category | Purpose and implementation |
| --- | --- |
| `https://accounts.google.com/o/oauth2/v2/auth` | System-browser authorization, `GoogleOAuthClient` |
| `https://oauth2.googleapis.com/token` | Authorization-code exchange and refresh |
| `https://www.googleapis.com/oauth2/v2/userinfo` | Optional account email display |
| `https://www.googleapis.com/drive/v3/files` | List/query, folder creation, metadata/media download, deletion |
| `https://www.googleapis.com/upload/drive/v3/files` | Multipart creation and media update |
| IPv4 loopback HTTP callback | Local authorization result only; bounded port range 18089–18093 |

### OAuth and token lifecycle

[GoogleOAuthClient.cs](native/Loikka.Infrastructure/GoogleDrive/GoogleOAuthClient.cs) serializes connection attempts and refreshes separately.

`ConnectAsync` reserves a loopback listener before opening the browser. It generates random state and PKCE verifier values, derives an S256 challenge, and requests offline access with consent. The browser is opened through an injected delegate; production uses shell browser activation.

The flow has a five-minute overall limit. Callback reading has a ten-second bound and an 8192-byte request limit. Parsing accepts the expected GET root query request and Host authority, rejects duplicate query parameters, verifies state with constant-time comparison, and requires a bounded non-empty authorization code. Provider denial and malformed requests become typed failures. The listener is closed on completion/error.

The code exchange includes the verifier and matching redirect URI. Initial connection requires a refresh token. A non-success user-info HTTP response leaves email unset; a transport or parsing exception can still abort connection before tokens are saved. Local database workflows remain independent of Google authentication.

`GetAccessTokenAsync` refreshes when expiry is within sixty seconds or a caller forces refresh. Concurrent refreshes are serialized. A response without a new refresh token preserves the existing one. Drive requests may force one refresh after a 401.

`GetStatusAsync` reports stored authentication state; it does not prove the account is still valid remotely. `DisconnectAsync` deletes local tokens. It does not revoke the Google grant or delete cloud backups.

[WindowsTokenStore.cs](native/Loikka.Infrastructure/GoogleDrive/WindowsTokenStore.cs) uses current-user DPAPI with application entropy, atomic temporary-file replacement, and zeroing of temporary plaintext byte buffers. Managed token strings still exist in process memory. No Windows Credential Manager implementation is used.

### Drive client behavior

[DriveClient.cs](native/Loikka.Infrastructure/GoogleDrive/DriveClient.cs) locates a root folder named `Loikka Backups`. Ambiguous duplicate roots are rejected; read operations do not silently create one.

Listings use explicit requested fields, Drive space, page size 1000, and next-page tokens. Repeated pagination tokens are rejected and file IDs deduplicated. Recursive photo enumeration tracks visited folders to reject cycles. Query-string escaping and file-ID URL encoding are separate operations.

Backup listing selects matching database names and orders by creation time/name. Deletion re-lists membership before deleting a selected backup. It deletes that database object, not its complete media/manifest family.

Downloads and uploads use whole byte arrays. Creation uses multipart upload; existing named media can use PATCH. Duplicate names at the same expected location are errors rather than arbitrary overwrite choices.

Safe GET/PATCH/DELETE requests retry selected network failures, HTTP 408/429/5xx, and quota-related 403 responses. There are up to three attempts with short 100/200 ms delays. The client does not implement Retry-After-based scheduling or jitter. Create operations do not have the same transient retry policy because repeating a create can duplicate remote objects. The one-time 401 refresh handling is separate.

Settings configures a five-minute `HttpClient` timeout and cancels page-owned operations on unload. This is not a five-minute maximum for an entire multi-file backup. There is no resumable upload protocol, transfer cache, background scheduler, or bandwidth limiter.

### Upload, selection, and manifests

[DriveBackupService.cs](native/Loikka.Infrastructure/GoogleDrive/DriveBackupService.cs) serializes transfers. Settings also runs the transfer through the session operation gate, preventing simultaneous ordinary UI database mutations.

`DriveSelection` independently selects database, profile media, and gallery media. A null selected-ID list means all matching files; an empty list means none. Local selection identifiers are local absolute paths; cloud selection identifiers are Drive IDs.

Upload creates a consistent SQLite snapshot when requested. It inventories managed files with reparse/path checks, uses unique timestamped snapshot names, and stores snapshot-specific media paths. Database names follow `loikka_backup_<timestamp>_<unique-suffix>.db`.

A final manifest uses format `loikka-native-drive`, version 1. It records the database ID/hash when present and media IDs, relative paths, SHA-256 values, and sizes. A database-backed manifest is named after the database with `.manifest.json` appended; media-only transfers use a corresponding media manifest.

The manifest is written after successful content transfer and acts as completion/integrity evidence. A native-looking backup without its required manifest is rejected as incomplete. Hashes detect mismatches; they are not cryptographic signatures or application-level encryption.

Failures report the failed item and count already transferred through `DriveTransferException`. Local staging is cleaned, but partial remote objects may remain. There is no all-or-nothing remote transaction.

### Restore scope and activation

`ListRestorePhotosAsync` and `RestoreAsync` resolve a consistent selected scope:

| Selection | Scope |
| --- | --- |
| Explicit backup ID | That snapshot's manifest, even for photo-only restoration |
| No ID, database selected | Latest eligible database backup |
| No ID, photos only | Cloud media library scope |
| Recognized legacy backup without native manifest | Compatibility handling with shared-media limitations and warnings |

Restore validates selected IDs against that scope, rejects unsafe Windows path segments and duplicate normalized destinations, and verifies available manifest hashes/sizes. [DrivePaths.cs](native/Loikka.Infrastructure/GoogleDrive/DrivePaths.cs) rejects traversal, reserved device names, invalid characters, trailing dots/spaces, and paths outside the expected media categories/root.

Each operation rechecks the Drive root and shares its listing and selected manifest within that operation. A photo-only restore snapshots the current local database. A full restore downloads the selected database directly into the stage. Both preserve existing managed media and local preferences and tokens. Selected files overlay the stage. Missing references are reported and ambiguous paths are rejected.

The staged database passes schema, integrity, and foreign-key checks before journaled activation. The previous active root is retained. Unselected current media is preserved. Other files such as earlier local backup/report directories remain available in the retained root but are not necessarily copied into the new active root.

This mechanism is a restore operation, not a conflict-resolving merge between two independently edited databases.

## 10. Security and privacy architecture

### Trust boundaries and implemented safeguards

| Boundary | Safeguards and limits |
| --- | --- |
| UI → database | Field validation, parameters for SQL values, transaction boundaries, FK/check constraints, same-athlete/acyclic combined-result validation |
| Imported JSON → database | Required collections, version/type/reference validation, rejection of unsupported extension fields, pre-import snapshot, atomic write transaction |
| Legacy directory → migrated root | Read-only source access, schema/FK/integrity checks, table/media fingerprints, separate stage, no silent overwrite, path remapping report |
| Staged root → active root | Same-volume/separate-root validation, journal, retained root, startup recovery |
| Google callback → tokens | Loopback binding before browser launch, random state, PKCE S256, exact callback checks, size/time bounds |
| Tokens → disk | Current-user DPAPI, protected representation, temporary-file replacement |
| Drive objects → local media | Scope membership, safe path segments, managed-root containment, duplicate destination rejection, hash/size checks |
| Photo deletion → filesystem | Managed-location checks, reference checks, reparse-point rejection; no unrestricted deletion of an imported absolute path |
| App process → selected data root | Exclusive sibling lock during the window lifetime; legacy-root startup exclusion |

The application has no local sign-in/role system. Windows account and filesystem access control are the local authorization boundary. The code does not add a custom ACL policy to all data files.

Google traffic uses HTTPS through normal .NET TLS/certificate validation. No certificate-validation bypass or custom pinning was found. Plain HTTP is limited to the OAuth loopback callback, not remote Drive transport.

### Sensitive data and retention

Databases, JSON exports, originals, thumbnails, migration reports and rollback roots may contain personal data. Windows DPAPI protects Google tokens and the device recovery code. Drive transfers selected database and media content over HTTPS. Journal sync separately encrypts records and media before transmission.

The implementation preserves originals and rollback data to protect recovery. This also means deleting an athlete or replacing a portrait is not complete data erasure. Old images can still be included when uploading all managed media. Cloud database deletion leaves related manifests/media unless separately addressed.

No automatic retention deadline, secure erasure, anonymization, or consent-record database was found. Confirmation dialogs provide operational consent for destructive/import/restore actions; they do not establish a wider legal consent policy.

### Inputs and filesystem access

There is no executable object deserialization or embedded web page execution. JSON is parsed into explicit models with `System.Text.Json`. SQL identifiers are internal, and user values are parameterized.

NativeFiles.Resolve supports fully qualified legacy paths in existing databases. New JSON imports restrict profile paths to validated relative paths under photos or profile_photos.

Path validation in Drive and migration is substantially stricter than generic legacy image resolution. Do not infer one boundary's guarantees automatically apply to another.

### Diagnostics, processes, and dependencies

UI errors frequently include `Exception.Message`. This helps diagnosis but can reveal local filenames/paths. Migration reports intentionally include provenance, unresolved paths, counts, and hashes. Treat exported diagnostics as potentially sensitive.

No production telemetry uploader or centralized diagnostic logger was found. Sonar analysis is a separate developer workflow requiring explicit external-upload authorization in its script.

Production external process execution is primarily the system browser for OAuth. Build/install scripts run development tooling. The NSIS manifest and publish checks prohibit several sensitive file patterns, but they are not a substitute for inspecting a release payload.

See [Directory.Packages.props](Directory.Packages.props) for package versions.

## 11. Performance, reliability, and resource ownership

### What the code does

- Database/file delegates use the session's serialized worker execution rather than performing the entire operation directly on the WinUI thread.
- Connections, streams, transactions, HTTP responses, and temporary upload/download stages have scoped ownership in the relevant implementations.
- SQLite backup APIs provide database snapshots; copying an actively written database file is not the normal backup mechanism.
- Parameterized queries and relevant indexes support common entity lookups. Many page queries still load whole tables into lists.
- Pages filter, sort, create controls, and draw charts in memory. No SQL paging or incremental data-loading abstraction exists.
- Lists use native controls, but an outer scroll viewer/stack and materialized data mean end-to-end virtualization and large-data behavior cannot be assumed from the control type alone.
- Images use derived thumbnails for gallery presentation while preserving full originals. Full-image viewing, JSON parsing, cloud transfer buffers, and migration fingerprints can still consume memory proportional to input size.
- Drive retries selected requests. Linked devices check for journal changes again after network connectivity returns.

### Reliability tradeoffs and profiling needs

Startup performs recovery, schema/integrity validation, initialization, and preferences before enabling navigation. This favors rejecting uncertain data early; startup latency with large real databases was not measured.

The operation gate avoids competing ordinary writes but also means a long cloud transfer/migration can delay other queued data actions. Not every delegate can be interrupted after it starts. UI control construction and chart drawing still execute on the UI thread and can become expensive for large result sets.

The Active flag protects navigation away from the page. A refresh generation guards error reporting. Successful results on overlapping refreshes can still arrive out of order.

The code has no custom download/image byte-size ceiling or streaming cloud transfer pipeline. The absence of a ceiling is a resource risk for large or malformed inputs, not proof of a denial-of-service vulnerability.

### Resource owners

| Resource | Owner and end of lifetime |
| --- | --- |
| Root lock stream | `MainWindow`; closed with window |
| Operation, root and modal semaphores and lifetime state | AppSession, disposed after tracked operations finish |
| SQLite connections/transactions | Individual `LocalDatabase` or migration operation |
| Cloud client/cancellation | `SettingsPage`; canceled/disposed on unload |
| OAuth listener and accepted client | Connection attempt; bounded callback handling |
| Image decode/encode streams and software bitmap | `NativeImageCodec.CreateThumbnail`; scoped disposal |
| Viewer overlay and focus state | `PhotoViewer`; removed/restored on close |
| Acceptance-test app process | PowerShell harness; only its owned process is closed/terminated |

The repository's workload harness records process memory and elapsed UI-automation operations. Those measurements are not frame-time profiling, a cold-cache benchmark, or a comparison against the legacy application. Historical results must not be generalized to this revision without rerunning the same workload.

## 12. Development, build, packaging, and release

### Prerequisites and configuration

Use Windows with the SDK selected by [global.json](global.json) and compatible WinUI and Windows build tooling.

The solution has Debug/Release and x64 application configuration. The app declares unpackaged deployment, self-contained .NET and Windows App SDK, and disables single-file publishing, trimming, and ReadyToRun. `EnableMsixTooling` is false. There is no MSIX packaging pipeline; use the unpackaged project/executable route.

Important configuration:

| Setting/input | Purpose |
| --- | --- |
| `--data-root <absolute-path>` | Explicit application data directory; mandatory for Debug and recommended for all tests |
| `oauth-client.json` beside deployed app | Optional Google installed-client configuration |
| `SONAR_TOKEN` | Developer analysis authentication; never print or put in documentation |
| `-AllowExternalUpload` | Explicit gate for the Sonar upload script |
| External Windows-check checkout | Shared quality wrappers' implementation |

The Windows client runs unpackaged and uses a local SQLite database. The separate sync service is optional.

### Build and test commands

The repository documents these commands from its root:

```powershell
dotnet restore Loikka.slnx -p:Platform=x64
dotnet build Loikka.slnx -c Release -p:Platform=x64
dotnet test native/Loikka.Tests/Loikka.Tests.csproj -c Release
dotnet test native/Loikka.UiTests/Loikka.UiTests.csproj -c Release
node --test tests/migration/reference-fixture.test.mjs
```

For debugging, select `Loikka.App` with an unpackaged launch target, x64, and a new absolute synthetic data root. Breakpoints in `App.OnLaunched`, `WindowLoaded`, page `Load`, and the relevant service trace the main workflow. Startup errors are shown in the window rather than a centralized log file.

Use a fresh synthetic data root and synthetic credentials for testing.

### Publish output

[docs/WINUI3_NATIVE_RUNBOOK.md](docs/WINUI3_NATIVE_RUNBOOK.md) defines the self-contained publish form:

```powershell
dotnet publish native/Loikka.App/Loikka.App.csproj -c Release -r win-x64 -p:Platform=x64 -p:SelfContained=true -p:WindowsAppSDKSelfContained=true -p:PublishSingleFile=false -p:PublishTrimmed=false -p:DebugSymbols=false -p:DebugType=None -o .native-artifacts/publish/win-x64
```

The app's `IncludeWinUiResourcesInPublish` target ensures the PRI resource is included. Publishing must retain the XAML resource/runtime files, native SQLite library, icon, and offline help. There is no separate installed Windows App Runtime prerequisite implied by the intended self-contained payload, but successful deployment still requires validating the complete output on a supported Windows machine.

### Installer and uninstall

[installer/Build-NativeInstaller.ps1](installer/Build-NativeInstaller.ps1) accepts mandatory publish/output directories, an optional NSIS compiler path, a three-part version defaulting to 1.0.0, and `-ValidateOnly`.

The script verifies output separation, rejects reparse entries, checks required app/runtime/resource files, and rejects sensitive/unwanted filenames such as databases, token/credential files, private-key containers, environment files, and PDBs. It creates a SHA-256 publish manifest and an explicit uninstall file list. `-ValidateOnly` still writes those generated validation artifacts; it is not a pure read-only command. The script does not install NSIS automatically.

[installer/Loikka.Native.Beta.nsi](installer/Loikka.Native.Beta.nsi) defines:

- A per-user, non-admin installation under `%LOCALAPPDATA%/Programs/Loikka.Native.Beta`.
- A minimum Windows build 22000 check.
- Finnish/English installer text, compressed payload, Start-menu shortcut, and HKCU uninstall registration.
- One Start-menu shortcut, `Loikka`, explicitly selecting the `Loikka.Native.Beta` data root. Setup removes the earlier `Loikka Native Beta` shortcuts; uninstalling is done from Windows settings.
- Uninstallation using the generated program-file list, removing program/shortcut/registry entries while retaining application data.

The installer filename is `Loikka-<version>-x64-setup.exe`. No automatic signing, certificate provisioning, update server, or in-app update protocol is defined.

### Versioning and CI

Version values occur in the app project, manifest, settings presentation, and installer parameter. They are not centralized by a release-version tool. Export format 1.0.0, schema version 20, preference bridge version 1, and Drive manifest version 1 are separate compatibility contracts.

No tracked GitHub Actions workflow or other repository CI pipeline was found. Local scripts provide build/test/security workflows, but their presence does not prove remote checks ran. Repository work instructions reserve commits/pushes for explicit authorization and pull-request creation/merging for the user.

## 13. Tests and code quality

### Automated test map

| Area | Files and evidence covered by tests |
| --- | --- |
| Domain rules | `native/Loikka.Tests/Rules/DomainGoldenTests.cs`: catalogue/age/skill/formatting/record/goal/statistics compatibility cases |
| Database | `Database/LocalDatabaseTests.cs`, `PersistenceBehaviorTests.cs`: real temporary SQLite, CRUD, relationships, derived state, persistence behavior |
| JSON | `ImportExport/JsonImportTests.cs`: validation, ID-preserving import, rollback, snapshots, unsupported inputs |
| Managed files | `Photos/ManagedPhotoFilesTests.cs`: safe referenced-file cleanup behavior |
| OAuth/Drive | `GoogleDrive/DriveTests.cs`, `DriveTransferTests.cs`: fake HTTP/token stores, synthetic callback/transfer cases, DPAPI and failure boundaries where exercised |
| Device synchronization | Database/JournalSyncTests.cs covers local and remote edits, conflicts, idle polling and media changes with a synthetic relay. |
| Migration | `Migration/HistoricalSchemaTests.cs`, `LegacyMigrationTests.cs`, `SnapshotRestoreTests.cs`: synthetic historical schemas, invariants, preservation, staging/recovery |
| Native codecs | `native/Loikka.UiTests/NativeImageTests.cs`: four formats plus corrupt input, original preservation, dimensions/thumbnails |
| Independent fixture oracle | `tests/migration/reference-fixture.test.mjs`: two Node tests for synthetic reference data and rejection/preservation cases |

The main .NET assembly enables method-level parallelization through `MSTestSettings.cs`. Tests use custom fake handlers/stores and actual isolated local SQLite/files rather than a mocking framework. The tests do not require a live Google account.

The codec tests link production codec source into the Windows-targeted test assembly. Passing them establishes decoding/thumbnail behavior for the committed JPEG, PNG, WebP, and animated GIF fixtures, plus corrupt input handling. It does not mean five GUI tests passed or that animated playback was visually checked.

The Node fixture generator uses frozen SQL/JSON data independent of the current production schema generator. This helps detect accidental migration/data-contract drift. Its fixture covers eleven application tables, 54 events, relationships, metadata, and synthetic media evidence. Keep that independence when changing production schema.

### Native UI acceptance harness

[native/Loikka.UiTests/README.md](native/Loikka.UiTests/README.md) and the PowerShell scripts define executable-level acceptance:

| Harness/mode | Purpose |
| --- | --- |
| `Invoke-NativeAcceptance.ps1`, default | Navigation, CRUD/edit/cancel, invalid-status clearing, participant deselection, charts/tabs, restart persistence, bulk actions |
| `-PhotosOnly` | Owned file pickers, originals/thumbnails, viewer, focus and related media cases |
| `-LocalToolsOnly` | Goals, help, import/rollback and other local-tool regressions with synthetic failure injection |
| `-RegressionOnly` | Selected F01–F11 regression cases, including lazy charts, combined breakdown, filtering, focus and window usability |
| `-WorkloadOnly` | 5,000 results, 1,000 tiny synthetic images, repeated process cycles, median and maximum timings and memory evidence |
| `Invoke-NativeWindowAcceptance.ps1` | Client/minimum size, DPI/work-area geometry, shortcuts and caption/window state |

The scripts identify the app by their owned process/window, collect UI Automation evidence, and close only the owned process. Inline user32 declarations support DPI, bounds, focus, and message operations; they are test infrastructure, not production UI architecture.

Use a new synthetic absolute data root and a separate evidence directory, as the runbook instructs. Existing roots and unrelated user windows must not be used. DLL/PRI hashes matter for artifact identity; hashing only the executable does not fully identify a WinUI build.

### Quality tooling

The wrappers under `tools/` route to the external `C:/Dev/Windows-check/tools/InvokeWindowsProjectCheck.ps1`:

| Wrapper | Check family |
| --- | --- |
| `bc.ps1` | Build |
| `db.ps1` | Dependabot |
| `dc.ps1` | Dependency checks |
| `lc.ps1` | Lint |
| `ql.ps1` | CodeQL |
| `sc.ps1` | Security |
| `ss.ps1` | Secrets |
| `tc.ps1` | Tests |

`windows-check.config.psd1` configures the shared runner. These wrappers' full behavior depends on another checkout; a fresh clone alone does not supply it.

`tools/sonar.ps1` supports `-PlanOnly`. Actual analysis requires `-AllowExternalUpload` and a token, restores tools/solution, begins analysis, builds Release/x64, collects VSXML/TRX coverage/test evidence, exercises four acceptance modes, validates nonzero application coverage/receipts, and ends analysis. It does not by itself establish that a remote quality gate subsequently passed.

Generated scanner output and reports are ignored. See the dated evidence for the scope of each coverage run.

No repository `.editorconfig`, independent analyzer ruleset, explicit global warning-as-error setting, or checked-in CI coverage threshold was found. Nullable checking is enabled. Some source suppressions document synchronous SQLite operations and constrained internal SQL construction; they are not permission to disable checks broadly.

## 14. Annotated repository structure

| Location | Responsibility |
| --- | --- |
| [App](native/Loikka.App) | Shell, native controls, pages, assets and session coordination |
| [Core](native/Loikka.Core) | Models, event and skill data, domain rules and formatting |
| [Infrastructure](native/Loikka.Infrastructure) | SQLite, journal sync, migration, preferences, photos and Drive |
| [Tests](native/Loikka.Tests) and [UI tests](native/Loikka.UiTests) | Domain and persistence tests, codecs and interactive acceptance |
| [Migration fixtures](tests/migration) | Independent synthetic data generator and tests |
| [Sync](sync) | Cloudflare Worker and deployment configuration |
| [Installer](installer) and [tools](tools) | Packaging and local checks |

## 15. Implementation conventions

| Concern | Existing convention to preserve |
| --- | --- |
| Namespaces | `Loikka_App` for the executable; `Loikka.Core.*` and `Loikka.Infrastructure.*` for libraries |
| Naming | English identifiers/filenames; Finnish user-facing text; PascalCase types/methods and camelCase locals |
| Models | Mutable sealed records, long IDs, nullable optional metadata, explicit JSON compatibility |
| Composition | Construct services directly; use the session as the window-scoped coordinator |
| Pages | Derive from `NativePage`, implement `Load`, use `Session.Run`, check page activity after awaits |
| Editors | Native controls and `AppSession.Edit`; validate before persistence and keep failed save visible |
| Navigation | `MainWindow.Navigate` constructs destinations; detail context passed explicitly |
| SQL | Parameterize values, keep identifiers code-defined, preserve created timestamps and dependent links |
| Persistence | Transactional related writes, stable event IDs, snapshots before destructive import/activation |
| Cloud | Inject HTTP/token dependencies, typed failures, explicit scope/selection, bounded retry |
| Paths | Normalize and validate at each trust boundary; never infer deletion authority from a display path |
| Formatting | Core result format/input rules, Finnish UI formatting, invariant persistence |
| Errors | Page InfoBar/dialog or typed infrastructure exception; no existing logging abstraction to extend |
| Tests | Synthetic roots and frozen historical fixtures; assert behavior and preservation boundaries |

There are intentionally duplicated representations where compatibility matters: event JSON and SQL seeds, result parent/child/breakdown forms, and stored versus recalculated flags. Changes must reconcile the correct representations without rewriting historical fixtures to mirror a new implementation automatically.

## 16. Guidelines for AI Coding Agents

See [CLAUDE.md](CLAUDE.md) for project instructions and validation. Follow the active user and workspace instructions.

## 17. Known gaps and unresolved questions

The following remain unverified or intentionally outside the implemented scope:

- **Real Google configuration:** installed-client setup, consent configuration, provider limits, actual account grant/refresh/revocation, and real cloud restore were not tested. Synthetic protocol tests cannot establish these.
- **Accessibility and display** still need spoken Narrator checks, high contrast, enlarged text, additional DPI scales and monitor transitions.
- **Real-world capacity:** no representative large-photo benchmark, long-running memory profile, or filesystem exhaustion test was performed.
- **Recovery concurrency:** closing during writes/transfers, active legacy writers, and all operating-system interruption points need dedicated runtime scenarios beyond the current automated cases.
- **Installer/release:** no publish, installer compilation, installation, upgrade, uninstall, signature verification, or clean-machine validation ran here.
- **Product decisions** include goal editing, combined-event editing, the gender selector and pruning retained copies.
- **Rule authority:** current external athletics regulations and the intended completeness of post-2025 skill limits were not independently verified.
- **Environment portability:** exact Visual Studio workloads and the external Windows-check checkout are not fully specified by a self-contained repository setup.
- **Coverage:** no coverage percentage was collected. The code's narrow unit/integration coverage does not prove every UI or deployment path.

These gaps are not authorization to implement unrelated changes.

## 18. Technical debt and potential improvements

| Area | Remaining constraint |
| --- | --- |
| Refresh order | Successful overlapping loads can finish out of order. See [NativePage.cs](native/Loikka.App/Pages/NativePage.cs). |
| Retention | Replaced profile images, rollback roots and cloud media can outlive a record. Preserve recovery copies until their owner confirms disposal. |
| Memory | Drive, JSON and image operations can buffer whole inputs. The synthetic workload uses tiny images. |
| Legacy paths | Existing databases can contain absolute references. New JSON import checks managed paths. |
| Database validation | The schema checks selected signatures, foreign keys and integrity. They do not compare every trigger, index or default. |
| Release | The shared Windows checks depend on an external checkout. Version labels span multiple files. |

## 19. Recommended verification procedures

These are future verification procedures, not additional results from this task. Use the smallest applicable set for the authorized change.

### Baseline and build

1. Inspect branch/status and preserve existing files. Apply active secrets-scanning instructions before reading.
2. Confirm SDK and x64 Windows prerequisites. Restore the solution using its declared dependencies, then run the documented Release build.
3. Run the relevant .NET tests and independent Node migration tests. Record versions, command exit codes, failures/skips, and the examined revision.

### Data behavior and recovery

Use new temporary roots with synthetic names/images only. Cover ID-preserving JSON upsert, omitted rows, unsupported fields, invalid references/cycles, pre-import snapshots, and transactional rollback. For combined-event changes, compare parent, children, serialized breakdown, medals, and record/goal flags.

For migration/restore changes, use frozen historical fixtures and compare all tables, sequence values, timestamps, unknown extensions, original/media hashes, and path-remapping reports. Exercise invalid schema/FKs, source change detection, staged interruption, journal recovery, and retained-root accessibility. Never use an actual legacy installation for destructive experiments.

### UI, accessibility, and resources

After a successful build, run the relevant existing acceptance mode with explicit executable, new data root, and evidence root. Record DLL/PRI identities. Verify normal and empty/error states, cancel behavior, extended selection, focus restoration, keyboard shortcuts, and persistence after restart.

For layout changes, include the native preferred minimum/work-area constraints, multiple DPI scales and enlarged Windows text, high contrast, keyboard-only interaction, and spoken Narrator checks. No current pass is implied. For capacity work, distinguish operation timings from rendering/frame times and record the dataset/photo dimensions.

### Cloud and release

Run fake-handler OAuth/Drive tests before any live operation. Live verification requires explicit authorization and an appropriate test account/folder: exercise connect/deny/refresh, partial upload, manifest membership/hash failures, snapshot-scoped photo-only restore, database restore, cancellation, and retained local data. Keep tokens and personal content out of logs/evidence.

For release, publish with the runbook flags, inspect the exact payload, validate installer inputs, verify intended version/signature policy, and test install/upgrade/uninstall on a supported Windows environment. Confirm uninstall leaves the selected data root intact. Do not infer those outcomes from installer source alone.

## 20. Documentation maintenance checklist

- [ ] Recheck the revision/date and separate newly executed evidence from historical receipts.
- [ ] Update framework, SDK, package, platform, and deployment settings from their owning files.
- [ ] Reconcile navigation, editors, shortcuts, automation identities, and offline help with implemented behavior.
- [ ] Review event IDs, age/skill rules, formatting, and derived-state semantics when domain logic changes.
- [ ] Update schema, relationship/deletion rules, migration support, and format versions together.
- [ ] Recheck JSON versus full-database/media backup scope; avoid calling a partial export a complete backup.
- [ ] Review token handling, scopes/endpoints, retries/timeouts, manifest validation, and restore selection rules after cloud changes.
- [ ] Update retention and privacy descriptions when physical files or cloud objects are deleted differently.
- [ ] Keep the test map/commands accurate and record skipped/blocked checks explicitly.
- [ ] Re-evaluate findings with fresh evidence; do not leave a fixed issue marked current or promote a hypothesis to a confirmed vulnerability.
- [ ] Validate links, source names, Mermaid fences, and table-of-contents anchors.
- [ ] Scan documentation for credentials and private user data before sharing or committing.

## 21. Revision and documentation provenance

This reference describes the Windows source tree and its optional sync service. [TEST_RESULTS.md](docs/TEST_RESULTS.md) records dated runs and limitations. The [native runbook](docs/WINUI3_NATIVE_RUNBOOK.md) covers build and operating procedures.
