-- 079_webauthn_pending_challenges.sql
-- Bind WebAuthn assertions to a server-issued, single-use challenge stored on the credential.
-- Rollback (forward corrective only; never drop tenant data automatically):
--   ALTER TABLE IF EXISTS "WebAuthnCredentials" DROP COLUMN IF EXISTS "PendingChallenge";
--   ALTER TABLE IF EXISTS "WebAuthnCredentials" DROP COLUMN IF EXISTS "PendingChallengeExpiresAt";

ALTER TABLE IF EXISTS "WebAuthnCredentials"
    ADD COLUMN IF NOT EXISTS "PendingChallenge" varchar(120);

ALTER TABLE IF EXISTS "WebAuthnCredentials"
    ADD COLUMN IF NOT EXISTS "PendingChallengeExpiresAt" timestamp with time zone;

ALTER TABLE IF EXISTS webauthn_credentials
    ADD COLUMN IF NOT EXISTS pending_challenge varchar(120);

ALTER TABLE IF EXISTS webauthn_credentials
    ADD COLUMN IF NOT EXISTS pending_challenge_expires_at timestamp with time zone;
