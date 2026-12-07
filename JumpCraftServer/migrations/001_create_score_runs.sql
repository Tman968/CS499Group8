-- Already applied to the existing Supabase database.
CREATE TABLE jumpcraft.score_runs (
    run_id UUID NOT NULL,
    player_id UUID NOT NULL,
    score INTEGER NOT NULL CHECK (score >= 0),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),

    PRIMARY KEY (player_id, run_id),

    FOREIGN KEY (player_id)
        REFERENCES jumpcraft.player_accounts(id)
        ON DELETE CASCADE
);

CREATE INDEX idx_score_runs_player_created
ON jumpcraft.score_runs (player_id, created_at DESC);

ALTER TABLE jumpcraft.score_runs
ENABLE ROW LEVEL SECURITY;
