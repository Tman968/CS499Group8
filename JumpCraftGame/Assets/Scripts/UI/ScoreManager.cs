
using UnityEngine;
using TMPro;

public class ScoreManager : MonoBehaviour
{
    public static ScoreManager Instance;

    [Header("Score Settings")]
    public int currentScore = 0;
    public int highScore = 0;

    [Header("UI References")]
    public TextMeshProUGUI scoreText;
    public TextMeshProUGUI highScoreText;

    private const string SinglePlayerHighScoreKey = "JumpCraft_HighScore";
    private const string MultiplayerHighScoreKey = "JumpCraft_Multiplayer_HighScore";

    private bool isMultiplayerRun;
    private string RunHighScoreKey => isMultiplayerRun ? MultiplayerHighScoreKey : SinglePlayerHighScoreKey;

#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern void JumpCraftReportCompletedRun(string runId, int score);

    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern void JumpCraftReportCompletedMultiplayerRun(string runId, int score);

    private string runId;
#endif

    private void Awake()
    {
        if (Instance == null)
            Instance = this;
        else
        {
            Destroy(gameObject);
            return;
        }

        // Both Unity launch paths select the mode before loading the gameplay scene.
        isMultiplayerRun = GameModeManager.IsMultiplayer;

#if UNITY_WEBGL && !UNITY_EDITOR
        runId = isMultiplayerRun ? GameModeManager.WebMultiplayerRunId : System.Guid.NewGuid().ToString("D");
#endif

        highScore = PlayerPrefs.GetInt(RunHighScoreKey, 0);
        UpdateScoreUI();
    }

    public void AddPoints(int points)
    {
        currentScore += points;
        UpdateScoreUI();
    }

    public void ResetScore()
    {
        currentScore = 0;
        UpdateScoreUI();
    }

    public void SaveHighScore()
    {
        if (currentScore > highScore)
        {
            highScore = currentScore;
            PlayerPrefs.SetInt(RunHighScoreKey, highScore);
            PlayerPrefs.Save();

            UpdateScoreUI();
        }
    }

    public void ReportCompletedRun()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (!isMultiplayerRun)
            JumpCraftReportCompletedRun(runId, currentScore);
        else if (runId != null)
            JumpCraftReportCompletedMultiplayerRun(runId, currentScore);
#endif
    }

    private void UpdateScoreUI()
    {
        if (scoreText != null)
            scoreText.text = "Score: " + currentScore;

        if (highScoreText != null)
            highScoreText.text = "High Score: " + highScore;
    }
}
