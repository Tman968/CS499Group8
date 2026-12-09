using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class ScoreIsolationTests
{
    private const string SinglePlayerHighScoreKey = "JumpCraft_HighScore";
    private const string MultiplayerHighScoreKey = "JumpCraft_Multiplayer_HighScore";
    private const string WebsiteConfiguration = "{\"players\":["
        + "{\"id\":\"d489a84f-be80-4091-83f1-55757670716d\",\"displayName\":\"River\",\"identityType\":\"account\"},"
        + "{\"id\":\"c5889643-6139-446f-a801-4905d39f9213\",\"displayName\":\"Guest-C58896\",\"identityType\":\"guest\"}]}";

    // Gameplay scripts use the predefined Assembly-CSharp assembly.
    private static readonly Type ModeType = Type.GetType("GameModeManager, Assembly-CSharp", true);
    private static readonly Type ScoreType = Type.GetType("ScoreManager, Assembly-CSharp", true);
    private static readonly Type HealthType = Type.GetType("PlayerHealth, Assembly-CSharp", true);

    private int? originalSinglePlayerHighScore;
    private int? originalMultiplayerHighScore;

    [SetUp]
    public void SeedHighScores()
    {
        originalSinglePlayerHighScore = ReadPreference(SinglePlayerHighScoreKey);
        originalMultiplayerHighScore = ReadPreference(MultiplayerHighScoreKey);
        PlayerPrefs.SetInt(SinglePlayerHighScoreKey, 120);
        PlayerPrefs.SetInt(MultiplayerHighScoreKey, 30);
    }

    [UnityTearDown]
    public IEnumerator RestoreHighScores()
    {
        if (SceneManager.GetActiveScene().name != "GameMenu")
            yield return SceneManager.LoadSceneAsync("GameMenu");

        RestorePreference(SinglePlayerHighScoreKey, originalSinglePlayerHighScore);
        RestorePreference(MultiplayerHighScoreKey, originalMultiplayerHighScore);
        PlayerPrefs.Save();
    }

    [UnityTest]
    public IEnumerator MultiplayerGameOverUpdatesOnlyTheSharedModeRecordFromBothLaunchPaths()
    {
        yield return StartRun("StartMultiplayer");
        AssertScoreAndDisplay(0, 30);
        AddPoints(18);
        AddPoints(37);
        AssertScoreAndDisplay(55, 30);
        yield return FinishMultiplayerRun();
        AssertRecords(singlePlayer: 120, multiplayer: 55);

        yield return StartRun("StartLocalMultiplayerFromWeb", WebsiteConfiguration);
        AssertScoreAndDisplay(0, 55);
        AddPoints(80);
        yield return FinishMultiplayerRun();
        AssertRecords(singlePlayer: 120, multiplayer: 80);
    }

    [UnityTest]
    public IEnumerator SwitchingModesResetsRunScoreAndLoadsOnlyThatModesRecord()
    {
        yield return StartRun("StartSinglePlayer");
        AssertScoreAndDisplay(0, 120);
        AddPoints(130);
        KillPlayer("Player1");
        yield return WaitForScene("GameMenu");
        AssertRecords(singlePlayer: 130, multiplayer: 30);

        yield return StartRun("StartMultiplayer");
        AssertScoreAndDisplay(0, 30);
        AddPoints(25);
        yield return FinishMultiplayerRun();
        AssertRecords(singlePlayer: 130, multiplayer: 30);

        yield return StartRun("StartSinglePlayer");
        AssertScoreAndDisplay(0, 130);
        AddPoints(5);
        KillPlayer("Player1");
        yield return WaitForScene("GameMenu");
        AssertRecords(singlePlayer: 130, multiplayer: 30);
    }

    [UnityTest]
    public IEnumerator ARunKeepsItsOriginalScoreModeEvenIfTheMenuFlagChanges()
    {
        yield return StartRun("StartMultiplayer");
        AddPoints(150);

        var modeField = ModeType.GetField("IsMultiplayer");
        modeField.SetValue(null, false);
        try
        {
            ScoreType.GetMethod("SaveHighScore").Invoke(ScoreManager(), null);
            AssertRecords(singlePlayer: 120, multiplayer: 150);
            AssertScoreAndDisplay(150, 150);
        }
        finally
        {
            modeField.SetValue(null, true);
        }
    }

    private static IEnumerator StartRun(string launchMethod, string configuration = null)
    {
        if (SceneManager.GetActiveScene().name != "GameMenu")
            yield return SceneManager.LoadSceneAsync("GameMenu");

        var modeManager = GameObject.Find("GameModeManager").GetComponent(ModeType);
        ModeType.GetMethod(launchMethod).Invoke(modeManager, configuration == null ? null : new object[] { configuration });
        yield return WaitForScene("SpriteTest");
    }

    private static IEnumerator FinishMultiplayerRun()
    {
        KillPlayer("Player1");
        yield return null;
        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("SpriteTest"));
        KillPlayer("Player2");
        yield return WaitForScene("GameMenu");
    }

    private static IEnumerator WaitForScene(string sceneName)
    {
        for (int frame = 0; frame < 60 && SceneManager.GetActiveScene().name != sceneName; frame++)
            yield return null;
        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(sceneName));
    }

    private static Component ScoreManager() => GameObject.Find("ScoreManager").GetComponent(ScoreType);

    private static void AddPoints(int points) => ScoreType.GetMethod("AddPoints").Invoke(ScoreManager(), new object[] { points });

    private static void KillPlayer(string name)
    {
        var health = GameObject.Find(name).GetComponent(HealthType);
        HealthType.GetMethod("DieFromFalling").Invoke(health, null);
    }

    private static void AssertScoreAndDisplay(int score, int highScore)
    {
        var manager = ScoreManager();
        Assert.That(ScoreType.GetField("currentScore").GetValue(manager), Is.EqualTo(score));
        Assert.That(ScoreType.GetField("highScore").GetValue(manager), Is.EqualTo(highScore));
        var scoreText = ScoreType.GetField("scoreText").GetValue(manager);
        var highScoreText = ScoreType.GetField("highScoreText").GetValue(manager);
        Assert.That(scoreText.GetType().GetProperty("text").GetValue(scoreText), Is.EqualTo($"Score: {score}"));
        Assert.That(highScoreText.GetType().GetProperty("text").GetValue(highScoreText), Is.EqualTo($"High Score: {highScore}"));
    }

    private static void AssertRecords(int singlePlayer, int multiplayer)
    {
        Assert.That(PlayerPrefs.GetInt(SinglePlayerHighScoreKey), Is.EqualTo(singlePlayer));
        Assert.That(PlayerPrefs.GetInt(MultiplayerHighScoreKey), Is.EqualTo(multiplayer));
    }

    private static int? ReadPreference(string key) => PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;

    private static void RestorePreference(string key, int? originalValue)
    {
        if (originalValue.HasValue)
            PlayerPrefs.SetInt(key, originalValue.Value);
        else
            PlayerPrefs.DeleteKey(key);
    }
}
