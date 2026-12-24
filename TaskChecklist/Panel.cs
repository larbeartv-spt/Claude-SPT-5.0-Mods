using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TaskChecklist;

/// <summary>
/// The list in a small window: drag it by its title, drag the lower left corner to resize it, press - to fold it up.
/// Only the title, the corner and the buttons notice the mouse, so the rest can't block the game's own.
/// </summary>
internal static class Panel
{
    internal static bool OnScreen;
    private static GameObject _root;
    private static Canvas _canvas;
    private static RectTransform _box, _bar, _corner;
    private static Image _back;
    private static TextMeshProUGUI _font, _title;
    private static string _name = "";
    private static List<Row> _rows = new();
    private static readonly List<Line> Lines = new();
    private static bool _act;  // whether anything can be taken or bought now
    private static readonly Btn Take = new(), Buy = new(), Fold = new();
    private static float _sureUntil;
    private static string _sureFor;  // the item the second press is for, "" for all
    private static string _surePrice;  // what that press agreed to pay
    private static bool _on;

    // While dragging, the new place or size is only kept here; the settings file is written once, on letting go.
    private enum Drag { None, Move, Resize }
    private static Drag _drag;
    private static float _x, _y, _size, _fromX, _fromY, _fromSize, _mouseX, _mouseY;

    private class Btn
    {
        internal RectTransform Rect;
        internal Image Back;
        internal TextMeshProUGUI Label;
    }

    private class Line
    {
        internal TextMeshProUGUI Text;
        internal readonly Btn Take = new(), Buy = new();
        internal Need Need;
    }

    internal static void Set(string title, List<Row> rows, bool act) => (_name, _rows, _act) = (title, rows, act);

    internal static void Show(bool on)
    {
        if (on && _root == null) Build();
        if (_root == null) return;
        if (_on != on) _root.SetActive(_on = on);
        if (!on) { _drag = Drag.None; return; }
        if (_drag == Drag.None) (_x, _y, _size) = (Plugin.X.Value, Plugin.Y.Value, Plugin.Size.Value);
        Draw();
    }

    private static void Draw()
    {
        var folded = Plugin.Folded.Value;
        float pad = _size * 0.6f, bar = _size * 1.7f, tall = _size * 1.6f, line = _size * 1.5f;
        if (_title.text != _name) _title.text = _name;
        _title.fontSize = _size;
        _back.color = new Color { a = Plugin.Backing.Value };
        if (!_act) _sureUntil = 0;

        while (Lines.Count < _rows.Count) Lines.Add(NewLine());
        var rows = folded ? 0 : _rows.Count;
        float widest = 0, buttons = 0;
        for (var i = 0; i < Lines.Count; i++)
        {
            var on = i < rows;
            var l = Lines[i];
            if (l.Text.gameObject.activeSelf != on) l.Text.gameObject.SetActive(on);
            l.Need = on ? _rows[i].Need : null;
            var need = _act ? l.Need : null;
            var x = 0f;
            // From the right edge inwards, so they stand in a column.
            Put(l.Buy, Plugin.AllowBuying.Value && need?.Buying.Count > 0, Sure(need?.Key) ? $"Sure? Pay {_surePrice}" : $"Buy {need?.Buying.Sum(b => b.Count)}", ref x, _size * 0.4f, line * 0.86f, 0.85f);
            Put(l.Take, need?.ToTake > 0, $"Take {need?.ToTake}", ref x, _size * 0.4f, line * 0.86f, 0.85f);
            l.Buy.Back.color = Sure(need?.Key) ? Asking : Plain;
            if (!on) continue;
            if (l.Text.text != _rows[i].Text) l.Text.text = _rows[i].Text;
            l.Text.fontSize = _size;
            l.Text.rectTransform.offsetMin = V2(pad, 0);
            l.Text.rectTransform.offsetMax = V2(-pad, 0);
            l.Text.rectTransform.sizeDelta = V2(-pad * 2, line);
            l.Text.rectTransform.anchoredPosition = V2(0, -bar - pad * 0.5f - i * line);
            widest = Mathf.Max(widest, l.Text.preferredWidth);
            buttons = Mathf.Max(buttons, x);
        }

        // For everything on this map at once, when that is more than one item.
        var take = Checklist.Here.Where(n => n.ToTake > 0).ToList();
        var buy = Checklist.Here.Where(n => n.Buying.Count > 0).ToList();
        var cost = string.Join(" + ", buy.SelectMany(n => n.Buying).GroupBy(b => b.Offer.Money).Select(g => Offers.Sum(g.Key, g.Sum(b => b.Offer.Cost(b.Count)))));
        var foot = pad;
        Put(Take, _act && !folded && take.Count > 1, $"Take all {take.Sum(n => n.ToTake)}", ref foot, pad, tall, 1);
        Put(Buy, _act && !folded && Plugin.AllowBuying.Value && buy.Count > 1, Sure("") ? $"Sure? Pay {cost}" : $"Buy all: {cost}", ref foot, pad, tall, 1);
        Take.Rect.anchoredPosition = V2(pad, pad);
        Buy.Rect.anchoredPosition = V2(Take.Rect.gameObject.activeSelf ? pad * 2 + Take.Rect.sizeDelta.x : pad, pad);
        Buy.Back.color = Sure("") ? Asking : Plain;

        _corner.gameObject.SetActive(!folded);
        _title.rectTransform.offsetMin = V2(pad, 0);
        _bar.sizeDelta = V2(0, bar);
        _corner.sizeDelta = V2(_size * 0.7f, _size * 0.7f);
        Fold.Rect.sizeDelta = V2(bar, bar);
        Fold.Label.fontSize = _size * 1.3f;
        Fold.Label.text = folded ? "+" : "-";
        var width = _title.preferredWidth + pad * 2 + bar;
        if (!folded) width = Mathf.Max(width, widest + pad * 2 + (buttons > 0 ? buttons + pad : 0), foot);
        var height = folded ? bar : bar + pad * 1.5f + rows * line + (foot > pad ? tall + pad : 0);
        _box.sizeDelta = V2(width, height);

        // Always enough on screen to grab it again.
        var screen = _root.GetComponent<RectTransform>().rect;
        _x = Mathf.Clamp(_x, 0, Mathf.Max(0, screen.width - width));
        _y = Mathf.Clamp(_y, 0, Mathf.Max(0, screen.height - bar));
        _box.anchoredPosition = V2(-_x, -_y);
    }

