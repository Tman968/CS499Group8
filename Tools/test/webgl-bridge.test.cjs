const assert = require("node:assert/strict");
const { readFileSync } = require("node:fs");
const path = require("node:path");
const test = require("node:test");
const vm = require("node:vm");

const assetsPath = path.resolve(__dirname, "../../JumpCraftGame/Assets");
const template = readFileSync(path.join(assetsPath, "WebGLTemplates/JumpCraft/index.html"), "utf8");
const bridge = readFileSync(path.join(assetsPath, "WebGLTemplates/JumpCraft/TemplateData/jumpcraft-bridge.js"), "utf8");
const launchPlugin = readFileSync(path.join(assetsPath, "Plugins/WebGL/JumpCraftLaunch.jslib"), "utf8");
const scorePlugin = readFileSync(path.join(assetsPath, "Plugins/WebGL/JumpCraftScore.jslib"), "utf8");

const origin = "https://jumpcraft.example";
const ready = { type: "jumpcraft:unity-ready" };
const players = [
    { id: "d489a84f-be80-4091-83f1-55757670716d", displayName: "River", identityType: "account" },
    { id: "c5889643-6139-446f-a801-4905d39f9213", displayName: "Guest-C58896", identityType: "guest" }
];
const launch = (requestId, configuration = { players }) => ({
    type: "jumpcraft:start-local-multiplayer", requestId, configuration
});
const failure = (requestId, code) => ({ type: "jumpcraft:launch-error", requestId, code });

function createFrame(embedded = true) {
    const events = [];
    const sends = [];
    const timers = new Map();
    let nextTimeout = 0;
    let receive;
    const parent = {
        postMessage(message, targetOrigin) {
            assert.equal(targetOrigin, origin);
            events.push(structuredClone(message));
        }
    };
    const window = {
        parent,
        location: { origin },
        addEventListener(name, listener) {
            assert.equal(name, "message");
            receive = listener;
        },
        setTimeout(callback) {
            timers.set(++nextTimeout, callback);
            return nextTimeout;
        },
        clearTimeout(id) { timers.delete(id); }
    };
    if (!embedded) window.parent = window;

    const library = {};
    const context = vm.createContext({
        window,
        LibraryManager: { library },
        mergeInto: Object.assign,
        UTF8ToString: (value) => value
    });
    for (const source of [bridge, launchPlugin, scorePlugin]) vm.runInContext(source, context);

    return {
        events,
        sends,
        timers,
        library,
        receive(data, options = {}) { receive?.({ source: parent, origin, data, ...options }); },
        attach(sendMessage = (...args) => sends.push(args)) {
            window.jumpCraftWebGLBridge.attachUnity({ SendMessage: sendMessage });
        },
        failInitialization() { window.jumpCraftWebGLBridge.failInitialization(); },
        setAvailable(available = true) { library.JumpCraftSetLaunchReceiverAvailable(available ? 1 : 0); },
        complete(errorCode = null) { library.JumpCraftCompleteLocalMultiplayerLaunch(errorCode); }
    };
}

