using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 게임 진행과 점수, 배속 관리
///
/// 연관된 스크립트
/// Board.cs, Snake.cs -> 맵과 뱀 상태 관리
/// SnakeAI.cs -> 다음 이동 방향 계산
/// SnakeBoardView.cs, SnakeSimulationUI.cs -> 변경 알림을 받아 화면 갱신
/// </summary>
public sealed class GameController : MonoBehaviour
{
    public enum GameState { Idle, Running, GameOver, Cleared, Paused }

    [SerializeField] private Board board;
    [SerializeField] private Snake snake;
    [SerializeField, Min(0.01f)] private float moveInterval = 0.5f;
    [SerializeField] private Button startButton;
    [SerializeField] private TMP_Text scoreText;
    [SerializeField] private TMP_Text gameOverText;

    private SnakeAI ai;
    private Coroutine moveRoutine;

    public GameState State { get; private set; } = GameState.Idle;
    public int Score { get; private set; }
    public Board Board => board;
    public Snake Snake => snake;
    public int MoveCount { get; private set; }
    public int RunNumber { get; private set; }
    public float ElapsedTime { get; private set; }
    public int SimulationSpeed { get; private set; } = 1;
    public Vector2Int NextDirection { get; private set; }
    public SnakeAI.AnalysisSnapshot Analysis { get; private set; }
    public event Action Changed;

    private bool hasNextDirection;

    private void Update()
    {
        if (State == GameState.Running) ElapsedTime += Time.deltaTime * SimulationSpeed;
    }

    private void OnEnable()
    {
        if (startButton != null) startButton.onClick.AddListener(StartGame);
        RefreshUI();
    }

    private void OnDisable()
    {
        if (startButton != null) startButton.onClick.RemoveListener(StartGame);
        if (State == GameState.Running || State == GameState.Paused)
            FinishGame(GameState.GameOver);
    }

    // Button OnClick에서도 호출 가능, 실행 중 중복 입력 무시
    public void StartGame()
    {
        if (!isActiveAndEnabled || State == GameState.Running || State == GameState.Paused) return;
        BeginGame();
    }

    public void RestartGame()
    {
        if (!isActiveAndEnabled) return;
        StopMovement();
        BeginGame();
    }

    public void TogglePause()
    {
        if (State == GameState.Running) State = GameState.Paused;
        else if (State == GameState.Paused) State = GameState.Running;
        else return;
        RefreshUI();
    }

    public void CycleSimulationSpeed()
    {
        SimulationSpeed = SimulationSpeed == 1 ? 2 : SimulationSpeed == 2 ? 4 : 1;
        RefreshUI();
    }

    private void BeginGame()
    {
        if (board == null || snake == null)
        {
            Debug.LogError("GameController에 Board와 Snake를 연결해야 합니다", this);
            return;
        }
        if (!board.Initialize() ||
            !snake.Initialize(board, new Vector2Int(board.Size.x / 2, board.Size.y / 2)))
        {
            Debug.LogError("맵 크기 또는 뱀 시작 좌표가 올바르지 않습니다", this);
            return;
        }

        // AI의 이전 탐색 상태도 함께 초기화
        ai = new SnakeAI();
        RunNumber++;
        Score = 0;
        MoveCount = 0;
        ElapsedTime = 0;
        Analysis = null;
        NextDirection = Vector2Int.zero;
        State = GameState.Running;
        if (board.IsFull(snake))
        {
            FinishGame(GameState.Cleared);
            return;
        }

        board.TrySpawnFood(snake);
        PrepareNextMove();
        RefreshUI();
        moveRoutine = StartCoroutine(MoveLoop());
    }

    private IEnumerator MoveLoop()
    {
        float remaining = Mathf.Max(0.01f, moveInterval);
        while (State == GameState.Running || State == GameState.Paused)
        {
            yield return null;
            if (State != GameState.Running) continue;
            // 생존 시간과 동일한 시뮬레이션 배속 적용
            remaining -= Time.deltaTime * SimulationSpeed;
            if (remaining > 0) continue;
            MoveOnce();
            remaining = Mathf.Max(0.01f, moveInterval);
        }
        moveRoutine = null;
    }

    private void MoveOnce()
    {
        if (board.IsFull(snake))
        {
            FinishGame(GameState.Cleared);
            return;
        }

        if (!hasNextDirection || !snake.TryMove(board, NextDirection, out bool ateFood))
        {
            FinishGame(GameState.GameOver);
            return;
        }

        MoveCount++;

        if (ateFood)
        {
            board.RemoveFood();
            Score++;
        }

        if (board.IsFull(snake))
        {
            FinishGame(GameState.Cleared);
            return;
        }

        // 먹이가 없으면 이동 후 한 번만 생성 재시도, 같은 프레임 내 반복 방지
        if (!board.Food.HasValue) board.TrySpawnFood(snake);
        PrepareNextMove();
        RefreshUI();
    }

    private void PrepareNextMove()
    {
        hasNextDirection = ai.TryGetNextDirection(board.Size, snake.Body, board.Food, out Vector2Int direction);
        NextDirection = direction;
        Analysis = ai.Analyze(board.Size, snake.Body, board.Food);
    }

    private void FinishGame(GameState result)
    {
        State = result;
        if (ai != null) Analysis = ai.Analyze(board.Size, snake.Body, board.Food);
        StopMovement();
        RefreshUI();
    }

    private void StopMovement()
    {
        if (moveRoutine != null)
        {
            StopCoroutine(moveRoutine);
            moveRoutine = null;
        }
    }

    private void RefreshUI()
    {
        if (startButton != null)
            startButton.interactable = State != GameState.Running && State != GameState.Paused;
        if (scoreText != null) scoreText.text = $"점수: {Score}";
        if (gameOverText != null)
        {
            bool ended = State == GameState.GameOver || State == GameState.Cleared;
            gameOverText.gameObject.SetActive(ended);
            gameOverText.text = State == GameState.Cleared ? "게임 클리어!" : "게임 오버";
        }
        Changed?.Invoke();
    }
}
