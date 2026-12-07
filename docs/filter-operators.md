# Filter operators — DSL to wire mapping

This document is WP0 of `docs/plans/query-remoting-and-filter-model.md`: the full mapping from Kapok's
per-property filter-string DSL (`FilterExpressionParser`, `TextParser`, `ExpressionHelper`) to the wire
vocabulary (`FilterOperator`, §3.2 of the plan) that `FilterRuleCodec` reads and writes. It is the
single source of truth both ends of the wire (and anyone hand-writing a filter string) should read.

## Where the DSL runs

`FilterExpressionParser` is instantiated once per property (`PropertyFilterStringFilter`,
`PropertyFilterViewModel`) — `_propertyMemberExpression` is fixed to that one property for the lifetime
of the parser. Everything the grammar produces is therefore either:

- a single comparison against that property, or
- a boolean tree (`&`/`|`/parentheses, though parentheses only group the arithmetic sub-grammar — see
  below) of such comparisons.

This is exactly the shape `IFilterNode` models: `ParseToNode()` walks the same grammar `Parse()` always
did and returns that structure directly; `Parse()` is now defined as
`FilterNodeCompiler.ToExpression(ParseToNode(), …)` — one grammar, one semantics.

## DSL → wire key mapping

| Kapok DSL | Meaning | Wire key(s) |
|---|---|---|
| *(bare value, no operator)* | equal | `_eq` (folds to `_null: true` when the value is the literal `null`) |
| `=`, `==` | equal | `_eq` (same null fold) |
| `!=`, `<>` | not equal | `_neq` (folds to `_null: false` when the value is `null`) |
| `>` | greater than | `_gt` |
| `>=` | greater than or equal | `_gte` |
| `<` | less than | `_lt` |
| `<=` | less than or equal | `_lte` |
| `~` *(explicit)* | case-insensitive wildcard match | `_ilike`, narrowed — see below |
| `!~` *(explicit)* | negated case-insensitive wildcard match | `_not` wrapping the above |
| a bare string containing `*`/`?` | case-insensitive wildcard match (this check runs **before** the general grammar and before the static-equality fast path — see "Wildcard precedence" below) | `_ilike`, narrowed — see below |
| leading `!` on a wildcard string | negated wildcard match | `_not` wrapping the above |
| `&`, `and` | boolean AND | `_and` (n-ary; two or more sibling comparisons in the DSL's `&`-chain collapse into one `_and` node) |
| `\|`, `or` | boolean OR | `_or` (n-ary, same collapsing) |
| `( … )` | groups an **arithmetic** sub-expression on the right-hand side of a comparison (e.g. `Property > (5 + 3) * 2`) — not boolean grouping. A comparison's left-hand side is always the fixed property; nothing in the grammar ever puts a paren where a property reference is expected. | not on the wire — folded to a constant, see below |
| `null` (as a value) | null literal | `_null` — see the fold rule above; there is no separate "is not null" key |
| `+` `-` `*` `/` `%`/`mod` `<<` `>>` on the right-hand side | arithmetic | **constant-folded client-side.** The parser evaluates the sub-expression with `Expression.Lambda(...).Compile().DynamicInvoke()`; if it references the entity (i.e. isn't closed over constants alone) `ParseToNode()` throws `ParseException` rather than putting an expression on the wire. |
| an unrecognised bare identifier, when the property is an enum | enum literal | the resolved enum member, serialized by **CLR member name** (never the localized display name — see `docs/plans/query-remoting-and-filter-model.md` §3.2) |
| OData-style aliases: `eq` `ne` `lt` `le` `gt` `ge` `and` `or` `not` `mod` | same as the symbolic operator | same wire key as the symbol (`TextParser.PredefinedAliases` rewrites the token before parsing even sees it) |

### Wildcard narrowing

A wildcard pattern (from `~`, `!~`, or a bare string containing `*`/`?`) is narrowed to the more specific
operator when it has exactly the shape a single leading, trailing, or enclosing `*` produces, and no `?`
at all — this keeps the common case (`"Sm*"`, `"*Sm"`, `"*Sm*"`) off the general pattern-matching path:

| DSL pattern | Wire key | Value |
|---|---|---|
| `*text` (single leading `*`, no `?`) | `_iends_with` | `text` |
| `text*` (single trailing `*`, no `?`) | `_istarts_with` | `text` |
| `*text*` (exactly two `*`, no `?`, no `*` inside `text`) | `_icontains` | `text` |
| anything else containing `*`/`?` | `_ilike` | the pattern verbatim, using Kapok's own `*`/`?` wildcard convention (not SQL `%`/`_`) |

`FilterExpressionParser` never emits the ordinal (`_contains`/`_starts_with`/`_ends_with`/`_like`) family —
those exist for a LINQ translator (`string.Contains`/`.StartsWith`/`.EndsWith` with
`StringComparison.Ordinal`) that this phase does not build. `_regex` is deliberately absent from the
vocabulary entirely (a ReDoS surface with no SQL equivalent) — nothing in the DSL or this phase's
producers can request it.

### Wildcard precedence

`ParseToNode()` (and, before it, `Parse()`) checks, **in this order**, stopping at the first that applies:

1. Try the whole string as a **static value** for the property's CLR type (`FilterStringToPropertyValue`).
   For a string property this succeeds for almost anything (`*`/`?` are not in the string branch's
   `operatorChar` reject-list), which is exactly why step 2 exists and runs unconditionally next.
2. **Unconditionally**, if the property is a string and the raw text contains `*` or `?`, that overrides
   step 1's result with the wildcard node (with the narrowing above and the `!`-prefix negation).
3. Only if neither of the above produced a result does the general `&`/`|`/comparison grammar run.

Consequence worth knowing: a `*`/`?` **inside** an explicit `~ pattern` or `!~ pattern` expression, or
inside a parenthesized arithmetic sub-expression, still triggers step 2 first — the *whole* input string
is what step 2 tests, not just the part after `~`. `~ Hello` (no wildcard characters) reaches the general
grammar's `Tilde` token and compiles to a plain `_ilike` with the literal pattern `Hello` (no wildcards is
a valid, if unusual, `_ilike` pattern — an exact case-insensitive match). This is pre-existing behaviour,
unchanged by the introduction of the node model.

## The full wire vocabulary

Every operator below is compiled by `FilterNodeCompiler`; only the ones the DSL parser can currently
produce are marked "DSL". The rest exist for `FilterRuleCodec.Read` (any well-formed document, from any
producer) and are ready for the LINQ translator when/if that phase is built.

| Group | Wire key | Value shape | DSL? |
|---|---|---|---|
| Comparison | `_eq` | scalar | yes |
| | `_neq` | scalar | yes |
| | `_lt` `_lte` `_gt` `_gte` | scalar | yes |
| Set | `_in` | array | no |
| Null/empty | `_null` | boolean (`true` = is null, `false` = is not null) | yes (via the fold rule) |
| | `_empty` | boolean (`true` = null-or-empty, `false` = neither); strings and collections | no |
| String, case-insensitive | `_icontains` `_istarts_with` `_iends_with` | scalar | yes (narrowed wildcard) |
| | `_ilike` | scalar, `*`/`?` wildcard pattern | yes (general wildcard) |
| String, ordinal | `_contains` `_starts_with` `_ends_with` `_like` | scalar | no (LINQ translator only) |
| Range | `_between` | two-element array `[lower, upper]` | no |
| Logical | `_and` `_or` | array of filter objects | yes |
| | `_not` | one filter object | yes |

**Unknown keys are rejected, not ignored** (both ends of the wire are Kapok's own — an unknown key is a
version mismatch, not something to skip past). **Anything outside this vocabulary throws at build time**
with the offending expression printed — never a silently different result set.

## Case sensitivity — the likely source of local/remote divergence

Kapok's `~` (and bare-wildcard-string) DSL syntax has always compiled to `EF.Functions.Like`, which under
SQL Server's and SQLite's default collations (`SQL_Latin1_General_CP1_CI_AS`, `NOCASE`) is
**case-insensitive**. That is why the DSL's wildcard family maps to the `_i…` operators, not the plain
ones: it is documenting existing behaviour, not choosing new semantics.

Two providers now implement this family (`IFilterOperatorProvider`, one per query backend):

- **`EfCoreFilterOperatorProvider`** — `_ilike`/`_like` compile to `EF.Functions.Like`; the `_i…`
  contains/starts-with/ends-with family compiles to plain `string.Contains`/`.StartsWith`/`.EndsWith`
  (EF Core translates these to a `LIKE '%…%'`-shaped clause, so they inherit the same
  collation-dependent case sensitivity — there is no way to request true ordinal matching through
  `EF.Functions.Like` at all, so the ordinal (`_contains` etc., non-`_i…`) family, while compiled, has
  no better-than-collation guarantee under this provider either).
- **`InMemoryFilterOperatorProvider`** — used for virtual entities (`InMemoryRepository<T>`, see finding
  2.1). `_i…` compiles to `string.Contains`/`.StartsWith`/`.EndsWith`/a wildcard matcher with
  `StringComparison.OrdinalIgnoreCase`; the ordinal family uses `StringComparison.Ordinal`. This is a
  **guaranteed** distinction, unlike the EF Core provider's collation-dependent one.

**Practical consequence:** an `_i…` filter gives guaranteed case-insensitive results in memory and
collation-dependent (in practice, case-insensitive under Kapok's supported databases) results under EF
Core. If a database is ever configured with a case-sensitive collation, `_i…` filters would diverge from
their name under that provider — this is the single most likely source of "the remote/in-memory result
differs from the SQL result" bug reports once more backends exist. There is no code fix available at this
layer; it is a property of the SQL `LIKE` operator itself. Document the collation requirement wherever
Kapok recommends a database setup.

## Value serialization conventions (pinned by WP2's tests)

| CLR type | Wire representation |
|---|---|
| `byte[]` | base64 |
| `Guid` | `"D"` format (`xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx`) |
| `DateTime`/`DateTimeOffset` | round-trip `"O"` format, but see below |
| `decimal` | number, without precision loss |
| `enum` | CLR member name (never the localized display name — see `EnumExtension.EnumValueToDisplayName`, which the DSL's *filter-string* form uses but the wire form must not) |

**`DataTypeAttribute` distinction:** `DateTime` properties decorated with `[DataType(DataType.Date)]`,
`[DataType(DataType.Time)]`, or `[DataType(DataType.DateTime)]` carry that distinction into the DSL's
filter-*string* form already (`FilterExpressionParser.PropertyValueToFilterString`/
`FilterStringToPropertyValue` format/parse with `"d"`/`"T"`/`"G"` respectively, culture-dependently). The
wire form is culture-invariant (`"O"`), but the same Date/Time/DateTime distinction must round-trip
through it — a `[DataType(DataType.Date)]` property's time-of-day component must not silently reappear
after a decode. `FilterRuleCodec`'s round-trip tests pin this.

## Known limitation the DSL still has: culture-dependent parsing

`PropertyFilterStringFilter` parses with `Thread.CurrentThread.CurrentUICulture` (both `PropertyFilter.cs`
call sites carry a `// TODO: should be taken from the view domain` comment). A German user's
`31.12.2026` is meaningless to an invariant-culture reader. This is a client-side-only concern for filter
*strings* — `IFilterNode` values are always culture-invariant CLR values by the time they reach
`ToFilterNode()`/the wire, so it does not leak into the wire format itself, but it is a known source of
"the filter string I typed doesn't parse the same way for a colleague in another locale" reports,
unrelated to and not fixed by this phase.