test("the rendered template uses Unity's build filenames, progress bar and fullscreen control", async () => {
    const variables = {
        PRODUCT_NAME: "JumpCraftGame",
        WIDTH: 960,
        HEIGHT: 600,
        LOADER_FILENAME: "WebGL.loader.js",
        DATA_FILENAME: "WebGL.data.unityweb",
        FRAMEWORK_FILENAME: "WebGL.framework.js.unityweb",
        CODE_FILENAME: "WebGL.wasm.unityweb",
        "JSON.stringify(COMPANY_NAME)": '"DefaultCompany"',
        "JSON.stringify(PRODUCT_NAME)": '"JumpCraftGame"',
        "JSON.stringify(PRODUCT_VERSION)": '"1.0"'
    };
    const rendered = template
        .replace(/^#if ([A-Z_]+)\r?\n([\s\S]*?)^#endif\r?\n/gm, (_, flag, block) => {
            const [enabled, disabled = ""] = block.split(/^#else\r?\n/m);
            return flag === "USE_WASM" ? enabled : disabled;
        })
        .replace(/{{{\s*(.*?)\s*}}}/g, (_, variable) => {
            assert.ok(Object.hasOwn(variables, variable), variable);
            return variables[variable];
        });
    assert.ok(rendered.includes('<script src="TemplateData/jumpcraft-bridge.js"></script>'));

    const elements = new Map();
    function element(selector) {
        if (!elements.has(selector)) elements.set(selector, { style: {} });
        return elements.get(selector);
    }
    let script;
    let attached;
    let fullscreen;
    const instance = { SetFullscreen(value) { fullscreen = value; } };
    vm.runInNewContext(rendered.match(/<script>([\s\S]*?)<\/script>/)[1], {
        document: {
            querySelector: element,
            createElement: () => ({}),
            body: { appendChild(value) { script = value; } }
        },
        navigator: { userAgent: "Desktop" },
        window: { jumpCraftWebGLBridge: { attachUnity(value) { attached = value; } } },
        createUnityInstance(canvas, config, progress) {
            assert.equal(canvas, element("#unity-canvas"));
            assert.equal(config.dataUrl, "Build/WebGL.data.unityweb");
            assert.equal(config.frameworkUrl, "Build/WebGL.framework.js.unityweb");
            assert.equal(config.codeUrl, "Build/WebGL.wasm.unityweb");
            assert.equal(config.fullscreenElementID, "unity-fullscreen-container");
            progress(0.5);
            assert.equal(element("#unity-progress-bar-full").style.width, "50%");
            progress(1);
            assert.equal(element("#unity-loading-container").style.display, "none");
            return Promise.resolve(instance);
        }
    });
    assert.equal(script.src, "Build/WebGL.loader.js");
    script.onload();
    await Promise.resolve();
    assert.equal(attached, instance);
    element("#unity-fullscreen-button").onclick();
    assert.equal(fullscreen, 1);
});

test("readiness waits for the loader and the Unity receiver in either order", () => {
    for (const order of [["setAvailable", "attach"], ["attach", "setAvailable"]]) {
        const frame = createFrame();
        frame[order[0]]();
        frame.receive(launch("too-early"));
        assert.deepEqual(frame.events, [failure("too-early", "unity-not-ready")]);
        frame[order[1]]();
        frame.receive({ type: "jumpcraft:request-unity-ready" });
        assert.deepEqual(frame.events.slice(1), [ready, ready]);
    }
});

test("accepts only the same-origin parent and rejects invalid player configurations", () => {
    const frame = createFrame();
    frame.attach();
    frame.setAvailable();
    frame.receive(launch("ignored"), { source: {} });
    frame.receive(launch("ignored"), { origin: "https://elsewhere.example" });
    frame.receive({ type: "jumpcraft:run-completed" });
    assert.deepEqual(frame.events, [ready]);
    frame.receive(launch(""));
    assert.deepEqual(frame.events.pop(), failure(null, "invalid-request-id"));

    const invalidPairs = [
        [players[0]],
        [...players, players[0]],
        [players[0], null],
        [players[0], { ...players[1], id: "invalid" }],
        [players[0], { ...players[0], id: players[0].id.toUpperCase() }],
        [{ ...players[0], displayName: " " }, players[1]],
        [players[0], { ...players[1], identityType: "other" }]
    ];
    for (const pair of invalidPairs) {
        frame.receive(launch("bad", { players: pair }));
        assert.deepEqual(frame.events.pop(), failure("bad", "invalid-configuration"));
    }
    assert.equal(frame.sends.length, 0);
});

