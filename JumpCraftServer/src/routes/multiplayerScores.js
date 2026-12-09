import { randomUUID } from 'node:crypto';
import { Router } from 'express';
import { pool } from '../lib/database.js';
import {
    issueMultiplayerRunTicket,
    readMultiplayerRunTicket,
    readPlayerScoreGrant
} from '../lib/multiplayerScoreAuthorization.js';

const router = Router();
const uuidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

function matchesWebsiteSession(req, playerOneId) {
    return playerOneId === null || req.session.playerId === playerOneId;
}

router.post('/prepare', (req, res) => {
    const { playerOneId, playerTwoGrant } = req.body ?? {};
    if (playerOneId !== null && (typeof playerOneId !== 'string' || !uuidPattern.test(playerOneId))) {
        return res.status(400).json({ error: 'Player 1 must be an account UUID or null for a guest.' });
    }

    const firstAccount = playerOneId?.toLowerCase() ?? null;
    if (!matchesWebsiteSession(req, firstAccount)) {
        return res.status(401).json({ error: 'Sign in again as Player 1 to authorize scores.' });
    }

    const secondAccount = readPlayerScoreGrant(playerTwoGrant);
    if (playerTwoGrant !== null && !secondAccount) {
        return res.status(403).json({ error: 'Player 2 must sign in again from the lobby to authorize scores.' });
    }
    const accounts = [firstAccount, secondAccount].filter(Boolean);
    if (accounts.length === 0 || (firstAccount && firstAccount === secondAccount)) {
        return res.status(400).json({ error: 'A score ticket requires one or two distinct registered players.' });
    }

    const runId = randomUUID();
    const ticket = issueMultiplayerRunTicket({ runId, playerOneId: firstAccount, accounts });
    return res.set('Cache-Control', 'no-store').json({ runId, ticket });
});

router.post('/', async (req, res) => {
    const { runId, score, ticket } = req.body ?? {};
    const run = readMultiplayerRunTicket(ticket);
    if (!run || run.runId !== runId || !matchesWebsiteSession(req, run.playerOneId)) {
        return res.status(401).json({ error: 'This multiplayer score is no longer authorized.' });
    }
    if (!Number.isInteger(score) || score < 0 || score > 2147483647) {
        return res.status(400).json({ error: 'score must be an integer between 0 and 2147483647' });
    }

    let client;
    let releaseError;
    try {
        client = await pool.connect();
        await client.query('BEGIN');
        const inserted = await client.query(
            `INSERT INTO jumpcraft.score_runs (player_id, run_id, score, mode)
             SELECT player_id, $1, $2, 'local-multiplayer'
             FROM unnest($3::uuid[]) AS participants(player_id)
             ORDER BY player_id
             ON CONFLICT (player_id, run_id) DO NOTHING`,
            [runId, score, run.accounts]
        );

        // This statement sees rows committed by another request that won an insert conflict.
        const saved = await client.query(
            `SELECT score, mode FROM jumpcraft.score_runs
             WHERE run_id = $1 AND player_id = ANY($2::uuid[])`,
            [runId, run.accounts]
        );
        if (saved.rows.length !== run.accounts.length || saved.rows.some((row) => row.score !== score || row.mode !== 'local-multiplayer')) {
            await client.query('ROLLBACK');
            return res.status(409).json({ error: 'This run already has a conflicting score.' });
        }

        await client.query('COMMIT');
        return res.status(inserted.rowCount ? 201 : 200).json({ runId, score });
    } catch (error) {
        if (client) {
            try {
                await client.query('ROLLBACK');
            } catch (rollbackError) {
                releaseError = rollbackError;
            }
        }
        console.error('Multiplayer score save error:', error.code);
        return res.status(500).json({ error: 'Unable to save the shared score.' });
    } finally {
        client?.release(releaseError);
    }
});

export default router;
