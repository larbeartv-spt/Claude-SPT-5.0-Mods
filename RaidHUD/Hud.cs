using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.HealthSystem;
using EFT.Interactive;
using EFT.InventoryLogic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RaidHUD;

/// <summary>The HUD's picture. Text and images only change when their values do, so it costs little per frame.</summary>
internal static partial class Hud
{
    private static readonly Color White = Rgb(0.95f, 0.94f, 0.91f), Grey = Rgb(0.87f, 0.87f, 0.84f), Orange = Rgb(0.94f, 0.62f, 0.15f),
        Green = Rgb(0.59f, 0.77f, 0.35f), Yellow = Rgb(0.95f, 0.85f, 0.3f), Red = Rgb(0.89f, 0.29f, 0.29f), Blue = Rgb(0.52f, 0.72f, 0.92f), Purple = Rgb(0.8f, 0.62f, 1f), Bone = Rgb(0.78f, 0.78f, 0.78f);
    private static readonly string[] Points = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
    private const int Ticks = 24, Slots = 40;
    private const float BarHeight = 38, LabelGap = 72, SideGap = 118, BarWidth = 216, BarThick = 28, NameAngle = 6;

    private class Label
    {
        internal RectTransform At;
        internal TextMeshProUGUI Text;
        internal string Value;
        internal Color Color;
        internal bool On = true;
        internal float Size;
        internal Image Plate;  // the dark patch behind it, as wide as the text

        internal void Set(string value, Color color)
        {
            if (Value != value)
            {
                Text.text = Value = value;
                Fit();
            }
            if (!Same(Color, color)) Text.color = Color = color;
        }

        internal void Fit()
        {
            if (Plate != null) At.sizeDelta = V2(string.IsNullOrEmpty(Value) ? 0 : Text.preferredWidth + 14, Text.fontSize + 6);
        }

        internal void Fade(float alpha)
        {
            Text.alpha = alpha;
            if (Plate != null) Plate.color = new Color { a = alpha * Plugin.Backing.Value };
        }

        internal void Show(bool on) { if (On != on) At.gameObject.SetActive(On = on); }
    }

    private class Slot
    {
        internal RectTransform At;
        internal Image Icon;
        internal Icon Shape;
        internal Label Distance;
        internal int Meters = -1, Others;
        internal Label Count;  // how many more share this icon; the smaller rows put it in the distance instead
        internal Image Arrow;  // up or down, for a marker close by on another floor
        internal int Level;
        internal bool On = true;
        internal Color Color;

        internal void Show(bool on) { if (On != on) At.gameObject.SetActive(On = on); }
    }

    private static GameObject _root;
    private static CanvasScaler _scaler;
    private static CanvasGroup _group;
    private static TMP_FontAsset _font;
    private static Material _outlined;
    private static readonly Dictionary<Icon, Sprite> Icons = new();
    private static Sprite _fade;
    private static RectTransform _compass, _bar, _health, _ammo;
    private static readonly Label[] TickLabels = new Label[Ticks];
    private static readonly Slot[] TaskSlots = new Slot[Slots], ExitSlots = new Slot[Slots];
    private static Label _heading, _name, _bullets, _gun;
    private static readonly Label[] StatText = new Label[3];
    private static readonly RectTransform[] Fill = new RectTransform[3];
    private static readonly Image[] FillImage = new Image[3];
    private static float _north, _nextSort, _width;
    private static bool _visible, _holdingGun;
    private static string _gunId, _gunName;
    private static readonly List<Label> Labels = new();
    private static readonly List<Image> Boxes = new();
    private static float _textSize = -1, _backing = -1;
    private static readonly List<float> Used = new();
    private static readonly List<Marker> NoMarkers = new();

    internal static void Show(bool on)
    {
        if (on && _root == null)
        {
            Build();
            _visible = true;
        }
        if (_root == null || _visible == on) return;
        _root.SetActive(_visible = on);
        if (on) FindNorth();
    }

    internal static void Resort() => _nextSort = 0;

