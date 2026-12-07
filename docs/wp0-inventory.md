# WP0 inventory — `IFilterJsonConverter` call sites and stored payload shape

The other half of WP0 (`docs/plans/query-remoting-and-filter-model.md`, §4 WP0). No code changes; this
is the evidence WP2b's migration is designed against.

## 1. What `IFilterJsonConverter` is

[`src/Kapok.Core/Filter/IFilterJsonConverter.cs`](../src/Kapok.Core/Filter/IFilterJsonConverter.cs) is a
`System.Text.Json` `JsonConverter<IFilter>` that serializes/deserializes an `IFilter`'s
`FilterExpression` via `Nuqleon.Linq.Expressions.Bonsai.Serialization` (`ExpressionSlimBonsaiSerializer`)
— a **general-purpose LINQ expression tree (de)serializer**. `Read` parses arbitrary Bonsai JSON, turns
it into an `ExpressionSlim`, calls `.ToExpression()`, and constructs a `Filter<TEntity>` by reflection.
There is no allowlist of expression node kinds, method calls, or types anywhere in this path — anything
representable as a Bonsai expression tree deserializes and is later compiled and executed. This is the
RCE surface item 1 of the rules this phase exists to close (§"No expression tree is ever deserialized").

One structural oddity worth noting precisely: the type is declared in `Kapok.Core` (production code,
`Kapok.Core.csproj`) but under namespace `Kapok.Core.UnitTest.Filter` — it reads as test scaffolding that
was never moved, but it ships in the production assembly and is used by production code (§2 below).

## 2. Call sites

| File:line | Usage |
|---|---|
| [`src/Kapok.View/MetadataEngine.cs:122`](../src/Kapok.View/MetadataEngine.cs) | `GetPageListViews` — **read path**. Registers `new IFilterJsonConverter()` into `JsonSerializerOptions` used to deserialize every `PageListView`/`UserPageListView` row's `Data` column into a `DataSetListView`. |
| [`src/Kapok.View.UnitTest/DataSetListViewTest.cs:37,54`](../src/Kapok.View.UnitTest/DataSetListViewTest.cs) | Round-trip serialize/deserialize tests for `DataSetListView` with an embedded `Filter`. |
| [`src/Kapok.Core.UnitTest/Filter/FilterSerializationTest.cs:53,65`](../src/Kapok.Core.UnitTest/Filter/FilterSerializationTest.cs) | Direct converter round-trip test (`IFilterJsonConverterTest`), plus a second test (`BonsaiSerializationTest`) that exercises the underlying Nuqleon serializer without the converter wrapper. |

Package references to remove alongside the converter in WP2b:
[`src/Kapok.Core/Kapok.Core.csproj:30`](../src/Kapok.Core/Kapok.Core.csproj) and
[`src/Kapok.Core.UnitTest/Kapok.Core.UnitTest.csproj:15`](../src/Kapok.Core.UnitTest/Kapok.Core.UnitTest.csproj)
(`Nuqleon.Linq.Expressions.Bonsai.Serialization` 1.0.0-beta.24).

