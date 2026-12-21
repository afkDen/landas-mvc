# Capabilities — landas-mvc

> Tools, constraints and project decisions.

Plan source: idea · updated 2026-12-21 · **2 undecided**

| Need | Status | How it is covered | Area | Limits |
|---|---|---|---|---|
| Data storage | CHOOSE | options: db-supabase | db-prisma | db-neon | database | Drizzle has no skill; Context7 covers its docs. |
| Maps and location | GAP | — | maps-geo | Scout a maps skill or MCP server; a provider key will be needed. |

## Undecided

- **Data storage** (database, CHOOSE): the architect picks one of db-supabase, db-prisma, db-neon
- **Maps and location** (maps-geo, GAP): nothing in Tier 1. Scout a maps skill or MCP server; a provider key will be needed.

## Notes

- Add findings the table cannot hold here (version constraints, licenses, fallbacks). This section is yours; the table above is regenerated.
