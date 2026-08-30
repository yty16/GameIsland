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
using System.Collections.Generic;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-002D-4AAA-8AAA-00000000002D",
    "Pool 台球",
    description: "白球撞色球进袋的简易台球 / Simple pool: pocket the colored balls with the cue ball")]
public class PoolComponent : ComponentBase
{
    // 桌面坐标与几何常量
    private const double W = 380;
    private const double H = 210;
    private const double Inset = 12;          // 库边内缩
    private const double BallR = 8;           // 球半径
    private const double PocketR = 14;        // 袋口半径
    private const double Friction = 0.987;    // 每帧摩擦
    private const double StopSpeed = 0.06;    // 视为静止的速度阈值
    private const double DefaultLaunch = 11;  // 默认发球最大速度
    private const double MinLaunch = 4;       // 球速滑块下限
    private const double MaxLaunch = 18;      // 球速滑块上限
    private const double MaxDrag = 130;       // 拖动映射的最大像素
    private const string SettingsKey = "pool";

    private class Ball
    {
        public double X, Y, Vx, Vy;
        public IBrush Fill = Brushes.White;
        public bool IsCue;
        public bool Active = true;
    }

    private readonly DispatcherTimer _timer = new();
    private readonly GameSettings _settings = GameSettings.Load();
    private readonly Canvas _canvas = new();
    private readonly List<Ball> _balls = new();
    private readonly List<(double X, double Y)> _pockets = new();

    private TextBlock? _scoreText;
    private TextBlock? _statusText;

    private bool _aiming;          // 鼠标拖拽瞄准中
    private Point _dragPoint;      // 当前拖拽点(相对画布)
    private double _aimAngle = 0;  // 键盘瞄准角度(向右为 0)
    private double _maxSpeed = DefaultLaunch;  // 当前发球最大速度（滑块可调）
    private double _aimPower = DefaultLaunch * 0.6;
    private bool _showKeyAim;      // 显示键盘瞄准线
    private int _score;
    private bool _won;

    public PoolComponent()
    {
        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
        this.Unloaded += (s, e) => _timer.Stop();
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        _timer.Interval = TimeSpan.FromMilliseconds(25);
        _timer.Tick += (_, _) => Tick();
        SetupPockets();
        ResetGame();
        _timer.Start();
    }

    private void SetupPockets()
    {
        _pockets.Clear();
        _pockets.Add((Inset, Inset));
        _pockets.Add((W - Inset, Inset));
        _pockets.Add((Inset, H - Inset));
        _pockets.Add((W - Inset, H - Inset));
        _pockets.Add((W / 2, Inset));
        _pockets.Add((W / 2, H - Inset));
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _scoreText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_scoreText);

        var restart = new Button
        {
            Content = Localization.Pick("重开", "Restart"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        restart.Click += (_, _) => ResetGame();
        header.Children.Add(restart);
        root.Children.Add(header);

        // 球速调节滑块
        var speedRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(0, 2, 0, 0)
        };
        speedRow.Children.Add(new TextBlock
        {
            Text = Localization.Pick("球速", "Speed"),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center
        });
        var speedSlider = new Slider
        {
            Minimum = MinLaunch,
            Maximum = MaxLaunch,
            Value = _maxSpeed,
            Width = 160,
            VerticalAlignment = VerticalAlignment.Center
        };
        var speedValue = new TextBlock
        {
            Text = _maxSpeed.ToString("F0"),
            FontSize = 12,
            Foreground = Brush.Parse("#666666"),
            VerticalAlignment = VerticalAlignment.Center,
            Width = 24
        };
        speedSlider.ValueChanged += (_, _) =>
        {
            _maxSpeed = speedSlider.Value;
            speedValue.Text = _maxSpeed.ToString("F0");
            if (_aimPower > _maxSpeed) _aimPower = _maxSpeed;
            if (!AnyMoving()) Render();
        };
        speedRow.Children.Add(speedSlider);
        speedRow.Children.Add(speedValue);
        root.Children.Add(speedRow);

        _canvas.Width = W;
        _canvas.Height = H;
        _canvas.HorizontalAlignment = HorizontalAlignment.Center;
        _canvas.Background = Brush.Parse("#0B6E2D");
        _canvas.ClipToBounds = true;
        _canvas.PointerPressed += OnPointerPressed;
        _canvas.PointerMoved += OnPointerMoved;
        _canvas.PointerReleased += OnPointerReleased;
        root.Children.Add(_canvas);

        _statusText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#888888"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        root.Children.Add(_statusText);

        Content = root;
    }

