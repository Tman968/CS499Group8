(function () {
    "use strict";

    const parentWindow = window.parent;
    const origin = window.location.origin;
    const embedded = parentWindow !== window && origin !== "null";
    const uuidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
    const requestIdPattern = /^[A-Za-z0-9_-]{1,64}$/;
    const accountNamePattern = /^[A-Za-z0-9_]{3,20}$/;
    const completedRequests = new Map();
    let unityInstance;
    let receiverAvailable = false;
    let requiresReload = false;
    let pendingLaunch;

    function post(message) {
        if (embedded) parentWindow.postMessage(message, origin);
    }

    function announceReady() {
        if (unityInstance && receiverAvailable && !pendingLaunch && !requiresReload) {
            post({ type: "jumpcraft:unity-ready" });
        }
    }

    function readConfiguration(configuration) {
        if (!Array.isArray(configuration?.players) || configuration.players.length !== 2) return null;

        const players = [];
        for (const player of configuration.players) {
            const { id, displayName, identityType } = player ?? {};
            if (typeof id !== "string" || !uuidPattern.test(id) || typeof displayName !== "string") return null;
            if (identityType === "account") {
                if (!accountNamePattern.test(displayName)) return null;
            } else if (identityType !== "guest" || displayName !== `Guest-${id.slice(0, 6).toUpperCase()}`) {
                return null;
            }

            // Forward only the fields Unity uses, even if the sender includes other data.
            players.push({ id, displayName, identityType });
        }

        if (players[0].id.toLowerCase() === players[1].id.toLowerCase()) return null;

        const { runId } = configuration;
        if (runId === undefined) return { players };
        if (typeof runId !== "string" || !uuidPattern.test(runId)) return null;
        return { players, runId: runId.toLowerCase() };
    }

    function errorMessage(requestId, code) {
        return { type: "jumpcraft:launch-error", requestId, code };
    }

    function completeLaunch(errorCode) {
        if (!pendingLaunch) return;

        const { requestId, timeout } = pendingLaunch;
        window.clearTimeout(timeout);
        pendingLaunch = null;

        const result = errorCode
            ? errorMessage(requestId, errorCode)
            : { type: "jumpcraft:launch-success", requestId };
        if (!errorCode) receiverAvailable = false;
        completedRequests.set(requestId, result);
        post(result);
        if (errorCode) announceReady();
    }

    function handleMessage(event) {
        if (event.source !== parentWindow || event.origin !== origin) return;

        const data = event.data;
        if (data?.type === "jumpcraft:request-unity-ready") {
            announceReady();
            return;
        }
        if (data?.type !== "jumpcraft:start-local-multiplayer") return;

        const { requestId } = data;
        if (typeof requestId !== "string" || !requestIdPattern.test(requestId)) {
            post(errorMessage(null, "invalid-request-id"));
            return;
        }
        if (completedRequests.has(requestId)) {
            post(completedRequests.get(requestId));
            return;
        }
        if (pendingLaunch?.requestId === requestId) return;
        if (pendingLaunch || requiresReload || !unityInstance || !receiverAvailable) {
            const code = pendingLaunch ? "launch-in-progress" : requiresReload ? "reload-required" : "unity-not-ready";
            post(errorMessage(requestId, code));
            return;
        }

        const configuration = readConfiguration(data.configuration);
        if (!configuration) {
            post(errorMessage(requestId, "invalid-configuration"));
            return;
        }

        pendingLaunch = {
            requestId,
            timeout: window.setTimeout(() => {
                // A late Unity result could otherwise acknowledge a newer request.
                requiresReload = true;
                completeLaunch("launch-timeout");
            }, 30000)
        };

        try {
            unityInstance.SendMessage("GameModeManager", "StartLocalMultiplayerFromWeb", JSON.stringify(configuration));
        } catch {
            completeLaunch("launch-dispatch-failed");
        }
    }

    window.jumpCraftWebGLBridge = {
        attachUnity(instance) {
            unityInstance = instance;
            announceReady();
        },
        failInitialization() {
            requiresReload = true;
            post(errorMessage(null, "unity-initialization-failed"));
        },
        setReceiverAvailable(available) {
            receiverAvailable = available;
            if (available) announceReady();
        },
        completeLaunch
    };

    if (embedded) window.addEventListener("message", handleMessage);
})();
