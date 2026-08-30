using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Audio;
using GameIsland.Models;
using System;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-0026-4AAA-8AAA-000000000026",
    "Bubble Shooter 泡泡龙",
    description: "发射同色泡泡，三连即消 / Shoot bubbles of the same color; match 3 to pop them")]
public class BubbleShooterComponent : ComponentBase
{
    private const int Cols = 8;            // 每行泡泡数（奇偶行相同，按奇偶横向偏移）
    private const double D = 28;           // 泡泡直径
    private const double R = 14;           // 泡泡半径
    private const int MaxRows = 13;
    private const int InitialRows = 5;
    private const double CanvasWidth = Cols * D + D;        // 252
    private const double CanvasHeight = MaxRows * D + 50;   // 414
    private const double ShooterX = CanvasWidth / 2;        // 126
    private const double ShooterY = CanvasHeight - 22;      // 392
    private const double LaunchLineY = CanvasHeight - 40;   // 374 触碰此线即失败
    private const double Speed = 8.0;       // 弹丸速度 (像素/帧)
    private const double DescentSpeed = 0.05; // 泡泡阵缓慢下沉速度
    private const double AimClamp = 1.45;   // 发射角度最大偏转(弧度)

    // 马卡龙配色
    private static readonly IBrush[] Palette =
    {
        Brush.Parse("#FFADAD"), // 红粉
        Brush.Parse("#FFD6A5"), // 桃
        Brush.Parse("#FDFFB6"), // 鹅黄
        Brush.Parse("#CAFFBF"), // 薄荷绿
        Brush.Parse("#9BF6FF"), // 天空蓝
        Brush.Parse("#BDB2FF")  // 薰衣草紫
    };

    private int?[,] _grid = new int?[Cols, MaxRows];
    private double _descent;
    private readonly System.Random _rnd = new();

    private bool _flying;
    private double _px, _py, _pvx, _pvy;
    private int _pcolor;

    private int _current;
    private int _next;
    private double _aimAngle;               // 0 = 正上，正 = 右偏
    private int _bounce;                    // 撞墙回弹脉冲帧

    private int _score;
    private int _combo;
    private bool _over;
    private bool _won;
    private bool _paused;

    private readonly DispatcherTimer _timer = new();
    private readonly GameSettings _settings = GameSettings.Load();

    private Canvas? _canvas;
    private Grid? _stage;
    private TextBlock? _scoreText;
    private TextBlock? _statusText;
    private Border? _overlay;
    private TextBlock? _overlayTitle;
    private TextBlock? _overlaySub;
    private Button? _overlayBtn;

    // 特效
    private readonly List<(double x, double y, int age)> _pops = new();
    private readonly List<(int color, double x, double y, double vy, int age)> _falls = new();
    private readonly List<(string text, double x, double y, int age)> _floats = new();

    public BubbleShooterComponent()
    {
        BuildUI();
        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.KeyDown += OnKeyDown;
        this.Unloaded += (_, _) => _timer.Stop();

        _timer.Tick += (_, _) => Tick();
        _timer.Interval = TimeSpan.FromMilliseconds(24);
        _timer.Start();
        ShowStartOverlay();
    }

    // ---------- UI ----------
    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _scoreText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#F2F2F2"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_scoreText);

