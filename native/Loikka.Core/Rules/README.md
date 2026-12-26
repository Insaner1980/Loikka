# Domain compatibility decisions

The pure Core layer defines the WinUI application's domain rules. It does not
read an installation or recalculate flags during initial data migration.

* Compatibility DTOs retain persisted entity fields and date/timestamp
  text. `LegacyJson.Options` uses camelCase. Unknown JSON properties survive
  round trips at the export root and in its entities. `Result.SubResults` remains
  a JSON **string**, independent of child `CombinedEventId` rows. Stored gender
  and national-record flags are retained.
* Age uses the supplied event year minus birth year and the stored T/P gender.
  The embedded limits cover ages 9–15 from 2014, 8–15 in 2025, and 8–13
  from 2026. See [sources and units](../../../docs/SKILL_LIMITS.md).
* Record calculations return copies in input order. The UI recalculates
  historical flags in memory. Writes update both affected groups in one
  transaction. Migration preserves the original flags. Ties use earliest date
  then lowest ID. Training is separate from competition records and marks.
* Statistics and athlete progress use separate series by implement weight,
  hurdle height and spacing. Unknown values stay in their own groups.
  Outdoor wind rules use the event year. From 2027, ages 12–13 require
  a reading in wind-sensitive events. Hall events use the hallikisat level.
* Goal progress accepts the supplied best value, preserving the legacy formula
  (including zero-target protection). New achievement evaluation considers only
  active goals and valid/null-status matching results. It never resets an already
  achieved goal or discards its stored achievement date. A discarded result with
  status DNS cannot achieve a running goal merely because its value is zero.
* Main statistics accept valid/null status, include zero values as the baseline
  does, compare with the immediately preceding calendar year, and select the
  latest four years that contain results. Athlete progress separately requires
  positive values, accepts empty status for stored-data compatibility, uses unit-based
  direction, and calculates first-to-last improvement within the selected period.
  It has the same eligibility for chart points as its period statistics.
  Its all-time badge retains the source's nonzero (rather than positive) value
  filter; its comparison takes four years before discarding invalid-only seasons.
* `SegmentedInput` handles integer hundredths/centimeters, typing-versus-blur
  fractional semantics and field limits. Cooper/combined values are
  not divided by 100. `ResultFormatter.Value` retains the generic legacy result
  formatter; contexts that display jump centimeters use `Distance` with
  `centimeters: DisciplineCatalog.UsesCentimeters(id)`.

These are domain fixtures, not native UI automation or a release acceptance
certificate. UI field focus, live typing and accessibility still require tests
against the actual WinUI controls.
