BEGIN;

CREATE SCHEMA IF NOT EXISTS planning_poker;

CREATE TABLE IF NOT EXISTS planning_poker.rooms (
    code text PRIMARY KEY CHECK (code ~ '^[0-9A-F]{10}$'),
    state jsonb,
    next_presence_expiry timestamptz,
    player_sessions integer NOT NULL DEFAULT 1,
    rounds_revealed integer NOT NULL DEFAULT 0,
    votes_revealed integer NOT NULL DEFAULT 0
);

CREATE INDEX IF NOT EXISTS rooms_active_expiry
    ON planning_poker.rooms (next_presence_expiry) WHERE next_presence_expiry IS NOT NULL;

CREATE TABLE IF NOT EXISTS planning_poker.visitors (
    visitor_id uuid PRIMARY KEY
);

GRANT USAGE ON SCHEMA planning_poker TO devzhuk_app;
GRANT SELECT, INSERT, UPDATE ON planning_poker.rooms TO devzhuk_app;
GRANT SELECT, INSERT ON planning_poker.visitors TO devzhuk_app;

COMMIT;
