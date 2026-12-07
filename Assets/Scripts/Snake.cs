using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>꼬리 → 머리 Queue와 점유 HashSet으로 실제 뱀 상태를 관리한다.</summary>
public sealed class Snake : MonoBehaviour
{
    [SerializeField] private Tilemap snakeTilemap;
    [SerializeField] private TileBase headTile;
    [SerializeField] private TileBase bodyTile;

    private readonly Queue<Vector2Int> body = new Queue<Vector2Int>();
    private readonly HashSet<Vector2Int> occupiedCells = new HashSet<Vector2Int>();

    // 같은 어셈블리의 GameController가 기존 SnakeAI의 Queue 입력에 전달한다.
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

    // 실패 시 원본 상태를 유지한다. 먹이 제거 및 재생성은 GameController가 담당한다.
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

    // 표시 갱신은 O(길이), 좌표 이동과 충돌 판정은 평균 O(1)이다.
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
