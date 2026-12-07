using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// 맵 크기와 먹이 위치 관리
///
/// 연관된 스크립트
/// GameController.cs -> 초기화와 먹이 생성 요청
/// Snake.cs -> 먹이 생성에 필요한 위치와 점유 정보 제공
/// </summary>
public sealed class Board : MonoBehaviour
{
    [SerializeField, Min(1)] private int sideLength = 10;
    [SerializeField] private Tilemap groundTilemap;
    [SerializeField] private TileBase groundTile;
    [SerializeField] private Tilemap foodTilemap;
    [SerializeField] private TileBase foodTile;

    private static readonly Vector2Int[] Directions =
    {
        Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right
    };

    private readonly Queue<Vector2Int> frontier = new Queue<Vector2Int>();
    private readonly HashSet<Vector2Int> visited = new HashSet<Vector2Int>();
    private readonly List<Vector2Int> foodCandidates = new List<Vector2Int>();

    public Vector2Int Size { get; private set; }
    public int TileCount { get; private set; }
    public Vector2Int? Food { get; private set; }

    public bool Initialize()
    {
        long area = (long)sideLength * sideLength;
        if (sideLength <= 0 || area > int.MaxValue)
            return false;

        Size = new Vector2Int(sideLength, sideLength);
        TileCount = (int)area;
        RemoveFood();
        frontier.Clear();
        visited.Clear();
        foodCandidates.Clear();

        if (groundTilemap != null && groundTile != null)
        {
            groundTilemap.ClearAllTiles();
            for (int y = 0; y < Size.y; y++)
                for (int x = 0; x < Size.x; x++)
                    groundTilemap.SetTile(new Vector3Int(x, y, 0), groundTile);
        }
        return true;
    }

    public bool InBounds(Vector2Int cell)
    {
        return cell.x >= 0 && cell.y >= 0 && cell.x < Size.x && cell.y < Size.y;
    }

    public bool IsFull(Snake snake)
    {
        return TileCount > 0 && snake != null && snake.Length == TileCount;
    }

    // 현재 몸통을 장애물로 취급, 먹이 생성 후보가 없으면 다음 이동 후 재시도
    public bool TrySpawnFood(Snake snake)
    {
        if (Food.HasValue) return true;
        if (snake == null || snake.Length == 0 || IsFull(snake) || !InBounds(snake.Head))
            return false;

        frontier.Clear();
        visited.Clear();
        foodCandidates.Clear();
        frontier.Enqueue(snake.Head);
        visited.Add(snake.Head);

        while (frontier.Count > 0)
        {
            Vector2Int current = frontier.Dequeue();
            foreach (Vector2Int direction in Directions)
            {
                Vector2Int next = current + direction;
                if (!InBounds(next) || snake.IsOccupied(next) || !visited.Add(next))
                    continue;

                frontier.Enqueue(next);
                foodCandidates.Add(next);
            }
        }

        if (foodCandidates.Count == 0) return false;

        Food = foodCandidates[Random.Range(0, foodCandidates.Count)];
        if (foodTilemap != null && foodTile != null)
            foodTilemap.SetTile(ToTileCell(Food.Value), foodTile);
        return true;
    }

    public void RemoveFood()
    {
        if (Food.HasValue && foodTilemap != null)
            foodTilemap.SetTile(ToTileCell(Food.Value), null);
        Food = null;
    }

    private static Vector3Int ToTileCell(Vector2Int cell)
    {
        return new Vector3Int(cell.x, cell.y, 0);
    }
}
