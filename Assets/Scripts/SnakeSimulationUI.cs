using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 조작 버튼, 게임 통계, 로그 표시
///
/// 연관된 스크립트
/// GameController.cs -> 버튼 입력 처리와 게임 정보 제공
/// </summary>
public sealed class SnakeSimulationUI : MonoBehaviour
{
    [SerializeField] private GameController controller;
    [SerializeField] private Button startButton;
    [SerializeField] private Button pauseButton;
    [SerializeField] private Button restartButton;
    [SerializeField] private Button speedButton;
    [SerializeField] private TMP_Text speedLabel;
    [SerializeField] private TMP_Text pauseLabel;
    [SerializeField] private Image pauseIcon;
    [SerializeField] private Sprite playSprite;
    [SerializeField] private Sprite pauseSprite;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text foodCountText;
    [SerializeField] private TMP_Text lengthText;
    [SerializeField] private TMP_Text survivalText;
    [SerializeField] private TMP_Text distanceText;
    [SerializeField] private TMP_Text spaceText;
    [SerializeField] private TMP_Text tailText;
    [SerializeField] private TMP_Text logText;
    [SerializeField] private ScrollRect logScroll;
    [SerializeField] private TMP_Text resultText;

    private readonly Queue<string> logs = new Queue<string>();
    private int lastRun = -1;
    private int lastMove = -1;
    private int lastScore;
    private int displayedSecond = -1;
    private GameController.GameState lastState = GameController.GameState.Idle;
    private bool scrollToBottom;

    private void OnEnable()
    {
        startButton.onClick.AddListener(controller.StartGame);
        pauseButton.onClick.AddListener(controller.TogglePause);
        restartButton.onClick.AddListener(controller.RestartGame);
        speedButton.onClick.AddListener(controller.CycleSimulationSpeed);
        controller.Changed += Refresh;
    }

    private void Start() { Refresh(); }

    private void OnDisable()
    {
        startButton.onClick.RemoveListener(controller.StartGame);
        pauseButton.onClick.RemoveListener(controller.TogglePause);
        restartButton.onClick.RemoveListener(controller.RestartGame);
        speedButton.onClick.RemoveListener(controller.CycleSimulationSpeed);
        controller.Changed -= Refresh;
    }

    private void Update()
    {
        int seconds = Mathf.FloorToInt(controller.ElapsedTime);
        if (seconds == displayedSecond) return;
        displayedSecond = seconds;
        survivalText.text = $"{seconds / 60:00}:{seconds % 60:00}";
    }

    private void LateUpdate()
    {
        if (!scrollToBottom) return;
        Canvas.ForceUpdateCanvases();
        logScroll.verticalNormalizedPosition = 0;
        scrollToBottom = false;
    }

    private void Refresh()
    {
        var state = controller.State;
        bool active = state == GameController.GameState.Running || state == GameController.GameState.Paused;
        bool paused = state == GameController.GameState.Paused;
        bool ended = state == GameController.GameState.GameOver || state == GameController.GameState.Cleared;
        startButton.interactable = !active;
        pauseButton.interactable = active;
        restartButton.interactable = state != GameController.GameState.Idle;
        pauseLabel.text = paused ? "계속" : "일시정지";
        pauseIcon.sprite = paused ? playSprite : pauseSprite;
        statusText.text = StateLabel(state);
        speedLabel.text = $"{controller.SimulationSpeed}배속";
        foodCountText.text = controller.Score.ToString();
        lengthText.text = controller.Snake.Length.ToString();
        displayedSecond = -1;
        Update();
        var analysis = controller.Analysis;
        distanceText.text = analysis == null ? "-" : analysis.FoodDistance < 0 ? "경로 없음" : $"{analysis.FoodDistance} 칸";
        spaceText.text = analysis == null ? "-" : $"{analysis.ReachableSpace} 칸";
        tailText.text = analysis == null ? "-" : analysis.TailReachable ? "가능" : "불가";
        resultText.gameObject.SetActive(ended || paused);
        resultText.text = paused ? "일시정지" : state == GameController.GameState.Cleared ? "게임 클리어!" : "게임 오버";

        if (lastRun != controller.RunNumber)
        {
            logs.Clear();
            lastMove = -1;
            lastScore = 0;
            AddLog(controller.RunNumber == 0 ? "시작 버튼 입력 대기 중" : "AI 시작 · 머리 1칸 / 먹이 1개");
            lastRun = controller.RunNumber;
        }
        if (state != lastState && (paused || lastState == GameController.GameState.Paused || ended))
            AddLog(StateLabel(state));
        if (controller.RunNumber > 0 && controller.MoveCount != lastMove)
        {
            if (controller.Score > lastScore) AddLog($"먹이 획득 · 점수 {controller.Score}");
            string direction = DirectionLabel(controller.NextDirection);
            AddLog($"#{controller.MoveCount} {direction}");
        }
        lastMove = controller.MoveCount;
        lastScore = controller.Score;
        lastState = state;
    }

    private void AddLog(string message)
    {
        bool follow = logs.Count == 0 || logScroll.content.rect.height <= logScroll.viewport.rect.height + .5f ||
            logScroll.verticalNormalizedPosition <= .05f;
        float time = controller.ElapsedTime;
        logs.Enqueue($"<color=#A9BDCC>[{(int)time / 60:00}:{time % 60:00.000}]</color> {message}");
        while (logs.Count > 60) logs.Dequeue();
        logText.text = string.Join("\n", logs);
        float height = Mathf.Max(logScroll.viewport.rect.height, logText.preferredHeight + 8);
        logScroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        logText.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        scrollToBottom |= follow;
    }

    private static string DirectionLabel(Vector2Int direction)
    {
        if (direction == Vector2Int.up) return "UP";
        if (direction == Vector2Int.down) return "DOWN";
        if (direction == Vector2Int.left) return "LEFT";
        if (direction == Vector2Int.right) return "RIGHT";
        return "STOP";
    }

    private static string StateLabel(GameController.GameState state)
    {
        switch (state)
        {
            case GameController.GameState.Running: return "실행 중";
            case GameController.GameState.Paused: return "일시정지";
            case GameController.GameState.GameOver: return "게임 오버";
            case GameController.GameState.Cleared: return "클리어";
            default: return "대기 중";
        }
    }
}
