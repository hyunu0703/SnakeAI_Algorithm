using UnityEngine;
using UnityEngine.UI;

/// <summary>실제 Board/Snake 좌표를 기존 Canvas 격자에 표시한다. 게임 규칙은 변경하지 않는다.</summary>
public sealed class SnakeBoardView : MonoBehaviour
{
    [SerializeField] private RectTransform[] cells; // x + y * width, 아래쪽이 y=0
    [SerializeField] private RectTransform gameplayLayer;
    [SerializeField] private Sprite headSprite;
    [SerializeField] private Sprite bodySprite;
    [SerializeField] private Sprite foodSprite;

    private Image[] pieces;

    private void EnsureImages()
    {
        if (pieces != null) return;
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)cells[0].parent);
        Canvas.ForceUpdateCanvases();
        pieces = CreatePool(gameplayLayer, "Piece", null, Color.white);
    }

    private Image[] CreatePool(RectTransform parent, string prefix, Sprite sprite, Color color)
    {
        var pool = new Image[cells.Length];
        for (int i = 0; i < pool.Length; i++)
        {
            var go = new GameObject(prefix + "_" + i, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.layer = gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = cells[i].anchoredPosition;
            rect.sizeDelta = cells[i].rect.size;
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
        if (game.Snake.Length == 0) return;

        int width = game.Board.Size.x;
        if (game.Board.TileCount != cells.Length)
        {
            Debug.LogError("Canvas 격자와 Board 크기가 일치하지 않습니다.", this);
            return;
        }
        // Idle 시 생성된 풀도 첫 레이아웃 완료 후 실제 셀 크기/위치를 따른다.
        for (int i = 0; i < cells.Length; i++)
        {
            pieces[i].rectTransform.anchoredPosition = cells[i].anchoredPosition;
            pieces[i].rectTransform.sizeDelta = cells[i].rect.size;
        }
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
    }

    private static void Hide(Image[] images)
    {
        foreach (var image in images) image.enabled = false;
    }
}
