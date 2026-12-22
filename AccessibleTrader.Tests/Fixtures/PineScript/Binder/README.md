# Pine binder fixtures

`errors/`: 64 deliberately wrong Pine Script files, written for this project (GPL-3.0-or-later, like the
rest of the repository). Each one has exactly one compile-time mistake. Line 2 says which diagnostic the
binder must give and where its span starts: `// expect PINE2xxx at line:column` (1-based; a tab counts
as one column). Every file parses cleanly; the mistake is one the binder (phase 2 of
`docs/PINE_SCRIPT_DESIGN.md`) must find: a name, type, qualifier, argument or version rule.

Where TradingView's own compiler was asked about a case, the design document's "Phase 2 result" says so.
