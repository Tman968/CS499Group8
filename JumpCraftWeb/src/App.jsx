import { useEffect, useRef, useState } from "react";
import { Routes, Route, Navigate, Link, useLocation, useNavigate } from "react-router";
import Layout from "./components/Layout";
import AccountPage from "./components/AccountPage";
import "./App.css";
import { AuthProvider, useAuth } from "./context/AuthContext";
import RequireAuth from "./components/RequireAuth";
import Statistics from "./components/Statistics";
import { apiRequest } from "./lib/apiRequest";
import { connectLocalMultiplayer } from "./lib/localMultiplayerLaunch";
import { connectMultiplayerScore } from "./lib/multiplayerScore";

const uuidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const guestStorageKey = "jumpcraft.multiplayerGuest";
const guestCreationError = "Could not start a guest session in this browser.";

function guestIdentity(id = crypto.randomUUID()) {
  return { id, displayName: `Guest-${id.slice(0, 6).toUpperCase()}` };
}

function readGuestIdentity() {
  try {
    const guest = JSON.parse(sessionStorage.getItem(guestStorageKey));
    if (typeof guest?.id === "string" && uuidPattern.test(guest.id)) {
      return guestIdentity(guest.id);
    }
  } catch {
    // A missing or unreadable guest identity leaves multiplayer unselected.
  }

  return null;
}

function getOrCreateGuestIdentity() {
  const guest = readGuestIdentity();
  if (guest) return guest;

  try {
    const identity = guestIdentity();
    sessionStorage.setItem(guestStorageKey, JSON.stringify(identity));
    return identity;
  } catch {
    throw new Error(guestCreationError);
  }
}

function Home() {
  const { player, checkingSession } = useAuth();
  const { state } = useLocation();
  const navigate = useNavigate();
  const [multiplayerMode, setMultiplayerMode] = useState(() => state?.enterGuestLobby ? "guest" : null);
  const [guest, setGuest] = useState(readGuestIdentity);
  const authDialog = useRef(null);
  const showAuth = multiplayerMode === "choosing" && !player;
  const lobbyPlayer = multiplayerMode === "account"
    ? player
    : multiplayerMode === "guest" && !checkingSession ? player ?? guest : null;

  useEffect(() => {
    if (!showAuth) return;

    const dialog = authDialog.current;
    dialog.showModal();
    return () => dialog.close();
  }, [showAuth]);

  function selectMultiplayer() {
    if (player) {
      setMultiplayerMode("account");
      return;
    }
    setMultiplayerMode(guest ? "guest" : "choosing");
  }

  function playAsGuest() {
    setGuest(getOrCreateGuestIdentity());
    setMultiplayerMode("guest");
  }

  function leaveLobby() {
    setMultiplayerMode(null);
    if (state?.enterGuestLobby) {
      navigate("/", { replace: true });
    }
  }

  return (
    <section className="placeholder-page lobby-page">
      <h2>Player Lobby</h2>

      {lobbyPlayer ? (
        <MultiplayerLobby
          key={lobbyPlayer.id}
          playerOne={lobbyPlayer}
          onBack={leaveLobby}
        />
      ) : (
        <div className="lobby-actions">
          <Link to="/play" className="sprite-test-button">
            Play JumpCraft
          </Link>
          <button
            type="button"
            className="sprite-test-button"
            onClick={selectMultiplayer}
            disabled={checkingSession}
          >
            Multiplayer
          </button>
        </div>
      )}

      {!checkingSession && !lobbyPlayer && !player && guest && (
        <p className="multiplayer-identity" role="status">
          Playing as <strong>{guest.displayName}</strong>
        </p>
      )}

      <dialog
        ref={authDialog}
        className="multiplayer-auth"
        aria-labelledby="multiplayer-auth-title"
        onCancel={(event) => {
          event.preventDefault();
          setMultiplayerMode(null);
        }}
      >
        <h2 id="multiplayer-auth-title">Multiplayer</h2>
        {showAuth && (
          <AccountPage
            onSignIn={() => setMultiplayerMode((mode) => mode === "choosing" ? "account" : mode)}
            onPlayAsGuest={playAsGuest}
          />
        )}
        <button type="button" onClick={() => setMultiplayerMode(null)}>Cancel</button>
      </dialog>
    </section>
  );
}

function localPlayerIdentity(player) {
  if (typeof player?.id !== "string" || !uuidPattern.test(player.id)) return null;

  if (typeof player.username === "string" && /^[A-Za-z0-9_]{3,20}$/.test(player.username)) {
    return { id: player.id, displayName: player.username, identityType: "account" };
  }

  if (player.displayName === guestIdentity(player.id).displayName) {
    return { id: player.id, displayName: player.displayName, identityType: "guest" };
  }

  return null;
}

