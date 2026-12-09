import { createHmac, timingSafeEqual } from 'node:crypto';

const playerGrantLifetime = 2 * 60 * 60 * 1000;
const runTicketLifetime = 24 * 60 * 60 * 1000;

function sign(payload) {
    return createHmac('sha256', process.env.SESSION_SECRET)
        .update('jumpcraft:multiplayer-score:')
        .update(payload)
        .digest();
}

function issue(purpose, claims, lifetime) {
    const payload = Buffer.from(JSON.stringify({ ...claims, purpose, expiresAt: Date.now() + lifetime })).toString('base64url');
    return `${payload}.${sign(payload).toString('base64url')}`;
}

function read(token, purpose) {
    if (typeof token !== 'string' || token.length > 1024 || !/^[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+$/.test(token)) return null;

    const [payload, signature] = token.split('.');
    const actual = Buffer.from(signature, 'base64url');
    const expected = sign(payload);
    if (actual.length !== expected.length || !timingSafeEqual(actual, expected)) return null;

    const claims = JSON.parse(Buffer.from(payload, 'base64url').toString('utf8'));
    return claims.purpose === purpose && claims.expiresAt > Date.now() ? claims : null;
}

export function issuePlayerScoreGrant(playerId) {
    return issue('player-two', { playerId }, playerGrantLifetime);
}

export function readPlayerScoreGrant(grant) {
    return read(grant, 'player-two')?.playerId ?? null;
}

export function issueMultiplayerRunTicket(run) {
    return issue('run', run, runTicketLifetime);
}

export function readMultiplayerRunTicket(ticket) {
    return read(ticket, 'run');
}
