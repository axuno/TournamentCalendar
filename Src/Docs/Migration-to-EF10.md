# Migrating from LLBLGen Pro to EF Core (Strangler Fig)

This blueprint describes how to replace LLBLGen Pro with Entity Framework Core in an ASP.NET Core application without a big-bang rewrite. Both ORMs run side by side behind the same repository interfaces, and the switch happens per aggregate through configuration.

Use it as a checklist for a new migration. The appendix shows how it applies to TournamentCalendar.

---

## 1. Decisions

These are the decisions the blueprint assumes. Change them only deliberately.

| Topic | Decision | Reason |
|---|---|---|
| Pattern | Strangler Fig, per aggregate | Small, reversible steps. Each aggregate is independently verifiable. |
| Target framework | Use the EF Core major version that matches the .NET version (EF Core 10 for .NET 10). | EF Core 10 requires .NET 10. All projects in TournamentCalendar target `net10.0`. |
| Domain project | Separate `Domain` project with no package references. Holds POCO models and repository interfaces. | The compiler keeps LLBLGen and EF types out of the domain and the web project. |
| EF mappings | Fluent API (`IEntityTypeConfiguration<T>`) in the Data project. No persistence attributes on POCOs. | Keeps domain models free of ORM concerns. |
| Switching | Configuration per aggregate (`Persistence:<Aggregate>` = `LlbGen` or `Ef`), read at startup. No runtime feature flags. | Simple and explicit. Rollback is a config change plus an application restart. |
| Granularity | Switch per aggregate, not per method | One unit of work must not span both ORMs. Separate connections mean no shared transaction. |
| Shared database | Both ORMs use the same database. No data migration, no dual writes. | Removes the hardest part of most strangler migrations. |
| Entities | EF persistence entities in `Ef\Entities\` are separate from the domain models. Each repository maps them to domain models at its boundary. | Keeps the table shape out of the domain and the web project. Costs one mapping step per aggregate. |
| Column lengths | The database schema owns persistence lengths. Each EF configuration sets `HasMaxLength(n)` once per column. Domain `*MaxLength` constants are UI validation limits only. | A form change can't alter the DDL. `EntityLengthTests` fails if a domain limit is wider than its column. |
| Relationships | The five DDL foreign keys are mapped with `HasOne`/`WithMany` in the Calendar and InfoService configurations, with `DeleteBehavior.Restrict` (the DDL's `NO_ACTION`). Navigations are on the persistence entities only. | `EntityRelationshipTests` checks the model's foreign keys and delete behaviour. Scaffold's `ClientSetNull` is not used, because the keys are required. |
| Caching | One caching decorator per aggregate, above both implementations. Shared tags and TTLs. | Writes through either ORM invalidate the same cache. |
| Shadow reads | Not used, in any environment. | Assurance comes from parity tests and a restored production-data copy. |
| Verification | Parity (contract) tests that run against both implementations on a real SQL Server database. | Unit tests with mocks or in-memory providers don't validate SQL semantics. |
| Flip order | Reads first, then writes, per aggregate | Both hit committed data, so the cache is the only consistency concern. |

---

## 2. Prerequisites and inventory

Complete these before starting Phase 1.

- [ ] Full list of LLBLGen usages: repository methods, `EntityCollection<T>` usages, `PredicateExpression` and `IPredicate` usages, `Fields[...]` and `IsNew`/`IsDirty` usages, `CacheResultset` calls, and `GetNewAdapter()` calls.
- [ ] Inventory of every caller of each repository method, including views and Razor models.
- [ ] Inventory of models that inherit from LLBLGen entities.
- [ ] Database schema export: tables, columns, nullability, types, relations, indexes, and default values. Compare it with the LLBLGen model, since they can drift.
- [ ] Collation of the database and of each column used in case-sensitive comparisons.
- [ ] Test database that can be reset to a known state. LocalDB is fine for development.
- [ ] Anonymized copy of production data for the parity suite, if privacy rules allow it.
- [ ] Target framework and EF Core version confirmed (EF Core version matches the .NET version).
- [ ] Logging and monitoring in place to compare error rates and latency before and after each flip.

---

## 3. Target architecture

```
Controllers / Razor / Services
  └─ IAppDb                                 (property names unchanged)
       └─ I<Aggregate>Repository            (persistence-neutral interface)
            └─ Caching<Aggregate>Repository (HybridCache, shared tags and TTLs)
                 └─ Router (DI factory, reads Persistence:<Aggregate>)
                      ├─ LlbGen<Aggregate>Repository   (legacy, frozen except bug fixes)
                      └─ Ef<Aggregate>Repository       (new, on AppDbContext)
                           └─ both → same SQL Server database

