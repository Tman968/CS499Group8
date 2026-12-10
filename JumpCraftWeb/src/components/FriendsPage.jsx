import { useCallback, useEffect, useRef, useState } from "react";
import { useAuth } from "../context/AuthContext";
import { apiRequest } from "../lib/apiRequest";
import "./FriendsPage.css";

function FriendRow({ username, children }) {
  return (
    <li className="friends-row">
      <span className="friends-username">{username}</span>
      <div className="friends-actions">{children}</div>
    </li>
  );
}

function FriendAction({ label, username, onClick, disabled, destructive = false }) {
  return (
    <button
      className={destructive ? "friends-button friends-button-danger" : "friends-button"}
      type="button"
      aria-label={`${label} ${username}`}
      disabled={disabled}
      onClick={onClick}
    >
      {label}
    </button>
  );
}

function RelationshipList({ title, emptyMessage, children }) {
  return (
    <section className="friends-panel">
      <h2>{title}</h2>
      {children.length ? <ul className="friends-list">{children}</ul> : <p>{emptyMessage}</p>}
    </section>
  );
}

export default function FriendsPage() {
  const { player, expireSession } = useAuth();

  return <PlayerFriends key={player.id} player={player} expireSession={expireSession} />;
}

function PlayerFriends({ player, expireSession }) {
  const [relationships, setRelationships] = useState({ status: "loading" });
  const [search, setSearch] = useState(null);
  const [actionPending, setActionPending] = useState(false);
  const [actionFeedback, setActionFeedback] = useState(null);
  const pageController = useRef(null);
  const searchController = useRef(null);
  const actionInFlight = useRef(false);

  const loadRelationships = useCallback((signal) => {
    const options = { signal, cache: "no-store" };

    return Promise.all([
      apiRequest("/api/friends", options),
      apiRequest("/api/friends/requests", options)
    ])
      .then(([{ friends }, { incoming, outgoing }]) => {
        if (signal.aborted) return;
        if (!Array.isArray(friends) || !Array.isArray(incoming) || !Array.isArray(outgoing)) {
          throw new Error("The server returned an invalid response.");
        }
        setRelationships({ status: "ready", friends, incoming, outgoing });
      })
      .catch((error) => {
        if (signal.aborted) return;
        if (error.status === 401) {
          expireSession(player);
        } else {
          setRelationships({ status: "error", message: error.message });
        }
      });
  }, [player, expireSession]);

  useEffect(() => {
    const controller = new AbortController();
    pageController.current = controller;
    void loadRelationships(controller.signal);

    return () => {
      controller.abort();
      searchController.current?.abort();
    };
  }, [loadRelationships]);

  function retryRelationships() {
    setRelationships({ status: "loading" });
    void loadRelationships(pageController.current.signal);
  }

  async function searchPlayers(query) {
    searchController.current?.abort();
    const controller = new AbortController();
    searchController.current = controller;
    const { signal } = controller;
    setSearch({ status: "loading", query });

    try {
      const params = new URLSearchParams({ q: query });
      const { players } = await apiRequest(`/api/players/search?${params}`, { signal, cache: "no-store" });
      if (signal.aborted) return;
      if (!Array.isArray(players)) throw new Error("The server returned an invalid response.");
      setSearch({ status: "ready", query, players });
    } catch (error) {
      if (signal.aborted) return;
      if (error.status === 401) {
        expireSession(player);
      } else {
        setSearch({ status: "error", query, message: error.message });
      }
    }
  }

  function handleSearch(event) {
    event.preventDefault();
    const query = new FormData(event.currentTarget).get("username").trim();

    if (query) {
      void searchPlayers(query);
    } else {
      searchController.current?.abort();
      setSearch({ status: "error", message: "Enter a username to search." });
    }
  }

  const relationshipsReady = relationships.status === "ready";
  const actionsDisabled = !relationshipsReady || actionPending;

  async function updateRelationship(path, options, successMessage) {
    if (actionsDisabled || actionInFlight.current) return;

    const { signal } = pageController.current;
    actionInFlight.current = true;
    setActionPending(true);
    setActionFeedback(null);

    try {
      // The browser's website session can change in another tab.
      const session = await apiRequest("/api/auth/me", { signal, cache: "no-store" });
      if (signal.aborted) return;
      if (session.player?.id !== player.id) {
        expireSession(player);
        return;
      }

      await apiRequest(path, { ...options, signal });
      if (signal.aborted) return;
      setActionFeedback({ message: successMessage });
    } catch (error) {
      if (signal.aborted) return;
      if (error.status === 401) {
        expireSession(player);
        return;
      }
      setActionFeedback({ message: `Could not complete the action. ${error.message}`, error: true });
    }

    // Another player may have changed the relationship, even if this action failed.
    await loadRelationships(signal);
    if (!signal.aborted) {
      actionInFlight.current = false;
      setActionPending(false);
    }
  }

  function sendRequest(id, username) {
    void updateRelationship("/api/friends/requests", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ recipientId: id })
    }, `Friend request sent to ${username}.`);
  }

  function removeFriend(friendshipId, username) {
    if (window.confirm(`Remove ${username} from your friends?`)) {
      void updateRelationship(`/api/friends/${friendshipId}`, { method: "DELETE" }, `${username} was removed from your friends.`);
    }
  }

  const statusByPlayer = new Map();
  if (relationshipsReady) {
    for (const { player_id } of relationships.friends) statusByPlayer.set(player_id, "Friends");
    for (const { requester_id } of relationships.incoming) statusByPlayer.set(requester_id, "Incoming request");
    for (const { recipient_id } of relationships.outgoing) statusByPlayer.set(recipient_id, "Request sent");
  }

  return (
    <div className="friends-page">
      <div role="status">
        {actionPending && <p>Updating relationships…</p>}
        {actionFeedback && !actionFeedback.error && <p>{actionFeedback.message}</p>}
      </div>
      {actionFeedback?.error && <p className="friends-error" role="alert">{actionFeedback.message}</p>}

      <section className="friends-panel">
        <h2>Find players</h2>
        <form className="friends-search" onSubmit={handleSearch}>
          <label htmlFor="friends-username">Username</label>
          <div className="friends-search-controls">
            <input id="friends-username" name="username" type="search" maxLength={100} required />
            <button className="friends-button" type="submit">Search</button>
          </div>
        </form>

        {search?.status === "loading" && <p role="status">Searching for players…</p>}
        {search?.status === "error" && (
          <div>
            <p className="friends-error" role="alert">
              {search.query ? `Unable to search for players. ${search.message}` : search.message}
            </p>
            {search.query && (
              <button className="friends-button" type="button" onClick={() => searchPlayers(search.query)}>
                Retry search
              </button>
            )}
          </div>
        )}
        {search?.status === "ready" && (
          <>
            <p role="status">
              {search.players.length === 0
                ? `No players found for “${search.query}”.`
                : `${search.players.length} ${search.players.length === 1 ? "match" : "matches"} for “${search.query}”.`}
            </p>
            {search.players.length === 20 && <p>Try a more specific username to narrow your results.</p>}
            {search.players.length > 0 && (
              <ul className="friends-list">
                {search.players.map(({ id, username }) => {
                  const status = statusByPlayer.get(id);
                  return (
                    <FriendRow key={id} username={username}>
                      {status && <span>{status}</span>}
                      {!relationshipsReady && <span>Relationship status unavailable</span>}
                      {relationshipsReady && !status && (
                        <FriendAction
                          label="Add friend"
                          username={username}
                          disabled={actionsDisabled}
                          onClick={() => sendRequest(id, username)}
                        />
                      )}
                    </FriendRow>
                  );
                })}
              </ul>
            )}
          </>
        )}
      </section>

      {relationships.status === "loading" && <p role="status">Loading friends and requests…</p>}
      {relationships.status === "error" && (
        <div>
          <p className="friends-error" role="alert">Unable to load friends and requests. {relationships.message}</p>
          <button className="friends-button" type="button" disabled={actionPending} onClick={retryRelationships}>
            Retry loading friends and requests
          </button>
        </div>
      )}
      {relationshipsReady && (
        <>
          <RelationshipList title="Incoming requests" emptyMessage="No incoming requests.">
            {relationships.incoming.map(({ id, requester_username: username }) => (
              <FriendRow key={id} username={username}>
                <FriendAction
                  label="Accept"
                  username={username}
                  disabled={actionsDisabled}
                  onClick={() => updateRelationship(`/api/friends/requests/${id}`, { method: "PATCH" }, `You and ${username} are now friends.`)}
                />
                <FriendAction
                  label="Decline"
                  username={username}
                  disabled={actionsDisabled}
                  destructive
                  onClick={() => updateRelationship(`/api/friends/requests/${id}`, { method: "DELETE" }, `Friend request from ${username} declined.`)}
                />
              </FriendRow>
            ))}
          </RelationshipList>

          <RelationshipList title="Outgoing requests" emptyMessage="No outgoing requests.">
            {relationships.outgoing.map(({ id, recipient_username: username }) => (
              <FriendRow key={id} username={username}>
                <FriendAction
                  label="Cancel"
                  username={username}
                  disabled={actionsDisabled}
                  destructive
                  onClick={() => updateRelationship(`/api/friends/requests/${id}`, { method: "DELETE" }, `Friend request to ${username} canceled.`)}
                />
              </FriendRow>
            ))}
          </RelationshipList>

          <RelationshipList title="Current friends" emptyMessage="No friends yet.">
            {relationships.friends.map(({ friendship_id: friendshipId, username }) => (
              <FriendRow key={friendshipId} username={username}>
                <FriendAction
                  label="Remove"
                  username={username}
                  disabled={actionsDisabled}
                  destructive
                  onClick={() => removeFriend(friendshipId, username)}
                />
              </FriendRow>
            ))}
          </RelationshipList>
        </>
      )}
    </div>
  );
}
