const readinessTimeout = 45_000;
const acknowledgmentTimeout = 35_000;
const readinessProbeInterval = 1_000;

const launchErrors = {
  "invalid-configuration": "Unity rejected the player configuration. Check both players in the lobby.",
  "unity-initialization-failed": "The Unity game failed to load.",
  "scene-unavailable": "The multiplayer scene is missing from this Unity build.",
  "scene-initialization-failed": "The multiplayer scene failed to initialize.",
  "launch-timeout": "Unity did not finish starting multiplayer.",
  "reload-required": "The Unity game needs to reload before it can start multiplayer."
};

export function connectLocalMultiplayer({ frameWindow, requestId, configuration, onStatus, host = window }) {
  const origin = host.location.origin;
  let phase = "loading";
  let closed = false;
  let timeout;
  let probe;

  function dispose() {
    if (closed) return;
    closed = true;
    host.removeEventListener("message", handleMessage);
    host.clearTimeout(timeout);
    host.clearInterval(probe);
  }

  function finish(status) {
    if (closed) return;
    dispose();
    onStatus(status);
  }

  function fail(message) {
    finish({ phase: "error", message });
  }

  function post(message) {
    if (closed) return;
    try {
      frameWindow.postMessage(message, origin);
    } catch {
      fail("Could not communicate with the Unity game.");
    }
  }

  function requestReadiness() {
    post({ type: "jumpcraft:request-unity-ready" });
  }

  function handleMessage(event) {
    if (closed || event.source !== frameWindow || event.origin !== origin) return;

    const data = event.data;
    if (data?.type === "jumpcraft:unity-ready" && phase === "loading") {
      phase = "starting";
      host.clearTimeout(timeout);
      host.clearInterval(probe);
      timeout = host.setTimeout(() => fail("Unity did not confirm the multiplayer launch."), acknowledgmentTimeout);
      onStatus({ phase });
      post({ type: "jumpcraft:start-local-multiplayer", requestId, configuration });
      return;
    }

    if (data?.type === "jumpcraft:launch-error" && data.requestId === null && data.code === "unity-initialization-failed") {
      fail(launchErrors[data.code]);
      return;
    }

    if (phase !== "starting" || data?.requestId !== requestId) return;
    if (data.type === "jumpcraft:launch-success") {
      finish({ phase: "playing" });
    } else if (data.type === "jumpcraft:launch-error" && typeof data.code === "string" && data.code.length > 0) {
      fail(Object.hasOwn(launchErrors, data.code) ? launchErrors[data.code] : "Unity could not start multiplayer.");
    }
  }

  host.addEventListener("message", handleMessage);
  timeout = host.setTimeout(
    () => fail("The multiplayer bridge did not become ready. A fresh Unity WebGL build may be needed."),
    readinessTimeout
  );
  probe = host.setInterval(requestReadiness, readinessProbeInterval);
  requestReadiness();

  return dispose;
}