    private void ResetGame()
    {
        _balls.Clear();
        _score = 0;
        _won = false;
        _aiming = false;
        _showKeyAim = false;
        _aimAngle = 0;
        _aimPower = DefaultLaunch * 0.6;

        // 白球(球杆球)
        _balls.Add(new Ball
        {
            X = W * 0.25,
            Y = H / 2,
            Fill = Brushes.White,
            IsCue = true
        });

        // 三角架 6 个彩球
        var rx = W * 0.66;
        var s = 2 * BallR + 2;
        var gap = s * 0.866;
        var colors = new[]
        {
            "#E53935", "#FDD835", "#1E88E5",
            "#FB8C00", "#8E24AA", "#43A047"
        };
        var pts = new (double x, double y)[]
        {
            (rx, H / 2),
            (rx + gap, H / 2 - s / 2), (rx + gap, H / 2 + s / 2),
            (rx + 2 * gap, H / 2 - s), (rx + 2 * gap, H / 2), (rx + 2 * gap, H / 2 + s)
        };
        for (var i = 0; i < pts.Length; i++)
            _balls.Add(new Ball { X = pts[i].x, Y = pts[i].y, Fill = Brush.Parse(colors[i]) });

        Render();
    }

    // ---- 指针瞄准 ----
    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        this.Focus();
        if (AnyMoving() || _won) return;
        var cue = CueBall();
        if (cue == null) return;
        var p = e.GetPosition(_canvas);
        var dx = p.X - cue.X;
        var dy = p.Y - cue.Y;
        if (dx * dx + dy * dy <= (BallR * 3) * (BallR * 3))
        {
            _aiming = true;
            _dragPoint = p;
            e.Pointer.Capture(_canvas);
            Render();
        }
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_aiming) return;
        _dragPoint = e.GetPosition(_canvas);
        Render();
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_aiming) return;
        _aiming = false;
        e.Pointer.Capture(null);
        var cue = CueBall();
        if (cue != null)
        {
            var dx = _dragPoint.X - cue.X;
            var dy = _dragPoint.Y - cue.Y;
            var len = Math.Sqrt(dx * dx + dy * dy);
            if (len > 2)
            {
                var power = Math.Min(len, MaxDrag) / MaxDrag * _maxSpeed;
                cue.Vx = dx / len * power;
                cue.Vy = dy / len * power;
                AudioManager.PlayFlap();
            }
        }
        Render();
    }

    // ---- 键盘微调 ----
    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (_won) return;
        switch (GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.Left: _aimAngle -= 0.08; _showKeyAim = true; Render(); break;
            case Key.Right: _aimAngle += 0.08; _showKeyAim = true; Render(); break;
            case Key.Up: _aimPower = Math.Min(_maxSpeed, _aimPower + 0.6); _showKeyAim = true; Render(); break;
            case Key.Down: _aimPower = Math.Max(1, _aimPower - 0.6); _showKeyAim = true; Render(); break;
            case Key.Space:
                if (!AnyMoving())
                {
                    var cue = CueBall();
                    if (cue != null)
                    {
                        cue.Vx = Math.Cos(_aimAngle) * _aimPower;
                        cue.Vy = Math.Sin(_aimAngle) * _aimPower;
                        AudioManager.PlayFlap();
                    }
                }
                break;
        }
    }

    // ---- 物理推进 ----
    private void Tick()
    {
        if (_won) return;
        var moving = false;

        foreach (var b in _balls)
        {
            if (!b.Active) continue;
            b.X += b.Vx;
            b.Y += b.Vy;
            b.Vx *= Friction;
            b.Vy *= Friction;

            // 进袋判定
            foreach (var pk in _pockets)
            {
                var dx = b.X - pk.X;
                var dy = b.Y - pk.Y;
                if (dx * dx + dy * dy <= PocketR * PocketR)
                {
                    Pocket(b);
                    break;
                }
            }
            if (!b.Active) continue;

            // 库边反弹
            if (b.X < Inset + BallR) { b.X = Inset + BallR; b.Vx = Math.Abs(b.Vx); }
            else if (b.X > W - Inset - BallR) { b.X = W - Inset - BallR; b.Vx = -Math.Abs(b.Vx); }
            if (b.Y < Inset + BallR) { b.Y = Inset + BallR; b.Vy = Math.Abs(b.Vy); }
            else if (b.Y > H - Inset - BallR) { b.Y = H - Inset - BallR; b.Vy = -Math.Abs(b.Vy); }

            if (b.Vx * b.Vx + b.Vy * b.Vy > StopSpeed * StopSpeed) moving = true;
            else { b.Vx = 0; b.Vy = 0; }
        }

        // 球-球碰撞
        for (var i = 0; i < _balls.Count; i++)
        {
            if (!_balls[i].Active) continue;
            for (var j = i + 1; j < _balls.Count; j++)
            {
                if (!_balls[j].Active) continue;
                ResolveCollision(_balls[i], _balls[j]);
            }
        }

        if (!moving && _balls.Exists(b => b.Active && (b.Vx != 0 || b.Vy != 0)))
        {
            // 安全兜底：全部清零
            foreach (var b in _balls) { b.Vx = 0; b.Vy = 0; }
        }

        Render();
    }

    private void ResolveCollision(Ball a, Ball b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist <= 0 || dist >= 2 * BallR) return;

        var nx = dx / dist;
        var ny = dy / dist;

        // 分离重叠
        var overlap = (2 * BallR - dist) / 2;
        a.X -= nx * overlap; a.Y -= ny * overlap;
        b.X += nx * overlap; b.Y += ny * overlap;

        // 等质量弹性碰撞：沿法线交换速度分量
        var p = (a.Vx - b.Vx) * nx + (a.Vy - b.Vy) * ny;
        if (p > 0)
        {
            a.Vx -= p * nx; a.Vy -= p * ny;
            b.Vx += p * nx; b.Vy += p * ny;
        }
    }

    private void Pocket(Ball b)
    {
        if (b.IsCue)
        {
            // 白球进袋：复位到无球遮挡的位置
            b.Active = true;
            b.Vx = 0; b.Vy = 0;
            var pos = FindEmptyCuePosition();
            b.X = pos.x; b.Y = pos.y;
        }
        else
        {
            b.Active = false;
            b.Vx = 0; b.Vy = 0;
            _score++;
            AudioManager.PlayScore();
            if (_score > _settings.GetBest(SettingsKey))
            {
                _settings.UpdateBest(SettingsKey, _score);
                _settings.Save();
            }
            if (_balls.FindAll(x => !x.IsCue && x.Active).Count == 0)
            {
                _won = true;
                _statusText!.Text = Localization.Pick($"全部清台！最终得分 {_score}。点击「重开」再来一局。", $"Table cleared! Final score {_score}. Tap 'Restart' for a new game.");
            }
        }
    }

    private Ball? CueBall() => _balls.Find(b => b.IsCue && b.Active);
    private bool AnyMoving() => _balls.Exists(b => b.Active && (b.Vx != 0 || b.Vy != 0));

    /// <summary>为白球找一个不与其它球重叠的复位位置（优先默认开球点，被占则螺旋搜索附近空位）。</summary>
    private (double x, double y) FindEmptyCuePosition()
    {
        var defaultX = W * 0.25;
        var defaultY = H / 2;
        if (!IsOccupied(defaultX, defaultY)) return (defaultX, defaultY);

        // 螺旋搜索：从默认点向外扩展，步长 = 球直径 + 小间隙
        var step = 2 * BallR + 2;
        for (var r = step; r <= W * 0.4; r += step)
        {
            for (var angle = 0.0; angle < 2 * Math.PI; angle += Math.PI / 6)
            {
                var x = defaultX + r * Math.Cos(angle);
                var y = defaultY + r * Math.Sin(angle);
                // 限制在库边内
                x = Math.Clamp(x, Inset + BallR + 1, W - Inset - BallR - 1);
                y = Math.Clamp(y, Inset + BallR + 1, H - Inset - BallR - 1);
                if (!IsOccupied(x, y)) return (x, y);
            }
        }
        // 极端情况：找不到空位（理论上不会），返回默认位置
        return (defaultX, defaultY);
    }

    private bool IsOccupied(double x, double y)
    {
        foreach (var b in _balls)
        {
            if (!b.Active || b.IsCue) continue;
            var dx = b.X - x; var dy = b.Y - y;
            if (dx * dx + dy * dy < (2.2 * BallR) * (2.2 * BallR)) return true;
        }
        return false;
    }

    // ---- 渲染 ----
    private void Render()
    {
        _canvas.Children.Clear();

        // 库边
        var cushion = new Rectangle
        {
            Width = W,
            Height = H,
            Stroke = Brush.Parse("#5D4037"),
            StrokeThickness = Inset,
            Fill = null
        };
        Canvas.SetLeft(cushion, 0);
        Canvas.SetTop(cushion, 0);
        _canvas.Children.Add(cushion);

        // 袋口
        foreach (var pk in _pockets)
        {
            var hole = new Ellipse
            {
                Width = PocketR * 2,
                Height = PocketR * 2,
                Fill = Brush.Parse("#111111")
            };
            Canvas.SetLeft(hole, pk.X - PocketR);
            Canvas.SetTop(hole, pk.Y - PocketR);
            _canvas.Children.Add(hole);
        }

        // 瞄准线
        DrawAim();

        // 球
        foreach (var b in _balls)
        {
            if (!b.Active) continue;
            var e = new Ellipse
            {
                Width = BallR * 2,
                Height = BallR * 2,
                Fill = b.Fill,
                Stroke = Brush.Parse("#000000"),
                StrokeThickness = 0.5
            };
            Canvas.SetLeft(e, b.X - BallR);
            Canvas.SetTop(e, b.Y - BallR);
            _canvas.Children.Add(e);
        }

        if (_scoreText != null)
            _scoreText.Text = Localization.Pick($"得分: {_score}  (最高 {_settings.GetBest(SettingsKey)})", $"Score: {_score}  (Best: {_settings.GetBest(SettingsKey)})");
        if (_statusText != null && !_won)
            _statusText.Text = AnyMoving()
                ? Localization.Pick("球运动中…", "Balls moving…")
                : Localization.Pick("在白球上按住拖动瞄准并蓄力，松开击球；也可用方向键调角度、空格击球。下方滑块可调发球速度。", "Press and drag on the cue ball to aim and charge, release to shoot; arrow keys adjust angle, Space to shoot. Use the slider below to set ball speed.");
    }

    private void DrawAim()
    {
        var cue = CueBall();
        if (cue == null) return;

        if (_aiming)
        {
            var dx = _dragPoint.X - cue.X;
            var dy = _dragPoint.Y - cue.Y;
            var len = Math.Min(Math.Sqrt(dx * dx + dy * dy), MaxDrag);
            if (len > 2)
            {
                var nx = dx / Math.Sqrt(dx * dx + dy * dy);
                var ny = dy / Math.Sqrt(dx * dx + dy * dy);
                var line = new Line
                {
                    StartPoint = new Point(cue.X, cue.Y),
                    EndPoint = new Point(cue.X + nx * len, cue.Y + ny * len),
                    Stroke = Brush.Parse("#FFEB3B"),
                    StrokeThickness = 2
                };
                _canvas.Children.Add(line);
            }
        }
        else if (_showKeyAim && !AnyMoving() && !_won)
        {
            var len = (_aimPower / _maxSpeed) * MaxDrag;
            var line = new Line
            {
                StartPoint = new Point(cue.X, cue.Y),
                EndPoint = new Point(cue.X + Math.Cos(_aimAngle) * len, cue.Y + Math.Sin(_aimAngle) * len),
                Stroke = Brush.Parse("#FFEB3B"),
                StrokeThickness = 2,
                StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 4, 3 }
            };
            _canvas.Children.Add(line);
        }
    }
}
