import assert from 'node:assert/strict';
import { once } from 'node:events';
import { readFile } from 'node:fs/promises';
import test from 'node:test';
import argon2 from 'argon2';
import express from 'express';
import session from 'express-session';

const databaseUrl = process.env.JUMPCRAFT_TEST_DATABASE_URL;

test('multiplayer score authorization and persistence with PostgreSQL', {
    skip: databaseUrl ? false : 'Set JUMPCRAFT_TEST_DATABASE_URL to an empty, disposable PostgreSQL database'
}, async (t) => {
    process.env.DATABASE_URL = databaseUrl;
    process.env.SESSION_SECRET = 'jumpcraft-multiplayer-test-secret';
    const { pool } = await import('../src/lib/database.js');
    const { default: authRouter, verifyMultiplayerCredentials } = await import('../src/routes/auth.js');
    const { default: scoresRouter } = await import('../src/routes/scores.js');
    const { default: multiplayerRouter } = await import('../src/routes/multiplayerScores.js');
    t.after(() => pool.end());

    const one = 'd489a84f-be80-4091-83f1-55757670716d';
    const two = 'c5889643-6139-446f-a801-4905d39f9213';
    const historicalRun = '1701b92a-e063-45fe-a334-b114c9efcd31';
    const password = 'test-password-only';
    await pool.query('CREATE SCHEMA jumpcraft');
    await pool.query(`CREATE TABLE jumpcraft.player_accounts (
        id UUID PRIMARY KEY, username TEXT NOT NULL, password_hash TEXT NOT NULL,
        created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
    )`);
    await pool.query('INSERT INTO jumpcraft.player_accounts (id, username, password_hash) VALUES ($1, $2, $3), ($4, $5, $3)',
        [one, 'PlayerOne', await argon2.hash(password), two, 'PlayerTwo']);
    await pool.query(await readFile(new URL('../migrations/001_create_score_runs.sql', import.meta.url), 'utf8'));
    await pool.query('INSERT INTO jumpcraft.score_runs (run_id, player_id, score) VALUES ($1, $2, 12)', [historicalRun, one]);
    await pool.query(await readFile(new URL('../migrations/002_add_score_run_mode.sql', import.meta.url), 'utf8'));

    const app = express();
    app.use(express.json());
    app.post('/api/auth/verify-player', verifyMultiplayerCredentials);
    app.use(session({ secret: process.env.SESSION_SECRET, resave: false, saveUninitialized: false }));
    app.use('/api/auth', authRouter);
    app.use('/api/scores/multiplayer', multiplayerRouter);
    app.use('/api/scores', scoresRouter);
    const server = app.listen(0, '127.0.0.1');
    t.after(() => new Promise((resolve) => server.close(resolve)));
    await once(server, 'listening');

    const base = `http://127.0.0.1:${server.address().port}`;
    function post(path, body, cookie) {
        const headers = { 'Content-Type': 'application/json' };
        if (cookie) headers.Cookie = cookie;
        return fetch(base + path, { method: 'POST', headers, body: JSON.stringify(body) });
    }
    const prepare = (playerOneId, playerTwoGrant, cookie) => post('/api/scores/multiplayer/prepare', { playerOneId, playerTwoGrant }, cookie);
    const save = (run, score, cookie) => post('/api/scores/multiplayer', { ...run, score }, cookie);
    const rows = async (runId) => (await pool.query(
        'SELECT player_id, score, mode FROM jumpcraft.score_runs WHERE run_id = $1 ORDER BY player_id', [runId]
    )).rows;
    async function login(username) {
        const response = await post('/api/auth/login', { username, password });
        assert.equal(response.status, 200);
        return response.headers.get('Set-Cookie').split(';', 1)[0];
    }

    const firstCookie = await login('PlayerOne');
    const verified = await post('/api/auth/verify-player', { username: 'PlayerTwo', password }, firstCookie);
    assert.equal(verified.status, 200);
    assert.equal(verified.headers.get('Set-Cookie'), null);
    const { scoreGrant } = await verified.json();
    async function prepareRun(first, second, cookie) {
        const response = await prepare(first, second, cookie);
        assert.equal(response.status, 200);
        assert.equal(response.headers.get('Cache-Control'), 'no-store');
        return response.json();
    }

    await t.test('account/account saves the exact roster once, including concurrent retries', async () => {
        const run = await prepareRun(one, scoreGrant, firstCookie);
        const responses = await Promise.all([save(run, 80, firstCookie), save(run, 80, firstCookie)]);
        assert.deepEqual(responses.map(({ status }) => status).sort(), [200, 201]);
        assert.deepEqual(await rows(run.runId), [two, one].map((id) => ({ player_id: id, score: 80, mode: 'local-multiplayer' })));
        assert.equal((await save(run, 81, firstCookie)).status, 409);
        const me = await fetch(base + '/api/auth/me', { headers: { Cookie: firstCookie } });
        assert.equal((await me.json()).player.id, one);
        const secondCookie = await login('PlayerTwo');
        for (const cookie of [firstCookie, secondCookie]) {
            const stats = await fetch(base + '/api/scores', { headers: { Cookie: cookie } });
            assert.equal(stats.status, 200);
            assert.equal((await stats.json()).highScore, 80);
        }
    });

    await t.test('both mixed combinations save only the registered player, and guests alone save nothing', async () => {
        for (const [first, grant, cookie, account] of [[one, null, firstCookie, one], [null, scoreGrant, undefined, two]]) {
            const run = await prepareRun(first, grant, cookie);
            assert.equal((await save(run, 50, cookie)).status, 201);
            assert.deepEqual(await rows(run.runId), [{ player_id: account, score: 50, mode: 'local-multiplayer' }]);
        }
        assert.equal((await prepare(null, null)).status, 400);
        assert.equal((await fetch(base + '/api/scores')).status, 401);
    });

    await t.test('plain account IDs, altered tickets, and the wrong session cannot authorize scores', async () => {
        assert.equal((await prepare(one, scoreGrant)).status, 401);
        assert.equal((await prepare(null, two)).status, 403);
        const duplicate = await post('/api/auth/verify-player', { username: 'PlayerOne', password });
        const { scoreGrant: duplicateGrant } = await duplicate.json();
        assert.equal((await prepare(one, duplicateGrant, firstCookie)).status, 400);
        const run = await prepareRun(one, scoreGrant, firstCookie);
        assert.equal((await prepare(null, run.ticket)).status, 403);
        assert.equal((await save(run, 70)).status, 401);
        assert.equal((await save({ ...run, ticket: 'X' + run.ticket.slice(1) }, 70, firstCookie)).status, 401);
        assert.equal((await save({ ...run, runId: historicalRun }, 70, firstCookie)).status, 401);
        assert.equal((await save(run, -1, firstCookie)).status, 400);
        assert.deepEqual(await rows(run.runId), []);
    });

    await t.test('a conflict in either slot rolls back the other write and solo persistence still works', async () => {
        const run = await prepareRun(one, scoreGrant, firstCookie);
        await pool.query('INSERT INTO jumpcraft.score_runs (run_id, player_id, score) VALUES ($1, $2, 32)', [run.runId, two]);
        assert.equal((await save(run, 91, firstCookie)).status, 409);
        assert.deepEqual(await rows(run.runId), [{ player_id: two, score: 32, mode: 'single-player' }]);
        assert.deepEqual(await rows(historicalRun), [{ player_id: one, score: 12, mode: 'single-player' }]);

        const solo = { runId: '2a30dcb9-6e2f-4135-b02e-e5c15e7b16cd', score: 28 };
        assert.equal((await post('/api/scores', solo, firstCookie)).status, 201);
        assert.equal((await post('/api/scores', solo, firstCookie)).status, 200);
        assert.deepEqual(await rows(solo.runId), [{ player_id: one, score: 28, mode: 'single-player' }]);
    });
});
