CREATE TABLE IF NOT EXISTS accounts (
    id INTEGER PRIMARY KEY, username TEXT UNIQUE NOT NULL, email TEXT UNIQUE NOT NULL,
    pass_hash TEXT NOT NULL, reg_ip TEXT NOT NULL DEFAULT '', created_at INTEGER NOT NULL,
    hwid TEXT, failed INTEGER NOT NULL DEFAULT 0, locked_until INTEGER NOT NULL DEFAULT 0,
    is_admin INTEGER NOT NULL DEFAULT 0, banned INTEGER NOT NULL DEFAULT 0,
    rename_month TEXT, rename_count INTEGER NOT NULL DEFAULT 0,
    session_expires_at INTEGER NOT NULL DEFAULT 0
);
CREATE UNIQUE INDEX IF NOT EXISTS accounts_username_folded ON accounts(lower(username));
CREATE UNIQUE INDEX IF NOT EXISTS accounts_email_folded ON accounts(lower(email));
CREATE TABLE IF NOT EXISTS tokens (
    token TEXT PRIMARY KEY, account TEXT NOT NULL, kind TEXT NOT NULL,
    created_at INTEGER NOT NULL, expires_at INTEGER NOT NULL, ip TEXT NOT NULL,
    hwid TEXT, last_seen INTEGER DEFAULT 0, game_started_at INTEGER DEFAULT 0
);
CREATE INDEX IF NOT EXISTS tokens_account ON tokens(account, kind, expires_at);
CREATE TABLE IF NOT EXISTS pending_regs (
    username TEXT PRIMARY KEY, email TEXT, pass_hash TEXT, reg_ip TEXT,
    code TEXT NOT NULL, created_at INTEGER NOT NULL, expires_at INTEGER NOT NULL,
    attempts INTEGER DEFAULT 0, hwid TEXT
);
CREATE TABLE IF NOT EXISTS captchas (cid TEXT PRIMARY KEY, code TEXT NOT NULL, created_at INTEGER NOT NULL, attempts INTEGER DEFAULT 0, ip TEXT);
CREATE TABLE IF NOT EXISTS hwid_used (hwid TEXT PRIMARY KEY, username TEXT NOT NULL, bound_at INTEGER NOT NULL);
CREATE TABLE IF NOT EXISTS guest_ip_usage (ip TEXT PRIMARY KEY, seconds_used INTEGER DEFAULT 0, last_start INTEGER);
CREATE TABLE IF NOT EXISTS guest_hwid_usage (hwid TEXT PRIMARY KEY, seconds_used INTEGER DEFAULT 0, last_start INTEGER);
CREATE TABLE IF NOT EXISTS unbind_codes (email TEXT PRIMARY KEY, code TEXT, created_at INTEGER, expires_at INTEGER, attempts INTEGER DEFAULT 0);
CREATE TABLE IF NOT EXISTS recovery_codes (email TEXT, purpose TEXT, code TEXT NOT NULL, expires_at INTEGER NOT NULL, attempts INTEGER NOT NULL DEFAULT 0, PRIMARY KEY(email,purpose));
CREATE TABLE IF NOT EXISTS mail_events (email TEXT NOT NULL, purpose TEXT NOT NULL, ip TEXT NOT NULL, created_at INTEGER NOT NULL);
CREATE INDEX IF NOT EXISTS mail_events_time ON mail_events(created_at);
CREATE TABLE IF NOT EXISTS disconnect_queue (account TEXT NOT NULL, created_at INTEGER NOT NULL);
CREATE TABLE IF NOT EXISTS security_migrations (version INTEGER PRIMARY KEY);
CREATE TABLE IF NOT EXISTS account_achievements (
    account_id INTEGER NOT NULL REFERENCES accounts(id),
    achievement_id TEXT NOT NULL, unlocked_at INTEGER NOT NULL,
    PRIMARY KEY(account_id, achievement_id)
);
CREATE TABLE IF NOT EXISTS achievement_matches (
    account_id INTEGER NOT NULL REFERENCES accounts(id), receipt TEXT NOT NULL,
    completed_at INTEGER NOT NULL, mode TEXT NOT NULL, result TEXT NOT NULL,
    eligible INTEGER NOT NULL, unit_kills INTEGER NOT NULL, building_kills INTEGER NOT NULL,
    side INTEGER NOT NULL, map_id TEXT NOT NULL, tanks_produced INTEGER NOT NULL DEFAULT 0, payload TEXT NOT NULL,
    PRIMARY KEY(account_id, receipt)
);
CREATE INDEX IF NOT EXISTS achievement_match_progress ON achievement_matches(account_id,eligible,result,mode,completed_at);
