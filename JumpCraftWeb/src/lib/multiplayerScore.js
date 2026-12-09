export function connectMultiplayerScore({ frameWindow, runId, saveScore, onStatus, signal, host = window }) {
  let acceptedScore;
  let saving = false;
  let saved = false;

  async function submit() {
    if (signal.aborted || saving || saved) return;
    saving = true;
    onStatus({ phase: "saving" });

    try {
      await saveScore(acceptedScore);
      saved = true;
      if (!signal.aborted) onStatus({ phase: "saved", score: acceptedScore });
    } catch (error) {
      if (!signal.aborted) {
        const retryable = error.status == null || error.status === 429 || error.status >= 500;
        onStatus({ phase: "failed", message: error.message, retry: retryable ? submit : null });
      }
    } finally {
      saving = false;
    }
  }

  function receiveScore(event) {
    if (signal.aborted || acceptedScore !== undefined || event.source !== frameWindow || event.origin !== host.location.origin) return;
    const score = event.data?.score;
    if (event.data?.type !== "jumpcraft:multiplayer-run-completed" || event.data.runId !== runId
      || !Number.isInteger(score) || score < 0 || score > 2147483647) return;

    acceptedScore = score;
    void submit();
  }

  host.addEventListener("message", receiveScore);
  return () => host.removeEventListener("message", receiveScore);
}
