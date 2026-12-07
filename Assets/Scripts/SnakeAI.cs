using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// BFS로 먹이 경로를 찾고 DFS로 생존 공간을 평가하여 다음 이동 방향을 결정
/// 후보별 가상 이동과 가중치 비교를 수행하며 실제 몸통은 변경하지 않음
///
/// 사용 알고리즘 및 구현 함수
/// BFS(너비 우선 탐색) -                 FindPath()
/// DFS(깊이 우선 탐색) -                 AnalyzeSpace()
/// 경로 역추적 -                         FindPath()
/// 맨해튼 거리(몸통 인접 검사) -         TryInitialize()
/// 휴리스틱 안전성 평가 -                EvaluateSafety()
/// 가상 이동 및 경로 시뮬레이션 -        SimulateMove(), SimulatePath()
/// 가중치 점수 계산 -                    EvaluateSafety(), EvaluateDirection()
/// 후보 점수 비교 및 최적 방향 선택 -    TryGetNextDirection()
/// </summary>

public sealed class SnakeAI
{
    // 후보 점수와 거리까지 같으면 배열에 먼저 정의된 방향을 우선
    private static readonly Vector2Int[] Directions =
    {
        Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right
    };

    private const float TailWeight = 0.5f;
    private const float SpaceWeight = 0.3f;
    private const float FoodWeight = 0.2f;

    // 후보 이동에 따른 몸통 변화와 충돌 여부를 확인하는 자료구조
    private readonly Queue<Vector2Int> simulatedBody = new Queue<Vector2Int>();             // 가상 이동 시뮬레이션 - 꼬리부터 머리까지 몸통 좌표를 선입선출로 관리
    private readonly HashSet<Vector2Int> simulatedCells = new HashSet<Vector2Int>();        // 충돌 검사 - 몸통의 좌표 조회

    // 먹이 경로 탐색, 생존 공간 분석, 이동 방향 비교에 사용하는 자료구조
    private readonly HashSet<Vector2Int> visited = new HashSet<Vector2Int>();               // BFS, DFS - 방문한 좌표를 기록하여 중복 탐색 방지
    private readonly Queue<Vector2Int> frontier = new Queue<Vector2Int>();                  // BFS - 선입선출 방식으로 시작점에서 가까운 좌표부터 탐색
    private readonly Stack<Vector2Int> dfs = new Stack<Vector2Int>();                       // DFS - 후입선출 방식으로 연결된 생존 공간 탐색
    private readonly Dictionary<Vector2Int, Vector2Int> previous = new Dictionary<Vector2Int, Vector2Int>();    // BFS 경로 역추적 - 방문 좌표의 이전 좌표를 기록
    private readonly Stack<Vector2Int> path = new Stack<Vector2Int>();                      // 경로 복원 - 역추적한 경로를 실제 이동 순서로 변환
    private readonly Vector2Int[] candidates = new Vector2Int[Directions.Length];           // 가중치 점수 비교 - 충돌 없이 이동 가능한 후보 방향 저장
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

    public AnalysisSnapshot Analyze(Vector2Int boardSize, Queue<Vector2Int> body, Vector2Int? food)
    {
        if (!TryInitialize(boardSize, body, food, out Vector2Int head)) return null;

        bool foundFood = food.HasValue && FindPath(head, food.Value);
        var bfsCells = food.HasValue ? CopyVisited() : Array.Empty<Vector2Int>();
        var foodPath = foundFood ? path.ToArray() : Array.Empty<Vector2Int>();
        int reachable = AnalyzeSpace(head, out bool reachesTail);

        return new AnalysisSnapshot
        {
            BfsVisited = Array.AsReadOnly(bfsCells),
            DfsVisited = Array.AsReadOnly(CopyVisited()),
            FoodPath = Array.AsReadOnly(foodPath),
            FoodDistance = foundFood ? foodPath.Length : -1,
            ReachableSpace = reachable,
            TailReachable = reachesTail
        };
    }

