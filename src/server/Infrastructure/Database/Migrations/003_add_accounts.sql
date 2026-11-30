CREATE TABLE accounts (
    account_id UUID PRIMARY KEY,
    nickname TEXT NOT NULL DEFAULT '玩家',
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    nickname_updated_at_utc TIMESTAMPTZ NULL,
    CONSTRAINT ck_accounts_nickname CHECK (
        char_length(nickname) BETWEEN 1 AND 32 AND
        position(chr(92) in nickname) = 0 AND
        nickname !~ '[[:cntrl:]]')
);

CREATE TABLE external_identities (
    issuer TEXT COLLATE "C" NOT NULL,
    subject TEXT COLLATE "C" NOT NULL,
    account_id UUID NOT NULL REFERENCES accounts (account_id) ON DELETE CASCADE,
    PRIMARY KEY (issuer, subject),
    CONSTRAINT ck_external_identities_values CHECK (length(issuer) > 0 AND length(subject) > 0)
);
CREATE INDEX ix_external_identities_account ON external_identities (account_id);

-- Old versions stored only sub. Require an operator-confirmed issuer for existing data.
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM training_sessions) AND
       COALESCE(current_setting('esports.legacy_identity_issuer', true), '') = '' THEN
        RAISE EXCEPTION 'Existing sessions require Authentication:LegacyIssuer to migrate their ownership safely.';
    END IF;
END;
$$;

CREATE TEMP TABLE legacy_account_map ON COMMIT DROP AS
    SELECT owner_id AS legacy_owner_id, gen_random_uuid() AS account_id
    FROM (SELECT DISTINCT owner_id FROM training_sessions) AS owners;

INSERT INTO accounts (account_id)
    SELECT account_id FROM legacy_account_map;
INSERT INTO external_identities (issuer, subject, account_id)
    SELECT current_setting('esports.legacy_identity_issuer', true), legacy_owner_id, account_id
    FROM legacy_account_map;

-- Retain the old hash input so existing session retries remain idempotent.
ALTER TABLE training_sessions ADD COLUMN legacy_owner_id TEXT NULL;
UPDATE training_sessions AS s
    SET legacy_owner_id = s.owner_id, owner_id = m.account_id::text
    FROM legacy_account_map AS m WHERE s.owner_id = m.legacy_owner_id;
ALTER TABLE training_sessions DROP CONSTRAINT ck_training_sessions_owner_id;
ALTER TABLE training_sessions ALTER COLUMN owner_id TYPE UUID USING owner_id::uuid;
ALTER TABLE training_sessions ADD CONSTRAINT fk_training_sessions_account
    FOREIGN KEY (owner_id) REFERENCES accounts (account_id);