`src/Kapok.View/ListPage.cs` does **not** call the converter directly — it only consumes an
already-deserialized `DataSetListView.Filter` (`ListPage.cs:166-170`,
`DataSet.Filter.Add((IFilter<TEntry>)CurrentListView.Filter, FilterLayer.Application)`). It is still a
call site in the sense that it is downstream of `GetPageListViews` and needs to keep working once
`GetPageListViews` returns a `DataSetListView` whose `Filter` may now be `null` for a stored view that
degrades on load (WP2b's mitigation) — `ListPage.cs:169` already guards with `if (CurrentListView.Filter
!= null)`, so no `ListPage.cs` change is anticipated, but it is the reason the degrade-not-throw
behaviour (below) is safe: nothing downstream assumes `Filter` is non-null.

### An asymmetry worth fixing while migrating

The **write** path, `MetadataEngine.SavePageListView` (`MetadataEngine.cs:175`), calls
`JsonSerializer.Serialize(dataSetListView)` with **no `JsonSerializerOptions` and no converter at all** —
only the read path registers `IFilterJsonConverter`. `DataSetListView.Filter` is declared as the
interface type `IFilter?`; without a converter, `System.Text.Json`'s default reflection-based writer has
no instructions for serializing an `IFilter` (its only public surface is `FilterExpression`, an
`Expression`, plus an event and a method — none of it maps to JSON) and will either write `{}` or throw,
depending on exact runtime behavior. Net effect: **it is not clear the filter half of a saved list view
has ever round-tripped correctly in practice** — `SavePageListView` likely already drops or mangles the
filter on save, independent of anything WP2b changes. WP2b should apply `FilterRuleCodec`
symmetrically to both `GetPageListViews` and `SavePageListView`, which incidentally fixes this
pre-existing asymmetry as a side effect.

## 3. Shape of `PageListView`/`UserPageListView.Data`

[`src/Kapok.View/DataModel/PageListView.cs:44-48`](../src/Kapok.View/DataModel/PageListView.cs): `Data`
is a plain nullable `string?` column (not `byte[]`), doc-commented as "JSON object holding a serialized
`DataSetListView`". Composite key `PageId` (`Guid`) + `Name` (`string`, max 128). `UserPageListView`
follows the same shape with an added `UserId` key component.

[`src/Kapok.View/Data/DataSetListView.cs`](../src/Kapok.View/Data/DataSetListView.cs) is what gets
serialized into `Data`: `Name`, `DisplayName` (localized `Caption`), `Columns`
(`List<ColumnPropertyView>?`), `SortDirection`, and `Filter` (`IFilter?`, the only field routed through
`IFilterJsonConverter`). `EntityType` and `SortBy` are `[JsonIgnore]`. **WP2b's degrade-on-failure
mitigation only needs to null out `Filter` and re-serialize/re-read the rest** — every other field is
already plain-data JSON with no expression-tree dependency, so a parse failure isolated to the `Filter`
sub-object naturally leaves the rest intact once the codec replaces this converter with one that fails
per-field rather than per-document (see WP2b acceptance criteria in the plan).

### A concrete stored payload (from `DataSetListViewTest.DeserializeTest`)

The embedded fixture at
[`src/Kapok.View.UnitTest/DataSetListViewTest.cs:47`](../src/Kapok.View.UnitTest/DataSetListViewTest.cs)
is a real (if synthetic) example of what ships in `PageListView.Data` today. Its `Filter.Context`
contains an `Assemblies` array with **fully assembly-qualified names including version**, e.g.:

```
"Kapok.View.UnitTest, Version=1.0.0.0, Culture=neutral, PublicKeyToken=fb21470c71926024"
"System.Private.CoreLib, Version=6.0.0.0, Culture=neutral, PublicKeyToken=7cec85d7bea7798e"
```

plus a `Members`/`Types`/`Expression` s-expression-like structure encoding the compiled predicate
(`e => e.Name.StartsWith("Jack")` in this fixture) and a Bonsai format version (`"Version":"0.9.0.0"`).

## 4. Quantifying already-unreadable payloads — not measurable from this repository

The plan's WP0 asks to "quantify how many stored payloads are already unreadable because of the embedded
assembly versions" so that number can decide whether an offline one-shot converter is worth writing.
**Kapok is a framework repository with no deployed database and no corpus of real `PageListView` rows to
sample** — that data lives only in a deployed database of an application built on Kapok. Application
source alone is not enough either: the number needs real `PageListView` rows accumulated across real
releases, so it has to come from whoever owns those environments. Producing it means attempting to
deserialize every stored `Data` payload with the current converter and counting failures before vs.
after each historical version bump.

What can be said from the payload shape alone, to make that later measurement cheap to reason about:

- **Every stored filter payload embeds the exact assembly-qualified name (including version) of every
  type the compiled expression touches** — the entity type, every property type, and any BCL type
  referenced in the predicate (`System.String`, `System.Func\`2`, etc.). Standard .NET type resolution
  from an assembly-qualified name matches on name **and version** by default; nothing in
  `IFilterJsonConverter` or the Nuqleon deserializer sets up version-tolerant binding redirects.
