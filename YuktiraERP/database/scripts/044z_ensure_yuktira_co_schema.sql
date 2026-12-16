-- Forward fix: 045_module_gap_tables creates CO tables in the legacy
-- yuktira_co schema, which no earlier script created. Create it first.
-- Sorts after 044_* and before 045_*.

CREATE SCHEMA IF NOT EXISTS yuktira_co;
