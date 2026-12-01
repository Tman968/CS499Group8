import { useEffect, useState } from "react";
import { useAuth } from "../context/AuthContext";
import { apiRequest } from "../lib/apiRequest";
import "./Statistics.css";

const dateFormat = new Intl.DateTimeFormat(undefined, {
  dateStyle: "medium",
  timeStyle: "short"
});

export default function Statistics() {
  const { player, expireSession } = useAuth();

  return <PlayerStatistics key={player.id} player={player} expireSession={expireSession} />;
}

function PlayerStatistics({ player, expireSession }) {
  const [result, setResult] = useState(null);

  useEffect(() => {
    const controller = new AbortController();

    apiRequest("/api/scores", { signal: controller.signal, cache: "no-store" })
      .then((stats) => {
        if (!controller.signal.aborted) setResult({ player, stats });
      })
      .catch((error) => {
        if (controller.signal.aborted) return;

        if (error.status === 401) {
          expireSession(player);
        } else {
          setResult({ player, error: error.message });
        }
      });

    return () => controller.abort();
  }, [player, expireSession]);

  const currentResult = result?.player === player ? result : null;
  const stats = currentResult?.stats;

  return (
    <section className="statistics-page" aria-labelledby="statistics-title">
      <h2 id="statistics-title">Statistics</h2>
      {!currentResult && <p role="status">Loading statistics…</p>}
      {currentResult?.error && (
        <p role="alert">Unable to load statistics. {currentResult.error}</p>
      )}
      {stats && (
        <>
          <dl className="statistics-summary">
            <div>
              <dt>Latest score</dt>
              <dd>{stats.latestScore ?? "—"}</dd>
            </div>
            <div>
              <dt>Personal high score</dt>
              <dd>{stats.highScore ?? "—"}</dd>
            </div>
          </dl>
          {stats.recentRuns.length === 0 ? (
            <p>You haven’t completed any games yet.</p>
          ) : (
            <>
              <h3 id="recent-games">Recent games</h3>
              <table className="statistics-history" aria-labelledby="recent-games">
                <thead>
                  <tr>
                    <th scope="col">Submitted</th>
                    <th scope="col">Score</th>
                  </tr>
                </thead>
                <tbody>
                  {stats.recentRuns.map(({ runId, score, createdAt }) => (
                    <tr key={runId}>
                      <td><time dateTime={createdAt}>{dateFormat.format(new Date(createdAt))}</time></td>
                      <td>{score}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </>
          )}
        </>
      )}
    </section>
  );
}