- Kapok's own `CHANGELOG.md`/versioning convention bumps `Version` per-project on essentially every
  release (`CLAUDE.md`: "Package `Version` is set per-project in each `.csproj` and must be bumped
  there"). Any release that changes the version of an assembly that defines a type appearing in a stored
  filter — the entity's own assembly (almost always the *application's*, not Kapok's) — is a candidate
  to break that payload's `Assemblies` entry.
  - **Caveat:** whether this "breaks" the payload strictly depends on the Nuqleon Bonsai deserializer's
    actual type-resolution leniency (exact match vs. a `Type.GetType`-style fallback that ignores
    version). That was not verified against the Nuqleon package internals as part of this inventory — it
    is exactly the kind of ambiguity the offline-converter decision in WP2b should resolve empirically
    (attempt-and-count) rather than by further static analysis.
- Practical implication for WP2b: because every application release is a plausible breaking point, the
  realistic expectation is that **a nontrivial and growing fraction of stored filters are already
  unreadable in any application that has shipped more than a couple of releases since a given saved view
  was created** — which is the concrete argument for WP2b's decision to degrade (drop the filter, keep
  the view) rather than invest in an offline one-shot converter: a converter would only recover payloads
  saved since the *last* version bump of whichever assembly happens to be involved, a shrinking and
  unpredictable set.

## 5. Survey of LINQ constructs outside the §3.2 filter vocabulary

Evidence for a later go/no-go decision on WP4 (the LINQ→`QueryRequest` translator) — not acted on here,
per the plan's explicit instruction ("Report the counts; do not act on them").

### `kapok-fwk` itself (`src/*/`, product code only)

Counted by category (joins / anonymous-type projections over an `IQueryable` / `GroupBy` / correlated
`Any`/`All` over a navigation inside a query):

| Category | Count | Representative example |
|---|---|---|
| Joins (`.Join`, query-syntax `join`, two queryables combined) | 0 | none found (the only `.Join(` hits are `string.Join`) |
| Anonymous-type projections over an `IQueryable` | 4 | `Kapok.View/MetadataEngine.cs:131,147` — `select new { lv.Data }` over a `PageListView`/`UserPageListView` queryable; `Kapok.Core/BusinessLayer/AutoCalculatePropertiesExtension.cs:186` — dynamically-built anonymous-type `Select` via `Expression.MemberInit` |
| `GroupBy` | 1 | `Kapok.Core/Data/EntityService.cs:236` — `entries.AsQueryable().GroupBy(groupByLambdaExpression)`, used for data-partition (tenant/company) sharding, not business filtering |
| Correlated `Any`/`All` over a navigation, inside a query | 0 | the closest analog, `Kapok.Acl/Authentication/DbUserIdentity.cs:37`, iterates an already-materialized in-memory object graph, not a translated subquery |

No `.Select(x => new SomeNamedType {...})` projection pattern occurs in product code at all. Framework
code overwhelmingly already funnels filtering through `Where(predicate)`-shaped expressions — consistent
with the fact that `FilterExpressionParser`/`PropertyFilterStringFilter` are themselves the primary
producers of query predicates here, and both only ever emit the constrained vocabulary this phase models.

### Overall assessment

Within `kapok-fwk` itself, essentially none of the framework's own LINQ falls outside the §3.2
vocabulary — a full LINQ-to-`QueryRequest` translator (WP4) would have almost nothing of the
framework's own code to translate today. This says nothing about application code built on Kapok,
which has to be surveyed separately before deciding on WP4.
