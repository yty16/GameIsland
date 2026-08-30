using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Audio;
using GameIsland.Models;
using System;
using System.Collections.Generic;

namespace GameIsland.Views;

[ComponentInfo("A1B2C3D4-0021-4AAA-8AAA-000000000021", "Color Match 色块挑战", description: "看目标颜色，点出所有对应色块，限时闯关 / Tap all squares matching the target color before time runs out")]
public class ColorMatchComponent : ComponentBase
{
    private const double FieldW = 352;
    private const double FieldH = 352;
    private const double Gap = 6;
    private const int TickMs = 33;             // ~30fps
    private const int FadeFrames = 12;         // 目标消除动画帧
    private const int FlashFrames = 3;         // 前几帧白闪
    private const int ShakeFrames = 10;        // 点错抖动帧
    private const int FloatFrames = 34;        // 飘分文字寿命

    // 马卡龙 / 高区分度配色
    private static readonly string[] Palette =
    {
        "#FF6B6B", "#FFA94D", "#FFD43B", "#69DB7C", "#38D9A9",
        "#4DABF7", "#B197FC", "#F783AC", "#A9E34B", "#FF922B"
    };

    private static readonly Dictionary<string, string> ZhNames = new()
    {
        ["#FF6B6B"] = "红", ["#FFA94D"] = "橙", ["#FFD43B"] = "黄", ["#69DB7C"] = "绿",
        ["#38D9A9"] = "青绿", ["#4DABF7"] = "蓝", ["#B197FC"] = "紫", ["#F783AC"] = "粉",
        ["#A9E34B"] = "黄绿", ["#FF922B"] = "琥珀"
    };

    private sealed class Cell
    {
        public Border Box = null!;
        public bool IsTarget;
        public bool Alive = true;
        public int FadeAge = -1;
        public int ShakeAge = -1;
        public double X, Y, Size;
        public string Color = "#FFFFFF";
    }

    private readonly DispatcherTimer _timer = new();
    private readonly GameSettings _settings = GameSettings.Load();
    private readonly Random _rng = new();
    private readonly List<Cell> _cells = new();
    private readonly List<(TextBlock tb, double x, double y, int age)> _floats = new();

    private int _score;
    private int _level = 1;
    private int _remainingTargets;
    private double _remaining;
    private double _levelTime;
    private string _target = "#FF6B6B";

    private bool _playing;
    private bool _paused = true;
    private bool _levelClearing;
    private int _clearTicks;

    private Canvas? _field;
    private TextBlock? _scoreText;
    private TextBlock? _statusText;
    private Border? _swatch;
    private TextBlock? _swatchLabel;
    private Border? _barTrack;
    private Border? _barFill;
    private TextBlock? _timeLabel;

    private Border? _overlay;
    private TextBlock? _overlayTitle;
    private TextBlock? _overlaySub;
    private Button? _overlayBtn;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        _timer.Tick += (_, _) => Tick();
        _timer.Interval = TimeSpan.FromMilliseconds(TickMs);
        _timer.Start();
        ShowStartOverlay();
        UpdateHud();

