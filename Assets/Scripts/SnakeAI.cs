using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// BFS, DFS와 가중치 점수를 이용해 생존에 유리한 다음 이동 방향을 결정
/// </summary>
public sealed class SnakeAI
{
    private static readonly Vector2Int[] Directions =
    {
        Vector2Int.up, 
        Vector2Int.down, 
        Vector2Int.left, 
        Vector2Int.right
    };

    private const float TailWeight = 0.5f;
    private const float SpaceWeight = 0.3f;
    private const float FoodWeight = 0.2f;

    private readonly Queue<Vector2Int> simulatedBody = new Queue<Vector2Int>();
    private readonly HashSet<Vector2Int> simulatedCells = new HashSet<Vector2Int>();
    private readonly HashSet<Vector2Int> visited = new HashSet<Vector2Int>();
    private readonly Queue<Vector2Int> frontier = new Queue<Vector2Int>();
    private readonly Stack<Vector2Int> dfs = new Stack<Vector2Int>();
    private readonly Dictionary<Vector2Int, Vector2Int> previous = new Dictionary<Vector2Int, Vector2Int>();
    private readonly Stack<Vector2Int> path = new Stack<Vector2Int>();
    private Vector2Int size;
    private int tileCount;

    public sealed class AnalysisSnapshot
    {
        public IReadOnlyList<Vector2Int> BfsVisited { get; internal set; }
        public IReadOnlyList<Vector2Int> DfsVisited { get; internal set; }
        public IReadOnlyList<Vector2Int> FoodPath { get; internal set; }
        public int FoodDistance { get; internal set; }
        public int ReachableSpace { get; internal set; }
        public bool TailReachable { get; internal set; }
    }

    // 현재 보드의 결과를 복사한다. 후보 방향의 가상 이동 데이터는 화면에 노출하지 않는다.
    public AnalysisSnapshot Analyze(Vector2Int boardSize, Queue<Vector2Int> body, Vector2Int? food)
    {
        long area = (long)boardSize.x * boardSize.y;
        if (boardSize.x <= 0 || boardSize.y <= 0 || area > int.MaxValue || body == null || body.Count == 0)
            return null;

        size = boardSize;
        tileCount = (int)area;
        ResetSimulation(body);
        if (simulatedCells.Count != body.Count) return null;
        Vector2Int head = Vector2Int.zero;
        foreach (Vector2Int cell in body)
        {
            if (!InBounds(cell)) return null;
            head = cell;
        }
        if (food.HasValue && (!InBounds(food.Value) || simulatedCells.Contains(food.Value))) return null;

        bool foundFood = food.HasValue && FindPath(head, food.Value, true);
        var bfsCells = food.HasValue ? new List<Vector2Int>(visited).ToArray() : Array.Empty<Vector2Int>();
        var foodPath = foundFood ? path.ToArray() : Array.Empty<Vector2Int>();
        int reachable = CountReachableTiles(head);
        var dfsCells = new List<Vector2Int>(visited).ToArray();
        bool reachesTail = FindPath(head, simulatedBody.Peek(), false);
        return new AnalysisSnapshot
        {
            BfsVisited = Array.AsReadOnly(bfsCells),
            DfsVisited = Array.AsReadOnly(dfsCells),
            FoodPath = Array.AsReadOnly(foodPath),
            FoodDistance = foundFood ? foodPath.Length : -1,
            ReachableSpace = reachable,
            TailReachable = reachesTail
        };
    }


    // 꼬리부터 머리 순서로 저장된 몸통을 읽고 다음 이동 방향을 반환
    public bool TryGetNextDirection(Vector2Int boardSize, Queue<Vector2Int> body, Vector2Int? food, out Vector2Int direction)
    {
        direction = Vector2Int.zero;
        long area = (long)boardSize.x * boardSize.y;

        if (boardSize.x <= 0 || boardSize.y <= 0 || area > int.MaxValue ||
            body == null || body.Count == 0 || body.Count >= area)
            return false;

        size = boardSize;
        tileCount = (int)area;
        simulatedCells.Clear();
        Vector2Int head = Vector2Int.zero;

        foreach (Vector2Int cell in body)
        {
            if (!InBounds(cell) || !simulatedCells.Add(cell)) return false;

            if (simulatedCells.Count > 1 &&
                Math.Abs(cell.x - head.x) + Math.Abs(cell.y - head.y) != 1)
                return false;

            head = cell;
        }

        if (food.HasValue && (!InBounds(food.Value) || simulatedCells.Contains(food.Value)))
            return false;

        float bestScore = float.NegativeInfinity;
        int bestDistance = int.MaxValue;
        bool bestSafeFood = false;
        bool found = false;

        foreach (Vector2Int candidate in Directions)
        {
            ResetSimulation(body);
            Vector2Int next = head + candidate;
            bool grows = food.HasValue && next == food.Value;

            if (!CanMove(next, grows)) continue;

            SimulateMove(next, grows);

            if (simulatedBody.Count == tileCount)
            {
                direction = candidate;
                return true;
            }

            bool safeFood = EvaluateDirection(next, food, out float score, out int distance);

            // 안전한 먹이 경로를 우선하고, 같은 그룹에서는 점수를 비교
            if (!found || (safeFood && !bestSafeFood) ||
                (safeFood == bestSafeFood && (score > bestScore ||
                (score == bestScore && distance < bestDistance))))
            {
                bestScore = score;
                bestDistance = distance;
                bestSafeFood = safeFood;
                direction = candidate;
                found = true;
            }
        }
        return found;
    }