    private static Line NewLine()
    {
        var l = new Line { Text = Words(_box, TextAlignmentOptions.Left) };
        var rect = l.Text.rectTransform;
        (rect.anchorMin, rect.anchorMax, rect.pivot) = (V2(0, 1), V2(1, 1), V2(0.5f, 1));
        Add(l.Take, rect, "Take", () => { if (l.Need != null) Errands.Pack(l.Need); });
        Add(l.Buy, rect, "Buy", () => { if (l.Need != null) PressBuy(l.Need); });
        foreach (var button in new[] { l.Take, l.Buy })
            button.Rect.anchorMin = button.Rect.anchorMax = button.Rect.pivot = V2(1, 0.5f);
        return l;
    }

    /// <summary>Every frame, so dragging is smooth.</summary>
    internal static void Frame()
    {
        if (!_on || _root == null) return;
        var mouse = Input.mousePosition;
        var at = V2(mouse.x, mouse.y);
        if (_drag == Drag.None)
        {
            if (!Input.GetMouseButtonDown(0)) return;
            var corner = _corner.gameObject.activeInHierarchy && Over(_corner, at);
            if (!corner && (!Over(_bar, at) || Over(Fold.Rect, at))) return;
            _drag = corner ? Drag.Resize : Drag.Move;
            (_fromX, _fromY, _fromSize, _mouseX, _mouseY) = (_x, _y, _size, at.x, at.y);
            return;
        }
        var scale = Mathf.Max(0.01f, _canvas.scaleFactor);
        float right = (at.x - _mouseX) / scale, up = (at.y - _mouseY) / scale;
        if (_drag == Drag.Move) (_x, _y) = (_fromX - right, _fromY - up);
        else _size = Mathf.Clamp(_fromSize + (-right - up) / 30, 9, 32);  // away from the window makes it larger
        Draw();
        if (Input.GetMouseButton(0)) return;
        _drag = Drag.None;
        (Plugin.X.Value, Plugin.Y.Value, Plugin.Size.Value) = (Mathf.Round(_x), Mathf.Round(_y), Mathf.Round(_size * 10) / 10);
    }

    private static bool Over(RectTransform rect, Vector2 at) => RectTransformUtility.RectangleContainsScreenPoint(rect, at, null);

    private static Color Asking => new() { r = 0.55f, g = 0.30f, b = 0.08f, a = 1 };
    private static Color Plain => new() { r = 0.22f, g = 0.24f, b = 0.24f, a = 1 };

    /// <summary>Sizes a button and puts it this far in from the right.</summary>
    private static void Put(Btn button, bool on, string label, ref float x, float gap, float tall, float text)
    {
        if (button.Rect.gameObject.activeSelf != on) button.Rect.gameObject.SetActive(on);
        if (!on) return;
        if (button.Label.text != label) button.Label.text = label;
        button.Label.fontSize = _size * text;
        var width = button.Label.preferredWidth + _size * 1.1f;
        button.Rect.sizeDelta = V2(width, tall);
        button.Rect.anchoredPosition = V2(-x, 0);
        x += width + gap;
    }