    private static void Build()
    {
        _root = new GameObject("RaidHUD");
        UnityEngine.Object.DontDestroyOnLoad(_root);
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -10;  // under the game's own screens
        _scaler = _root.AddComponent<CanvasScaler>();
        _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        _scaler.matchWidthOrHeight = 1f;
        _group = _root.AddComponent<CanvasGroup>();
        _group.blocksRaycasts = false;
        _group.interactable = false;
        FindFont();
        MakePictures();

        var root = _root.GetComponent<RectTransform>();
        _compass = Rect("Compass", root, 0.5f, 1f);
        _bar = Box(_compass, 100, BarHeight, 0.5f, 1f);
        if (_fade != null) _bar.GetComponent<Image>().sprite = _fade;
        for (var i = 0; i < Ticks; i++) TickLabels[i] = Make(_compass, 0, -BarHeight / 2, 70, 28, i % 3 == 0 ? 26 : 19, White, TextAlignmentOptions.Center);
        Shape(_compass, Icon.Caret, White, 0, 3, 18, 0.5f, 1f);
        for (var i = Slots - 1; i >= 0; i--)  // nearest last, so it's drawn on top
        {
            TaskSlots[i] = MakeSlot(false);
            ExitSlots[i] = MakeSlot(true);
        }
        BuildBodies(root);
        _heading = Make(_compass, 0, 24, 80, 24, 18, White, TextAlignmentOptions.Center);
        _name = Make(_compass, 0, -BarHeight - 78, 700, 28, 23, White, TextAlignmentOptions.Center, true);

        _health = Rect("Health", root, 0f, 0f);
        Box(_health, 274, 120, 0f, 0f);
        var icons = new[] { Icon.Heart, Icon.Bolt, Icon.Drop };
        var colors = new[] { Green, Orange, Blue };
        for (var i = 0; i < 3; i++)
        {
            float y = 98 - i * 38;
            Shape(_health, icons[i], colors[i], 24, y, 28, 0f, 0f);
            Place(Picture("Back", _health, Rgb(0.2f, 0.2f, 0.19f)).rectTransform, 46, y - BarThick / 2, BarWidth, BarThick, 0f, 0f);
            FillImage[i] = Picture("Fill", _health, Green);
            Fill[i] = FillImage[i].rectTransform;
            Place(Fill[i], 46, y - BarThick / 2, BarWidth, BarThick, 0f, 0f);
            StatText[i] = Make(_health, 46 + BarWidth / 2, y, BarWidth, BarThick, 21, White, TextAlignmentOptions.Center);
        }

        _ammo = Rect("Ammo", root, 1f, 0f);
        Box(_ammo, 290, 108, 1f, 0f);
        _bullets = Make(_ammo, -145, 72, 262, 56, 44, White, TextAlignmentOptions.Right);
        _gun = Make(_ammo, -145, 24, 262, 30, 20, White, TextAlignmentOptions.Right);

        Layout();
        FindNorth();
        Plugin.Logger.LogInfo($"HUD built: font {(_font == null ? "none" : _font.name)}, north {_north:0}, screen {Screen.width}x{Screen.height}");
    }

    private static void FindNorth()
    {
        var level = UnityEngine.Object.FindAnyObjectByType<LevelSettings>();
        if (level != null) _north = level.NorthDirection;
    }