function LobbyPlayerCard({ player, label, children }) {
  return (
    <article className="lobby-player-card">
      <h3>{label}</h3>
      <div className="lobby-player-details">
        <div className="lobby-player-avatar" aria-hidden="true" />
        <strong className="lobby-player-name">{player.username ?? player.displayName}</strong>
        {children}
      </div>
    </article>
  );
}

function MultiplayerLobby({ playerOne, onBack }) {
  const [playerTwo, setPlayerTwo] = useState(null);
  const [addingPlayer, setAddingPlayer] = useState(false);
  const [launch, setLaunch] = useState(null);
  const authDialog = useRef(null);
  const verification = useRef(null);
  const firstPlayer = localPlayerIdentity(playerOne);
  const secondPlayer = localPlayerIdentity(playerTwo);
  const canPlay = firstPlayer && secondPlayer && firstPlayer.id.toLowerCase() !== secondPlayer.id.toLowerCase();

  useEffect(() => {
    if (!addingPlayer) return;

    const dialog = authDialog.current;
    const controller = new AbortController();
    verification.current = controller;
    dialog.showModal();
    return () => {
      controller.abort();
      verification.current = null;
      dialog.close();
    };
  }, [addingPlayer]);

  function closeAuth() {
    verification.current?.abort();
    setAddingPlayer(false);
  }

  async function verifyPlayerTwo(username, password) {
    const { signal } = verification.current;
    const { player, scoreGrant } = await apiRequest("/api/auth/verify-player", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ username, password }),
      credentials: "omit",
      signal
    });

    if (signal.aborted) return;
    if (player.id === playerOne.id) {
      throw new Error("This account is already playing as Player 1.");
    }
    if (typeof scoreGrant !== "string" || !scoreGrant) {
      throw new Error("Player 2 score authorization is unavailable. Try signing in again.");
    }
    setPlayerTwo({ ...player, scoreGrant });
    closeAuth();
  }

  function addGuest() {
    let guest;
    try {
      do {
        guest = guestIdentity();
      } while (guest.id === playerOne.id || guest.displayName === playerOne.displayName);
    } catch {
      throw new Error(guestCreationError);
    }
    setPlayerTwo(guest);
    closeAuth();
  }

  function playMultiplayer() {
    if (!canPlay) return;
    setLaunch({
      configuration: { players: [firstPlayer, secondPlayer] },
      participants: {
        playerOneId: firstPlayer.identityType === "account" ? firstPlayer.id : null,
        playerTwoGrant: secondPlayer.identityType === "account" ? playerTwo.scoreGrant : null
      },
      attempt: 0
    });
  }

  if (launch) {
    return (
      <MultiplayerGame
        key={launch.attempt}
        configuration={launch.configuration}
        participants={launch.participants}
        onRetry={() => setLaunch((current) => ({ ...current, attempt: current.attempt + 1 }))}
        onBack={() => setLaunch(null)}
      />
    );
  }

  return (
    <section className="multiplayer-lobby" aria-label="Local multiplayer lobby">
      <div className="lobby-player-cards">
        <LobbyPlayerCard player={playerOne} label="Player 1" />
        {playerTwo ? (
          <LobbyPlayerCard player={playerTwo} label="Player 2">
            <button type="button" className="lobby-remove-button" onClick={() => setPlayerTwo(null)}>
              Remove Player
            </button>
          </LobbyPlayerCard>
        ) : (
          <button
            type="button"
            className="lobby-player-card lobby-player-card-empty"
            aria-label="Add Player"
            aria-haspopup="dialog"
            onClick={() => setAddingPlayer(true)}
          >
            <span className="lobby-player-label">Player 2</span>
            <span className="lobby-player-details">
              <span className="lobby-add-icon" aria-hidden="true">+</span>
              <strong>Add Player</strong>
            </span>
          </button>
        )}
      </div>

      <dialog
        ref={authDialog}
        className="multiplayer-auth"
        aria-labelledby="player-two-auth-title"
        onCancel={(event) => {
          event.preventDefault();
          closeAuth();
        }}
      >
        <h2 id="player-two-auth-title">Add Player 2</h2>
        {addingPlayer && <AccountPage verifyCredentials={verifyPlayerTwo} onPlayAsGuest={addGuest} />}
        <button type="button" onClick={closeAuth}>Cancel</button>
      </dialog>

      <button
        type="button"
        className="sprite-test-button lobby-play-button"
        disabled={!canPlay}
        onClick={playMultiplayer}
      >
        Play
      </button>
      <button type="button" className="lobby-back-button" onClick={onBack}>
        Back
      </button>
    </section>
  );
}