    private static void Add(Btn button, RectTransform parent, string name, Action press)
    {
        button.Back = Picture(parent, name, Plain, true);
        button.Rect = button.Back.rectTransform;
        button.Rect.anchorMin = button.Rect.anchorMax = button.Rect.pivot = V2(0, 0);
        button.Label = Words(button.Rect, TextAlignmentOptions.Center);
        button.Back.gameObject.AddComponent<Button>().onClick.AddListener((Action)(() =>
        {
            try { press(); }
            catch (Exception ex) { Plugin.Logger.LogError($"{name} button: {ex}"); }
        }));
    }

    private static bool Sure(string key) => key != null && _sureFor == key && Time.unscaledTime < _sureUntil;

    /// <summary>The first press asks, a second one on the same button within five seconds pays.</summary>
    private static void PressBuy(Need need)
    {
        if (!_act) return;
        var key = need?.Key ?? "";
        var price = Errands.Price(need);
        if (!Sure(key) || price != _surePrice)  // a new price asks again
        {
            (_sureFor, _sureUntil, _surePrice) = (key, Time.unscaledTime + 5, price);
            Draw();
            return;
        }
        if (_sureUntil - Time.unscaledTime > 4.5f) return;  // a double-click is not a yes
        _sureUntil = 0;
        Errands.Buy(need, price);
    }

    private static void Build()
    {
        _root = new GameObject("TaskChecklist");
        Object.DontDestroyOnLoad(_root);
        _canvas = _root.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 100;  // over the menu
        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = V2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 1f;
        _root.AddComponent<GraphicRaycaster>();

        _back = Picture(_root.transform, "Box", new Color(), false);
        _box = _back.rectTransform;
        _box.anchorMin = _box.anchorMax = _box.pivot = V2(1, 1);

        _font = Words(_box, TextAlignmentOptions.Left);  // never shown, only holds the font
        FindFont();
        _font.gameObject.SetActive(false);

        _bar = Picture(_box, "Title", new Color { r = 0.13f, g = 0.15f, b = 0.15f, a = 1 }, true).rectTransform;
        (_bar.anchorMin, _bar.anchorMax, _bar.pivot) = (V2(0, 1), V2(1, 1), V2(1, 1));
        _title = Words(_bar, TextAlignmentOptions.Left);
        Add(Fold, _bar, "Fold", () => { Plugin.Folded.Value = !Plugin.Folded.Value; Draw(); });
        Fold.Rect.anchorMin = Fold.Rect.anchorMax = Fold.Rect.pivot = V2(1, 1);

        _corner = Picture(_box, "Corner", new Color { r = 0.45f, g = 0.47f, b = 0.45f, a = 0.8f }, true).rectTransform;
        _corner.anchorMin = _corner.anchorMax = _corner.pivot = V2(0, 0);

        Add(Take, _box, "Take all", () => Errands.Pack());
        Add(Buy, _box, "Buy all", () => PressBuy(null));
        _on = true;
    }

    private static Image Picture(Transform parent, string name, Color color, bool mouse)
    {
        var made = new GameObject(name);
        made.transform.SetParent(parent, false);
        var image = made.AddComponent<Image>();
        (image.color, image.raycastTarget) = (color, mouse);
        return image;
    }

    /// <summary>Text filling its parent.</summary>
    private static TextMeshProUGUI Words(RectTransform parent, TextAlignmentOptions align)
    {
        var made = new GameObject("Text");
        made.transform.SetParent(parent, false);
        var text = made.AddComponent<TextMeshProUGUI>();
        if (_font != null) text.font = _font.font;
        text.alignment = align;
        text.color = new Color { r = 0.95f, g = 0.94f, b = 0.91f, a = 1 };
        text.raycastTarget = false;
        text.richText = true;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
        var rect = text.rectTransform;
        (rect.anchorMin, rect.anchorMax, rect.offsetMin, rect.offsetMax) = (V2(0, 0), V2(1, 1), V2(0, 0), V2(0, 0));
        return text;
    }

    /// <summary>Borrows the font of any text the game already shows.</summary>
    private static void FindFont()
    {
        TMP_FontAsset best = null;
        var rank = 9;
        foreach (var other in Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (other == null || other.font == null || other.Pointer == _font.Pointer) continue;
            var name = other.font.name;
            // The game's plain lettering is the easiest to read.
            var r = (name.Contains("Bender") ? 0 : 4) + (name.Contains("Outline") || name.Contains("Light") ? 2 : 0) + (name.Contains("Bold") ? 1 : 0);
            if (r < rank) (best, rank) = (other.font, r);
        }
        if (best != null)
        {
            _font.font = best;
            Plugin.Logger.LogInfo($"Panel made, font {best.name}");
            return;
        }
        Plugin.Logger.LogWarning("No game font found, using the default one");
    }

    private static Vector2 V2(float x, float y) => new() { x = x, y = y };
}
