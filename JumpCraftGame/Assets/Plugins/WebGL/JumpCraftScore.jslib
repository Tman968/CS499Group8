mergeInto(LibraryManager.library, {
    JumpCraftReportCompletedRun: function (runIdPtr, score) {
        if (window.parent === window || window.location.origin === "null") {
            return;
        }

        window.parent.postMessage({
            type: "jumpcraft:run-completed",
            runId: UTF8ToString(runIdPtr),
            score: score
        }, window.location.origin);
    },

    JumpCraftReportCompletedMultiplayerRun: function (runIdPtr, score) {
        if (window.parent === window || window.location.origin === "null") return;

        window.parent.postMessage({
            type: "jumpcraft:multiplayer-run-completed",
            runId: UTF8ToString(runIdPtr),
            score: score
        }, window.location.origin);
    }
});
