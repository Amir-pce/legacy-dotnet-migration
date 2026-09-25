# Incremental .NET migration

A real .NET Framework 4.8 service, and a .NET 10 application taking it over one route at
a time. Both run at once. A caller sees a single API and cannot tell which routes have
moved.

This is the strangler fig pattern, and it is how an application that a business depends
on gets modernised without a rewrite that lands all at once a year from now.

```
                     ┌──────────────────────────────┐
  client  ──────────▶│  Modern  (.NET 10)           │
                     │                              │
                     │  /api/products      handled  │
                     │  /api/products/{id} handled  │
                     │                              │
                     │  everything else ──┐         │
                     └────────────────────┼─────────┘
                                          │ YARP
                                          ▼
                     ┌──────────────────────────────┐
                     │  Legacy  (.NET Framework 4.8)│
                     │  Web API 2 on OWIN           │
                     │  /api/categories             │
                     │  /api/stock/low              │
                     └──────────────────────────────┘
                                 │
                     ┌───────────┴──────────────────┐
                     │  SQL Server — not migrated   │
                     └──────────────────────────────┘
```

## The legacy side is genuinely legacy

`src/Legacy` targets `net48`, which means the compiler runs at **C# 7.3**. No records,
no top-level statements, no nullable reference types, no async streams. That constraint
is not decoration — it is what the code being migrated actually looks like, and it is
enforced by the target framework rather than by convention.

It is ASP.NET Web API 2 self-hosted on OWIN, with raw ADO.NET called synchronously
straight from the controller actions and no dependency injection. It builds with the
.NET 10 SDK alone, through `Microsoft.NETFramework.ReferenceAssemblies`, so no Visual
Studio install is needed to run any of this.

## Running it

Two processes and a SQL Server. The legacy application creates and seeds the database on
first start.

```bash
dotnet run --project src/Legacy    # http://localhost:5301
dotnet run --project src/Modern    # http://localhost:5212  ← the front door
```

Point clients at the modern application only. Nothing should reach port 5301 directly
once the proxy is in place.

## What answers what

Every response carries `X-Served-By`, so the routing is visible from outside:

| Route | Served by |
| --- | --- |
| `GET /api/health` | `modern-net10` |
| `GET /api/products` | `modern-net10` — migrated |
| `GET /api/products/{id}` | `modern-net10` — migrated |
| `GET /api/categories` | `legacy-net48` — proxied |
| `GET /api/stock/low` | `legacy-net48` — proxied |

Moving the next route is a three-line change: write the handler in `src/Modern`, map it
above `MapReverseProxy()`, and add it to the `Migration:Routes` list that `/api/health`
reports. The catch-all route is registered last, so anything the modern application
claims wins and everything else still falls through.

Deleting the old code is a **separate** step, taken later. Nothing about the transition
depends on it, which means a route can be moved back by deleting one handler if it
misbehaves in production.

## The condition that makes it safe

A migrated route has to be indistinguishable from the one it replaced. `tests/parity.ps1`
calls every route both directly on the legacy application and through the modern front
door, then compares status codes and bodies:

```
Result Route                          Served   Status    Body
------ -----                          ------   ------    ----
PASS   /api/products                  migrated 200 / 200 identical
PASS   /api/products?category=Sensors migrated 200 / 200 identical
PASS   /api/products/1                migrated 200 / 200 identical
PASS   /api/products/3                migrated 200 / 200 identical
PASS   /api/products/999              migrated 404 / 404 identical
PASS   /api/categories                proxied  200 / 200 identical
PASS   /api/stock/low                 proxied  200 / 200 identical
PASS   /api/stock/low?threshold=50    proxied  200 / 200 identical

8 identical, 0 differing
```

Run it after moving anything:

```bash
powershell -File tests/parity.ps1
```

## Details that decide whether this works

**The database does not move.** Both applications read the same tables throughout. The
schema is the thing with the longest tail of dependencies, so it is migrated last or not
at all, and keeping it shared is what lets two applications serve the same data
simultaneously.

**JSON has to match, including the casing.** Web API 2 camel-cases property names through
its Newtonsoft formatter. The migrated endpoints camel-case their SQL column names by hand
to produce the same keys. Get this wrong and every client breaks on the routes you moved
— quietly, because the status code is still 200.

**Error shapes have to match too.** Web API's `NotFound()` returns 404 with an empty body.
`Results.NotFound()` does the same, which is why the 999 case is in the parity test: a
client treating an empty 404 as "no such product" has to keep working.

**Parity is checked on values, not text.** The two serialisers order properties
differently, which is an implementation detail. The test re-serialises both sides before
comparing so it fails on real differences rather than on key order.

## Layout

```
src/Legacy/          .NET Framework 4.8 — Web API 2 on OWIN, ADO.NET, C# 7.3
  Store.cs           data access, untouched by the migration
  Controllers.cs     the original controllers
  Program.cs         OWIN self-host

src/Modern/          .NET 10 — the front door
  Program.cs         migrated routes first, YARP catch-all last
  Migrated/          endpoints that have moved across
  appsettings.json   proxy configuration and the migrated-route list

tests/parity.ps1     old vs new, route by route
```