    private static void FindFont()
    {
        // Text the game is already showing has its own font, which suits the rest of the screen.
        try
        {
            var fonts = new Dictionary<string, TMP_FontAsset>();
            foreach (var shown in UnityEngine.Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (shown != null && shown.font != null) fonts[shown.font.name] = shown.font;
            // The game's solid lettering: its outline-only version is too thin to read in a raid.
            var name = fonts.Keys.OrderBy(n => n.Contains("Bender") ? 0 : 1).ThenBy(n => n.Contains("Outline") || n.Contains("Light") ? 1 : 0)
                .ThenBy(n => n.Contains("Bold") ? 1 : 0).ThenBy(n => n.Length).FirstOrDefault();
            if (name != null) _font = fonts[name];
            Plugin.Logger.LogInfo($"Fonts on hand: {string.Join(", ", fonts.Keys)}");
        }
        catch (Exception ex) { Plugin.Logger.LogWarning($"Couldn't borrow the game's font: {ex.Message}"); }
        if (_font == null) _font = TMP_Settings.defaultFontAsset;
        try
        {
            _outlined = new Material(_font.material);
            _outlined.EnableKeyword("OUTLINE_ON");
            // An outline grows inward as well, so the letters are thickened by as much or they end up thin.
            _outlined.SetFloat("_FaceDilate", 0.22f);
            _outlined.SetFloat("_OutlineWidth", 0.22f);
            _outlined.SetColor("_OutlineColor", Rgb(0, 0, 0));
        }
        catch (Exception ex)
        {
            _outlined = null;
            Plugin.Logger.LogWarning($"No text outline: {ex.Message}");
        }
    }

    private static void MakePictures()
    {
        try
        {
            const int n = 64;
            foreach (var icon in Enum.GetValues<Icon>())
                Icons[icon] = Draw(n, n, (x, y) =>
                {
                    var (white, alpha) = Shapes.Pixel(icon, x, y, n);
                    return new Color { r = white, g = white, b = white, a = alpha };
                });
            _fade = Draw(n, 1, (x, _) => new Color { r = 1, g = 1, b = 1, a = Math.Min(1, Math.Min(x, n - 1 - x) / 14f) });
        }
        catch (Exception ex) { Plugin.Logger.LogWarning($"Couldn't draw the icons, using squares: {ex.Message}"); }
    }

    private static Sprite Draw(int w, int h, Func<int, int, Color> pixel)
    {
        var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                texture.SetPixel(x, y, pixel(x, y));
        texture.Apply();
        UnityEngine.Object.DontDestroyOnLoad(texture);
        var sprite = Sprite.Create(texture, new Rect(0, 0, w, h), V2(0.5f, 0.5f));
        UnityEngine.Object.DontDestroyOnLoad(sprite);
        return sprite;
    }

    /// <summary>Follows the settings, so changes made with F12 show at once.</summary>
    internal static void Layout()
    {
        var scale = Math.Max(0.1f, Plugin.Scale.Value);
        _scaler.referenceResolution = V2(1920 / scale, 1080 / scale);
        _group.alpha = Plugin.Opacity.Value;
        if (_textSize != Plugin.TextSize.Value)
        {
            _textSize = Plugin.TextSize.Value;
            foreach (var label in Labels)
            {
                label.Text.fontSize = label.Size * _textSize;
                label.Fit();
            }
        }
        if (_backing != Plugin.Backing.Value)
        {
            _backing = Plugin.Backing.Value;
            foreach (var box in Boxes) box.color = new Color { a = _backing };
        }
        _width = Plugin.Width.Value;
        _bar.sizeDelta = V2(_width, BarHeight);
        _compass.anchoredPosition = V2(0, -Plugin.CompassY.Value);
        _health.anchoredPosition = V2(Plugin.HealthX.Value, Plugin.HealthY.Value);
        _ammo.anchoredPosition = V2(-Plugin.AmmoX.Value, Plugin.AmmoY.Value);
        Active(_compass, Plugin.Compass.Value);
        Active(_health, Plugin.Health.Value);
        Active(_ammo, Plugin.Ammo.Value && _holdingGun);
    }

    internal static void DrawCompass(Player me)
    {
        var now = Time.unscaledTime;
        var heading = Wrap(me.Rotation.x - _north);
        var perDegree = _width / Plugin.Degrees.Value;
        var half = Plugin.Degrees.Value / 2f;

        for (var i = 0; i < Ticks; i++)
        {
            var angle = i * 360 / Ticks;
            var offset = Delta(angle - heading);
            var label = TickLabels[i];
            var on = Math.Abs(offset) < half - 3;
            label.Show(on);
            if (!on) continue;
            label.Set(angle % 45 == 0 ? Points[angle / 45] : angle.ToString(), angle % 45 == 0 ? White : Grey);
            label.At.anchoredPosition = V2(offset * perDegree, -BarHeight / 2);
        }
        _heading.Set($"{(int)heading}°", White);

        var eye = me.Position;
        var tasks = Plugin.Tasks.Value ? Objectives.Tasks : NoMarkers;
        var exits = Plugin.Extracts.Value ? Objectives.Exits : NoMarkers;
        if (now >= _nextSort)
        {
            _nextSort = now + 0.5f;
            Measure(tasks, eye);
            Measure(exits, eye);
        }

        var row = -BarHeight - 17;
        Marker best = null;
        var bestOffset = NameAngle;
        Draw(tasks, TaskSlots, false, ref row, eye, heading, perDegree, half, ref best, ref bestOffset);
        Draw(exits, ExitSlots, true, ref row, eye, heading, perDegree, half, ref best, ref bestOffset);
        Draw(Plugin.OnCompass.Value ? Bodies.Shown : NoMarkers, BodySlots, true, ref row, eye, heading, perDegree, half, ref best, ref bestOffset);

        _name.Show(Plugin.Names.Value && best != null);
        if (best == null) return;
        _name.At.anchoredPosition = V2(0, row - 2);
        _name.Set($"{best.Name}, {(int)best.Distance} m{(best.Missing == null ? "" : ", " + best.Missing)}", ColorOf(best));
    }

    private static void Measure(List<Marker> markers, Vector3 eye)
    {
        foreach (var m in markers)
        {
            float x = m.Position.x - eye.x, z = m.Position.z - eye.z;
            m.Distance = (float)Math.Sqrt(x * x + z * z);
        }
        markers.Sort((a, b) => a.Distance.CompareTo(b.Distance));
    }

    private struct Lead
    {
        internal Marker Marker;
        internal float Bearing;
        internal int Others;
    }

    private static readonly List<Lead> Leads = new();
    private static readonly HashSet<string> Seen = new(), Near = new();

    /// <summary>One row of markers, nearest first. Ones that would overlap share the nearest one's icon.</summary>
    private static void Draw(List<Marker> markers, Slot[] slots, bool side, ref float row, Vector3 eye, float heading, float perDegree, float half, ref Marker best, ref float bestOffset)
    {
        var gap = side ? SideGap : LabelGap;
        Leads.Clear();
        Seen.Clear();
        Near.Clear();
        var room = Plugin.MostTasks.Value;
        foreach (var m in markers)
        {
            // Tasks: one marker for each step, at its nearest spot, and only the nearest few tasks. Story always shows.
            if (!side)
            {
                if (Plugin.Nearest.Value && !Seen.Add(m.Name + m.Step)) continue;
                if (!m.Story && !Near.Contains(m.Name))
                {
                    if (Near.Count >= room) continue;
                    Near.Add(m.Name);
                }
            }
            if (m.Exit is not null && !IsOpen(m.Exit)) continue;
            float x = m.Position.x - eye.x, z = m.Position.z - eye.z;
            var bearing = (float)(Math.Atan2(x, z) * 180 / Math.PI) - _north;

            // Every marker can still be named by looking right at it, even when it shares an icon.
            var away = Math.Abs(Delta(bearing - heading));
            if (away < bestOffset) (bestOffset, best) = (away, m);

            var shared = false;
            for (var i = 0; i < Leads.Count && !shared && Plugin.Group.Value; i++)
            {
                var lead = Leads[i];
                if (Math.Abs(Delta(bearing - lead.Bearing)) * perDegree >= gap) continue;
                lead.Others++;
                Leads[i] = lead;
                shared = true;
            }
            if (!shared && Leads.Count < Slots) Leads.Add(new Lead { Marker = m, Bearing = bearing });
        }

        Used.Clear();
        for (var i = 0; i < Slots; i++)
        {
            var slot = slots[i];
            var offset = i < Leads.Count ? Delta(Leads[i].Bearing - heading) : float.MaxValue;
            if (Math.Abs(offset) > half)
            {
                slot.Show(false);
                continue;
            }

            var (m, others) = (Leads[i].Marker, Plugin.Counts.Value ? Leads[i].Others : 0);
            slot.Show(true);
            var at = offset * perDegree;
            slot.At.anchoredPosition = V2(at, row);
            var color = ColorOf(m);
            if (!Same(slot.Color, color)) slot.Icon.color = slot.Color = color;
            if (slot.Shape != m.Icon && Icons.TryGetValue(slot.Shape = m.Icon, out var sprite)) slot.Icon.sprite = sprite;

            Point(slot, m, eye.y);

            var clear = true;
            foreach (var used in Used)
                if (Math.Abs(used - at) < gap) clear = false;
            slot.Distance.Show(clear);
            if (slot.Count != null) slot.Count.Show(others > 0);
            if (!clear) continue;
            Used.Add(at);
            var meters = (int)m.Distance;
            if (slot.Meters != meters || slot.Others != others)
            {
                (slot.Meters, slot.Others) = (meters, others);
                slot.Distance.Set(slot.Count == null && others > 0 ? $"{meters} m  +{others}" : $"{meters} m", color);
                if (slot.Count != null) slot.Count.Set($"+{others}", White);
            }
            else slot.Distance.Set(slot.Distance.Value, color);
        }
        if (Leads.Count > 0) row -= side ? 32 : 63;
    }

    private static readonly HashSet<string> Pointed = new();

    /// <summary>An arrow for a marker close by that is on another floor.</summary>
    private static void Point(Slot slot, Marker m, float feet)
    {
        if (slot.Arrow == null) return;
        var level = Plugin.Levels.Value && m.Distance <= Plugin.LevelRange.Value ? Floors.Compare(feet, m.Position.y + m.Below, m.Position.y + m.Above) : 0;
        if (slot.Level == level) return;
        slot.Level = level;
        slot.Arrow.enabled = level != 0;
        if (level == 0) return;
        if (Icons.TryGetValue(level > 0 ? Icon.Up : Icon.Down, out var sprite)) slot.Arrow.sprite = sprite;
        if (Pointed.Count < 60 && Pointed.Add($"{m.Name}{level}"))
            Plugin.Logger.LogInfo($"Arrow {(level > 0 ? "up" : "down")} for {m.Name}: {m.Distance:0} m away at height {m.Position.y + m.Below:0.0} to {m.Position.y + m.Above:0.0}, you are at {feet:0.0}");
    }

    private static bool IsOpen(ExfiltrationPoint exit) =>
        exit != null && exit.Status is not (EExfiltrationStatus.NotPresent or EExfiltrationStatus.Hidden);

    private static Color ColorOf(Marker m) => m.Body ? Bone : m.Exit is null ? (m.Story ? Purple : Orange)
        : m.Exit.Status is EExfiltrationStatus.RegularMode or EExfiltrationStatus.Countdown or EExfiltrationStatus.Pending ? Green : Yellow;

    internal static void DrawHealth(float current, float maximum, ValueStruct energy, ValueStruct water)
    {
        Stat(0, current, maximum, $"{current:0}/{maximum:0}", Green);
        Stat(1, energy.Current, energy.Maximum, $"{energy.Current:0}/{energy.Maximum:0}", Orange);
        Stat(2, water.Current, water.Maximum, $"{water.Current:0}/{water.Maximum:0}", Blue);
    }

    private static void Stat(int i, float value, float maximum, string text, Color color)
    {
        var part = maximum <= 0 ? 0 : Math.Clamp(value / maximum, 0, 1);
        StatText[i].Set(text, White);
        Fill[i].sizeDelta = V2(BarWidth * part, BarThick);
        var shade = part < 0.25f ? Red : color;  // darkened, so the white numbers stand out
        FillImage[i].color = Rgb(shade.r * 0.6f, shade.g * 0.6f, shade.b * 0.6f);
    }

    internal static void DrawAmmo(Player.FirearmController hands)
    {
        var gun = hands?.Item;
        if (_holdingGun != (gun != null)) Active(_ammo, _holdingGun = gun != null);
        if (gun == null) return;
        var launcher = hands.UnderbarrelWeapon;
        if (launcher != null && hands.IsInLauncherMode())
        {
            var shells = launcher.ChamberAmmoCount;
            _bullets.Set($"{shells}", shells == 0 ? Red : White);
            _gun.Set(Objectives.Text(launcher.StringTemplateId + " ShortName") ?? "Launcher", White);
            return;
        }
        var magazine = gun.GetCurrentMagazine();
        var loaded = (magazine == null ? 0 : magazine.Count) + gun.ChamberAmmoCount;
        var room = magazine == null ? 0 : magazine.MaxCount;
        _bullets.Set(room > 0 ? $"{loaded}<size=62%> / {room}</size>" : $"{loaded}", loaded == 0 ? Red : room > 0 && loaded <= room / 4 ? Yellow : White);
        var mode = gun.SelectedFireMode switch
        {
            Weapon.EFireMode.fullauto => ", full auto",
            Weapon.EFireMode.single => ", single",
            Weapon.EFireMode.burst => ", burst",
            Weapon.EFireMode.doublet => ", double",
            Weapon.EFireMode.doubleaction => ", double action",
            Weapon.EFireMode.semiauto => ", semi auto",
            _ => "",
        };
        _gun.Set(GunName(gun) + mode, White);
    }

    private static string GunName(Weapon gun)
    {
        var id = gun.StringTemplateId;
        if (_gunId != id)
        {
            _gunId = id;
            _gunName = Objectives.Text(id + " ShortName") ?? "Gun";
        }
        return _gunName;
    }

    // Building blocks. Positions are from the group's own anchor, in 1080p pixels.

    private static Slot MakeSlot(bool exit)
    {
        var at = Rect(exit ? "Extract" : "Task", _compass, 0.5f, 1f);
        var color = exit ? Green : Orange;
        var shape = exit ? Icon.Exit : Icon.Pin;
        var icon = Shape(at, shape, color, 0, 0, exit ? 26 : 30, 0.5f, 0.5f);
        var slot = new Slot { At = at, Icon = icon, Shape = shape, Color = color, Distance = exit ? Beside(at, color) : Make(at, 0, -30, 90, 22, 19, color, TextAlignmentOptions.Center, true) };
        if (!exit) slot.Count = Make(at, 25, 7, 30, 18, 16, White, TextAlignmentOptions.Center);
        slot.Arrow = MakeArrow(at);
        slot.Show(false);
        return slot;
    }

    private static Image MakeArrow(RectTransform at)
    {
        var arrow = Shape(at, Icon.Up, White, -25, 0, 20, 0.5f, 0.5f);
        arrow.enabled = false;
        return arrow;
    }

    /// <summary>A distance to the right of its icon, for the rows that are only one line high.</summary>
    private static Label Beside(RectTransform at, Color color)
    {
        var label = Make(at, 0, 0, 90, 22, 18, color, TextAlignmentOptions.Center, true);
        label.At.pivot = V2(0, 0.5f);
        label.At.anchoredPosition = V2(16, 0);
        return label;
    }

    private static Image Shape(RectTransform parent, Icon icon, Color color, float x, float y, float size, float ax, float ay)
    {
        var image = Picture(icon.ToString(), parent, color);
        if (Icons.TryGetValue(icon, out var sprite)) image.sprite = sprite;
        Place(image.rectTransform, x, y, size, size, ax, ay);
        image.rectTransform.pivot = V2(0.5f, 0.5f);
        return image;
    }

    private static Label Make(RectTransform parent, float x, float y, float w, float h, float size, Color color, TextAlignmentOptions align, bool plate = false)
    {
        Image back = null;
        var host = parent;
        if (plate)
        {
            back = Picture("Plate", parent, new Color { a = Plugin.Backing.Value });
            Boxes.Add(back);
            host = back.rectTransform;
        }
        var go = new GameObject("Text");
        go.transform.SetParent(host, false);
        var text = go.AddComponent<TextMeshProUGUI>();
        if (_font != null) text.font = _font;
        if (_outlined != null) text.fontSharedMaterial = _outlined;
        text.fontSize = size;
        text.color = color;
        text.alignment = align;
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
        var rect = text.rectTransform;
        if (plate)
        {
            Place(rect, 0, 0, w, h, 0.5f, 0.5f);
            rect = host;
        }
        rect.anchorMin = rect.anchorMax = parent.pivot;
        rect.pivot = V2(0.5f, 0.5f);
        rect.sizeDelta = V2(plate ? 0 : w, h);
        rect.anchoredPosition = V2(x, y);
        var label = new Label { At = rect, Text = text, Color = color, Size = size, Plate = back };
        Labels.Add(label);
        return label;
    }

    private static RectTransform Rect(string name, RectTransform parent, float ax, float ay)
    {
        var rect = new GameObject(name).AddComponent<RectTransform>();
        rect.SetParent(parent, false);
        Place(rect, 0, 0, 0, 0, ax, ay);
        return rect;
    }

    private static Image Picture(string name, RectTransform parent, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var image = go.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static RectTransform Box(RectTransform parent, float w, float h, float ax, float ay)
    {
        var image = Picture("Box", parent, new Color { a = Plugin.Backing.Value });
        Boxes.Add(image);
        var rect = image.rectTransform;
        Place(rect, 0, 0, w, h, ax, ay);
        return rect;
    }

    private static void Place(RectTransform rect, float x, float y, float w, float h, float ax, float ay)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = V2(ax, ay);
        rect.sizeDelta = V2(w, h);
        rect.anchoredPosition = V2(x, y);
    }

    private static void Active(RectTransform rect, bool on)
    {
        if (rect.gameObject.activeSelf != on) rect.gameObject.SetActive(on);
    }

    private static bool Same(Color a, Color b) => a.r == b.r && a.g == b.g && a.b == b.b;
    private static float Wrap(float angle) => (angle % 360 + 360) % 360;
    private static Vector2 V2(float x, float y) => new() { x = x, y = y };
    private static Color Rgb(float r, float g, float b) => new() { r = r, g = g, b = b, a = 1 };

    private static float Delta(float angle)
    {
        angle = Wrap(angle);
        return angle > 180 ? angle - 360 : angle;
    }
}
