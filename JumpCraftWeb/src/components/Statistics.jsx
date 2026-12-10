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

  return (
    <div className="statistics-layout">
      <div className="statistics-art">
        <img className="statistics-art-wizard" src="/images/Wizard.png" alt="" width="34" height="50" />
        <img className="statistics-art-skeleton" src="/images/Skeleton.png" alt="" width="26" height="47" />
      </div>
      <PlayerStatistics key={player.id} player={player} expireSession={expireSession} />
      <div className="statistics-art">
        <img className="statistics-art-wand" src="/images/SkullWand.png" alt="" width="51" height="231" />
        <img className="statistics-art-rune-slab" src="/images/RuneLift.png" alt="" width="40" height="15" />
      </div>
    </div>
  );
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
    <div className="statistics-page">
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
              <h2 id="recent-games">Recent games</h2>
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
    </div>
  );
}
