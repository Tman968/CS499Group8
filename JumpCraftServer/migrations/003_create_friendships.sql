BEGIN;

CREATE TABLE jumpcraft.friendships (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),

    requester_id UUID NOT NULL
        REFERENCES jumpcraft.player_accounts(id)
        ON DELETE CASCADE,

    recipient_id UUID NOT NULL
        REFERENCES jumpcraft.player_accounts(id)
        ON DELETE CASCADE,

    status TEXT NOT NULL DEFAULT 'pending'
        CHECK (status IN ('pending', 'accepted')),

    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),

    CONSTRAINT no_self_friendship
        CHECK (requester_id <> recipient_id)
);

CREATE UNIQUE INDEX friendships_unique_pair
ON jumpcraft.friendships (
    LEAST(requester_id, recipient_id),
    GREATEST(requester_id, recipient_id)
);

CREATE INDEX friendships_requester_idx
ON jumpcraft.friendships (requester_id);

CREATE INDEX friendships_recipient_idx
ON jumpcraft.friendships (recipient_id);

ALTER TABLE jumpcraft.friendships
ENABLE ROW LEVEL SECURITY;

COMMIT;