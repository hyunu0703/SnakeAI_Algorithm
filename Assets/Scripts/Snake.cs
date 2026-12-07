using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// 뱀의 이동, 성장, 충돌 판정
///
/// 연관된 스크립트
/// GameController.cs -> 초기화와 이동 요청
/// Board.cs -> 맵 경계와 먹이 위치 제공
/// </summary>
public sealed class Snake : MonoBehaviour
{
    [SerializeField] private Tilemap snakeTilemap;
    [SerializeField] private TileBase headTile;
    [SerializeField] private TileBase bodyTile;

    private readonly Queue<Vector2Int> body = new Queue<Vector2Int>();
    private readonly HashSet<Vector2Int> occupiedCells = new HashSet<Vector2Int>();

    // 같은 어셈블리의 GameController를 통해 SnakeAI의 Queue 입력으로 전달
    internal Queue<Vector2Int> Body => body;
    public IEnumerable<Vector2Int> Positions => body;
    public Vector2Int Head { get; private set; }
    public int Length => body.Count;

    public bool Initialize(Board board, Vector2Int start)
    {
        if (board == null || !board.InBounds(start)) return false;

        body.Clear();
        occupiedCells.Clear();
        if (snakeTilemap != null) snakeTilemap.ClearAllTiles();

        Head = start;
        body.Enqueue(start);
        occupiedCells.Add(start);
        Render();
        return true;
    }

    public bool IsOccupied(Vector2Int cell)
    {
        return occupiedCells.Contains(cell);
    }

    // 이동 실패 시 원본 상태 유지, 먹이 제거 및 재생성은 GameController에서 처리
    public bool TryMove(Board board, Vector2Int direction, out bool ateFood)
    {
        ateFood = false;
        if (board == null || body.Count == 0 ||
            (direction != Vector2Int.up && direction != Vector2Int.down &&
             direction != Vector2Int.left && direction != Vector2Int.right))
            return false;

        Vector2Int next = Head + direction;
        bool grows = board.Food.HasValue && next == board.Food.Value;
        if (!board.InBounds(next) ||
            (occupiedCells.Contains(next) && (grows || next != body.Peek())))
            return false;

        if (!grows)
        {
            Vector2Int tail = body.Dequeue();
            occupiedCells.Remove(tail);
            if (snakeTilemap != null)
                snakeTilemap.SetTile(new Vector3Int(tail.x, tail.y, 0), null);
        }

        body.Enqueue(next);
        occupiedCells.Add(next);
        Head = next;
        ateFood = grows;
        Render();
        return true;
    }

    // 시간 복잡도: 표시 갱신 O(길이), 좌표 이동과 충돌 판정 평균 O(1)
    private void Render()
    {
        if (snakeTilemap == null) return;
        foreach (Vector2Int cell in body)
        {
            TileBase tile = cell == Head ? headTile : bodyTile;
            snakeTilemap.SetTile(new Vector3Int(cell.x, cell.y, 0), tile);
        }
    }
}
