import { Router } from 'express';
import { pool } from '../lib/database.js';

const router = Router();

// Require an authenticated player
router.use((req, res, next) => {
    if (!req.session.playerId) {
        return res.status(401).json({
            error: 'Not authenticated'
        });
    }

    next();
});

// Search for players by username
router.get('/search', async (req, res) => {
    const query = req.query.q;
    const playerId = req.session.playerId;

    if (
        typeof query !== 'string' ||
        query.trim().length === 0 ||
        query.trim().length > 100
    ) {
        return res.status(400).json({
            error: 'Invalid search query'
        });
    }

    try {
        const { rows } = await pool.query(
            `SELECT id, username
             FROM jumpcraft.player_accounts
             WHERE id <> $1
             AND STRPOS(LOWER(username), LOWER($2)) > 0
             ORDER BY LOWER(username), id
             LIMIT 20`,
            [playerId, query.trim()]
        );

        return res.json({ players: rows });

    } catch (error) {
        console.error('Player search error:', error.code);

        return res.status(500).json({
            error: 'Unable to search players'
        });
    }
});

export default router;