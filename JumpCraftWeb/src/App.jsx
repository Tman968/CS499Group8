import { useEffect, useRef, useState } from "react";
import { Routes, Route, Navigate, Link } from "react-router";
import Layout from "./components/Layout";
import AccountPage from "./components/AccountPage";
import "./App.css";
import { AuthProvider, useAuth } from "./context/AuthContext";
import RequireAuth from "./components/RequireAuth";
import Statistics from "./components/Statistics";
import { apiRequest } from "./lib/apiRequest";

function Home() {
  return (
    <section className="placeholder-page lobby-page">
      <h2>Player Lobby</h2>
      <p>Our multiplayer lobby will go here.</p>

      <Link to="/play" className="sprite-test-button">
        Play JumpCraft
      </Link>
    </section>
  );
}

function PlaceholderPage({ name }) {
  return (
    <section className="placeholder-page">
      <h2>{name}</h2>
      <p>This page is under construction.</p>
    </section>
  );
}

function Login() {
  return (
    <div className="login-page">
      <h1>JumpCraft</h1>
      <section className="login-panel">
        <AccountPage />
      </section>
    </div>
  );
}

const runIdPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

function Game() {
  const { player, expireSession } = useAuth();

  return <PlayerGame key={player.id} player={player} expireSession={expireSession} />;
}

function PlayerGame({ player, expireSession }) {
  const gameFrame = useRef(null);
  const [submissions, setSubmissions] = useState(null);

  useEffect(() => {
    const controller = new AbortController();
    const { signal } = controller;
    const runs = new Map();

    function updateRun(key, submission) {
      runs.set(key, submission);
      setSubmissions({ player, runs: [...runs.values()] });
    }

    async function submitRun(run) {
      const key = run.runId.toLowerCase();
      const status = runs.get(key)?.status;
      if (signal.aborted || status === "saving" || status === "saved") return;

      updateRun(key, { ...run, status: "saving" });

      try {
        // The session cookie can change in another tab while this game stays open.
        const session = await apiRequest("/api/auth/me", { signal, cache: "no-store" });
        if (signal.aborted) return;
        if (session.player?.id !== player.id) {
          controller.abort();
          expireSession(player);
          return;
        }

        await apiRequest("/api/scores", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify(run),
          signal
        });

        if (!signal.aborted) updateRun(key, { ...run, status: "saved" });
      } catch (error) {
        if (signal.aborted) return;
        if (error.status === 401) {
          controller.abort();
          expireSession(player);
          return;
        }

        const retryable = error.status !== 400 && error.status !== 409;
        updateRun(key, {
          ...run,
          status: "failed",
          retry: retryable ? () => submitRun(run) : null
        });
      }
    }

    function handleGameMessage(event) {
      const gameWindow = gameFrame.current?.contentWindow;
      if (!gameWindow || event.origin !== window.location.origin || event.source !== gameWindow) {
        return;
      }

      const { type, runId, score } = event.data ?? {};
      if (
        type !== "jumpcraft:run-completed" ||
        typeof runId !== "string" ||
        runId.length !== 36 ||
        !runIdPattern.test(runId) ||
        !Number.isInteger(score) ||
        score < 0 ||
        score > 2147483647
      ) {
        return;
      }

      if (!runs.has(runId.toLowerCase())) {
        void submitRun({ runId, score });
      }
    }

    window.addEventListener("message", handleGameMessage);
    return () => {
      window.removeEventListener("message", handleGameMessage);
      controller.abort();
    };
  }, [player, expireSession]);

  const runs = submissions?.player === player ? submissions.runs : [];
  const isSaving = runs.some(({ status }) => status === "saving");
  const lastSaved = runs.findLast(({ status }) => status === "saved");

  return (
    <section className="game-page">
      <h2>Play JumpCraft</h2>

      <iframe
        ref={gameFrame}
        title="JumpCraft Game"
        src="/game/index.html"
        className="game-frame"
        allowFullScreen
      />

      <p>Click inside the game to use keyboard controls.</p>
      <div role="status">
        {isSaving && <p>Saving score…</p>}
        {lastSaved && <p>Score saved ({lastSaved.score}).</p>}
        {runs.filter(({ status }) => status === "failed").map(({ runId, score, retry }) => (
          <p key={runId}>
            Could not save score ({score}).{" "}
            {retry && <button type="button" onClick={retry}>Retry save</button>}
          </p>
        ))}
      </div>
    </section>
  );
}

function App() {
  return (
    <AuthProvider>
      <Routes>
        {/* Public authentication pages */}
        <Route path="/login" element={<Login />} />
        <Route path="/account" element={<Login />} />

        {/* Protected JumpCraft pages */}
        <Route element={<RequireAuth />}>
          <Route element={<Layout />}>
            <Route path="/" element={<Home />} />
            <Route path="/friends" element={<PlaceholderPage name="Friends" />} />
            <Route path="/statistics" element={<Statistics />} />
            <Route path="/achievements" element={<PlaceholderPage name="Achievements" />} />
            <Route path="/profile" element={<PlaceholderPage name="Profile" />} />
            <Route path="/settings" element={<PlaceholderPage name="Settings" />} />
            <Route path="/play" element={<Game />} />
          </Route>
        </Route>

        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </AuthProvider>
  );
}

export default App;