    // 맵 내부 좌표인지 확인
    private bool InBounds(Vector2Int cell)
    {
        return cell.x >= 0 && cell.y >= 0 && cell.x < size.x && cell.y < size.y;
    }


    // 실제 몸통을 변경하지 않고 가상 이동 데이터를 복사
    private void ResetSimulation(Queue<Vector2Int> body)
    {
        simulatedBody.Clear();
        simulatedCells.Clear();
        foreach (Vector2Int cell in body)
        {
            simulatedBody.Enqueue(cell);
            simulatedCells.Add(cell);
        }
    }


    // 일반 이동에서 사라질 꼬리 칸은 진입을 허용
    private bool CanMove(Vector2Int next, bool grows)
    {
        return InBounds(next) && (!simulatedCells.Contains(next) ||
            (!grows && next == simulatedBody.Peek()));
    }


    // 일반 이동은 꼬리를 제거하고, 성장 시에는 기존 꼬리를 유지
    private void SimulateMove(Vector2Int next, bool grows)
    {
        if (!grows) simulatedCells.Remove(simulatedBody.Dequeue());
        simulatedBody.Enqueue(next);
        simulatedCells.Add(next);
    }


    // BFS로 최단 경로를 찾고, 필요할 때만 이동 경로를 복원
    private bool FindPath(Vector2Int start, Vector2Int target, bool buildPath)
    {
        frontier.Clear();
        visited.Clear();

        if (buildPath)
        {
            previous.Clear();
            path.Clear();
        }

        Vector2Int tail = simulatedBody.Peek();
        frontier.Enqueue(start);
        visited.Add(start);

        while (frontier.Count > 0)
        {
            Vector2Int current = frontier.Dequeue();

            if (current == target)
            {
                if (buildPath)
                {
                    // Stack을 이용해 시작점부터 이동하는 순서로 경로를 복원
                    while (current != start)
                    {
                        path.Push(current);
                        current = previous[current];
                    }
                }
                return true;
            }

            foreach (Vector2Int dir in Directions)
            {
                Vector2Int next = current + dir;

                if (!InBounds(next) || (simulatedCells.Contains(next) && next != tail) || !visited.Add(next))
                {
                    continue;
                }

                if (buildPath) previous.Add(next, current);

                frontier.Enqueue(next);
            }
        }
        return false;
    }


    // DFS로 현재 머리에서 접근 가능한 빈 타일 수를 계산
    private int CountReachableTiles(Vector2Int head)
    {
        dfs.Clear();
        visited.Clear();
        dfs.Push(head);
        visited.Add(head);

        while (dfs.Count > 0)
        {
            Vector2Int current = dfs.Pop();

            foreach (Vector2Int dir in Directions)
            {
                Vector2Int next = current + dir;
                if (!InBounds(next) || simulatedCells.Contains(next) || !visited.Add(next))
                    continue;
                dfs.Push(next);
            }
        }
        return visited.Count - 1;
    }


    // 꼬리 접근 가능 여부와 빈 공간 비율로 현재 상태의 안전성을 평가
    private bool EvaluateSafety(Vector2Int head, out float score)
    {
        int freeTiles = tileCount - simulatedBody.Count;

        if (freeTiles == 0)
        {
            score = TailWeight + SpaceWeight;
            return true;
        }

        bool reachesTail = FindPath(head, simulatedBody.Peek(), false);
        int reachable = CountReachableTiles(head);
        score = (reachesTail ? TailWeight : 0f) + SpaceWeight * reachable / freeTiles;

        // 남은 공간이 적을 때는 전체 빈 타일 수를 기준으로 제한한다.
        int requiredSpace = Math.Min(simulatedBody.Count, freeTiles);

        return reachesTail && reachable >= requiredSpace;
    }


    // 먹이까지 가상으로 이동하며 매 이동의 충돌과 성장 여부를 확인
    private bool SimulatePath(Vector2Int head, Vector2Int food, out int distance)
    {
        distance = 1;
        if (head == food) return true;
        if (!FindPath(head, food, true)) return false;
        distance += path.Count;

        while (path.Count > 0)
        {
            Vector2Int next = path.Pop();
            bool grows = next == food;
            if (!CanMove(next, grows)) return false;
            SimulateMove(next, grows);
        }
        return true;
    }


    // 먹이 획득 이후가 안전하면 미래 상태 점수를, 아니면 현재 생존 점수를 사용
    private bool EvaluateDirection(Vector2Int head, Vector2Int? food, out float score, out int distance)
    {
        EvaluateSafety(head, out score);
        distance = int.MaxValue;

        if (!food.HasValue || !SimulatePath(head, food.Value, out int foodDistance) ||
            !EvaluateSafety(food.Value, out float foodSafetyScore))
            return false;

        distance = foodDistance;
        float foodScore = 1f - (distance - 1f) / tileCount;
        score = foodSafetyScore + FoodWeight * foodScore;

        return true;
    }

}