    public bool TryGetNextDirection(Vector2Int boardSize, Queue<Vector2Int> body, Vector2Int? food, out Vector2Int direction)
    {
        direction = Vector2Int.zero;
        if (!TryInitialize(boardSize, body, food, out Vector2Int head) || body.Count == tileCount)
            return false;

        // 후보 열거 및 필터링: 상하좌우 4방향 중 충돌하지 않는 방향만 수집
        int count = 0;

        foreach (Vector2Int candidate in Directions)
        {
            Vector2Int next = head + candidate;
            if (CanMove(next, food.HasValue && next == food.Value))
                candidates[count++] = candidate;
        }

        float bestScore = float.NegativeInfinity;
        int bestDistance = int.MaxValue;
        bool bestSafeFood = false;
        bool found = false;

        for (int i = 0; i < count; i++)
        {
            // 가상 이동 시뮬레이션: 각 후보를 동일한 원본 몸통 상태에서 독립적으로 평가
            if (i > 0) ResetSimulation(body);
            Vector2Int candidate = candidates[i];
            Vector2Int next = head + candidate;
            SimulateMove(next, food.HasValue && next == food.Value);

            // 맵을 모두 채우는 이동은 추가 생존 평가 없이 즉시 선택
            if (simulatedBody.Count == tileCount)
            {
                direction = candidate;
                return true;
            }

            bool safeFood = EvaluateDirection(next, food, out float score, out int distance);

            // 가중치 점수 비교: 안전한 먹이 경로 여부, 점수, 짧은 거리 순으로 최적 후보 선택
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

    private bool TryInitialize(Vector2Int boardSize, Queue<Vector2Int> body, Vector2Int? food, out Vector2Int head)
    {
        head = Vector2Int.zero;
        long area = (long)boardSize.x * boardSize.y;

        if (boardSize.x <= 0 || boardSize.y <= 0 || area > int.MaxValue ||
            body == null || body.Count == 0 || body.Count > area)
            return false;

        size = boardSize;
        tileCount = (int)area;
        simulatedBody.Clear();
        simulatedCells.Clear();

        foreach (Vector2Int cell in body)
        {
            if (!InBounds(cell) || !simulatedCells.Add(cell)) return false;

            // 맨해튼 거리: 연속된 몸통 좌표의 거리 합이 1인지 검사
            if (simulatedBody.Count > 0 && Math.Abs(cell.x - head.x) + Math.Abs(cell.y - head.y) != 1)
                return false;

            simulatedBody.Enqueue(cell);
            head = cell;
        }
        return !food.HasValue || (InBounds(food.Value) && !simulatedCells.Contains(food.Value));
    }

    private bool InBounds(Vector2Int cell)
    {
        return cell.x >= 0 && cell.y >= 0 && cell.x < size.x && cell.y < size.y;
    }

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

    // 벽과 몸통 충돌을 검사하되 일반 이동에서 비워질 꼬리 칸은 허용
    private bool CanMove(Vector2Int next, bool grows)
    {
        return InBounds(next) && (!simulatedCells.Contains(next) ||
            (!grows && next == simulatedBody.Peek()));
    }

    // 일반 이동은 꼬리를 제거하고 성장 시에는 유지하며 순서와 점유 상태를 동기화
    private void SimulateMove(Vector2Int next, bool grows)
    {
        if (!grows) simulatedCells.Remove(simulatedBody.Dequeue());
        simulatedBody.Enqueue(next);
        simulatedCells.Add(next);
    }

    // BFS(너비 우선 탐색): 현재 점유 상태에서 최단 경로 탐색, 미래 몸통 이동은 고려하지 않음
    private bool FindPath(Vector2Int start, Vector2Int target)
    {
        frontier.Clear();
        visited.Clear();
        previous.Clear();
        path.Clear();
        Vector2Int tail = simulatedBody.Peek();
        frontier.Enqueue(start);
        visited.Add(start);

        // BFS: Queue의 FIFO 순서로 시작점에서 가까운 칸부터 탐색
        while (frontier.Count > 0)
        {
            Vector2Int current = frontier.Dequeue();

            if (current == target)
            {
                // 경로 역추적: Dictionary의 이전 좌표를 따라가며 Stack에 이동 경로를 역순으로 저장
                while (current != start)
                {
                    path.Push(current);
                    current = previous[current];
                }
                return true;
            }

            foreach (Vector2Int dir in Directions)
            {
                Vector2Int next = current + dir;

                // BFS 방문 처리: 꼬리는 통과 가능하다고 가정하고 HashSet으로 중복 방문 차단
                if (!InBounds(next) || (simulatedCells.Contains(next) && next != tail) || !visited.Add(next))
                    continue;

                previous.Add(next, current);
                frontier.Enqueue(next);
            }
        }
        return false;
    }

    // DFS(깊이 우선 탐색): 한 번의 탐색으로 빈 공간 개수와 꼬리 접근 여부 확인
    private int AnalyzeSpace(Vector2Int head, out bool reachesTail)
    {
        dfs.Clear();
        visited.Clear();
        Vector2Int tail = simulatedBody.Peek();
        reachesTail = head == tail;
        dfs.Push(head);
        visited.Add(head);

        // 반복형 DFS: Stack의 LIFO 순서로 탐색하며 재귀 호출 없이 연결된 빈 공간 방문
        while (dfs.Count > 0)
        {
            Vector2Int current = dfs.Pop();

            foreach (Vector2Int dir in Directions)
            {
                Vector2Int next = current + dir;
                if (!InBounds(next)) continue;

                // 꼬리는 접근 여부만 기록하고 통과하거나 빈 공간으로 집계하지 않음
                if (next == tail) reachesTail = true;
                if (simulatedCells.Contains(next) || !visited.Add(next)) continue;
                dfs.Push(next);
            }
        }
        // 방문 집합에 포함된 시작점인 머리를 제외
        return visited.Count - 1;
    }

    private Vector2Int[] CopyVisited()
    {
        var cells = new Vector2Int[visited.Count];
        visited.CopyTo(cells);
        return cells;
    }

    // 휴리스틱 안전성 평가: 꼬리 접근 여부와 빈 공간 비율로 생존 가능성을 추정
    private bool EvaluateSafety(Vector2Int head, out float score)
    {
        int freeTiles = tileCount - simulatedBody.Count;
        if (freeTiles == 0)
        {
            score = TailWeight + SpaceWeight;
            return true;
        }
        int reachable = AnalyzeSpace(head, out bool reachesTail);

        // 가중치 점수 계산: 꼬리 접근은 0 또는 TailWeight, 빈 공간은 접근 가능한 비율만큼 SpaceWeight 반영
        score = (reachesTail ? TailWeight : 0f) + SpaceWeight * reachable / freeTiles;

        // 몸통 길이만큼의 공간을 요구하되 남은 빈 칸 수를 상한으로 제한
        return reachesTail && reachable >= Math.Min(simulatedBody.Count, freeTiles);
    }

    // 경로 시뮬레이션: BFS로 구한 경로를 순서대로 실행하며 충돌과 먹이 획득을 검증
    private bool SimulatePath(Vector2Int head, Vector2Int food, out int distance)
    {
        // 후보의 첫 이동은 이미 반영되었으므로 거리 계산에 포함
        distance = 1;

        if (!FindPath(head, food)) return false;
        distance += path.Count;

        // 이동할 때마다 바뀌는 점유 상태를 기준으로 충돌 검사
        while (path.Count > 0)
        {
            Vector2Int next = path.Pop();
            bool grows = next == food;
            if (!CanMove(next, grows)) return false;
            SimulateMove(next, grows);
        }
        return true;
    }

    // 먹이 획득 후 안전하다고 평가되면 미래 점수로 교체하고 실패 시 첫 이동 직후 점수를 유지
    // 반환값은 안전한 먹이 경로의 존재 여부이며 가상 몸통은 호출자가 다음 후보에서 복원
    private bool EvaluateDirection(Vector2Int head, Vector2Int? food, out float score, out int distance)
    {
        bool safe = EvaluateSafety(head, out score);

        // 안전한 먹이 경로가 없으면 거리 비교에서 우선하지 않도록 초기화
        distance = int.MaxValue;
        if (!food.HasValue) return false;

        int foodDistance = 1;
        float foodSafetyScore = score;

        // 첫 이동으로 먹이를 획득했다면 동일한 상태의 DFS 결과를 재사용
        if (head == food.Value)
        {
            if (!safe) return false;
        }
        else if (!SimulatePath(head, food.Value, out foodDistance) ||
                 !EvaluateSafety(food.Value, out foodSafetyScore))
            return false;

        // 먹이 거리 점수: 이동 거리를 맵 크기로 정규화하고 FoodWeight를 곱해 안전성 점수에 합산
        distance = foodDistance;
        float foodScore = 1f - (distance - 1f) / tileCount;
        score = foodSafetyScore + FoodWeight * foodScore;

        return true;
    }
}
