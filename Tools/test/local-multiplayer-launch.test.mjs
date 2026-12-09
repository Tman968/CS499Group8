import assert from "node:assert/strict";
import test from "node:test";
import { connectLocalMultiplayer } from "../../JumpCraftWeb/src/lib/localMultiplayerLaunch.js";

const origin = "https://jumpcraft.example";
const ready = { type: "jumpcraft:unity-ready" };
const requestId = "d489a84f-be80-4091-83f1-55757670716d";
const configuration = {
  players: [
    { id: requestId, displayName: "River", identityType: "account" },
    { id: "c5889643-6139-446f-a801-4905d39f9213", displayName: "Guest-C58896", identityType: "guest" }
  ]
};

function fakeLaunch(id = requestId) {
  const listeners = new Set();
  const timers = new Map();
  const statuses = [];
  const sent = [];
  let nextTimer = 0;

  const frameWindow = {
    postMessage(message, target) {
      assert.equal(target, origin);
      sent.push(message);
    }
  };
  const host = {
    location: { origin },
    addEventListener(type, listener) {
      assert.equal(type, "message");
      listeners.add(listener);
    },
    removeEventListener(type, listener) {
      assert.equal(type, "message");
      listeners.delete(listener);
    },
    setTimeout(callback, delay) {
      timers.set(++nextTimer, { callback, delay });
      return nextTimer;
    },
    setInterval(callback, delay) { return this.setTimeout(callback, delay); },
    clearTimeout(timer) { timers.delete(timer); },
    clearInterval(timer) { timers.delete(timer); }
  };

  const dispose = connectLocalMultiplayer({ frameWindow, requestId: id, configuration, onStatus: (status) => statuses.push(status), host });
  return {
    listeners, timers, statuses, sent, dispose,
    receive(data, overrides = {}) {
      const event = { data, origin, source: frameWindow, ...overrides };
      for (const listener of listeners) listener(event);
    },
    timer(delay) {
      const timer = [...timers.values()].find((entry) => entry.delay === delay);
      assert.ok(timer);
      return timer.callback;
    }
  };
}

test("probes for Unity and sends one launch after same-origin iframe readiness", () => {
  const launch = fakeLaunch();
  const probe = { type: "jumpcraft:request-unity-ready" };
  assert.deepEqual(launch.sent, [probe]);
  launch.timer(1_000)();
  launch.receive(ready, { source: {} });
  launch.receive(ready, { origin: "https://elsewhere.example" });
  assert.deepEqual(launch.sent, [probe, probe]);

  launch.receive(ready);
  launch.receive(ready);
  assert.deepEqual(launch.sent.slice(2), [{ type: "jumpcraft:start-local-multiplayer", requestId, configuration }]);
  assert.deepEqual(launch.statuses, [{ phase: "starting" }]);
  assert.deepEqual([...launch.timers.values()].map(({ delay }) => delay), [35_000]);
  launch.dispose();
});

test("accepts only a matching acknowledgment and ignores game score messages", () => {
  const launch = fakeLaunch();
  const success = { type: "jumpcraft:launch-success", requestId };
  launch.receive(success);
  launch.receive(ready);
  launch.receive(success, { source: {} });
  launch.receive(success, { origin: "https://elsewhere.example" });
  launch.receive({ ...success, requestId: "stale-request" });
  launch.receive({ type: "jumpcraft:launch-error", requestId, code: {} });
  launch.receive({ type: "jumpcraft:run-completed", runId: requestId, score: 80 });
  assert.deepEqual(launch.statuses, [{ phase: "starting" }]);

  launch.receive(success);
  assert.deepEqual(launch.statuses.at(-1), { phase: "playing" });
  assert.equal(launch.listeners.size, 0);
  assert.equal(launch.timers.size, 0);
});

test("handles loader failure and recoverable Unity rejection", () => {
  const loader = fakeLaunch();
  loader.receive({ type: "jumpcraft:launch-error", requestId: null, code: "unity-initialization-failed" });
  assert.equal(loader.statuses.at(-1).phase, "error");
  assert.match(loader.statuses.at(-1).message, /failed to load/);
  assert.equal(loader.timers.size, 0);

  const retry = fakeLaunch("fresh-request");
  retry.receive(ready);
  retry.receive({ type: "jumpcraft:launch-error", requestId, code: "scene-unavailable" });
  assert.equal(retry.statuses.at(-1).phase, "starting");
  retry.receive({ type: "jumpcraft:launch-error", requestId: "fresh-request", code: "scene-unavailable" });
  assert.equal(retry.statuses.at(-1).phase, "error");
  assert.match(retry.statuses.at(-1).message, /scene is missing/);
  assert.equal(retry.listeners.size, 0);
});

test("times out independently while waiting for readiness or launch confirmation", () => {
  const loading = fakeLaunch();
  loading.timer(45_000)();
  assert.match(loading.statuses.at(-1).message, /did not become ready/);
  assert.equal(loading.timers.size, 0);

  const starting = fakeLaunch();
  starting.receive(ready);
  starting.timer(35_000)();
  starting.receive({ type: "jumpcraft:launch-success", requestId });
  assert.match(starting.statuses.at(-1).message, /did not confirm/);
  assert.equal(starting.timers.size, 0);
  assert.equal(starting.listeners.size, 0);
});

test("returning to the lobby disposes listeners and invalidates queued callbacks", () => {
  const launch = fakeLaunch();
  const lateProbe = launch.timer(1_000);
  const lateTimeout = launch.timer(45_000);
  launch.dispose();
  launch.dispose();
  lateProbe();
  lateTimeout();
  launch.receive(ready);
  assert.equal(launch.sent.length, 1);
  assert.deepEqual(launch.statuses, []);
  assert.equal(launch.timers.size, 0);
  assert.equal(launch.listeners.size, 0);
});
