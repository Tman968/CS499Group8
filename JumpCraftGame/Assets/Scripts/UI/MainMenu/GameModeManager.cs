using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting;

public class GameModeManager : MonoBehaviour
{
    [Serializable]
    private sealed class LocalMultiplayerPayload
    {
        public PlayerPayload[] players;
        public string runId;
    }

    [Serializable]
    private sealed class PlayerPayload
    {
        public string id;
        public string displayName;
        public string identityType;
    }

    public sealed class LocalPlayerIdentity
    {
        public Guid Id { get; }
        public string DisplayName { get; }
        public string IdentityType { get; }

        internal LocalPlayerIdentity(Guid id, string displayName, string identityType)
        {
            Id = id;
            DisplayName = displayName;
            IdentityType = identityType;
        }
    }

    // True = 2-Player Co-op, False = Single Player
    public static bool IsMultiplayer = false;
    public static string WebMultiplayerRunId { get; private set; }

    private static LocalPlayerIdentity playerOneIdentity;
    private static LocalPlayerIdentity playerTwoIdentity;
    private bool gameplayLoading;

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")]
    private static extern void JumpCraftSetLaunchReceiverAvailable(int available);

    [DllImport("__Internal")]
    private static extern void JumpCraftCompleteLocalMultiplayerLaunch(string errorCode);
#endif

    [Header("Scene Names")]
    public string gameplaySceneName = "GameScene"; // Change to your actual gameplay scene name

    private void Awake()
    {
        // GameMenu creates a new manager whenever the player returns from gameplay.
        ResetGameMode();
    }

    private void Start()
    {
        SetLaunchReceiverAvailable(!gameplayLoading);
    }

    private void OnDestroy()
    {
        SetLaunchReceiverAvailable(false);
    }

    public void StartSinglePlayer()
    {
        LoadGameplayScene(false);
    }

    public void StartMultiplayer()
    {
        LoadGameplayScene(true);
    }

    [Preserve]
    public void StartLocalMultiplayerFromWeb(string configurationJson)
    {
        if (!TryReadPlayerIdentities(configurationJson, out var playerOne, out var playerTwo, out var runId))
        {
            Debug.LogWarning("Invalid local multiplayer player configuration.");
            if (!gameplayLoading) CompleteWebLaunch("invalid-configuration");
            return;
        }

        LoadGameplayScene(true, playerOne, playerTwo, fromWeb: true, webRunId: runId);
    }

    public static LocalPlayerIdentity GetPlayerIdentity(int playerSlot)
    {
        return playerSlot switch
        {
            1 => playerOneIdentity,
            2 => playerTwoIdentity,
            _ => null
        };
    }

    public static string GetPlayerDisplayName(int playerSlot)
    {
        return GetPlayerIdentity(playerSlot)?.DisplayName ?? $"Player {playerSlot}";
    }

    private void LoadGameplayScene(bool multiplayer, LocalPlayerIdentity playerOne = null,
        LocalPlayerIdentity playerTwo = null, bool fromWeb = false, string webRunId = null)
    {
        if (gameplayLoading) return;

        if (!Application.CanStreamedLevelBeLoaded(gameplaySceneName))
        {
            Debug.LogWarning("The gameplay scene is unavailable.");
            if (fromWeb) CompleteWebLaunch("scene-unavailable");
            return;
        }

        gameplayLoading = true;
        SetLaunchReceiverAvailable(false);
        playerOneIdentity = playerOne;
        playerTwoIdentity = playerTwo;
        WebMultiplayerRunId = webRunId;
        IsMultiplayer = multiplayer;

        if (fromWeb) SceneManager.sceneLoaded += ConfirmWebGameplayInitialization;
        try
        {
            SceneManager.LoadScene(gameplaySceneName);
        }
        catch (Exception error)
        {
            if (fromWeb) SceneManager.sceneLoaded -= ConfirmWebGameplayInitialization;
            ResetGameMode();
            gameplayLoading = false;
            SetLaunchReceiverAvailable(true);
            if (fromWeb) CompleteWebLaunch("scene-load-failed");
            Debug.LogException(error);
        }
    }

    private void ConfirmWebGameplayInitialization(Scene scene, LoadSceneMode mode)
    {
        // This one-shot callback survives the menu object being destroyed by the scene load.
        SceneManager.sceneLoaded -= ConfirmWebGameplayInitialization;
        var initializer = FindAnyObjectByType<GameInitializer>();
        // Unity raises sceneLoaded after the gameplay scene's Awake callbacks.
        if ((scene.name == gameplaySceneName || scene.path == gameplaySceneName)
            && initializer != null && initializer.gameObject.scene == scene && initializer.MultiplayerInitialized)
        {
            CompleteWebLaunch(null);
            return;
        }

        ResetGameMode();
        CompleteWebLaunch("scene-initialization-failed");
        if (scene.name != "GameMenu") SceneManager.LoadScene("GameMenu");
    }

    private static void SetLaunchReceiverAvailable(bool available)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        JumpCraftSetLaunchReceiverAvailable(available ? 1 : 0);
#endif
    }

    private static void CompleteWebLaunch(string errorCode)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        JumpCraftCompleteLocalMultiplayerLaunch(errorCode);
#endif
    }

    private static void ResetGameMode()
    {
        IsMultiplayer = false;
        WebMultiplayerRunId = null;
        playerOneIdentity = null;
        playerTwoIdentity = null;
    }

    private static bool TryReadPlayerIdentities(string json, out LocalPlayerIdentity playerOne,
        out LocalPlayerIdentity playerTwo, out string runId)
    {
        playerOne = null;
        playerTwo = null;
        runId = null;
        if (string.IsNullOrWhiteSpace(json)) return false;

        LocalMultiplayerPayload payload;
        try
        {
            payload = JsonUtility.FromJson<LocalMultiplayerPayload>(json);
        }
        catch (ArgumentException)
        {
            return false;
        }

        if (payload?.players?.Length != 2
            || !TryReadPlayer(payload.players[0], out playerOne)
            || !TryReadPlayer(payload.players[1], out playerTwo)
            || playerOne.Id == playerTwo.Id)
        {
            return false;
        }

        // Unity menu launches and older website payloads have no scored web run ID.
        if (string.IsNullOrEmpty(payload.runId)) return true;
        if (payload.runId.Length != 36 || !Guid.TryParseExact(payload.runId, "D", out var id)) return false;

        runId = id.ToString("D");
        return true;
    }

    private static bool TryReadPlayer(PlayerPayload payload, out LocalPlayerIdentity player)
    {
        player = null;
        if (payload?.id == null || payload.id.Length != 36
            || !Guid.TryParseExact(payload.id, "D", out var id)
            || string.IsNullOrWhiteSpace(payload.displayName)
            || (payload.identityType != "account" && payload.identityType != "guest"))
        {
            return false;
        }

        player = new LocalPlayerIdentity(id, payload.displayName, payload.identityType);
        return true;
    }
}
