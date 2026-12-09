import assert from "node:assert/strict";
import test from "node:test";
import { connectMultiplayerScore } from "../../JumpCraftWeb/src/lib/multiplayerScore.js";

test("co-op score retries keep the first matching result and never accept solo or foreign frame messages", async () => {
  const controller = new AbortController();
  const frameWindow = {};
  const origin = "https://jumpcraft.example";
  const runId = "1701b92a-e063-45fe-a334-b114c9efcd31";
  const statuses = [];
  const attempts = [];
  let receive;
  const host = {
    location: { origin },
    addEventListener(_type, listener) { receive = listener; },
    removeEventListener(_type, listener) { assert.equal(receive, listener); receive = null; }
  };
  const disconnect = connectMultiplayerScore({
    frameWindow, runId, signal: controller.signal, host,
    async saveScore(score) {
      attempts.push(score);
      if (attempts.length === 1) throw Object.assign(new Error("Temporary failure"), { status: 500 });
    },
    onStatus: (status) => statuses.push(status)
  });

  const completion = { type: "jumpcraft:multiplayer-run-completed", runId, score: 23 };
  receive({ source: {}, origin, data: completion });
  receive({ source: frameWindow, origin: "https://elsewhere.example", data: completion });
  receive({ source: frameWindow, origin, data: { ...completion, type: "jumpcraft:run-completed" } });
  receive({ source: frameWindow, origin, data: { ...completion, runId: "stale-run" } });
  assert.deepEqual(attempts, []);

  receive({ source: frameWindow, origin, data: completion });
  receive({ source: frameWindow, origin, data: { ...completion, score: 90 } });
  await Promise.resolve();
  const { retry } = statuses.at(-1);
  await Promise.all([retry(), retry()]);
  assert.deepEqual(attempts, [23, 23]);
  assert.deepEqual(statuses.at(-1), { phase: "saved", score: 23 });
  controller.abort();
  disconnect();
  await retry();
  assert.deepEqual(attempts, [23, 23]);
  assert.equal(receive, null);
});