Domain project:  POCO models and repository interfaces. No package references, no ORM references.
```

Project layout:

- `Domain` project: POCO models, repository interfaces, and optionally DTOs used by views. No package references.
- `Data` project: `AppDbContext`, EF persistence entities (`Ef/Entities/`), and EF configurations, plus `Ef/`, `LlbGen/`, and `Caching/` folders. References `Domain`.
- Web project: DI registration (router and decorators), `IAppDb` with constructor-injected interfaces.

---

## 4. Phases

Each phase has entry and exit criteria. Do not start a phase until the previous exit criteria are met.

### Phase 0: Baseline and characterization

**Goal:** Lock in current behavior before anything changes.

Steps:
1. Run the existing test suite on the test database. Fix or document any failing tests before starting.
2. Add characterization tests for each repository method on the LLBLGen implementation. Cover ordering, null handling, case sensitivity, date boundaries, and exceptions.
3. Record golden results: serialize the output of each characterization case to JSON and store it as a fixture.

**Exit criteria:** All repository methods have characterization tests. The suite is green on the test database.

**Status:** Characterization tests are done for `CountriesRepository` (7 tests), `SentNewsletterRepository` (6), `InfoServiceRepository` (8), `CalendarRepository` (21), and `GenericRepository` (10). Golden JSON fixtures are done for four deterministic outputs (`CountriesList`, `SentNewsletters`, `InfoServiceSubscriber`, `CalendarTournament`) in `Src\TournamentCalendar.Tests\Golden\`, created with `UPDATE_GOLDEN=1` and compared on every normal run. The full suite is 90 of 90 passing. Test rows are cleaned up after each run, and `InfoService` returns to 334 rows. The schema diff listed in Appendix A is done. Phase 0 is complete.

### Phase 1: Domain models and interfaces (LLBLGen only)

**Goal:** Introduce persistence-neutral types and interfaces. Behavior does not change.

Steps:
1. Create the `Domain` project and POCO models. Use the same property names as the LLBLGen entities, so the rest of the code keeps compiling with minimal change.
2. Create one interface per aggregate (`I<Aggregate>Repository`) in the `Domain` project. Signatures use domain types, `IReadOnlyList<T>`, `CancellationToken`, and `Expression<Func<T, bool>>` instead of `EntityCollection<T>`, `PredicateExpression`, and `IPredicate`.
3. Move the existing LLBLGen repositories into `LlbGen/` and implement the interfaces. Map LLBLGen entities to domain models at the boundary.
4. Change `IAppDb` to expose the interfaces, and have `AppDb` receive them through constructor injection.
5. Register the LLBLGen implementations directly in DI.

**Exit criteria:** The application builds. Characterization tests pass unchanged. No controller depends on an LLBLGen type through a repository.

**Sequencing constraint:** If a view model inherits from an LLBLGen entity and is passed to the repository (`Save(this)`), its aggregate can't get a neutral interface until the view model is decoupled. Do Phases 1 and 2 together for such aggregates.

**Status:** Done for all aggregates (Phases 1 and 2). The full suite without `CollectingTests` is 287 of 287 passing.

- Done: `TournamentCalendar.Domain` project, constructor injection in `AppDb` (`IDbContext.AppDb` was removed), and neutral interfaces for Countries and SentNewsletter. The `LlbGen/` adapters wrap the existing repositories, so the characterization tests stay unchanged. The full suite is 98 of 98 passing.
- `GetLastSendDate` was added to the interface in the SentNewsletter step (see below), so both providers return the same sentinel.
- Done together with Phase 2: InfoService. `InfoServiceRegistration` replaces the entity in the edit, approve, unsubscribe, and confirm models, the mailer, and the views. `InfoServiceWorkflowTests` records the behavior of the pages end to end, and was written against the old code first.
- Done together with Phase 2: Calendar. `Tournament`, `TournamentSurface`, and `PlayingAbility` replace the entities in the edit, display, browse, approve, and newsletter models, the mailer, and the views. `CalendarWorkflowTests` was written against the old code first. `GenericRepository` is no longer in `IAppDb`.
- The only LLBLGen reference left in the web project is the runtime configuration in `WebAppStartup.cs`. It stays until Phase 5.
- Intentional differences in Calendar: too long texts get a field message. On new rows, text columns that are not posted are stored as `NULL` instead of the database default (an empty string); readers see an empty string in both cases. An invalid approval request shows the normal "not found" page.
- Rule for the EF implementation: write empty optional texts as `NULL`, but leave an existing `NULL` or empty string untouched if the text did not change (`RepositoryInterfaceTests` checks this).
- Decided and fixed in Calendar: `ShowTournament` approves new entries only for editors; geocoding runs only if the address changed or coordinates are missing; unreadable dates and times get a field message; playing abilities are swapped (except 99 as "from"); the duplicate check always ignores deleted rows; an invalid edit form shows the stored status; `/nl/show` only returns "show" until the newsletter is completed. Left as is: `[Bind]` accepts fields that are not in the form.
- Intentional differences in InfoService: an unknown GUID in the edit form shows the form again (was HTTP 500), and too long values get a specific message instead of "Der Wert ... ist ungültig".
- Decided and fixed in InfoService: a new or changed email address must be confirmed with the link in the email. Case-only changes keep the confirmation. Saving the form no longer confirms implicitly, and distance or address changes no longer touch the confirmation date.
- Decided and fixed in InfoService: geocoding is skipped if zip code and city are both empty.
- Decided and fixed in InfoService: entering the email address of an unconfirmed entry resends the confirmation mail (valid captcha required) and shows a neutral message. It no longer opens the existing entry.
- Decided and fixed in InfoService: removing the address also deletes the stored coordinates and the location cookie.
- Decided, unchanged: the GUID stays the same when the email address changes, so links in older mails keep working and can also confirm the new address.

### Phase 2: Decouple the UI from entities

**Goal:** Remove inheritance from LLBLGen entities in view models.

Steps:
1. Convert view models that inherit from entities into classes that hold a domain model or copy values into their own properties.
2. Keep public property names and `[Bind]` attributes stable, so Razor views need few changes.
3. Replace `Fields[...].IsChanged`, `IsDirty`, `IsNew`, and `SetNewFieldValue` with explicit logic in the repository layer or with EF change tracking later.
4. Replace `Fields.Clone()` and similar LLBLGen-specific operations.
5. Update generic models (`ConfirmModel<T>`, approval models, mailers) to use domain types.

**Exit criteria:** No view model, mailer, or Razor view references an LLBLGen type. Tests pass.

### Phase 3: Router, caching decorators, and configuration (all LlbGen)

**Goal:** Install the switching infrastructure. Behavior does not change, because every aggregate still points to LLBLGen.

Steps:
1. Add the `Persistence` configuration section with every aggregate set to `LlbGen`. Changes take effect after an application restart.
2. Register the router for each aggregate. It resolves either implementation based on configuration.
3. Move caching out of the LLBLGen repositories (`CacheResultset`, `CacheController`) into a `Caching<Aggregate>Repository` decorator using HybridCache. Keep the same tags and TTLs.
4. Confirm that cache invalidation works through the decorator. Writes purge the tag with `RemoveByTagAsync`.
5. Deploy. Compare error rate and latency with the previous release.

**Exit criteria:** Deployed with no behavior change. Cache invalidation verified by test.

**Status (steps 1–4 done, committed in `7629c5d`; current state after Phase A `59bf8b4`):** `CachingCalendarRepository` (tag `Calendar`, 60 min) and `CachingCountriesRepository` (tag `Countries`, 1 day) on HybridCache 10.1.0. `AddPersistence()` (`Src\TournamentCalendar\Services\PersistenceRegistration.cs`) registers each decorator around its EF repository, so the web app and the tests use the caching path. The `Persistence` section and the LlbGen/Ef router were removed in Phase A. A save purges the tag in `finally`, so a failed save also purges; legacy skipped the purge on exceptions. Cache window verified at decorator level by `CachingRepositoryTests`. 287/287 non-network tests passed at the time of step 4. Step 5 (deploy) is superseded by Phase A.

### Phase 4: Migrate each aggregate

Repeat this phase for each aggregate. Order by risk: lowest first, then most complex.

Suggested order:
1. Small, mostly static reference data (for example, lookup tables)
2. Supporting entities with simple writes
3. Entities with complex queries and relations
4. The main aggregate, with the most writes and the most complex queries
5. Generic operations (save, delete, unique lookups) last

Use the per-aggregate checklist in section 5.

**Exit criteria per aggregate:** Parity suite green. Reads and writes flipped to `Ef`. Soak period complete with no regression in error rate or latency.

**Status Countries (committed in `1c204db`):** `AppDbContext` (Ef folder, `Country` mapped to `dbo.Country` with no schema change, no migrations), `EfCountriesRepository` (SQL `IN`, then an ordinal in-memory filter to match legacy case and trailing-space behavior), `Persistence:Countries` accepts `Ef`. `CountriesParityTests` (8 read-only tests) pass. The non-network suite passes 295/295 with the default `LlbGen` and again with `Persistence__Countries=Ef`. Flipped to `Ef` in Phase A (`59bf8b4`). The soak period is not recorded here.

**Status Calendar (committed in `b847e8d`):** `CalendarEntry` persistence entity and three configurations (`CalendarEntry`, `TournamentSurface`, `PlayingAbility`). `EfCalendarRepository` implements `ICalendarRepository` with fetch-then-apply `Save`. It is wrapped in `CachingCalendarRepository` under `Persistence:Calendar=Ef`. `CalendarParityTests` (21 tests) write committed rows and purge `pt-` rows in `TearDown`. The non-network suite passes 316/316 under both `LlbGen` and `Ef`, and the catalog returns to 2031 rows with no `pt-` or `ct-` rows afterwards.

**Status SentNewsletter (committed in `299b550`):** `EfSentNewsletterRepository` implements `GetLastNewsletters` (top 4, newest first, no tracking), `GetLastSendDate` (max `StartedOn`, `DateTime.MinValue` when empty) and `Add` (inserts a copy, so the caller's `Id` stays 0). `SentNewsletterEntryConfiguration` maps `SentNewsletterEntry` to `dbo.SentNewsletters` with `datetime` columns. `SentNewsletterParityTests` (8 tests) compare with LLBLGen and clean up by Id. `NewsletterModel` now sets `LastSendDate` from `Newsletters.First()` (newest) instead of `Last()`, which was the oldest of the top 4. A regression test in `RepositoryInterfaceTests` covers this. The non-network suite passes 338/338 under both `LlbGen` and `Ef`. `AppDb_ExposesRepositoriesRegisteredInDi` reads the resolved `Persistence` options, so it expects the type for the configured provider. `GetLastSendDate` was added to the domain interface and both providers.

**Status InfoService (committed in `d1201bc`):** `InfoServiceEntry` maps the full `dbo.InfoService` table, including Title, UserName, UserPassword, and Comments. Since Option 3 (`7040797`) the four columns are domain fields. The repository reads and writes them, so an update keeps the stored values unless the caller sets them. The public forms do not bind them, so web inserts write `''`. `EfInfoServiceRepository` implements the read, save, and delete methods. `Save` with `Id == 0` inserts. Otherwise it fetches the row, returns false if it is missing, and applies all fields. `Delete` uses `ExecuteDeleteAsync`. `InfoServiceParityTests` (17 tests) compare with LLBLGen and clean up `ct-` rows in `TearDown`. Email lookup is case-insensitive in both providers, and an empty Guid reads the same. The suite passes 355/355 under both `LlbGen` and `Ef`. Every aggregate now has an EF implementation. Flipped to `Ef` in Phase A (`59bf8b4`). The soak period is not recorded here.

**Rule:** Run the non-network suite before each commit: `dotnet test "Src\TournamentCalendar.Tests\TournamentCalendar.Tests.csproj" --filter "FullyQualifiedName!~CollectingTests"`. `CollectingTests` stay excluded because they make live HTTP calls. `Src\Test-Providers.ps1` was removed with the LLBLGen provider.


### Phase 5: Decommission LLBLGen

**Goal:** Remove the legacy code once every aggregate runs on EF.

Steps:
1. Confirm every `Persistence` setting is `Ef` and has been stable for the agreed soak period.
2. Delete `LlbGen/` implementations, the router branches, and the LLBLGen DAL projects.
3. Remove `ConfigureLlblgenPro`, the LLBLGen runtime configuration, and the `SD.LLBLGen.Pro.*` packages.
4. Remove the `Persistence` configuration section and simplify the DI registration.
5. Keep the golden JSON fixtures from Phase 0 as permanent regression baselines.
6. Update logging configuration, replacing LLBLGen trace settings with EF logging categories.

**Exit criteria:** No reference to LLBLGen in the solution. Build and full test suite green.

**Status (done):** Phase A (`59bf8b4`) made `Ef` the only path, so the router and the `Persistence` section are gone (steps 1 and 4). Phase B (`2cff6a6`) replaced the LLBLGen implementations and their wiring (step 3). Phase C (`7040797`) removed the LLBLGen DAL projects, the LLBLGen packages, and `System.Data.SqlClient`. The DDL reference is still at `Src\DAL\SqlDDL\`. Step 5: golden fixtures are kept under `Src\TournamentCalendar.Tests\Golden\`. Step 6: `AppSettings.Development.json` sets `Microsoft.EntityFrameworkCore.Database.Command` to `Information`. No LLBLGen reference remains outside the docs.

---

## 5. Per-aggregate checklist

Use this checklist for every aggregate in Phase 4.

**Preparation**
- [ ] Inventory every method in `I<Aggregate>Repository` and its callers.
- [ ] Document each method's contract: input rules, output order (if it matters), null behavior, and exceptions thrown.
- [ ] Note the cache tag and TTL used today.

**Implementation**
- [ ] Implement `Ef<Aggregate>Repository` on `AppDbContext`, using `AsNoTracking()` for reads.
- [ ] Use `Include` where the LLBLGen code used prefetch paths. Check the generated SQL.
- [ ] For writes, match the LLBLGen behavior: insert or update decision, refetch after save if the old code did so, and the exception type on constraint violations.
- [ ] Confirm the caching decorator keeps the same tag and TTL.

**Verification**
- [ ] Parity tests cover every method. Reads compare results, and writes compare resulting table rows.
- [ ] Parity tests use the edge-case dataset (section 6).
- [ ] Parity suite passes against the restored production-data copy, if available.
- [ ] Existing integration tests pass with the aggregate set to `Ef`.
- [ ] Generated SQL for the heaviest queries reviewed in the EF logs.

**Rollout**
- [ ] Set reads to `Ef` in a deployment. Monitor error rate, latency, and logged exceptions for the soak period.
- [ ] If reads are stable, set writes to `Ef`. Monitor again for the soak period.
- [ ] Record the date and configuration of each flip.

**Rollback**
- [ ] Set the aggregate back to `LlbGen` and restart. This is safe because both implementations use the same database and the cache is shared.

---

## 6. Parity test design

Parity tests replace shadow reads. They run the same operation on both implementations against the same seeded database and compare the results.

**Setup**
- Run against a real SQL Server database. LocalDB is fine for development.
- Write tests commit rows to the real `TournamentCalendar` LocalDB catalog. Every row a test creates gets a marker prefix (`pt-` for parity tests), and `TearDown` deletes rows with that prefix. Rollback is not used. A `TransactionScope` over LLBLGen and EF opens two connections, which promotes to MSDTC, and LocalDB rejects that with `Implicit distributed transactions have not been enabled`. A separate test catalog was tried and dropped as too complex.
- Resolve both implementations from the same DI container, so the tests use the same configuration as production.

**Reads**
- Compare full results. If order is part of the contract, assert exact order. Otherwise sort both results by a stable key before comparing.
- Compare every field of the domain model.

**Writes**
- Run the operation on the LLBLGen implementation against a reset dataset. Record the table contents.
- Reset the dataset. Run the same operation on the EF implementation. Record the table contents.
- Compare the two table snapshots, and the returned values.

**Errors**
- Assert that the same failure produces the same caller-visible outcome. Map ORM-specific exceptions to a shared error type if callers depend on them.

**Edge-case dataset (minimum set)**
- Mixed-case and accented strings, especially for case-sensitive lookups
- Empty strings, null values, and trailing spaces
- Dates at midnight, at the start and end of a day, and at time zone boundaries
- Duplicate candidates for duplicate-detection queries
- Rows with and without optional relations
- Ties in sort keys
- Decimal values near rounding boundaries
- Long strings near column length limits

**Generated data**
- Add a randomized generator with a fixed seed to cover combinations that aren't written by hand. Log the seed so failures can be reproduced.

**Limits**
- Parity tests only cover what they encode. They don't prove identical behavior.
- They don't cover concurrency, cache timing, or performance. Use separate tests for those.

---

## 7. API mapping (LLBLGen to EF Core)

| LLBLGen | EF Core |
|---|---|
| `GetNewAdapter()` / `DataAccessAdapter` | Scoped `AppDbContext` |
| `LinqMetaData` | `DbSet<T>` |
| `FetchEntityUsingUniqueConstraint` | `AsNoTracking().FirstOrDefaultAsync(predicate)` (tracked when editing) |
| `SaveEntityAsync(e, refetch)` | `Add` or attach, then `SaveChangesAsync`; refetch with `Entry(e).ReloadAsync()` |
| `DeleteEntityAsync` | `Remove`, then `SaveChangesAsync` |
| `IsNew` | `Entry(e).State == EntityState.Added` |
| `IsDirty` | `Entry(e).State == EntityState.Modified` |
| `Fields[x].IsChanged` | `Entry(e).Property(x).IsModified` |
| `WithPath(PathEdge(PrefetchPath...))` | `Include(...)` and `ThenInclude(...)` |
| `PredicateExpression` / `IPredicate` | `Expression<Func<T, bool>>` |
| `EntityField2` comparisons | Lambda comparisons |
| `EntityCollection<T>` out parameter | `IReadOnlyList<T>` return value |
| `CacheResultset(duration, tag)` | HybridCache with tags, in a decorator |
| `CacheController.PurgeResultsets(tag)` | `RemoveByTagAsync(tag)` |
| `RuntimeConfiguration.AddConnectionString` | `AddDbContext` with `UseSqlServer` |
| Catalog and schema overrides per adapter | `HasDefaultSchema` or `ToTable(name, schema)` |
| Entity default values in constructors | Keep constructor defaults. Use `HasDefaultValue` only for database defaults. |

---

## 8. Behavior traps checklist

- [ ] **Tracking:** LLBLGen returns detached objects. Use `AsNoTracking` for reads and cache-friendly DTOs. Don't cache tracked EF entities.
- [ ] **Context lifetime:** EF contexts are not thread-safe. Background jobs must create their own scope.
- [ ] **Context lifetime in DI:** keep the LLBLGen configuration singleton separate from the scoped `AppDbContext`.
- [ ] **Case-sensitive comparisons:** reproduce the database collation behavior with `EF.Functions.Collate` if needed, and test it on real data.
- [ ] **Date types:** check the SQL column types. Set `HasColumnType` where EF's default mapping differs, and test date-only comparisons.
- [ ] **Single vs first:** `First()` throws when nothing matches, and `FirstOrDefault()` doesn't. Keep the current behavior unless it's an intentional change.
- [ ] **Ordering:** add explicit tie-breakers to `OrderBy` where the old query was ambiguous.
- [ ] **Exceptions:** constraint violations, concurrency conflicts, and missing rows throw different exceptions. Map them to the same caller-visible outcome.
- [ ] **Cache keys:** include every parameter that changes the result. Keep the tag names stable so existing purge calls still work.
- [ ] **Two SQL clients:** the old code may use `System.Data.SqlClient`, and EF uses `Microsoft.Data.SqlClient`. Both can load in one process. Verify in tests.
- [ ] **Transactions:** don't combine LLBLGen and EF operations in one unit of work. Keep each aggregate's writes on one ORM per request.
- [ ] **Navigation properties in POCOs:** avoid circular navigation graphs in models that are serialized or cached.
- [ ] **Missing ID returns zero, not an exception:** `InfoServiceRepository.GetIdForGuid` returns `0` for an unknown GUID because `FirstOrDefault()` on a `long` gives 0. Keep the zero contract or change every caller in the same step.
- [x] **Empty-table date sentinel:** `SentNewsletterRepository.GetLastSendDate` returns `DateTime.MinValue` on an empty table, not `null`, although the return type is `DateTime?`. Decided: keep the sentinel. The domain interface returns `DateTime` and documents `DateTime.MinValue`, and both providers are covered by parity tests.
- [ ] **Stale reads after writes that bypass the repository:** the `Calendar` result cache keeps returning old rows until the `Calendar` tag is purged. `Save` purges the tag, so keep that purge on every write path in the new implementation.
- [ ] **Duplicate check has two branches:** both ignore deleted rows, but only existing entries exclude their own Guid. `Guid != x` in SQL also excludes the 61 rows with a NULL Guid, while EF Core includes them by default. Both branches need parity tests.
- [ ] **Cache entry lifetime vs purge interval:** each query's lifetime comes from its `CacheDuration`. The `ResultsetCache` constructor argument is the purge interval in seconds (fixed to 86400 in `DbContext.cs`). Do not confuse the two.
- [ ] **Case-insensitive email lookup:** `InfoServiceRepository.GetRegistrationByEmail` matches case-insensitively because of the column collation, even though the setting is named `CaseSensitiveCollation`. Verify the new implementation against the real database collation.
- [ ] **Length checks in entity setters:** LLBLGen setters throw for too long strings, and model binding turns this into a field error. Plain properties do not, so add `[MaxLength]` to the edit models.
- [ ] **Entity state after a write without refetch:** after `GenericRepository.Save(entity, refetchAfterSave: false)`, reading any property throws `ORMEntityOutOfSyncException`. After `Delete`, reading properties throws `ORMEntityIsDeletedException`. Capture values before the call. Decide whether the EF version keeps these semantics or changes the callers in the same step.
- [ ] **`UpdateDateIfNotSet` semantics:** it sets the date only when the field is unset. It returns `true` without saving when a date already exists, and `(found: false, result: false)` for an unknown row. No caller uses it today, so it can be removed or kept as a plain method, but keep the test.
- [ ] **Unverified refetch defaults:** whether `Save(refetchAfterSave: true)` exposes database defaults (for example `''` for unset string columns) is not yet verified. Test this in the parity suite against the real schema.

---

## 9. Risks and mitigations

| Risk | Mitigation |
|---|---|
| Behavior differs in cases the tests don't cover | Parity suite with an edge-case dataset. Restored production-data copy. Golden fixtures. |
| Stale cache after a write | Shared caching decorator. Tests that verify purge after each write path. |
| Long period with two ORMs | Timebox the migration. Freeze LLBLGen code except for bug fixes. Track remaining aggregates. |
| Two implementations diverge during migration | Changes to an aggregate go to both implementations, or the aggregate is migrated first. Parity tests catch drift. |
| Regression after a flip | Config rollback to `LlbGen`. Keep the LLBLGen implementation until Phase 5. |
| Views or models still depend on entities | Phase 2 completes before Phase 3. Build fails if a legacy type is referenced in the web project. |
| Performance regressions in heavy queries | Compare generated SQL. Load-test the main aggregate before its flip. |
| Date or collation differences | Edge-case dataset. Explicit column types. Tests on the production collation. |

---

## 10. Definition of done

- [x] Every aggregate runs on EF Core. Done in Phase A (`59bf8b4`), and the `Persistence` setting no longer exists.
- [ ] Parity suite green on LocalDB and on the restored production-data copy. LocalDB is green (non-network suite 244/244). The production-data copy is not verified.
- [x] Integration tests green. The non-network suite passes 244/244; `CollectingTests` are excluded because they make live HTTP calls.
- [x] No LLBLGen packages, projects, or configuration remain in the solution (Phase C, `7040797`).
- [x] Golden fixtures kept as regression baselines (`Src\TournamentCalendar.Tests\Golden\`).
- [ ] Logging, monitoring, and deployment documentation updated. EF command logging is set in `AppSettings.Development.json`. Monitoring and deployment docs are not checked here.
- [x] This blueprint updated with lessons learned.

### Lessons learned

1. **Don't put LLBLGen and EF in one `TransactionScope`.** Two connections promote to MSDTC, and LocalDB rejects that. Parity tests commit rows with a `pt-` prefix and clean up in `TearDown` (section 6).
2. **Parity tests only prove what they encode.** Pair them with the edge-case dataset and golden fixtures (section 6).
3. **Parity tests found a real bug.** `NewsletterModel` used `Last()` instead of `First()` for `LastSendDate`, which returned the oldest of the top 4 newsletters. A regression test now covers it.
4. **Keep legacy quirks on purpose and document them.** Examples: the ordinal country filter, the `DateTime.MinValue` sentinel, and case-insensitive email lookup (see the status entries above).
5. **SQL and EF differ on NULL comparisons.** `Guid != x` in SQL excludes NULL rows, but EF includes them by default. Open: see the duplicate-check item above.
6. **Map the whole table when migrating an aggregate, and record intent per column.** The `InfoService` columns were left out because the app didn't read them. Inserts then wrote `''` until Option 3 (`7040797`).
7. **Call out caching behavior changes.** The EF decorators purge the cache in `finally`, so failed saves also purge it. Covered by open issue 3.
8. **Update status text when a flag flips.** The "Default stays LlbGen" lines stayed in place after Phase A.
9. **Replace SQL tracing before removing the old one.** EF command logging (`Microsoft.EntityFrameworkCore.Database.Command: Information`) was set before the LLBLGen DAL was removed.
10. **Exclude live-HTTP tests from the gate.** `CollectingTests` make network calls, so the gate uses `--filter "FullyQualifiedName!~CollectingTests"`.

---

## 11. Open issues

Issues to address later. Items 1 and 2 are the first two listed.

1. **Update returns false when the row is missing.** The legacy `LlbGenCalendarRepository.Save` returns false for an unknown id. The EF version matches this. Covered by `Save_UnknownId_ReturnsFalseInBoth`.
2. **Duplicate checks exclude NULL GUIDs on update.** Done. Both providers exclude only the row itself by `Id`, not by `Guid`. Covered by `GetPossibleDuplicate_NullGuidDuplicateOnUpdate_ReturnsDuplicateInBoth` and `GetPossibleDuplicate_NullGuidRowOnSelfUpdate_ReturnsNullInBoth`.
3. Done. The `finally` purge on failed saves in `CachingCalendarRepository` is covered by `CalendarCache_FailedSave_StillPurgesCache` (both providers).
4. Done. Accepted as legacy data. 21 `Calendar` rows have `PlayingAbilityFrom` greater than `PlayingAbilityTo`. Rows where `from` is the unlimited sentinel (99) are excluded, because `EditModel` does not swap "unlimited to X". The data is left unchanged. Display renders these rows with reversed bounds.
5. Done. `ValidateDateAttribute` computes its range on each call, because attribute instances are cached for the life of the process. The window is checked against today, not the time the attribute was built. Covered by `ValidateDateAttributeTests` (both providers). Client validation is disabled globally (`WebAppStartup.cs:111`), so no client rules are emitted. The boundaries are tested, but the drift over a long-running process is not. No clock seam is added (no change agreed).
6. Done. When the address changes, `InfoService.EditModel.TryGetLongitudeLatitude` clears the stored coordinates before the lookup, as `Calendar` does. If geocoding fails, the row is saved without coordinates, and the controller clears the user's location cookie. Covered by `InfoServiceWorkflowTests.Change_AddressField_DecidesAboutGeocoding` (both providers). A country change counts as an address change, as in `Calendar`, because it changes the geocoding result. `Change_AddressField_DecidesAboutGeocoding` expects this for `CountryId`. The earlier behaviour, where a country-only change kept the coordinates, is replaced.
7. Done. The Countries decorator caches the full table once under `countries:all` (1 day, tag `Countries`) and filters per request, so the key space is one entry. `GetAllCountries` was added to the domain interface and both providers. The filter is ordinal, which matches the existing case-sensitive behavior. Covered by `CountriesCache_ManyDistinctIdSets_LoadsAllCountriesOnce`, `CountriesCache_FiltersRequestedIds_IgnoringUnknownAndDuplicates`, `CountriesCache_GetAllCountries_ReturnsEveryCountry`, and `GetAllCountries_MatchesLlbGen`. Both providers 327/327.
8. Done. The `ct-` tests adopt the `pt-` purge. Every fixture calls `TestRowPurge.DeleteRowsWithPrefixAsync` in `TearDown`. It matches Calendar `Guid`, `PostalCode`, and `PostedByEmail`, and InfoService `Guid` and `Email`.
9. Done (tests only). `HybridCacheSerializationTests` writes `Tournament` and `Country` through an L2 cache, reads them from a second HybridCache instance, and asserts the factory does not run. Writes to L2 are background, so the test waits for the write to land. Reads go through the same wrapper as writes, because the raw `DistributedMemoryCache` missed the entry. Production registers no L2 (`WebAppStartup.cs:61`), so this is latent. Both providers 329/329.
10. Done at decorator level. `CalendarCache_DirectWriteStaysHidden_UntilSaveThroughDecorator` shows a direct write stays hidden until a save through the decorator. `ICalendarRepository.Save` is the only calendar write path, and both providers are wrapped. The HTTP workflow tests call `PurgeCache()` manually, so they do not prove the production purge.
11. The NU1902 and NU1903 package warnings are declined for now.
12. Done. Empty Guid on write matches LLBLGen in both aggregates, verified by code reading. Calendar: LLBLGen `SetText` (`LlbGenCalendarRepository.cs:150-155`) and EF `NullableText` (`EfCalendarRepository.cs:142-146`) both store NULL for an empty value in the nullable column. InfoService: both providers assign `Guid` directly (`LlbGenInfoServiceRepository.cs:53`, `EfInfoServiceRepository.cs:88`), so `""` is stored. No test covers an empty-Guid write. The domain reads NULL and `""` the same way.
13. Done (closed 2026-12-23). `NewsletterModel` takes `LastSendDate` from `Newsletters.First()` (newest) instead of `Last()` (oldest of the top 4), per the "LastSendDate: fix" instruction in `299b550`. This changes which tournaments appear in the next newsletter. The user confirmed the behavior change is intended.

---

## Appendix A: TournamentCalendar reference

| Item | Value |
|---|---|
| Target framework | `net10.0` for every project. EF Core 10 is the matching version. |
| Domain project | `TournamentCalendar.Domain` (new, correct spelling). No package references. Holds POCOs and repository interfaces. |
| Switch | None. EF Core is the only path since Phase A (`59bf8b4`). The `Persistence` section was removed. |
| Database | SQL Server, schema `dbo`, six tables: `Calendar`, `Country`, `InfoService`, `PlayingAbility`, `SentNewsletters`, `Surface` |
| LLBLGen version | SD.LLBLGen.Pro 5.13.1 (removed in Phase C, `7040797`) |
| Stored procedures | None. `RetrievalProcedures.cs` and `ActionProcedures.cs` are empty. |
| Repositories | `GenericRepository`, `CalendarRepository`, `CountriesRepository`, `InfoServiceRepository`, `SentNewsletterRepository` |
| Caches | `Calendar` tag, 60 minutes. `Countries` tag, 1 day. `ResultsetCache` purge interval is 86400 seconds (fixed from `TimeSpan.FromDays(1).Seconds`, which was 0). |
| Entities inherited by view models | None. All view models are decoupled. |
| Startup wiring | `WebAppStartup.cs`: `AddPersistence()` registers the EF repositories. No LLBLGen wiring remains. |
| Configuration | `Configuration/DbContext.config` no longer exists in the repository. |
| Case-sensitive lookup | `InfoServiceRepository`, `CaseSensitiveCollation = true`. The name is misleading: the email match is case-insensitive in practice, because of the column collation. |
| Tests | `BasicIntegrationTests.cs` and `CollectingTests.cs`, using LocalDB |

### Open schema questions (resolve before Phase 1)

- **DDL resolved:** `Src\DAL\SqlDDL\SQL Server (SqlClient)\CreateDDL_TournamentCalendar.sql` was synced to LocalDB. `TeamName`, `ClubName`, `Nickname`, and `UnSubscribedOn` were removed from `InfoService`, `Calendar.Info` is `nvarchar(2048)`, and `InfoService.UserPassword` is `nvarchar(50)`. The user confirmed production matches LocalDB. The `app` schema is kept and owned by `dbo` (`CREATE SCHEMA app AUTHORIZATION [dbo]`).
- **Unverified runtime effect:** the old `ResultsetCache(0)` purge interval was never confirmed at runtime. The fix to 86400 seconds is a deliberate change. Record it as a behavior change in the cutover notes.
- **Confirmed:** `CollectingTests` make live HTTP calls. Leave them untouched during the migration.

### Aggregate order (proposed)

1. Countries
2. SentNewsletter
3. InfoService
4. Calendar
5. GenericRepository operations, last

### TournamentCalendar-specific items to watch

- `CalendarRepository`: duplicate detection, prefetch of `Surface` and `PlayingAbility`, and the 60-minute cache.
- `InfoServiceRepository`: case-sensitive email lookup and `First()` behavior in `GetIdForGuid`.
- `CalendarEntityDisplayModel`: `Fields.Clone()` was replaced by `Tournament.CopyFrom` (done).
- `Models/Calendar/EditModel`: `IsNew`, `IsDirty`, and `Fields[]` logic was replaced by `Id` and `Tournament.HasSameValuesAs` (done).
- Done. The confirmation views bind to domain types (`ConfirmModel<Tournament>`, `ConfirmModel<InfoServiceRegistration>`). No LLBLGen type is referenced.
- Done. `Mailer` takes `ConfirmModel<Tournament>` and `ConfirmModel<InfoServiceRegistration>`.

## Appendix B: Schema changes with EF Core migrations

After the baseline, EF Core migrations are the only way to change the schema. The DDL script `Src\Database\SQL Server\CreateDDL_TournamentCalendar.sql` is a reference for the baseline only. Migrations do not update it.

### Setup (done)

| Item | Location | Purpose |
|---|---|---|
| `Microsoft.EntityFrameworkCore.Design` 10.0.10 | `TournamentCalendar.Data.csproj` (`PrivateAssets` all) | Lets the `dotnet ef` tools read the model. |
| `AppDbContextFactory` | `Ef\AppDbContextFactory.cs` | Design-time factory. Uses the connection string in the `TOURNAMENTCALENDAR_CONNECTION` environment variable, or LocalDB `TournamentCalendar` if the variable is not set. |
| Baseline migration `20261226185631_Baseline` | `Ef\Migrations\` | Empty `Up` and `Down`. It adopts the schema that already existed. `database update` only records it in `dbo.__EFMigrationsHistory`. Do not edit it. |
| `Microsoft.Data.SqlClient` 8.0.0 | `TournamentCalendar.Data.csproj` | Replaces 6.1.x, whose dependencies raised NU1902/NU1903 advisories. Those warnings made `dotnet ef` exit with code 1. |
| `Microsoft.Bcl.Cryptography` 10.0.16 (pinned) | `TournamentCalendar.Data.csproj` | Its 10.0.15 dependency has advisory GHSA-jhxf-6qff-p2jg (fixed in 10.0.16). Remove the pin after the .NET 10 runtime on the machines and servers is 10.0.16 or later. |

All `dotnet ef` commands below run from the solution root:

```
dotnet ef migrations list --project Src\TournamentCalendar.Data\TournamentCalendar.Data.csproj
```

`migrations list` shows which migrations are applied and which are pending.

### What a migration can and cannot do

A migration is C# code with an `Up` method (apply) and a `Down` method (undo). EF translates its `MigrationBuilder` calls to SQL Server.

It can:

- Create and drop tables, columns, indexes, primary keys, and foreign keys.
- Alter a column's type, length, nullability, or default.
- Rename tables and columns. Use `RenameColumn`; otherwise EF may generate a drop and an add, which loses data.
- Change data with `InsertData`, `UpdateData`, `DeleteData`, or raw SQL through `migrationBuilder.Sql(...)`.
- Record each applied migration in `dbo.__EFMigrationsHistory`, so `database update` runs only the pending migrations, in order.

It cannot:

- Adopt an existing schema. EF does not compare the database with the model; it trusts the history table. This is why the Baseline is empty. `EntityLengthTests` and `EntityRelationshipTests` are the checks that the model matches the DDL.
- Undo data loss. `Down` after `DropTable` or `DropColumn` cannot restore the data. Take a backup first.
- Generate an inverse for raw SQL. `Sql(...)` has no automatic reverse, so `Down` must be written by hand.
- Detect changes made outside EF. If someone edits the schema in SSMS, EF does not notice, and a later migration can fail or act on a wrong assumption.
- Run by itself. The app never calls `Migrate()`, so migrations run only when `dotnet ef database update` is run. Production changes only when you apply it.
- Read the C# model at run time. `Up` and `Down` are fixed code. The model snapshot is used only to compute the next migration's diff.

Review generated code before applying it. EF may propose a drop and recreate when a column type changes or a column is renamed, and that deletes data. Check `Up` first, especially for production.

### Add a table or column

1. Add the entity in `Ef\Entities\`. Give it an `Id` key, even for a single-column table. Strings need an explicit `nvarchar(n)` (`StringColumns_AreNvarcharOfTheirMaxLength`).
2. Add the configuration in `Ef\Configurations\`: `ToTable("Name", "dbo")`, the key, and `HasMaxLength` or `HasPrecision`.
3. Add a `DbSet<>` to `Ef\AppDbContext.cs`.
4. Generate the migration:
   ```
   dotnet ef migrations add <Name> --project Src\TournamentCalendar.Data\TournamentCalendar.Data.csproj --output-dir Ef\Migrations
   ```
5. Review the generated `Up` and `Down`.
6. If there is a new foreign key, update the expected list in `EntityRelationshipTests.ForeignKeys_MatchTheDdl`.
7. Run the tests (`TournamentCalendar.Tests`). `EntityLengthTests` and `EntityRelationshipTests` check the model against the rules above.
8. Apply the migration to LocalDB:
   ```
   dotnet ef database update --project Src\TournamentCalendar.Data\TournamentCalendar.Data.csproj
   ```
9. Apply it to production only after an explicit confirmation and a database backup. Set the connection string for the current shell only, so it is not written to a file:
   ```
   $env:TOURNAMENTCALENDAR_CONNECTION = '<production connection string>'
   dotnet ef database update --project Src\TournamentCalendar.Data\TournamentCalendar.Data.csproj
   Remove-Item Env:TOURNAMENTCALENDAR_CONNECTION
   ```
10. Commit the entity, configuration, `AppDbContext` change, and the migration files (`Ef\Migrations\`, including the `.Designer.cs` file and `AppDbContextModelSnapshot.cs`) together.

### Database-first alternative (exception only)

The steps above are the default. As an exception, a table can be created with a hand-written `CREATE TABLE` in SSMS, followed by a migration with an empty `Up` and `Down`, as was done for the Baseline. The migration then only records the change in `dbo.__EFMigrationsHistory`. This only works if the table already exists in every database that runs the migration, including fresh installs. Because `Down` is empty, `database update <PreviousMigrationName>` does not drop the table, so undoing it needs a manual `DROP TABLE`. For a new table, use the migration route above, since the migration creates it in every database.

### Undo a migration

Once a migration is applied to production, do not remove it. Add a new migration that reverses the change instead. For a migration that is only applied locally:

1. Roll back the database to the previous migration. This runs the `Down` method and drops the table or column:
   ```
   dotnet ef database update <PreviousMigrationName> --project Src\TournamentCalendar.Data\TournamentCalendar.Data.csproj
   ```
2. Remove the migration files and revert the model snapshot:
   ```
   dotnet ef migrations remove --project Src\TournamentCalendar.Data\TournamentCalendar.Data.csproj
   ```
3. Delete the entity and configuration files, and remove the `DbSet<>`.
4. Run the build and the tests.
