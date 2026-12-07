using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 뱀과 먹이, AI 탐색 결과를 격자에 표시
///
/// 연관된 스크립트
/// GameController.cs -> 맵, 뱀, 탐색 정보 제공
/// 토글 -> 탐색 결과와 경로 표시 전환
/// </summary>
public sealed class SnakeBoardView : MonoBehaviour
{
    [SerializeField] private GameController controller;
    [SerializeField] private Toggle bfsToggle;
    [SerializeField] private Toggle dfsToggle;
    [SerializeField] private Toggle pathToggle;
    [SerializeField] private RectTransform[] cells; // x + y * width, 아래쪽이 y=0
    [SerializeField] private RectTransform bfsLayer;
    [SerializeField] private RectTransform dfsLayer;
    [SerializeField] private RectTransform pathLayer;
    [SerializeField] private RectTransform gameplayLayer;
    [SerializeField] private Sprite headSprite;
    [SerializeField] private Sprite bodySprite;
    [SerializeField] private Sprite foodSprite;
    [SerializeField] private Sprite overlaySprite;
    [SerializeField] private Sprite pathSprite;

    private Image[] pieces;
    private Image[] bfs;
    private Image[] dfs;
    private Image[] path;
    private readonly Vector3[] corners = new Vector3[4];

    private void OnEnable()
    {
        if (controller != null) controller.Changed += Refresh;
        if (bfsToggle != null) bfsToggle.onValueChanged.AddListener(SetBfsVisible);
        if (dfsToggle != null) dfsToggle.onValueChanged.AddListener(SetDfsVisible);
        if (pathToggle != null) pathToggle.onValueChanged.AddListener(SetPathVisible);
        Canvas.willRenderCanvases += RefreshLayout;
        SyncVisibility();
    }

    private void Start() { Refresh(); }

    private void OnDisable()
    {
        if (controller != null) controller.Changed -= Refresh;
        if (bfsToggle != null) bfsToggle.onValueChanged.RemoveListener(SetBfsVisible);
        if (dfsToggle != null) dfsToggle.onValueChanged.RemoveListener(SetDfsVisible);
        if (pathToggle != null) pathToggle.onValueChanged.RemoveListener(SetPathVisible);
        Canvas.willRenderCanvases -= RefreshLayout;
    }

    private void Refresh()
    {
        if (controller != null) Render(controller);
    }

    private void SetBfsVisible(bool visible) { if (bfsLayer != null) bfsLayer.gameObject.SetActive(visible); }
    private void SetDfsVisible(bool visible) { if (dfsLayer != null) dfsLayer.gameObject.SetActive(visible); }
    private void SetPathVisible(bool visible) { if (pathLayer != null) pathLayer.gameObject.SetActive(visible); }

    private void SyncVisibility()
    {
        if (bfsToggle != null) SetBfsVisible(bfsToggle.isOn);
        if (dfsToggle != null) SetDfsVisible(dfsToggle.isOn);
        if (pathToggle != null) SetPathVisible(pathToggle.isOn);
    }

    private void EnsureImages()
    {
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)cells[0].parent);
        // 복구 전 스크립트를 사용한 씬에 남아 있는 실제 레이어 재연결
        if (bfsLayer == null) bfsLayer = transform.Find("BFS_Overlay") as RectTransform;
        if (dfsLayer == null) dfsLayer = transform.Find("DFS_Overlay") as RectTransform;
        if (pathLayer == null) pathLayer = transform.Find("Path_Overlay") as RectTransform;
        if (pieces == null) pieces = CreatePool(gameplayLayer, "Piece", null, Color.white);
        if (bfs == null) bfs = CreatePool(bfsLayer, "BFS", overlaySprite, new Color(.16f, .55f, 1, .55f));
        if (dfs == null) dfs = CreatePool(dfsLayer, "DFS", overlaySprite, new Color(.65f, .2f, 1, .8f));
        if (path == null) path = CreatePool(pathLayer, "Path", pathSprite,
            pathSprite != null ? Color.white : new Color(1, .87f, .2f));
        SyncVisibility();
    }

    private Image[] CreatePool(RectTransform parent, string prefix, Sprite sprite, Color color)
    {
        var pool = new Image[cells.Length];
        for (int i = 0; i < pool.Length; i++)
        {
            var go = new GameObject(prefix + "_" + i, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            image.enabled = false;
            pool[i] = image;
        }
        return pool;
    }

    public void Render(GameController game)
    {
        EnsureImages();
        Hide(pieces);
        Hide(bfs);
        Hide(dfs);
        Hide(path);
        if (game.Snake.Length == 0) return;

        int width = game.Board.Size.x;
        if (game.Board.TileCount != cells.Length)
        {
            Debug.LogError("Canvas 격자와 Board 크기가 일치하지 않습니다", this);
            return;
        }
        RefreshLayout();
        foreach (Vector2Int cell in game.Snake.Positions)
        {
            var image = pieces[cell.x + cell.y * width];
            image.sprite = cell == game.Snake.Head ? headSprite : bodySprite;
            image.enabled = true;
        }
        if (game.Board.Food.HasValue)
        {
            Vector2Int food = game.Board.Food.Value;
            var image = pieces[food.x + food.y * width];
            image.sprite = foodSprite;
            image.enabled = true;
        }
        var analysis = game.Analysis;
        if (analysis == null) return;
        Mark(analysis.BfsVisited, bfs, game);
        Mark(analysis.DfsVisited, dfs, game);
        for (int i = 0; i < analysis.FoodPath.Count && i < path.Length; i++)
        {
            Vector2Int next = analysis.FoodPath[i];
            int index = next.x + next.y * width;
            path[index].enabled = true;
        }
    }

    private void Mark(IEnumerable<Vector2Int> positions, Image[] pool, GameController game)
    {
        foreach (Vector2Int cell in positions)
        {
            if (game.Snake.IsOccupied(cell) || game.Board.Food == cell) continue;
            int index = cell.x + cell.y * game.Board.Size.x;
            var image = pool[index];
            image.enabled = true;
        }
    }

    // 레이아웃 완료 후 셀 기준 배치 및 서로 다른 부모의 좌표계 변환
    private void RefreshLayout()
    {
        if (pieces == null || bfs == null || dfs == null || path == null) return;
        for (int i = 0; i < cells.Length; i++)
        {
            AlignToCell(pieces[i], cells[i], 1f);
            AlignToCell(bfs[i], cells[i], 1f);
            AlignToCell(dfs[i], cells[i], .12f, true);
            AlignToCell(path[i], cells[i], .85f);
        }
    }

    private void AlignToCell(Image image, RectTransform cell, float scale, bool bottomLeft = false)
    {
        cell.GetWorldCorners(corners);
        var parent = (RectTransform)image.transform.parent;
        Vector3 min = parent.InverseTransformPoint(corners[0]);
        Vector3 max = parent.InverseTransformPoint(corners[2]);
        var rect = image.rectTransform;
        rect.pivot = new Vector2(.5f, .5f);
        rect.sizeDelta = new Vector2(max.x - min.x, max.y - min.y) * scale;
        // DFS 크기는 셀의 12%, 왼쪽과 아래 여백은 각각 6%로 유지
        rect.localPosition = bottomLeft
            ? min + new Vector3(rect.sizeDelta.x * .5f + (max.x - min.x) * .06f,
                rect.sizeDelta.y * .5f + (max.y - min.y) * .06f, 0)
            : (min + max) * .5f;
    }

    private static void Hide(Image[] images)
    {
        foreach (var image in images) image.enabled = false;
    }
}
