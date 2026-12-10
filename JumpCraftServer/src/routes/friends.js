import { Router } from 'express';
import { pool } from '../lib/database.js';

const router = Router();

const uuidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

// Require authentication
router.use((req, res, next) => {
    if (!req.session.playerId) {
        return res.status(401).json({
            error: 'Not authenticated'
        });
    }

    next();
});

// Send a friend request
router.post('/requests', async (req, res) => {
    const { recipientId } = req.body ?? {};
    const requesterId = req.session.playerId;

    if (
        typeof recipientId !== 'string' ||
        recipientId.length !== 36 ||
        !uuidPattern.test(recipientId)
    ) {
        return res.status(400).json({
            error: 'Invalid player ID'
        });
    }

    if (recipientId.toLowerCase() === requesterId.toLowerCase()) {
        return res.status(400).json({
            error: 'You cannot add yourself'
        });
    }

    try {
        const { rows, rowCount } = await pool.query(
            `INSERT INTO jumpcraft.friendships
                (requester_id, recipient_id)
             VALUES ($1, $2)
             ON CONFLICT DO NOTHING
             RETURNING id, requester_id, recipient_id,
                       status, created_at`,
            [requesterId, recipientId]
        );

        if (rowCount === 0) {
            return res.status(409).json({
                error: 'Friendship or request already exists'
            });
        }

        return res.status(201).json({
            message: 'Friend request sent',
            friendship: rows[0]
        });

    } catch (error) {
        if (error.code === '23503') {
            return res.status(404).json({
                error: 'Player not found'
            });
        }

        console.error('Friend request error:', error.code);

        return res.status(500).json({
            error: 'Unable to send friend request'
        });
    }
});

// Retrieve pending friend requests
router.get('/requests', async (req, res) => {
    const playerId = req.session.playerId;

    try {
        const { rows } = await pool.query(
            `SELECT
                f.id,
                f.requester_id,
                f.recipient_id,
                requester.username AS requester_username,
                recipient.username AS recipient_username,
                f.created_at
             FROM jumpcraft.friendships f
             JOIN jumpcraft.player_accounts requester
                ON requester.id = f.requester_id
             JOIN jumpcraft.player_accounts recipient
                ON recipient.id = f.recipient_id
             WHERE f.status = 'pending'
             AND (
                f.requester_id = $1
                OR f.recipient_id = $1
             )
             ORDER BY f.created_at DESC`,
            [playerId]
        );

        const incoming = rows.filter(
            request => request.recipient_id === playerId
        );

        const outgoing = rows.filter(
            request => request.requester_id === playerId
        );

        return res.json({ incoming, outgoing });

    } catch (error) {
        console.error('Friend request retrieval error:', error.code);

        return res.status(500).json({
            error: 'Unable to retrieve friend requests'
        });
    }
});

// Accept a pending friend request
router.patch('/requests/:id', async (req, res) => {
    const requestId = req.params.id;
    const playerId = req.session.playerId;

    if (
        requestId.length !== 36 ||
        !uuidPattern.test(requestId)
    ) {
        return res.status(400).json({
            error: 'Invalid request ID'
        });
    }

    try {
        const { rows, rowCount } = await pool.query(
            `UPDATE jumpcraft.friendships
             SET status = 'accepted',
                 updated_at = NOW()
             WHERE id = $1
             AND recipient_id = $2
             AND status = 'pending'
             RETURNING id, requester_id, recipient_id,
                       status, updated_at`,
            [requestId, playerId]
        );

        if (rowCount === 0) {
            return res.status(404).json({
                error: 'Pending friend request not found'
            });
        }

        return res.json({
            message: 'Friend request accepted',
            friendship: rows[0]
        });

    } catch (error) {
        console.error('Friend acceptance error:', error.code);

        return res.status(500).json({
            error: 'Unable to accept friend request'
        });
    }
});

// Decline or cancel a pending friend request
router.delete('/requests/:id', async (req, res) => {
    const requestId = req.params.id;
    const playerId = req.session.playerId;

    if (
        requestId.length !== 36 ||
        !uuidPattern.test(requestId)
    ) {
        return res.status(400).json({
            error: 'Invalid request ID'
        });
    }

    try {
        const { rowCount } = await pool.query(
            `DELETE FROM jumpcraft.friendships
             WHERE id = $1
             AND status = 'pending'
             AND (
                 requester_id = $2
                 OR recipient_id = $2
             )`,
            [requestId, playerId]
        );

        if (rowCount === 0) {
            return res.status(404).json({
                error: 'Pending friend request not found'
            });
        }

        return res.json({
            message: 'Friend request removed'
        });

    } catch (error) {
        console.error('Friend request removal error:', error.code);

        return res.status(500).json({
            error: 'Unable to remove friend request'
        });
    }
});

// Retrieve accepted friends
router.get('/', async (req, res) => {
    const playerId = req.session.playerId;

    try {
        const { rows } = await pool.query(
            `SELECT
                f.id AS friendship_id,
                p.id AS player_id,
                p.username,
                f.updated_at AS friends_since
             FROM jumpcraft.friendships f
             JOIN jumpcraft.player_accounts p
                ON p.id = CASE
                    WHEN f.requester_id = $1
                    THEN f.recipient_id
                    ELSE f.requester_id
                END
             WHERE f.status = 'accepted'
             AND (
                 f.requester_id = $1
                 OR f.recipient_id = $1
             )
             ORDER BY LOWER(p.username), p.id`,
            [playerId]
        );

        return res.json({ friends: rows });

    } catch (error) {
        console.error('Friends retrieval error:', error.code);

        return res.status(500).json({
            error: 'Unable to retrieve friends'
        });
    }
});

// Remove an accepted friend
router.delete('/:id', async (req, res) => {
    const friendshipId = req.params.id;
    const playerId = req.session.playerId;

    if (
        friendshipId.length !== 36 ||
        !uuidPattern.test(friendshipId)
    ) {
        return res.status(400).json({
            error: 'Invalid friendship ID'
        });
    }

    try {
        const { rowCount } = await pool.query(
            `DELETE FROM jumpcraft.friendships
             WHERE id = $1
             AND status = 'accepted'
             AND (
                 requester_id = $2
                 OR recipient_id = $2
             )`,
            [friendshipId, playerId]
        );

        if (rowCount === 0) {
            return res.status(404).json({
                error: 'Friendship not found'
            });
        }

        return res.json({
            message: 'Friend removed'
        });

    } catch (error) {
        console.error('Friend removal error:', error.code);

        return res.status(500).json({
            error: 'Unable to remove friend'
        });
    }
});

export default router;