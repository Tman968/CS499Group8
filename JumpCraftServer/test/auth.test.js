import assert from 'node:assert/strict';
import { once } from 'node:events';
import test from 'node:test';
import argon2 from 'argon2';
import express from 'express';
import session from 'express-session';

process.env.DATABASE_URL = 'postgresql://localhost/jumpcraft_test';
process.env.SESSION_SECRET = 'jumpcraft-test-session-secret-only';
const { pool } = await import('../src/lib/database.js');
const { default: authRouter, verifyMultiplayerCredentials } = await import('../src/routes/auth.js');
const { default: scoresRouter } = await import('../src/routes/scores.js');
const { readPlayerScoreGrant } = await import('../src/lib/multiplayerScoreAuthorization.js');

test('Player 2 verification leaves guests and existing website sessions unchanged', async (t) => {
    const playerOne = { id: 'd489a84f-be80-4091-83f1-55757670716d', username: 'PlayerOne' };
    const playerTwo = { id: 'c5889643-6139-446f-a801-4905d39f9213', username: 'PlayerTwo' };
    const password = 'test-password-only';
    const passwordHash = await argon2.hash(password);
    const accounts = [playerOne, playerTwo];

    t.mock.method(pool, 'query', async (sql, [value]) => {
        const rows = sql.includes('password_hash')
            ? accounts.filter((account) => account.username.toLowerCase() === value.toLowerCase())
                .map((account) => ({ ...account, password_hash: passwordHash }))
            : accounts.filter((account) => account.id === value);
        return { rows };
    });
    t.after(() => pool.end());

    const app = express();
    app.use(express.json());
    app.post('/api/auth/verify-player', verifyMultiplayerCredentials);

    const store = new session.MemoryStore();
    const sessionMethods = ['get', 'set', 'touch', 'destroy'].map((method) => t.mock.method(store, method));
    const sessionCalls = () => sessionMethods.map((method) => method.mock.callCount());
    app.use(session({ store, secret: 'jumpcraft-test-session-secret-only', resave: false, saveUninitialized: false }));
    app.use('/api/auth', authRouter);
    app.use('/api/scores', scoresRouter);

    const server = app.listen(0, '127.0.0.1');
    t.after(() => new Promise((resolve) => server.close(resolve)));
    await once(server, 'listening');

    const baseUrl = `http://127.0.0.1:${server.address().port}`;
    function post(path, credentials, cookie) {
        const headers = { 'Content-Type': 'application/json' };
        if (cookie) headers.Cookie = cookie;
        return fetch(baseUrl + path, { method: 'POST', headers, body: JSON.stringify(credentials) });
    }

    const verifyPath = '/api/auth/verify-player';
    const playerTwoCredentials = { username: '  playertwo  ', password };

    await t.test('requires valid credentials and returns a minimal identity without creating a session', async () => {
        const initialSessionCalls = sessionCalls();
        const malformed = await post(verifyPath, { username: '!', password });
        assert.equal(malformed.status, 400);
        const rejected = await post(verifyPath, { ...playerTwoCredentials, password: 'wrong-password' });
        assert.equal(rejected.status, 401);

        const verified = await post(verifyPath, playerTwoCredentials);
        assert.equal(verified.status, 200);
        assert.equal(verified.headers.get('Cache-Control'), 'no-store');
        assert.equal(verified.headers.get('Set-Cookie'), null);
        const { player, scoreGrant } = await verified.json();
        assert.deepEqual(player, playerTwo);
        assert.equal(readPlayerScoreGrant(scoreGrant), playerTwo.id);
        assert.deepEqual(sessionCalls(), initialSessionCalls);

        assert.equal((await fetch(baseUrl + '/api/auth/me')).status, 401);
        assert.equal((await fetch(baseUrl + '/api/scores')).status, 401);
    });

    await t.test('leaves an existing session untouched even if a cookie is sent', async () => {
        const login = await post('/api/auth/login', { username: playerOne.username, password });
        assert.equal(login.status, 200);
        assert.deepEqual(await login.json(), { message: 'Login successful!', player: playerOne });
        const cookie = login.headers.get('Set-Cookie').split(';', 1)[0];
        const initialSessionCalls = sessionCalls();

        const verified = await post(verifyPath, playerTwoCredentials, cookie);
        assert.equal(verified.status, 200);
        assert.equal(verified.headers.get('Set-Cookie'), null);
        const { player, scoreGrant } = await verified.json();
        assert.deepEqual(player, playerTwo);
        assert.equal(readPlayerScoreGrant(scoreGrant), playerTwo.id);
        assert.deepEqual(sessionCalls(), initialSessionCalls);

        const me = await fetch(baseUrl + '/api/auth/me', { headers: { Cookie: cookie } });
        assert.equal(me.status, 200);
        assert.deepEqual(await me.json(), { player: playerOne });
    });
});
