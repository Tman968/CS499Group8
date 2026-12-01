import { Router } from 'express';
import { pool } from '../lib/database.js';

const router = Router();
const uuidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const maxScore = 2147483647;

router.use((req, res, next) => {
    if (!req.session.playerId) {
        return res.status(401).json({ error: 'Not authenticated' });
    }

    next();
});

router.post('/', async (req, res) => {
    const { runId, score } = req.body ?? {};
    const playerId = req.session.playerId;

    if (typeof runId !== 'string' || runId.length !== 36 || !uuidPattern.test(runId)) {
        return res.status(400).json({ error: 'runId must be a valid UUID' });
    }

    if (!Number.isInteger(score) || score < 0 || score > maxScore) {
        return res.status(400).json({ error: 'score must be an integer between 0 and 2147483647' });
    }

    try {
        const inserted = await pool.query(
            `INSERT INTO jumpcraft.score_runs (player_id, run_id, score)
             VALUES ($1, $2, $3)
             ON CONFLICT (player_id, run_id) DO NOTHING
             RETURNING run_id AS "runId", score, created_at AS "createdAt"`,
            [playerId, runId, score]
        );

        if (inserted.rowCount === 1) {
            return res.status(201).json({ run: inserted.rows[0] });
        }

        // A separate statement can see the row committed by a concurrent insert.
        const existing = await pool.query(
            `SELECT run_id AS "runId", score, created_at AS "createdAt"
             FROM jumpcraft.score_runs
             WHERE player_id = $1 AND run_id = $2`,
            [playerId, runId]
        );

        const run = existing.rows[0];
        if (!run) {
            return res.status(500).json({ error: 'Unable to save score' });
        }

        if (run.score !== score) {
            return res.status(409).json({ error: 'runId already exists with a different score' });
        }

        return res.json({ run });
    } catch (error) {
        console.error('Score save error:', error.code);
        return res.status(500).json({ error: 'Unable to save score' });
    }
});

router.get('/', async (req, res) => {
    try {
        const { rows } = await pool.query(
            `WITH best AS (
                 SELECT MAX(score) AS high_score
                 FROM jumpcraft.score_runs
                 WHERE player_id = $1
             ), recent AS (
                 SELECT run_id, score, created_at
                 FROM jumpcraft.score_runs
                 WHERE player_id = $1
                 ORDER BY created_at DESC, run_id DESC
                 LIMIT 10
             )
             SELECT best.high_score AS "highScore", recent.run_id AS "runId",
                    recent.score, recent.created_at AS "createdAt"
             FROM best
             LEFT JOIN recent ON TRUE
             ORDER BY recent.created_at DESC, recent.run_id DESC`,
            [req.session.playerId]
        );

        const { highScore, score: latestScore } = rows[0];
        const recentRuns = rows
            .filter(({ runId }) => runId !== null)
            .map(({ runId, score, createdAt }) => ({ runId, score, createdAt }));

        return res.json({ latestScore, highScore, recentRuns });
    } catch (error) {
        console.error('Score retrieval error:', error.code);
        return res.status(500).json({ error: 'Unable to retrieve scores' });
    }
});

export default router;
