using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// [ 핵심 로직 ] 
/// BFS로 먹이 경로를 찾고 DFS로 생존 공간을 평가하여 다음 이동 방향을 결정한다
/// 후보별 가상 이동과 가중치 비교를 수행하며 실제 몸통은 변경하지 않음
///
/// 사용 알고리즘 및 구현 함수
/// BFS(너비 우선 탐색) -                 FindPath()
/// DFS(깊이 우선 탐색) -                 AnalyzeSpace()
/// A*(몸통 이동을 반영한 제한 탐색) -    TryPlanMovingFood()
/// 미래 탈출 경로 검사 -                 CanReachSafety()
/// 검증된 먹이 경로 유지 -               TryFollowFoodPlan()
/// 경로 역추적 -                         FindPath()
/// 맨해튼 거리(몸통 인접 검사) -         TryInitialize()
/// 휴리스틱 안전성 평가 -                EvaluateSafety()
/// 가상 이동 및 경로 시뮬레이션 -        TrySimulateMove(), SimulatePath()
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
    private const int MaxEscapeStates = 128;
    private const int MaxFoodSearchStates = 2048;

    private sealed class BodyComparer : IEqualityComparer<Vector2Int[]>
    {
        public static readonly BodyComparer Instance = new BodyComparer();

        public bool Equals(Vector2Int[] left, Vector2Int[] right)
        {
            if (ReferenceEquals(left, right)) return true;
            if (left == null || right == null || left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++)
                if (left[i] != right[i]) return false;
            return true;
        }

        public int GetHashCode(Vector2Int[] body)
        {
            unchecked
            {
                int hash = 17;
                foreach (Vector2Int cell in body)
                {
                    hash = hash * 31 + cell.x;
                    hash = hash * 31 + cell.y;
                }
                return hash;
            }
        }
    }

    private sealed class FoodSearchState : IComparable<FoodSearchState>
    {
        public Vector2Int[] Body;
        public FoodSearchState Parent;
        public int Depth;
        public int Distance;
        public int Order;

        public int CompareTo(FoodSearchState other)
        {
            int result = (Depth + Distance).CompareTo(other.Depth + other.Distance);
            if (result == 0) result = Distance.CompareTo(other.Distance);
            return result != 0 ? result : Order.CompareTo(other.Order);
        }
    }

    // 안전성을 확인한 먹이 경로를 매 이동마다 바꾸지 않고 끝까지 따른다
    private readonly Queue<Vector2Int> foodPlan = new Queue<Vector2Int>();
    private readonly Queue<Vector2Int> expectedBody = new Queue<Vector2Int>();
    private Vector2Int plannedSize;
    private Vector2Int? plannedFood;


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


    /// <summary>
    /// BFS 탐색 / DFS 탐색 / BFS 최단 경로
    /// 현재 점유 상태에서 탐색한 결과를 화면에 표시하기 위한 데이터
    /// </summary>
    public sealed class AnalysisSnapshot
    {
        public IReadOnlyList<Vector2Int> BfsVisited { get; internal set; }
        public IReadOnlyList<Vector2Int> DfsVisited { get; internal set; }
        public IReadOnlyList<Vector2Int> FoodPath { get; internal set; }
        public int FoodDistance { get; internal set; }
        public int ReachableSpace { get; internal set; }
        public bool TailReachable { get; internal set; }
    }


    /// <summary>
    /// 현재 보드의 먹이 경로와 이동 가능 공간을 분석한다
    /// </summary>
    /// <param name="boardSize" > 보드의 가로와 세로 칸 수 </param>
    /// <param name="body"      > 꼬리부터 머리까지 순서대로 담은 몸통 좌표 </param>
    /// <param name="food"      > 현재 먹이 좌표, 먹이가 없으면 null </param>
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


    /// <summary>
    /// 유효한 기존 계획을 따르거나, 현재 보드에서 다음 한 칸의 이동 방향을 선택한다
    /// </summary>
    /// <param name="boardSize">    보드의 가로와 세로 칸 수 </param>
    /// <param name="body">         꼬리부터 머리까지 순서대로 담은 몸통 좌표, 호출 중에는 변경하지 않는다 </param>
    /// <param name="food">         현재 먹이 좌표, 먹이가 없으면 null </param>
    /// <param name="direction">    선택한 상하좌우 방향, 실패하면 Vector2Int.zero </param>
    /// <returns> 이동을 골랐으면 true 반환 / 입력이 유효하지 않거나 이동할 수 없으면 false </returns>
    public bool TryGetNextDirection(Vector2Int boardSize, Queue<Vector2Int> body, Vector2Int? food, out Vector2Int direction)
    {
        direction = Vector2Int.zero;
        if (!TryInitialize(boardSize, body, food, out Vector2Int head) || body.Count == tileCount)
        {
            ClearFoodPlan();
            return false;
        }

        if (TryFollowFoodPlan(body, food, out direction)) return true;

        // 후보 열거 및 필터링: 상하좌우 4방향 중 충돌하지 않는 방향만 수집
        int count = 0;

        foreach (Vector2Int candidate in Directions)
        {
            Vector2Int next = head + candidate;
            if (CanMove(next))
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
            if (!TrySimulateMove(next, food.HasValue && next == food.Value)) continue;

            // 맵을 모두 채우는 이동은 추가 생존 평가 없이 즉시 선택
            if (simulatedBody.Count == tileCount)
            {
                direction = candidate;
                return true;
            }

            bool safeFood = EvaluateDirection(next, food, out float score, out int distance);

            // 안전한 먹이 경로끼리는 거리를 우선하여 생존 점수 때문에 먹이를 계속 미루지 않음
            if (!found || (safeFood && !bestSafeFood) ||
                (safeFood == bestSafeFood &&
                ((safeFood && distance < bestDistance) ||
                ((!safeFood || distance == bestDistance) && score > bestScore))))
            {
                bestScore = score;
                bestDistance = distance;
                bestSafeFood = safeFood;
                direction = candidate;
                found = true;
            }
        }

        // 고정된 몸통으로는 경로가 없거나 위험해 보여도, 꼬리가 이동하면 안전한 길이 열린다
        if (found && !bestSafeFood && food.HasValue && TryPlanMovingFood(body, food.Value, out Vector2Int plannedDirection))
        {
            direction = plannedDirection;
            return true;
        }

        if (found && bestSafeFood)
        {
            ResetSimulation(body);
            Vector2Int next = head + direction;
            if (TrySimulateMove(next, next == food.Value) &&
                (next == food.Value || FindPath(next, food.Value)))
            {
                foodPlan.Enqueue(next);
                if (next != food.Value)
                    foreach (Vector2Int cell in path) foodPlan.Enqueue(cell);
                PrepareFoodPlan(body, food.Value);
                if (TryFollowFoodPlan(body, food, out Vector2Int confirmedDirection))
                    direction = confirmedDirection;
            }
        }
        return found;
    }

    private void ClearFoodPlan()
    {
        foodPlan.Clear();
        expectedBody.Clear();
        plannedFood = null;
    }

    private static void CopyBody(IEnumerable<Vector2Int> source, Queue<Vector2Int> target)
    {
        target.Clear();
        foreach (Vector2Int cell in source) target.Enqueue(cell);
    }

    private void PrepareFoodPlan(Queue<Vector2Int> body, Vector2Int food)
    {
        plannedSize = size;
        plannedFood = food;
        CopyBody(body, expectedBody);
        ResetSimulation(body);
    }

    // 이동 후 몸통 전체를 탐색 상태에 포함하여 현재 몸통 칸도 실제로 비워진 뒤에만 통과
    private bool TryPlanMovingFood(Queue<Vector2Int> body, Vector2Int food, out Vector2Int direction)
    {
        direction = Vector2Int.zero;
        var pending = new SortedSet<FoodSearchState>();
        var bestDepth = new Dictionary<Vector2Int[], int>(BodyComparer.Instance);
        int order = 0;
        Vector2Int head = Vector2Int.zero;
        foreach (Vector2Int cell in body) head = cell;
        pending.Add(new FoodSearchState
        {
            Body = body.ToArray(),
            Distance = Math.Abs(head.x - food.x) + Math.Abs(head.y - food.y),
            Order = order++
        });
        int examined = 0;

        while (pending.Count > 0 && examined++ < MaxFoodSearchStates)
        {
            FoodSearchState state = pending.Min;
            pending.Remove(state);
            ResetSimulation(state.Body);
            head = state.Body[state.Body.Length - 1];
            if (head == food)
            {
                if (!EvaluateSafety(head, out _) && !CanReachSafety()) continue;
                var route = new Stack<Vector2Int>();
                for (FoodSearchState step = state; step.Parent != null; step = step.Parent)
                    route.Push(step.Body[step.Body.Length - 1]);
                foreach (Vector2Int cell in route) foodPlan.Enqueue(cell);
                PrepareFoodPlan(body, food);
                return TryFollowFoodPlan(body, food, out direction);
            }
            if (state.Depth >= tileCount) continue;

            foreach (Vector2Int dir in Directions)
            {
                Vector2Int next = head + dir;
                if (!CanMove(next)) continue;
                bool grows = next == food;
                var moved = new Vector2Int[state.Body.Length + (grows ? 1 : 0)];
                Array.Copy(state.Body, grows ? 0 : 1, moved, 0, moved.Length - 1);
                moved[moved.Length - 1] = next;
                int depth = state.Depth + 1;
                if (bestDepth.TryGetValue(moved, out int previousDepth) && previousDepth <= depth) continue;
                bestDepth[moved] = depth;
                pending.Add(new FoodSearchState
                {
                    Body = moved, Parent = state, Depth = depth,
                    Distance = Math.Abs(next.x - food.x) + Math.Abs(next.y - food.y),
                    Order = order++
                });
            }
        }
        return false;
    }

    private bool TryFollowFoodPlan(Queue<Vector2Int> body, Vector2Int? food, out Vector2Int direction)
    {
        direction = Vector2Int.zero;
        bool matches = food.HasValue && foodPlan.Count > 0 && plannedSize == size && plannedFood == food &&
            expectedBody.Count == body.Count;
        if (matches)
        {
            using (var expected = expectedBody.GetEnumerator())
            {
                foreach (Vector2Int cell in body)
                {
                    if (!expected.MoveNext() || expected.Current != cell)
                    {
                        matches = false;
                        break;
                    }
                }
            }
        }
        if (!matches)
        {
            ClearFoodPlan();
            return false;
        }

        Vector2Int next = foodPlan.Peek();
        Vector2Int head = Vector2Int.zero;
        foreach (Vector2Int cell in body) head = cell;
        Vector2Int candidate = next - head;
        if (Math.Abs(candidate.x) + Math.Abs(candidate.y) != 1 || !CanMove(next))
        {
            ClearFoodPlan();
            return false;
        }

        foodPlan.Dequeue();
        if (next != food.Value) expectedBody.Dequeue();
        expectedBody.Enqueue(next);
        direction = candidate;
        return true;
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

    private void ResetSimulation(IEnumerable<Vector2Int> body)
    {
        simulatedBody.Clear();
        simulatedCells.Clear();

        foreach (Vector2Int cell in body)
        {
            simulatedBody.Enqueue(cell);
            simulatedCells.Add(cell);
        }
    }

    // 꼬리가 비워지기 전에 충돌을 검사하여 현재 몸통의 모든 칸으로 진입을 차단
    private bool CanMove(Vector2Int next)
    {
        return InBounds(next) && !simulatedCells.Contains(next);
    }

    // 충돌 시 상태를 유지하고 실패를 반환한다. 유효한 이동만 몸통과 점유 상태에 반영
    private bool TrySimulateMove(Vector2Int next, bool grows)
    {
        if (!CanMove(next)) return false;

        if (!grows) simulatedCells.Remove(simulatedBody.Dequeue());
        simulatedBody.Enqueue(next);
        simulatedCells.Add(next);
        return true;
    }

    // BFS(너비 우선 탐색): 현재 점유 상태에서 최단 경로 탐색, 미래 몸통 이동은 고려하지 않음
    private bool FindPath(Vector2Int start, Vector2Int target)
    {
        frontier.Clear();
        visited.Clear();
        previous.Clear();
        path.Clear();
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

                // BFS도 이동 후보 검사와 동일하게 꼬리를 포함한 몸통 전체를 장애물로 취급
                if (!InBounds(next) || simulatedCells.Contains(next) || !visited.Add(next))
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

    // 먹이 도착 시의 고정된 몸통만으로 탈락시키지 않고, 실제로 몸통을 이동시켜
    // 기존 안전 조건을 만족하는 탈출 상태까지 도달할 수 있는지 제한된 수만큼 검사한다
    private bool CanReachSafety()
    {
        var pending = new Stack<(Vector2Int[] Body, int Depth)>();
        var seen = new HashSet<Vector2Int[]>(BodyComparer.Instance);
        int maxDepth = (int)Math.Min(tileCount, (long)simulatedBody.Count * 2);
        pending.Push((simulatedBody.ToArray(), 0));
        int examined = 0;
        while (pending.Count > 0 && examined++ < MaxEscapeStates)
        {
            var state = pending.Pop();
            ResetSimulation(state.Body);
            Vector2Int head = state.Body[state.Body.Length - 1];
            if (state.Depth > 0 && EvaluateSafety(head, out _)) return true;
            if (state.Depth >= maxDepth) continue;

            for (int i = Directions.Length - 1; i >= 0; i--)
            {
                Vector2Int next = head + Directions[i];
                if (!CanMove(next)) continue;
                var moved = new Vector2Int[state.Body.Length];
                Array.Copy(state.Body, 1, moved, 0, moved.Length - 1);
                moved[moved.Length - 1] = next;
                if (seen.Add(moved)) pending.Push((moved, state.Depth + 1));
            }
        }
        return false;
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
            if (!TrySimulateMove(next, grows)) return false;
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
            if (!safe && !CanReachSafety()) return false;
        }
        else if (!SimulatePath(head, food.Value, out foodDistance) ||
                 (!EvaluateSafety(food.Value, out foodSafetyScore) && !CanReachSafety()))
            return false;

        // 먹이 거리 점수: 이동 거리를 맵 크기로 정규화하고 FoodWeight를 곱해 안전성 점수에 합산
        distance = foodDistance;
        float foodScore = 1f - (distance - 1f) / tileCount;
        score = foodSafetyScore + FoodWeight * foodScore;

        return true;
    }
}