        this.Unloaded += (_, _) => { _timer.Stop(); };
    }

    // ---------- UI ----------
    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 8, Margin = new Thickness(8) };

        // 顶栏：得分 + 重新开局
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center };
        _scoreText = new TextBlock
        {
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_scoreText);

        var restart = new Button
        {
            Content = Localization.Pick("重新开局", "Restart"),
            FontSize = 11,
            Padding = new Thickness(8, 3),
            Background = Brush.Parse("#E9ECEF"),
            Foreground = Brush.Parse("#333333"),
            CornerRadius = new CornerRadius(5)
        };
        restart.Click += (_, _) => NewGame();
        header.Children.Add(restart);
        root.Children.Add(header);

        // 目标颜色提示框
        var targetBox = new Border
        {
            Background = Brush.Parse("#FFFFFF"),
            BorderBrush = Brush.Parse("#E2E2E6"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 8),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        var targetRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        _swatch = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(6),
            Background = Brush.Parse(_target),
            BorderBrush = Brush.Parse("#00000022"),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center
        };
        _swatchLabel = new TextBlock
        {
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center
        };
        targetRow.Children.Add(new TextBlock
        {
            Text = Localization.Pick("目标：", "Target:"),
            FontSize = 14,
            Foreground = Brush.Parse("#777777"),
            VerticalAlignment = VerticalAlignment.Center
        });
        targetRow.Children.Add(_swatch);
        targetRow.Children.Add(_swatchLabel);
        targetBox.Child = targetRow;
        root.Children.Add(targetBox);

        // 倒计时进度条
        var barRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        _barTrack = new Border
        {
            Width = 300,
            Height = 14,
            CornerRadius = new CornerRadius(7),
            Background = Brush.Parse("#E9ECEF"),
            VerticalAlignment = VerticalAlignment.Center,
            ClipToBounds = true
        };
        _barFill = new Border
        {
            Width = 300,
            Height = 14,
            CornerRadius = new CornerRadius(7),
            Background = Brush.Parse("#69DB7C"),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        _barTrack.Child = _barFill;
        _timeLabel = new TextBlock
        {
            FontSize = 12,
            Width = 42,
            Foreground = Brush.Parse("#777777"),
            VerticalAlignment = VerticalAlignment.Center
        };
        barRow.Children.Add(_barTrack);
        barRow.Children.Add(_timeLabel);
        root.Children.Add(barRow);

        // 游戏区
        _field = new Canvas
        {
            Width = FieldW,
            Height = FieldH,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Brush.Parse("#FAFAFB"),
            ClipToBounds = true
        };

        _overlay = new Border
        {
            Width = FieldW,
            Height = FieldH,
            Background = Brush.Parse("#000000"),
            Opacity = 0.72,
            IsVisible = false
        };
        Canvas.SetLeft(_overlay, 0);
        Canvas.SetTop(_overlay, 0);
        var ovGrid = new Grid();
        var ovStack = new StackPanel
        {
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _overlayTitle = new TextBlock
        {
            FontSize = 22,
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.White,
            TextAlignment = TextAlignment.Center
        };
        _overlaySub = new TextBlock
        {
            FontSize = 13,
            Foreground = Brush.Parse("#D5D5D5"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 300
        };
        _overlayBtn = new Button
        {
            FontSize = 14,
            Padding = new Thickness(20, 7),
            Background = Brush.Parse("#4DABF7"),
            Foreground = Brushes.White,
            CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        ovStack.Children.Add(_overlayTitle);
        ovStack.Children.Add(_overlaySub);
        ovStack.Children.Add(_overlayBtn);
        ovGrid.Children.Add(ovStack);
        _overlay.Child = ovGrid;
        _field.Children.Add(_overlay);

        root.Children.Add(_field);

        _statusText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#8A8A8A"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        root.Children.Add(_statusText);

        Content = root;
    }

    // ---------- 关卡 / 流程 ----------
    private static int SideForLevel(int level) => Math.Min(4 + (level - 1), 8);
    private static double TimeForLevel(int level) => Math.Max(22 - (level - 1) * 2, 9);

    private void NewGame()
    {
        _score = 0;
        _level = 1;
        _playing = true;
        _paused = false;
        _levelClearing = false;
        if (_overlay != null) _overlay.IsVisible = false;
        BuildLevel(_level);
    }

    private void BuildLevel(int level)
    {
        ClearCells();

        var side = SideForLevel(level);
        var pitch = FieldW / side;
        var size = pitch - Gap;
        var total = side * side;

        _levelTime = TimeForLevel(level);
        _remaining = _levelTime;

        // 目标颜色
        _target = Palette[_rng.Next(Palette.Length)];

        // 目标格数量：约 1/4，至少 3，至多 total-2
        var targetCount = Math.Clamp(total / 4, 3, total - 2);

        // 生成 isTarget 布尔序列并打乱
        var flags = new bool[total];
        for (var i = 0; i < targetCount; i++) flags[i] = true;
        for (var i = total - 1; i > 0; i--)
        {
            var j = _rng.Next(i + 1);
            (flags[i], flags[j]) = (flags[j], flags[i]);
        }

        _remainingTargets = targetCount;

        var pNear = Math.Min(0.12 * level, 0.55);
        var idx = 0;
        for (var r = 0; r < side; r++)
            for (var c = 0; c < side; c++)
            {
                var isTarget = flags[idx++];
                var color = isTarget
                    ? _target
                    : PickDistractor(level, pNear);

                var box = new Border
                {
                    Width = size,
                    Height = size,
                    CornerRadius = new CornerRadius(7),
                    Background = Brush.Parse(color),
                    BorderThickness = new Thickness(0),
                    RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative)
                };
                var x = c * pitch + Gap / 2;
                var y = r * pitch + Gap / 2;
                Canvas.SetLeft(box, x);
                Canvas.SetTop(box, y);

                var cell = new Cell
                {
                    Box = box,
                    IsTarget = isTarget,
                    X = x,
                    Y = y,
                    Size = size,
                    Color = color
                };
                box.PointerPressed += (_, e) =>
                {
                    e.Handled = true;
                    OnCellClick(cell);
                };
                _cells.Add(cell);
                _field!.Children.Add(box);
            }

        // 保证 overlay 始终在最上层
        if (_overlay != null)
        {
            _field!.Children.Remove(_overlay);
            _field.Children.Add(_overlay);
        }

        UpdateSwatch();
        UpdateHud();
    }

    private string PickDistractor(int level, double pNear)
    {
        if (level >= 3 && _rng.NextDouble() < pNear)
            return NearColor(_target, level);

        // 随机取一个与目标不同的调色板颜色
        string c;
        do { c = Palette[_rng.Next(Palette.Length)]; } while (c == _target);
        return c;
    }

    // 生成与目标相近但可分辨的干扰色，关卡越高越接近
    private string NearColor(string hex, int level)
    {
        var (r, g, b) = ParseHex(hex);
        var delta = Math.Max(80 - level * 8, 20);
        int Off() => _rng.Next(-delta, delta + 1);
        var dr = Off(); var dg = Off(); var db = Off();
        if (Math.Abs(dr) + Math.Abs(dg) + Math.Abs(db) < 24)
            dr += dr >= 0 ? 22 : -22;   // 避免与目标几乎相同
        int Cl(int v) => Math.Clamp(v, 0, 255);
        return ToHex(Cl(r + dr), Cl(g + dg), Cl(b + db));
    }

    private void ClearCells()
    {
        foreach (var cell in _cells)
            _field?.Children.Remove(cell.Box);
        _cells.Clear();
        // 清理飘字
        foreach (var (tb, _, _, _) in _floats)
            _field?.Children.Remove(tb);
        _floats.Clear();
    }

    private void OnCellClick(Cell cell)
    {
        if (_paused || !_playing || _levelClearing) return;
        if (!cell.Alive) return;

        if (cell.IsTarget)
        {
            cell.Alive = false;
            cell.FadeAge = 0;
            _score += 10;
            _remainingTargets--;
            AudioManager.PlayClick();
            SpawnFloat(cell.X + cell.Size / 2, cell.Y + cell.Size / 2, "+10", "#2F9E44");
            UpdateHud();
            if (_remainingTargets <= 0)
                LevelClear();
        }
        else
        {
            // 点错：红色震动 + 扣分 + 扣时间
            cell.ShakeAge = 0;
            cell.Box.BorderBrush = Brush.Parse("#E03131");
            cell.Box.BorderThickness = new Thickness(3);
            _score = Math.Max(0, _score - 5);
            _remaining = Math.Max(0, _remaining - 2);
            AudioManager.PlayDrop();
            SpawnFloat(cell.X + cell.Size / 2, cell.Y + cell.Size / 2, "-5", "#E03131");
            UpdateHud();
        }
    }

    private void LevelClear()
    {
        _levelClearing = true;
        _paused = true;
        var bonus = (int)_remaining * 2;
        _score += bonus;
        AudioManager.PlayWin();
        UpdateHud();

        if (_overlayBtn != null) _overlayBtn.IsVisible = false;
        if (_overlayTitle != null) _overlayTitle.Text = Localization.Pick($"第 {_level} 关完成 ✓", $"Level {_level} Cleared ✓");
        if (_overlaySub != null) _overlaySub.Text = Localization.Pick($"时间奖励 +{bonus}　准备进入下一关…", $"Time bonus +{bonus}　Next level coming up…");
        if (_overlay != null) _overlay.IsVisible = true;

        _clearTicks = 27; // ≈0.9s 后自动进入下一关
    }

    private void NextLevel()
    {
        _levelClearing = false;
        _level++;
        _paused = false;
        if (_overlay != null) _overlay.IsVisible = false;
        if (_overlayBtn != null) _overlayBtn.IsVisible = true;
        BuildLevel(_level);
    }

    private void ShowStartOverlay()
    {
        _playing = false;
        _paused = true;
        if (_overlayBtn != null) _overlayBtn.IsVisible = true;
        if (_overlayTitle != null) _overlayTitle.Text = Localization.Pick("色块挑战", "Color Match");
        if (_overlaySub != null) _overlaySub.Text = Localization.Pick(
            "看上方目标颜色，点出场内所有相同颜色的方块。\n点对加分，点错扣分并扣时间；点完全部目标进入下一关。\n倒计时归零即结束！",
            "Watch the target color above and tap every matching square.\nCorrect scores, wrong loses points and time. Clear all targets to advance.\nGame over when the timer hits zero!");
        if (_overlayBtn != null)
        {
            _overlayBtn.Content = Localization.Pick("开始游戏", "Start Game");
            _overlayBtn.Click -= OnOverlayStart;
            _overlayBtn.Click -= OnOverlayRestart;
            _overlayBtn.Click += OnOverlayStart;
        }
        if (_overlay != null) _overlay.IsVisible = true;
    }

    private void OnOverlayStart(object? sender, RoutedEventArgs e) => NewGame();

    private void ShowGameOver()
    {
        _playing = false;
        _paused = true;
        _levelClearing = false;
        if (_settings.UpdateBest("colormatch", _score))
            _settings.Save();

        if (_overlayBtn != null) _overlayBtn.IsVisible = true;
        if (_overlayTitle != null) _overlayTitle.Text = Localization.Pick("时间到！", "Time's Up!");
        if (_overlaySub != null) _overlaySub.Text = Localization.Pick(
            $"到达第 {_level} 关　总得分 {_score}　最高 {_settings.GetBest("colormatch")}。",
            $"Reached level {_level}　Score {_score}　Best {_settings.GetBest("colormatch")}.");
        if (_overlayBtn != null)
        {
            _overlayBtn.Content = Localization.Pick("再来一局", "Play Again");
            _overlayBtn.Click -= OnOverlayStart;
            _overlayBtn.Click -= OnOverlayRestart;
            _overlayBtn.Click += OnOverlayRestart;
        }
        if (_overlay != null) _overlay.IsVisible = true;
    }

    private void OnOverlayRestart(object? sender, RoutedEventArgs e) => NewGame();

    // ---------- 主循环 ----------
    private void Tick()
    {
        UpdateFloats();
        UpdateCellAnims();

        if (_levelClearing)
        {
            _clearTicks--;
            if (_clearTicks <= 0) NextLevel();
            return;
        }

        if (!_playing || _paused) return;

        _remaining -= TickMs / 1000.0;
        if (_remaining <= 0)
        {
            _remaining = 0;
            UpdateHud();
            AudioManager.PlayDrop();
            ShowGameOver();
            return;
        }
        UpdateHud();
    }

    private void UpdateCellAnims()
    {
        foreach (var cell in _cells)
        {
            // 消除动画
            if (cell.FadeAge >= 0)
            {
                var age = cell.FadeAge;
                if (age >= FadeFrames)
                {
                    cell.Box.IsVisible = false;
                    cell.Box.RenderTransform = null;
                    cell.FadeAge = -1;
                }
                else if (age < FlashFrames)
                {
                    cell.Box.Background = Brushes.White;
                    cell.FadeAge = age + 1;
                }
                else
                {
                    var p = (age - FlashFrames) / (double)(FadeFrames - FlashFrames);
                    cell.Box.Background = Brush.Parse(cell.Color);
                    cell.Box.Opacity = 1 - p;
                    var scale = 1 + 0.6 * p;
                    cell.Box.RenderTransform = new ScaleTransform(scale, scale);
                    cell.FadeAge = age + 1;
                }
                continue;
            }

            // 点错抖动
            if (cell.ShakeAge >= 0)
            {
                var age = cell.ShakeAge;
                if (age >= ShakeFrames)
                {
                    cell.Box.RenderTransform = null;
                    cell.Box.BorderThickness = new Thickness(0);
                    cell.ShakeAge = -1;
                }
                else
                {
                    var amp = 5.0 * (1 - age / (double)ShakeFrames);
                    var dx = Math.Sin(age * 1.7) * amp;
                    cell.Box.RenderTransform = new TranslateTransform(dx, 0);
                    cell.ShakeAge = age + 1;
                }
            }
        }
    }

    private void SpawnFloat(double x, double y, string text, string color)
    {
        if (_field == null) return;
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 15,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse(color),
            TextAlignment = TextAlignment.Center
        };
        Canvas.SetLeft(tb, x - 12);
        Canvas.SetTop(tb, y - 10);
        _field.Children.Add(tb);
        // 飘字置于 overlay 之下无妨（overlay 不可见时才显示）
        _floats.Add((tb, x, y, 0));
    }

    private void UpdateFloats()
    {
        for (var i = _floats.Count - 1; i >= 0; i--)
        {
            var (tb, x, y, age) = _floats[i];
            var a = age + 1;
            var ny = y - a * 0.8;
            Canvas.SetTop(tb, ny - 10);
            tb.Opacity = Math.Max(0, 1 - a / (double)FloatFrames);
            if (a >= FloatFrames)
            {
                _field?.Children.Remove(tb);
                _floats.RemoveAt(i);
            }
            else
                _floats[i] = (tb, x, ny, a);
        }
    }

    // ---------- HUD ----------
    private void UpdateSwatch()
    {
        if (_swatch != null) _swatch.Background = Brush.Parse(_target);
        if (_swatchLabel != null)
        {
            var name = ZhNames.TryGetValue(_target, out var n) ? n : "";
            _swatchLabel.Text = Localization.Pick($"{name}　（点出全部）", "(tap all)");
        }
    }

    private void UpdateHud()
    {
        if (_scoreText != null)
            _scoreText.Text = Localization.Pick(
                $"得分 {_score}　最高 {_settings.GetBest("colormatch")}　关卡 {_level}",
                $"Score {_score}  Best {_settings.GetBest("colormatch")}  Level {_level}");

        if (_barFill != null && _barTrack != null)
        {
            var frac = _levelTime > 0 ? Math.Clamp(_remaining / _levelTime, 0, 1) : 0;
            _barFill.Width = 300 * frac;
            _barFill.Background = frac > 0.5
                ? Brush.Parse("#69DB7C")
                : frac > 0.25 ? Brush.Parse("#FFD43B") : Brush.Parse("#FF6B6B");
        }
        if (_timeLabel != null)
            _timeLabel.Text = $"{Math.Ceiling(_remaining)}s";

        if (_statusText != null && _playing && !_paused)
            _statusText.Text = Localization.Pick(
                $"目标剩余 {_remainingTargets} 块　点击 / 触摸相同颜色方块",
                $"Targets left {_remainingTargets}　tap / touch matching squares");
    }

    // ---------- 颜色工具 ----------
    private static (int r, int g, int b) ParseHex(string hex)
    {
        var s = hex.TrimStart('#');
        var r = Convert.ToInt32(s.Substring(0, 2), 16);
        var g = Convert.ToInt32(s.Substring(2, 2), 16);
        var b = Convert.ToInt32(s.Substring(4, 2), 16);
        return (r, g, b);
    }

    private static string ToHex(int r, int g, int b) => $"#{r:X2}{g:X2}{b:X2}";
}
