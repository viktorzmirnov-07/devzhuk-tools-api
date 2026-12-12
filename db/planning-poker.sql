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

CREATE TABLE IF NOT EXISTS planning_poker.arcade_profiles (
    profile_id text PRIMARY KEY,
    alias text,
    alias_key text UNIQUE,
    code_hash text UNIQUE,
    snake integer NOT NULL DEFAULT 0,
    blocks integer NOT NULL DEFAULT 0,
    wins integer NOT NULL DEFAULT 0,
    draws integer NOT NULL DEFAULT 0,
    losses integer NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS planning_poker.arcade_devices (
    visitor_id uuid PRIMARY KEY,
    profile_id text NOT NULL REFERENCES planning_poker.arcade_profiles(profile_id)
);
CREATE INDEX IF NOT EXISTS arcade_top_snake ON planning_poker.arcade_profiles (snake DESC, alias_key)
    WHERE alias IS NOT NULL AND snake > 0;
CREATE INDEX IF NOT EXISTS arcade_top_blocks ON planning_poker.arcade_profiles (blocks DESC, alias_key)
    WHERE alias IS NOT NULL AND blocks > 0;
CREATE INDEX IF NOT EXISTS arcade_top_wins ON planning_poker.arcade_profiles (wins DESC, alias_key)
    WHERE alias IS NOT NULL AND (wins > 0 OR draws > 0 OR losses > 0);

GRANT USAGE ON SCHEMA planning_poker TO devzhuk_app;
GRANT SELECT, INSERT, UPDATE ON planning_poker.arcade_profiles, planning_poker.arcade_devices TO devzhuk_app;
GRANT SELECT, INSERT, UPDATE ON planning_poker.rooms TO devzhuk_app;
GRANT SELECT, INSERT ON planning_poker.visitors TO devzhuk_app;

COMMIT;