function GameFrame({ frameRef, title, inactive }) {
  return (
    <iframe
      ref={frameRef}
      title={title}
      src="/game/index.html"
      className="game-frame"
      inert={inactive}
      allowFullScreen
    />
  );
}

function MultiplayerGame({ configuration, participants, onRetry, onBack }) {
  const gameFrame = useRef(null);
  const [requestId] = useState(() => crypto.randomUUID());
  const [status, setStatus] = useState({ phase: "loading" });
  const [submission, setSubmission] = useState(null);

  useEffect(() => {
    const controller = new AbortController();
    const { signal } = controller;
    const frameWindow = gameFrame.current.contentWindow;
    const requestOptions = {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      credentials: participants.playerOneId ? "include" : "omit",
      signal
    };
    let disconnectLaunch;
    let disconnectScore;

    async function start() {
      try {
        const persistScore = Boolean(participants.playerOneId || participants.playerTwoGrant);
        const authorization = persistScore
          ? await apiRequest("/api/scores/multiplayer/prepare", {
              ...requestOptions, body: JSON.stringify(participants)
            })
          : null;
        if (signal.aborted) return;
        if (persistScore && (typeof authorization?.runId !== "string" || !uuidPattern.test(authorization.runId)
          || typeof authorization.ticket !== "string" || !authorization.ticket)) {
          throw new Error("The server returned an invalid multiplayer score authorization.");
        }

        disconnectLaunch = connectLocalMultiplayer({
          frameWindow,
          requestId,
          configuration: authorization ? { ...configuration, runId: authorization.runId } : configuration,
          onStatus(nextStatus) {
            if (nextStatus.phase === "playing" && authorization) {
              const { runId, ticket } = authorization;
              disconnectScore = connectMultiplayerScore({
                frameWindow, runId, signal,
                saveScore: (score) => apiRequest("/api/scores/multiplayer", {
                  ...requestOptions, body: JSON.stringify({ runId, score, ticket })
                }),
                onStatus: setSubmission
              });
            }
            setStatus(nextStatus);
          }
        });
      } catch (error) {
        if (!signal.aborted) setStatus({ phase: "error", message: error.message });
      }
    }

    void start();
    return () => {
      controller.abort();
      disconnectLaunch?.();
      disconnectScore?.();
    };
  }, [configuration, participants, requestId]);

  const playing = status.phase === "playing";
  const failed = status.phase === "error";

  return (
    <section className="game-page multiplayer-game" aria-label="Local multiplayer game">
      <h2>Local Multiplayer</h2>
      <div className="multiplayer-game-frame">
        {!failed && <GameFrame frameRef={gameFrame} title="JumpCraft Local Multiplayer" inactive={!playing} />}
        {!playing && (
          <div className="multiplayer-game-status">
            {failed ? (
              <>
                <p role="alert">{status.message}</p>
                <button type="button" className="sprite-test-button" onClick={onRetry}>Retry</button>
              </>
            ) : (
              <p role="status">{status.phase === "loading" ? "Loading JumpCraft…" : "Starting multiplayer…"}</p>
            )}
          </div>
        )}
      </div>
      {playing && <p>Click inside the game to use keyboard controls.</p>}
      <div role="status">
        {submission?.phase === "saving" && <p>Saving shared score…</p>}
        {submission?.phase === "saved" && <p>Shared score saved ({submission.score}).</p>}
        {submission?.phase === "failed" && (
          <p>
            {submission.message}{" "}
            {submission.retry && <button type="button" onClick={submission.retry}>Retry score save</button>}
          </p>
        )}
      </div>
      <button type="button" className="lobby-back-button" onClick={onBack}>Back to Lobby</button>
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
  const navigate = useNavigate();

  function playAsGuest() {
    getOrCreateGuestIdentity();
    navigate("/", { replace: true, state: { enterGuestLobby: true } });
  }

  return (
    <div className="login-page">
      <h1>JumpCraft</h1>
      <section className="login-panel">
        <AccountPage onPlayAsGuest={playAsGuest} />
      </section>
    </div>
  );
}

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
        !uuidPattern.test(runId) ||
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

      <GameFrame frameRef={gameFrame} title="JumpCraft Game" />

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

        <Route element={<Layout />}>
          <Route path="/" element={<Home />} />
        </Route>

        {/* Protected JumpCraft pages */}
        <Route element={<RequireAuth />}>
          <Route element={<Layout />}>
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