test("sends only the player fields once and waits for Unity's result", () => {
    const frame = createFrame();
    frame.attach();
    frame.setAvailable();
    const request = launch("first", {
        players: [{ ...players[0], password: "example" }, players[1]],
        sessionToken: "example"
    });
    frame.receive(request);
    frame.receive(request);
    assert.deepEqual(frame.sends, [["GameModeManager", "StartLocalMultiplayerFromWeb", JSON.stringify({ players })]]);
    assert.deepEqual(frame.events, [ready]);

    frame.receive(launch("second"));
    assert.deepEqual(frame.events.pop(), failure("second", "launch-in-progress"));
    frame.complete();
    const success = { type: "jumpcraft:launch-success", requestId: "first" };
    assert.deepEqual(frame.events.pop(), success);
    assert.equal(frame.timers.size, 0);
    frame.receive(launch("second"));
    assert.deepEqual(frame.events.pop(), failure("second", "unity-not-ready"));

    frame.setAvailable();
    frame.receive(request);
    assert.deepEqual(frame.events.pop(), success);
    assert.equal(frame.sends.length, 1);
    frame.receive(launch("second"));
    assert.equal(frame.sends.length, 2);
});

test("Unity rejection and dispatch errors release the pending request for a retry", () => {
    const frame = createFrame();
    frame.setAvailable();
    frame.attach(() => { throw new Error("dispatch failed"); });
    frame.receive(launch("dispatch"));
    assert.ok(frame.events.some((event) => event.code === "launch-dispatch-failed"));
    assert.equal(frame.timers.size, 0);

    frame.attach();
    frame.receive(launch("first"));
    frame.setAvailable(false);
    frame.complete("scene-initialization-failed");
    assert.deepEqual(frame.events.at(-1), failure("first", "scene-initialization-failed"));
    frame.setAvailable();
    frame.receive(launch("retry"));
    assert.equal(frame.sends.length, 2);
});

test("forwards the public run ID without authorization data and reports co-op separately", () => {
    const frame = createFrame();
    frame.attach();
    frame.setAvailable();
    const runId = "1701b92a-e063-45fe-a334-b114c9efcd31";
    frame.receive(launch("bad", { players, runId: "invalid" }));
    assert.deepEqual(frame.events.at(-1), failure("bad", "invalid-configuration"));
    frame.receive(launch("co-op", { players, runId, ticket: "not-forwarded", scoreGrant: "not-forwarded" }));
    assert.deepEqual(frame.sends, [["GameModeManager", "StartLocalMultiplayerFromWeb", JSON.stringify({ players, runId })]]);
    frame.library.JumpCraftReportCompletedMultiplayerRun(runId, 46);
    assert.deepEqual(frame.events.at(-1), { type: "jumpcraft:multiplayer-run-completed", runId, score: 46 });
});

test("a timeout requires an iframe reload and cannot acknowledge a later request", () => {
    const frame = createFrame();
    frame.setAvailable();
    frame.attach();
    frame.receive(launch("first"));
    frame.timers.values().next().value();
    assert.deepEqual(frame.events.at(-1), failure("first", "launch-timeout"));
    frame.complete();
    frame.setAvailable();
    frame.receive(launch("second"));
    assert.deepEqual(frame.events.at(-1), failure("second", "reload-required"));
    assert.equal(frame.sends.length, 1);
});

test("reports loader failure and preserves standalone and completed-run behavior", () => {
    const frame = createFrame();
    frame.failInitialization();
    assert.deepEqual(frame.events, [failure(null, "unity-initialization-failed")]);
    frame.library.JumpCraftReportCompletedRun(players[0].id, 17);
    assert.deepEqual(frame.events.at(-1), { type: "jumpcraft:run-completed", runId: players[0].id, score: 17 });

    const standalone = createFrame(false);
    standalone.attach();
    standalone.setAvailable();
    standalone.receive(launch("ignored"));
    standalone.library.JumpCraftReportCompletedRun(players[0].id, 17);
    assert.deepEqual(standalone.events, []);
    assert.deepEqual(standalone.sends, []);
});
