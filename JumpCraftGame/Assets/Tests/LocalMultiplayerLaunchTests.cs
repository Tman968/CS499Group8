using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class LocalMultiplayerLaunchTests
{
    private const string PlayerOneId = "d489a84f-be80-4091-83f1-55757670716d";
    private const string PlayerTwoId = "c5889643-6139-446f-a801-4905d39f9213";
    private const string WebRunId = "1701b92a-e063-45fe-a334-b114c9efcd31";
    private const string InvalidConfigurationWarning = "Invalid local multiplayer player configuration.";

    // Test the scene component without moving the gameplay scripts out of Assembly-CSharp.
    private static readonly Type ManagerType = Type.GetType("GameModeManager, Assembly-CSharp", true);
    private MonoBehaviour manager;

    private static bool IsMultiplayer => (bool)ManagerType.GetField("IsMultiplayer").GetValue(null);

    [UnitySetUp]
    public IEnumerator OpenGameMenu()
    {
        yield return SceneManager.LoadSceneAsync("GameMenu");
        manager = GameObject.Find("GameModeManager").GetComponent(ManagerType) as MonoBehaviour;
        Assert.That(manager, Is.Not.Null);
    }

    [UnityTest]
    public IEnumerator WebsiteConfigurationBindsSlotsBeforeLoadingAndClearsOnMenuReturn()
    {
        string configuration = Configuration(Player(PlayerOneId, "River", "account"), Player(PlayerTwoId, "Guest-C58896", "guest"));
        LaunchFromWebsite(configuration.Insert(1, $"\"runId\":\"{WebRunId}\","));
        var webRunId = ManagerType.GetProperty("WebMultiplayerRunId");
        Assert.That(IsMultiplayer, Is.True);
        Assert.That(webRunId.GetValue(null), Is.EqualTo(WebRunId));
        AssertIdentity(1, PlayerOneId, "River", "account");
        AssertIdentity(2, PlayerTwoId, "Guest-C58896", "guest");

        yield return WaitForScene("SpriteTest");
        Assert.That(GameObject.Find("Player1"), Is.Not.Null);
        Assert.That(GameObject.Find("Player2"), Is.Not.Null);
        Assert.That(webRunId.GetValue(null), Is.EqualTo(WebRunId));
        AssertIdentity(1, PlayerOneId, "River", "account");
        AssertIdentity(2, PlayerTwoId, "Guest-C58896", "guest");

        yield return SceneManager.LoadSceneAsync("GameMenu");
        Assert.That(IsMultiplayer, Is.False);
        Assert.That(webRunId.GetValue(null), Is.Null);
        AssertDefaultIdentities();
    }

    [UnityTest]
    public IEnumerator InvalidConfigurationsLeaveTheCurrentSceneAndIdentityStateAlone()
    {
        string first = Player(PlayerOneId, "River", "account");
        string second = Player(PlayerTwoId, "Guest-C58896", "guest");
        string[] invalidConfigurations =
        {
            null,
            " ",
            "{\"players\":[",
            "{}",
            Configuration(first),
            Configuration(first, second, second),
            Configuration(first, "null"),
            Configuration(first, Player("bad-id", "Guest-C58896", "guest")),
            Configuration(first, Player(PlayerOneId.ToUpperInvariant(), "River", "account")),
            Configuration(first, Player(PlayerTwoId, "   ", "guest")),
            Configuration(first, Player(PlayerTwoId, "Guest-C58896", "other")),
            Configuration(first, second).Insert(1, "\"runId\":\"bad-id\",")
        };

        foreach (string invalid in invalidConfigurations)
        {
            LogAssert.Expect(LogType.Warning, InvalidConfigurationWarning);
            LaunchFromWebsite(invalid);
            Assert.That(IsMultiplayer, Is.False, invalid);
            AssertDefaultIdentities();
        }

        yield return null;
        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("GameMenu"));
    }

    [UnityTest]
    public IEnumerator ARejectedConfigurationCannotReplaceOneAlreadyAccepted()
    {
        LaunchFromWebsite(Configuration(Player(PlayerOneId, "River", "account"), Player(PlayerTwoId, "Guest-C58896", "guest")));
        LogAssert.Expect(LogType.Warning, InvalidConfigurationWarning);
        LaunchFromWebsite(Configuration(Player(PlayerOneId, "OtherName", "account"), Player("bad-id", "Guest-C58896", "guest")));

        yield return WaitForScene("SpriteTest");
        Assert.That(IsMultiplayer, Is.True);
        AssertIdentity(1, PlayerOneId, "River", "account");
        AssertIdentity(2, PlayerTwoId, "Guest-C58896", "guest");
    }

    [UnityTest]
    public IEnumerator ASecondValidLaunchCannotReplaceThePairDuringSceneLoad()
    {
        LaunchFromWebsite(Configuration(Player(PlayerOneId, "River", "account"), Player(PlayerTwoId, "Guest-C58896", "guest")));
        LaunchFromWebsite(Configuration(Player(PlayerOneId, "OtherName", "account"), Player(PlayerTwoId, "Guest-C58896", "guest")));

        yield return WaitForScene("SpriteTest");
        AssertIdentity(1, PlayerOneId, "River", "account");
        AssertIdentity(2, PlayerTwoId, "Guest-C58896", "guest");
    }

    [UnityTest]
    public IEnumerator AnUnavailableGameplaySceneLeavesTheMenuAvailableForAnotherLaunch()
    {
        var sceneField = ManagerType.GetField("gameplaySceneName");
        sceneField.SetValue(manager, "UnavailableLocalMultiplayerScene");
        string configuration = Configuration(Player(PlayerOneId, "River", "account"), Player(PlayerTwoId, "Guest-C58896", "guest"));
        LogAssert.Expect(LogType.Warning, "The gameplay scene is unavailable.");
        LaunchFromWebsite(configuration);

        yield return null;
        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("GameMenu"));
        Assert.That(IsMultiplayer, Is.False);
        AssertDefaultIdentities();

        sceneField.SetValue(manager, "SpriteTest");
        LaunchFromWebsite(configuration);
        yield return WaitForScene("SpriteTest");
        Assert.That(GameObject.Find("Player2"), Is.Not.Null);
    }

    [UnityTest]
    public IEnumerator UnityMenuStartsMultiplayerAndSinglePlayerWithDefaultNames()
    {
        ManagerType.GetMethod("StartMultiplayer").Invoke(manager, null);
        yield return WaitForScene("SpriteTest");
        Assert.That(IsMultiplayer, Is.True);
        Assert.That(GameObject.Find("Player2"), Is.Not.Null);
        AssertDefaultIdentities();

        yield return OpenGameMenu();
        ManagerType.GetMethod("StartSinglePlayer").Invoke(manager, null);
        yield return WaitForScene("SpriteTest");
        Assert.That(IsMultiplayer, Is.False);
        Assert.That(GameObject.Find("Player1"), Is.Not.Null);
        Assert.That(GameObject.Find("Player2"), Is.Null);
        AssertDefaultIdentities();
    }

    private static string Player(string id, string displayName, string identityType)
    {
        return $"{{\"id\":\"{id}\",\"displayName\":\"{displayName}\",\"identityType\":\"{identityType}\"}}";
    }

    private static string Configuration(params string[] players) => $"{{\"players\":[{string.Join(",", players)}]}}";

    private void LaunchFromWebsite(string json)
    {
        ManagerType.GetMethod("StartLocalMultiplayerFromWeb").Invoke(manager, new object[] { json });
    }

    private static IEnumerator WaitForScene(string sceneName)
    {
        for (int frame = 0; frame < 60 && SceneManager.GetActiveScene().name != sceneName; frame++)
            yield return null;
        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(sceneName));
    }

    private static object GetIdentity(int slot) => ManagerType.GetMethod("GetPlayerIdentity").Invoke(null, new object[] { slot });

    private static void AssertIdentity(int slot, string id, string displayName, string identityType)
    {
        object identity = GetIdentity(slot);
        Assert.That(identity, Is.Not.Null);
        Type identityTypeInfo = identity.GetType();
        Assert.That(identityTypeInfo.GetProperty("Id").GetValue(identity), Is.EqualTo(Guid.Parse(id)));
        Assert.That(identityTypeInfo.GetProperty("DisplayName").GetValue(identity), Is.EqualTo(displayName));
        Assert.That(identityTypeInfo.GetProperty("IdentityType").GetValue(identity), Is.EqualTo(identityType));
    }

    private static void AssertDefaultIdentities()
    {
        Assert.That(GetIdentity(1), Is.Null);
        Assert.That(GetIdentity(2), Is.Null);
        var displayName = ManagerType.GetMethod("GetPlayerDisplayName");
        Assert.That(displayName.Invoke(null, new object[] { 1 }), Is.EqualTo("Player 1"));
        Assert.That(displayName.Invoke(null, new object[] { 2 }), Is.EqualTo("Player 2"));
    }
}