        var restart = new Button
        {
            Content = Localization.Pick("重新开局", "Restart"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#3A3A4A"),
            Foreground = Brushes.White,
            CornerRadius = new CornerRadius(4)
        };
        restart.Click += (_, _) => StartGame();
        header.Children.Add(restart);
        root.Children.Add(header);

        _canvas = new Canvas
        {
            Width = CanvasWidth,
            Height = CanvasHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Brush.Parse("#2A2F42"),
            ClipToBounds = true
        };
        _canvas.PointerPressed += (_, _) => { this.Focus(); Fire(); };
        _canvas.Tapped += (_, _) => Fire();
        _canvas.PointerMoved += OnPointerMoved;

        _stage = new Grid 
        { 
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Brushes.Transparent 
        };
        _stage.Children.Add(_canvas);

        // 覆盖层（开始 / 失败 / 通关）
        _overlay = new Border
        {
            Width = CanvasWidth,
            Height = CanvasHeight,
            Background = Brush.Parse("#000000"),
            Opacity = 0.74,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(_overlay, 0);
        Canvas.SetTop(_overlay, 0);
        var grid = new Grid();
        var stack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _overlayTitle = new TextBlock
        {
            FontSize = 20,
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.White,
            TextAlignment = TextAlignment.Center
        };
        _overlaySub = new TextBlock
        {
            FontSize = 13,
            Foreground = Brush.Parse("#CFCFCF"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        _overlayBtn = new Button
        {
            FontSize = 13,
            Padding = new Thickness(18, 6),
            Background = Brush.Parse("#2E7D32"),
            Foreground = Brushes.White,
            CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _overlayBtn.Click += (_, _) => StartGame();
        stack.Children.Add(_overlayTitle);
        stack.Children.Add(_overlaySub);
        stack.Children.Add(_overlayBtn);
        grid.Children.Add(stack);
        _overlay.Child = grid;
        _stage.Children.Add(_overlay);

        root.Children.Add(_stage);

        _statusText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#9A9A9A"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        root.Children.Add(_statusText);

        Content = root;
    }

    private void ShowStartOverlay()
    {
        _paused = true;
        if (_overlayTitle != null) _overlayTitle.Text = Localization.Pick("泡泡龙 Bubble", "Bubble Shooter");
        if (_overlaySub != null) _overlaySub.Text = Localization.Pick(
            "鼠标 / 方向键瞄准，点击 / 空格发射。\n三粒以上同色相连即消除，悬空泡泡会掉落加分。\n泡泡会缓缓下沉，别让它碰到发射区！",
            "Mouse / arrows to aim, click / Space to shoot.\nMatch 3+ same-color bubbles; floating clusters drop for bonus.\nBubbles slowly descend — don't let them reach the launcher!");
        if (_overlayBtn != null) _overlayBtn.Content = Localization.Pick("开始游戏", "Start Game");
        if (_overlay != null) { _overlay.IsVisible = true; _overlay.IsHitTestVisible = true; }
        Render();
    }

    private void ShowEndOverlay()
    {
        _paused = true;
        var best = _settings.GetBest("bubbleshooter");
        if (_won)
        {
            if (_overlayTitle != null) _overlayTitle.Text = Localization.Pick("通关！", "Cleared!");
            if (_overlaySub != null) _overlaySub.Text = Localization.Pick($"全部消除！得分 {_score}　最高 {best}。", $"All cleared! Score {_score}　Best {best}.");
        }
        else
        {
            if (_overlayTitle != null) _overlayTitle.Text = Localization.Pick("游戏失败", "Game Over");
            if (_overlaySub != null) _overlaySub.Text = Localization.Pick($"泡泡触底！得分 {_score}　最高 {best}。", $"Bubbles reached the bottom! Score {_score}　Best {best}.");
        }
        if (_overlayBtn != null) _overlayBtn.Content = Localization.Pick("重新开始", "Restart");
        if (_overlay != null) { _overlay.IsVisible = true; _overlay.IsHitTestVisible = true; }
    }

    private void StartGame()
    {
        _grid = new int?[Cols, MaxRows];
        for (var r = 0; r < InitialRows; r++)
            for (var c = 0; c < Cols; c++)
                _grid[c, r] = _rnd.Next(Palette.Length);

        _score = 0;
        _combo = 0;
        _over = false;
        _won = false;
        _flying = false;
        _descent = 0;
        _bounce = 0;
        _pops.Clear();
        _falls.Clear();
        _floats.Clear();
        _current = _rnd.Next(Palette.Length);
        _next = _rnd.Next(Palette.Length);
        _aimAngle = 0;

        if (_overlay != null) { _overlay.IsVisible = false; _overlay.IsHitTestVisible = false; }
        _paused = false;
        Render();
    }

    // ---------- 输入 ----------
    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_canvas == null || _paused || _over) return;
        var p = e.GetPosition(_canvas);
        SetAimFromPoint(p.X, p.Y);
        Render();
    }

    private void SetAimFromPoint(double px, double py)
    {
        var dx = px - ShooterX;
        var dy = py - ShooterY;
        if (dy > -2) dy = -2;
        _aimAngle = Math.Atan2(dx, -dy);
        if (_aimAngle < -AimClamp) _aimAngle = -AimClamp;
        if (_aimAngle > AimClamp) _aimAngle = AimClamp;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_paused || _over) return;
        switch (GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.Left: _aimAngle = Math.Max(-AimClamp, _aimAngle - 0.06); Render(); break;
            case Key.Right: _aimAngle = Math.Min(AimClamp, _aimAngle + 0.06); Render(); break;
        }
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key) == Key.Space) Fire();
    }

    private void Fire()
    {
        if (_paused || _over || _flying) return;
        var ux = Math.Sin(_aimAngle);
        var uy = -Math.Cos(_aimAngle);
        _pcolor = _current;
        _px = ShooterX;
        _py = ShooterY;
        _pvx = ux * Speed;
        _pvy = uy * Speed;
        _flying = true;
        AudioManager.PlayLaunch();
        Render();
    }

    // ---------- 主循环 ----------
    private void Tick()
    {
        UpdateEffects();
        if (!_paused && !_over)
        {
            AdvanceDescent();
            if (!_over && _flying) MoveProjectile();
        }
        Render();
    }

    private void AdvanceDescent()
    {
        _descent += DescentSpeed;
        if (_descent >= D)
        {
            _descent -= D;
            ShiftGridDown();
        }
        CheckReachBottom();
    }

    private void ShiftGridDown()
    {
        for (var r = MaxRows - 1; r >= 1; r--)
            for (var c = 0; c < Cols; c++)
                _grid[c, r] = _grid[c, r - 1];
        for (var c = 0; c < Cols; c++)
            _grid[c, 0] = _rnd.Next(Palette.Length);
    }

    private void CheckReachBottom()
    {
        for (var r = 0; r < MaxRows; r++)
            for (var c = 0; c < Cols; c++)
            {
                if (!_grid[c, r].HasValue) continue;
                if (CellCenter(c, r).y + R >= LaunchLineY)
                {
                    EndGame(false);
                    return;
                }
            }
    }

    private void MoveProjectile()
    {
        _px += _pvx;
        _py += _pvy;

        // 左右墙反弹 + 回弹脉冲
        if (_px - R <= 0) { _px = R; _pvx = -_pvx; _bounce = 6; }
        else if (_px + R >= CanvasWidth) { _px = CanvasWidth - R; _pvx = -_pvx; _bounce = 6; }

        if (_bounce > 0) _bounce--;

        // 到达顶部
        if (_py - R <= 0) { Snap(); return; }

        // 与泡泡网格碰撞
        for (var r = 0; r < MaxRows; r++)
            for (var c = 0; c < Cols; c++)
            {
                if (!_grid[c, r].HasValue) continue;
                var (cx, cy) = CellCenter(c, r);
                var ddx = _px - cx;
                var ddy = _py - cy;
                if (ddx * ddx + ddy * ddy < D * D) { Snap(); return; }
            }

        // 触底仍未撞到（接近发射区）—— 发射后球始终向上飞，正常情况下不会回落到发射区；
        // 仅作安全兜底：仅当球向下回落并触及发射台时吸附（正常游玩几乎不会触发）。
        // 注意：不能用 LaunchLineY 判断，发射点 ShooterY 本就低于 LaunchLineY，
        // 否则会在第一帧被误判为"触底"而瞬间吸附，导致球根本飞不出去。
        if (_pvy > 0 && _py + R >= ShooterY) { Snap(); }
    }

    private void Snap()
    {
        var (c, r) = PixelToCell(_px, _py);

        var candidates = new List<(int c, int r)> { (c, r) };
        candidates.AddRange(Neighbors(c, r));

        var best = (-1, -1);
        var bestDist = double.MaxValue;
        foreach (var cell in candidates)
        {
            if (!IsValidCell(cell.c, cell.r) || _grid[cell.c, cell.r].HasValue) continue;
            var (cx, cy) = CellCenter(cell.c, cell.r);
            var d = (_px - cx) * (_px - cx) + (_py - cy) * (_py - cy);
            if (d < bestDist) { bestDist = d; best = cell; }
        }

        if (best == (-1, -1))
        {
            for (var rr = 0; rr < MaxRows; rr++)
                for (var cc = 0; cc < Cols; cc++)
                {
                    if (_grid[cc, rr].HasValue) continue;
                    var (cx, cy) = CellCenter(cc, rr);
                    var d = (_px - cx) * (_px - cx) + (_py - cy) * (_py - cy);
                    if (d < bestDist) { bestDist = d; best = (cc, rr); }
                }
        }

        if (best != (-1, -1))
        {
            _grid[best.Item1, best.Item2] = _pcolor;
            Resolve(best.Item1, best.Item2);
        }

        _flying = false;
        _current = _next;
        _next = _rnd.Next(Palette.Length);
        CheckReachBottom();
    }

    private void Resolve(int c, int r)
    {
        var group = FloodSameColor(c, r);
        if (group.Count >= 3)
        {
            _combo++;
            var popped = group.Count;
            // 消除闪光
            foreach (var g in group)
            {
                var (cx, cy) = CellCenter(g.c, g.r);
                _pops.Add((cx, cy, 0));
                _grid[g.c, g.r] = null;
            }

            var dropped = DropDisconnected();
            var gained = popped * 10 * _combo + dropped * 20 * _combo;
            _score += gained;

            // 飘分文字（在消除簇中心）
            var (mx, my) = ClusterCenter(group);
            _floats.Add((Localization.Pick($"+{gained}", $"+{gained}"), mx, my, 0));

            AudioManager.PlayPop();

            if (CountOccupied() == 0)
            {
                EndGame(true);
                return;
            }
        }
        else
        {
            _combo = 0;
        }

        CheckReachBottom();
    }

    private void EndGame(bool won)
    {
        _won = won;
        _over = true;
        _flying = false;
        if (_settings.UpdateBest("bubbleshooter", _score))
            _settings.Save();
        ShowEndOverlay();
    }

    private HashSet<(int c, int r)> FloodSameColor(int c, int r)
    {
        var target = _grid[c, r]!.Value;
        var group = new HashSet<(int c, int r)>();
        var st = new Stack<(int c, int r)>();
        st.Push((c, r));
        while (st.Count > 0)
        {
            var (cc, rr) = st.Pop();
            if (!group.Add((cc, rr))) continue;
            foreach (var n in Neighbors(cc, rr))
            {
                if (IsValidCell(n.c, n.r) && _grid[n.c, n.r].HasValue &&
                    _grid[n.c, n.r]!.Value == target && !group.Contains(n))
                    st.Push(n);
            }
        }
        return group;
    }

    private int DropDisconnected()
    {
        var reached = new HashSet<(int c, int r)>();
        var st = new Stack<(int c, int r)>();
        for (var c = 0; c < Cols; c++)
            if (_grid[c, 0].HasValue) st.Push((c, 0));

        while (st.Count > 0)
        {
            var (cc, rr) = st.Pop();
            if (!reached.Add((cc, rr))) continue;
            if (!IsValidCell(cc, rr) || !_grid[cc, rr].HasValue) continue;
            foreach (var n in Neighbors(cc, rr))
                if (IsValidCell(n.c, n.r) && _grid[n.c, n.r].HasValue && !reached.Contains(n))
                    st.Push(n);
        }

        var dropped = 0;
        for (var r = 0; r < MaxRows; r++)
            for (var c = 0; c < Cols; c++)
            {
                if (_grid[c, r].HasValue && !reached.Contains((c, r)))
                {
                    var (cx, cy) = CellCenter(c, r);
                    _falls.Add((_grid[c, r]!.Value, cx, cy, 1.5, 0));
                    _grid[c, r] = null;
                    dropped++;
                }
            }
        return dropped;
    }

    private int CountOccupied()
    {
        var n = 0;
        for (var r = 0; r < MaxRows; r++)
            for (var c = 0; c < Cols; c++)
                if (_grid[c, r].HasValue) n++;
        return n;
    }

    private (double x, double y) ClusterCenter(HashSet<(int c, int r)> group)
    {
        double sx = 0, sy = 0;
        foreach (var g in group)
        {
            var (cx, cy) = CellCenter(g.c, g.r);
            sx += cx; sy += cy;
        }
        return (sx / group.Count, sy / group.Count);
    }

    // ---------- 网格几何 ----------
    private bool IsValidCell(int c, int r)
    {
        if (r < 0 || r >= MaxRows) return false;
        return c >= 0 && c < Cols;
    }

    private List<(int c, int r)> Neighbors(int c, int r)
    {
        var list = new List<(int c, int r)>();
        void Add(int cc, int rr) { if (IsValidCell(cc, rr)) list.Add((cc, rr)); }

        if (r % 2 == 0)
        {
            Add(c - 1, r); Add(c + 1, r);
            Add(c - 1, r - 1); Add(c, r - 1);
            Add(c - 1, r + 1); Add(c, r + 1);
        }
        else
        {
            Add(c - 1, r); Add(c + 1, r);
            Add(c, r - 1); Add(c + 1, r - 1);
            Add(c, r + 1); Add(c + 1, r + 1);
        }
        return list;
    }

    private (double x, double y) CellCenter(int c, int r)
    {
        var cx = (r % 2 == 0) ? c * D + R : c * D + 2 * R;
        var cy = r * D + R + _descent;
        return (cx, cy);
    }

    private (int c, int r) PixelToCell(double px, double py)
    {
        var r = (int)Math.Round((py - R - _descent) / D);
        r = Math.Max(0, Math.Min(MaxRows - 1, r));
        int c;
        if (r % 2 == 0)
            c = (int)Math.Round((px - R) / D);
        else
            c = (int)Math.Round((px - 2 * R) / D);
        c = Math.Max(0, Math.Min(Cols - 1, c));
        return (c, r);
    }

    // ---------- 特效 ----------
    private void UpdateEffects()
    {
        for (var i = _pops.Count - 1; i >= 0; i--)
        {
            var (x, y, age) = _pops[i];
            if (age >= 12) _pops.RemoveAt(i);
            else _pops[i] = (x, y, age + 1);
        }
        for (var i = _falls.Count - 1; i >= 0; i--)
        {
            var (col, x, y, vy, age) = _falls[i];
            var ny = y + vy;
            var nvy = vy + 0.4;
            if (ny > CanvasHeight + 20) _falls.RemoveAt(i);
            else _falls[i] = (col, x, ny, nvy, age + 1);
        }
        for (var i = _floats.Count - 1; i >= 0; i--)
        {
            var (t, x, y, age) = _floats[i];
            var ny = y - 0.7;
            if (age >= 36) _floats.RemoveAt(i);
            else _floats[i] = (t, x, ny, age + 1);
        }
    }

    private Ellipse MakeBubble(double cx, double cy, IBrush fill, double scale = 1)
    {
        var rad = (R - 1) * scale;
        var e = new Ellipse
        {
            Width = 2 * rad,
            Height = 2 * rad,
            Fill = fill
        };
        if (Math.Abs(scale - 1) > 0.001)
        {
            e.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
            e.RenderTransform = new ScaleTransform(scale, scale);
        }
        Canvas.SetLeft(e, cx - rad);
        Canvas.SetTop(e, cy - rad);
        return e;
    }

    // ---------- 渲染 ----------
    private void Render()
    {
        if (_canvas == null) return;
        _canvas.Children.Clear();

        // 发射区分隔线
        _canvas.Children.Add(new Line
        {
            StartPoint = new Point(0, LaunchLineY),
            EndPoint = new Point(CanvasWidth, LaunchLineY),
            Stroke = Brush.Parse("#5A6180"),
            StrokeThickness = 1,
            Opacity = 0.6
        });

        // 网格泡泡
        for (var r = 0; r < MaxRows; r++)
            for (var c = 0; c < Cols; c++)
            {
                if (!_grid[c, r].HasValue) continue;
                var (cx, cy) = CellCenter(c, r);
                _canvas.Children.Add(MakeBubble(cx, cy, Palette[_grid[c, r]!.Value]));
            }

        // 掉落中的泡泡
        foreach (var (col, x, y, _, age) in _falls)
        {
            var b = MakeBubble(x, y, Palette[col]);
            b.Opacity = Math.Max(0, 1 - age / 40.0);
            _canvas.Children.Add(b);
        }

        // 消除闪光
        foreach (var (x, y, age) in _pops)
        {
            var p = age / 12.0;
            var rad = R + p * 10;
            var e = new Ellipse
            {
                Width = 2 * rad,
                Height = 2 * rad,
                Fill = Brushes.White,
                Opacity = 1 - p
            };
            Canvas.SetLeft(e, x - rad);
            Canvas.SetTop(e, y - rad);
            _canvas.Children.Add(e);
        }

        // 飘分文字
        foreach (var (t, x, y, age) in _floats)
        {
            var tb = new TextBlock
            {
                Text = t,
                FontSize = 13,
                FontWeight = FontWeight.Bold,
                Foreground = Brush.Parse("#FFE08A"),
                TextAlignment = TextAlignment.Center
            };
            tb.Opacity = Math.Max(0, 1 - age / 36.0);
            Canvas.SetLeft(tb, x - 14);
            Canvas.SetTop(tb, y - 8);
            _canvas.Children.Add(tb);
        }

        // 瞄准线（带一次反弹的虚线点）
        if (!_flying && !_paused && !_over)
        {
            var ux = Math.Sin(_aimAngle);
            var uy = -Math.Cos(_aimAngle);
            var x = ShooterX; var y = ShooterY;
            for (var i = 0; i < 220; i++)
            {
                x += ux * 6; y += uy * 6;
                if (x - R <= 0) { x = R; ux = -ux; }
                else if (x + R >= CanvasWidth) { x = CanvasWidth - R; ux = -ux; }
                if (y - R <= 0) break;
                var hit = false;
                for (var r = 0; r < MaxRows && !hit; r++)
                    for (var c = 0; c < Cols && !hit; c++)
                    {
                        if (!_grid[c, r].HasValue) continue;
                        var (cx, cy) = CellCenter(c, r);
                        var ddx = x - cx;
                        var ddy = y - cy;
                        if (ddx * ddx + ddy * ddy < D * D) hit = true;
                    }
                if (hit) break;
                if (i % 4 == 0)
                {
                    var dot = new Ellipse { Width = 4, Height = 4, Fill = Brushes.White, Opacity = 0.5 };
                    Canvas.SetLeft(dot, x - 2);
                    Canvas.SetTop(dot, y - 2);
                    _canvas.Children.Add(dot);
                }
            }
        }

        // 发射台底座
        _canvas.Children.Add(new Ellipse
        {
            Width = 24,
            Height = 24,
            Fill = Brush.Parse("#90A4AE"),
            Opacity = 0.65
        });
        Canvas.SetLeft(_canvas.Children[^1], ShooterX - 12);
        Canvas.SetTop(_canvas.Children[^1], ShooterY - 12);

        // 当前 / 飞行泡泡
        if (!_flying)
            _canvas.Children.Add(MakeBubble(ShooterX, ShooterY, Palette[_current]));
        else
        {
            var scale = _bounce > 0 ? 1 + 0.35 * (_bounce / 6.0) : 1;
            _canvas.Children.Add(MakeBubble(_px, _py, Palette[_pcolor], scale));
        }

        // 下一个预览
        _canvas.Children.Add(MakeBubble(CanvasWidth - 16, 16, Palette[_next], 0.8));
        var nextLabel = new TextBlock
        {
            Text = Localization.Pick("下一个", "Next"),
            FontSize = 9,
            Foreground = Brush.Parse("#CFD8DC")
        };
        Canvas.SetLeft(nextLabel, CanvasWidth - 40);
        Canvas.SetTop(nextLabel, 4);
        _canvas.Children.Add(nextLabel);

        // 文本
        var remaining = CountOccupied();
        var best = _settings.GetBest("bubbleshooter");
        if (_scoreText != null)
            _scoreText.Text = Localization.Pick(
                $"得分 {_score}　剩余 {remaining}　最高 {best}",
                $"Score {_score}  Left {remaining}  Best {best}");

        if (_statusText != null && !_paused && !_over)
        {
            _statusText.Text = _combo >= 2
                ? Localization.Pick($"连击 x{_combo}！继续消除拿更高分。", $"Combo x{_combo}! Keep popping for bigger bonuses.")
                : Localization.Pick("鼠标 / ← → 瞄准，点击 / 空格发射。三连同色消除，悬空掉落加分。",
                    "Mouse / ← → to aim, click / Space to shoot. Match 3 to pop; floating drops give bonus.");
        }
    }
}
