ALTER TABLE jumpcraft.score_runs
ADD COLUMN mode TEXT NOT NULL DEFAULT 'single-player'
    CHECK (mode IN ('single-player', 'local-multiplayer'));
