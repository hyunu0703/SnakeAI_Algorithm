using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>시작·재시작, 단일 Coroutine 이동 주기와 각 시스템의 실행 순서를 관리한다.</summary>
public sealed class GameController : MonoBehaviour
{
    public enum GameState { Idle, Running, GameOver, Cleared }

    [SerializeField] private Board board;
    [SerializeField] private Snake snake;
    [SerializeField, Min(0.01f)] private float moveInterval = 0.2f;
    [SerializeField] private Button startButton;
    [SerializeField] private TMP_Text scoreText;
    [SerializeField] private TMP_Text gameOverText;

    private SnakeAI ai;
    private Coroutine moveRoutine;

    public GameState State { get; private set; } = GameState.Idle;
    public int Score { get; private set; }

    private void OnEnable()
    {
        if (startButton != null) startButton.onClick.AddListener(StartGame);
        RefreshUI();
    }

    private void OnDisable()
    {
        if (startButton != null) startButton.onClick.RemoveListener(StartGame);
        if (State == GameState.Running) FinishGame(GameState.GameOver);
    }

    // Button OnClick에서도 호출할 수 있다. 실행 중 중복 입력은 무시한다.
    public void StartGame()
    {
        if (!isActiveAndEnabled || State == GameState.Running) return;
        if (board == null || snake == null)
        {
            Debug.LogError("GameController에 Board와 Snake를 연결해야 합니다.", this);
            return;
        }
        if (!board.Initialize() ||
            !snake.Initialize(board, new Vector2Int(board.Size.x / 2, board.Size.y / 2)))
        {
            Debug.LogError("맵 크기 또는 뱀 시작 좌표가 올바르지 않습니다.", this);
            return;
        }

        // AI의 이전 탐색 상태도 함께 초기화한다.
        ai = new SnakeAI();
        Score = 0;
        State = GameState.Running;
        if (board.IsFull(snake))
        {
            FinishGame(GameState.Cleared);
            return;
        }

        board.TrySpawnFood(snake);
        RefreshUI();
        moveRoutine = StartCoroutine(MoveLoop());
    }

    private IEnumerator MoveLoop()
    {
        while (State == GameState.Running)
        {
            yield return new WaitForSeconds(Mathf.Max(0.01f, moveInterval));
            if (State != GameState.Running) yield break;
            MoveOnce();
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

        if (!ai.TryGetNextDirection(board.Size, snake.Body, board.Food, out Vector2Int direction) ||
            !snake.TryMove(board, direction, out bool ateFood))
        {
            FinishGame(GameState.GameOver);
            return;
        }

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

        // 먹이가 없으면 이동 후 한 번만 재시도한다. 같은 프레임에서 반복하지 않는다.
        if (!board.Food.HasValue) board.TrySpawnFood(snake);
        RefreshUI();
    }

    private void FinishGame(GameState result)
    {
        State = result;
        if (moveRoutine != null)
        {
            StopCoroutine(moveRoutine);
            moveRoutine = null;
        }
        RefreshUI();
    }

    private void RefreshUI()
    {
        if (startButton != null) startButton.interactable = State != GameState.Running;
        if (scoreText != null) scoreText.text = $"점수: {Score}";
        if (gameOverText != null)
        {
            bool ended = State == GameState.GameOver || State == GameState.Cleared;
            gameOverText.gameObject.SetActive(ended);
            gameOverText.text = State == GameState.Cleared ? "게임 클리어!" : "게임 오버";
        }
    }
}
