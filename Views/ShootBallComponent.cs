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
using GameIsland.Helpers;
using GameIsland.Models;
using System;
using System.Collections.Generic;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-000C-4AAA-8AAA-00000000000C",
    "Basketball 投篮",
    description: "拖动蓄力投篮进移动篮筐，5 次机会比拼最高分 / Drag to charge and shoot into the moving hoop; 5 shots, beat your best")]
public class ShootBallComponent : ComponentBase
{
    // 横向画布
    private const double W = 400;
    private const double H = 300;
    private const double BallR = 9;

    // 底部固定发射点
    private const double LaunchX = W / 2;
    private const double LaunchY = H - 26;

    // 篮筐（顶部，左右匀速移动）
    private const double RimY = 92;
    private const double RimHalf = 22;
    private const double BasketMinX = RimHalf + 10;
    private const double BasketMaxX = W - RimHalf - 10;

    // 物理（抛物线）
    private const double Gravity = 0.16;     // 每帧竖直加速度 px/帧^2
    private const double MinSpeed = 5.0;      // 力度 0% 对应初速
    private const double MaxSpeed = 10.0;     // 力度 100% 对应初速（封顶避免冲出顶部，保证可玩）
    private const double MaxDragPx = 140;     // 拖拽到此距离即满力
    private const int FlightTimeout = 520;    // 飞行安全帧上限，防止无限弹跳

    // 规则
    private const int ShotsTotal = 5;
    private const int PointsPerBasket = 2;
    private const string SettingsKey = "basket";

    // 计时
    private const int TickMs = 16;

    // HUD
    private const double PowerTrackW = 200;

    private readonly DispatcherTimer _timer = new();
    private readonly GameSettings _settings = GameSettings.Load();

    // 篮筐状态
    private double _basketX = W / 2;
    private int _basketDir = 1;

    // 篮球状态
    private double _ballX = LaunchX;
    private double _ballY = LaunchY;
    private double _ballVx;
    private double _ballVy;
    private bool _flying;
    private int _flightTicks;

    // 瞄准 / 蓄力
    private double _angle;        // 与竖直向上夹角（度），负为左
    private double _power;        // 0..100
    private bool _aiming;
    private Point _lastDrag;

    private int _score;
    private int _shotsLeft = ShotsTotal;
    private bool _started;
    private bool _gameOver;

    // 特效
    private readonly List<Point> _trail = new();
    private readonly List<(string text, double x, double y, int age, string color)> _floats = new();
    private int _flashAge;

    // UI
    private Canvas? _canvas;
    private Border? _overlay;
    private TextBlock? _overlayTitle;
    private TextBlock? _overlaySub;
    private Button? _overlayBtn;
    private TextBlock? _scoreText;
    private TextBlock? _statusText;
    private Rectangle? _powerFill;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        _timer.Interval = TimeSpan.FromMilliseconds(TickMs);
        _timer.Tick += (_, _) => Tick();
        this.Unloaded += (_, _) => _timer.Stop();
        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        ShowStartOverlay();
        _timer.Start();
    }

    // ---------- UI ----------
    private void BuildUI()
    {
        var root = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(8),
            HorizontalAlignment = HorizontalAlignment.Center
        };

        // 顶栏：得分 / 最高 / 剩余 + 重新开局
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center };
        _scoreText = new TextBlock
        {
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#212529"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_scoreText);

        var restart = new Button
        {
            Content = Localization.Pick("重新开局", "Restart"),
            FontSize = 11,
            Padding = new Thickness(8, 3),
            Background = Brush.Parse("#E9ECEF"),
            Foreground = Brush.Parse("#212529"),
            CornerRadius = new CornerRadius(5)
        };
        restart.Click += (_, _) => NewGame();
        header.Children.Add(restart);
        root.Children.Add(header);

        // 蓄力进度条
        var pwRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        pwRow.Children.Add(new TextBlock
        {
            Text = Localization.Pick("力度", "Power"),
            FontSize = 12,
            Foreground = Brush.Parse("#868E96"),
            VerticalAlignment = VerticalAlignment.Center
        });
        var powerTrack = new Border
        {
            Width = PowerTrackW,
            Height = 12,
            CornerRadius = new CornerRadius(6),
            Background = Brush.Parse("#E9ECEF"),
            VerticalAlignment = VerticalAlignment.Center,
            ClipToBounds = true
        };
        _powerFill = new Rectangle
        {
            Height = 12,
            Width = 0,
            Fill = Brush.Parse("#E8590C"),
            HorizontalAlignment = HorizontalAlignment.Left,
            RadiusX = 6,
            RadiusY = 6
        };
        powerTrack.Child = _powerFill;
        pwRow.Children.Add(powerTrack);
        root.Children.Add(pwRow);

        // 画布 + 弹窗层
        var grid = new Grid
        {
            Width = W,
            Height = H,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _canvas = new Canvas
        {
            Width = W,
            Height = H,
            Background = Brush.Parse("#F4F6F8"),
            ClipToBounds = true
        };
        _canvas.PointerPressed += OnPointerPressed;
        _canvas.PointerMoved += OnPointerMoved;
        _canvas.PointerReleased += OnPointerReleased;
        _canvas.PointerExited += (_, _) =>
        {
            if (_aiming)
            {
                _aiming = false;
                Render();
            }
        };
        grid.Children.Add(_canvas);

        _overlay = MakeOverlay();
        grid.Children.Add(_overlay);
        root.Children.Add(grid);

        _statusText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#868E96"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center,
            MaxWidth = W
        };
        root.Children.Add(_statusText);

        Content = root;
    }

    private Border MakeOverlay()
    {
        var ov = new Border
        {
            Width = W,
            Height = H,
            Background = Brush.Parse("#0B1E2B"),
            Opacity = 0.82,
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        var g = new Grid();
        var sp = new StackPanel
        {
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(20)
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
            Foreground = Brush.Parse("#CED4DA"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = W - 40
        };
        _overlayBtn = new Button
        {
            FontSize = 14,
            Padding = new Thickness(20, 7),
            Background = Brush.Parse("#E8590C"),
            Foreground = Brushes.White,
            CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _overlayBtn.Click += (_, _) => NewGame();
        sp.Children.Add(_overlayTitle);
        sp.Children.Add(_overlaySub);
        sp.Children.Add(_overlayBtn);
        g.Children.Add(sp);
        ov.Child = g;
        return ov;
    }

    // ---------- 流程 ----------
    private void ShowStartOverlay()
    {
        _started = false;
        _gameOver = false;
        if (_overlayTitle != null)
            _overlayTitle.Text = Localization.Pick("投篮挑战", "Basketball");
        if (_overlaySub != null)
            _overlaySub.Text = Localization.Pick(
                "从底部小球向后（下方）拖拽蓄力，松手让篮球尽量垂直向上飞入移动篮筐；也可用 ←→ 微调、↑↓ 调力度、空格投球。\n篮筐会左右缓慢移动，投进 +2 分，得分越高篮筐越快，5 次机会用尽即结束！",
                "Drag the ball downward to charge, release to lob it UP into the moving hoop; ←→ nudge, ↑↓ power, Space to shoot.\nThe hoop slides slowly left-right; each basket +2. Higher score = faster hoop. 5 shots total!");
        if (_overlayBtn != null)
            _overlayBtn.Content = Localization.Pick("开始游戏", "Start Game");
        if (_overlay != null) _overlay.IsVisible = true;
        ResetBall();
        Render();
    }

    private void NewGame()
    {
        _started = true;
        _gameOver = false;
        _score = 0;
        _shotsLeft = ShotsTotal;
        _basketX = W / 2;
        _basketDir = 1;
        _angle = 0;
        _power = 0;
        _aiming = false;
        _floats.Clear();
        _flashAge = 0;
        ResetBall();
        if (_overlay != null) _overlay.IsVisible = false;
        Render();
    }

    private void ResetBall()
    {
        _ballX = LaunchX;
        _ballY = LaunchY;
        _ballVx = 0;
        _ballVy = 0;
        _flying = false;
        _flightTicks = 0;
        _trail.Clear();
    }

    private void GameOver()
    {
        _gameOver = true;
        ResetBall();
        AudioManager.PlayBasketOver();
        var best = _settings.GetBest(SettingsKey);
        if (_overlayTitle != null)
            _overlayTitle.Text = Localization.Pick("游戏结束", "Game Over");
        if (_overlaySub != null)
            _overlaySub.Text = Localization.Pick(
                $"本局得分 {_score}　历史最高 {best}{( _score >= best && _score > 0 ? "（新纪录!）" : "")}",
                $"Score {_score}　Best {best}{( _score >= best && _score > 0 ? " (New Record!)" : "")}");
        if (_overlayBtn != null)
            _overlayBtn.Content = Localization.Pick("再来一局", "Play Again");
        if (_overlay != null) _overlay.IsVisible = true;
    }

    // ---------- 主循环 ----------
    private void Tick()
    {
        if (_started && !_gameOver)
            MoveBasket();
        if (_flying)
            PhysicsStep();

        UpdateFloats();
        if (_flashAge > 0) _flashAge--;

        Render();
    }

    private void MoveBasket()
    {
        var speed = Math.Clamp(0.6 + _score * 0.05, 0.6, 2.0); // 难度递增（缓慢，保证可投进）
        _basketX += _basketDir * speed;
        if (_basketX <= BasketMinX) { _basketX = BasketMinX; _basketDir = 1; }
        else if (_basketX >= BasketMaxX) { _basketX = BasketMaxX; _basketDir = -1; }
    }

    private void PhysicsStep()
    {
        // 抛物线积分
        _ballVy += Gravity;
        _ballX += _ballVx;
        _ballY += _ballVy;
        _flightTicks++;

        // 飞行轨迹
        _trail.Add(new Point(_ballX, _ballY));
        if (_trail.Count > 20) _trail.RemoveAt(0);

        // 边缘反弹（墙 / 顶，带轻微阻尼，避免无限弹跳）
        if (_ballX < BallR) { _ballX = BallR; _ballVx = Math.Abs(_ballVx) * 0.9; }
        else if (_ballX > W - BallR) { _ballX = W - BallR; _ballVx = -Math.Abs(_ballVx) * 0.9; }
        if (_ballY < BallR) { _ballY = BallR; _ballVy = Math.Abs(_ballVy) * 0.9; }

        // 先判进球（优先级高于筐沿碰撞，避免球从开口穿过时被小柱误弹开）
        CheckScore();
        if (!_flying) return; // 已进球结束
        // 未进球才处理筐沿碰撞
        CheckRimCollision();

        // 落地未进 = 投篮失败
        if (_ballY >= H - BallR)
        {
            _ballY = H - BallR;
            EndShot(false);
            return;
        }
        // 安全兜底：飞行过久强制结束
        if (_flightTicks > FlightTimeout)
            EndShot(false);
    }

    // 篮筐两端小柱碰撞（圆-圆），沿法线反弹并推出
    private bool CheckRimCollision()
    {
        var hit = false;
        foreach (var sign in new[] { -1, 1 })
        {
            var px = _basketX + sign * RimHalf;
            var py = RimY;
            var dx = _ballX - px;
            var dy = _ballY - py;
            var dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist > 0.001 && dist < BallR + 3)
            {
                var nx = dx / dist;
                var ny = dy / dist;
                var vdotn = _ballVx * nx + _ballVy * ny;
                if (vdotn < 0)
                {
                    _ballVx -= 2 * vdotn * nx;
                    _ballVy -= 2 * vdotn * ny;
                }
                var overlap = (BallR + 3) - dist;
                _ballX += nx * overlap;
                _ballY += ny * overlap;
                _ballVx *= 0.7;
                _ballVy *= 0.7;
                hit = true;
            }
        }
        return hit;
    }

    // 球穿过筐口水平线（上升或下落）且穿越点落在开口内 = 进球；
    // 若下落穿过却没进，立即判失败，避免球在场内无意义乱飞拖慢节奏
    private void CheckScore()
    {
        var prevY = _ballY - _ballVy;
        var prevX = _ballX - _ballVx;
        var crossedDown = prevY < RimY && _ballY >= RimY;
        var crossedUp = prevY >= RimY && _ballY < RimY;
        if (!crossedDown && !crossedUp) return;

        // 线性插值求球心恰好穿过 RimY 时的横坐标，避免逐帧位移过大造成漏判/错判
        var dy = _ballY - prevY;
        var t = Math.Abs(dy) < 1e-6 ? 0.0 : (RimY - prevY) / dy;
        t = Math.Clamp(t, 0, 1);
        var crossX = prevX + (_ballX - prevX) * t;

        // 开口半宽内即入筐（球心落在 ±(RimHalf+2) 内），宽容易上手
        if (Math.Abs(crossX - _basketX) <= RimHalf + 2)
            EndShot(true);
        else if (crossedDown)
            EndShot(false); // 下落穿过筐口仍未进 -> 本次投篮结束
    }

    private void EndShot(bool scored)
    {
        _flying = false;
        _trail.Clear();
        _shotsLeft--;

        if (scored)
        {
            _score += PointsPerBasket;
            AudioManager.PlayBasketScore();
            _flashAge = 16;
            SpawnFloat(_basketX, RimY - 6, $"+{PointsPerBasket}", "#E8590C");
            _settings.UpdateBest(SettingsKey, _score);
            _settings.Save();
        }
        else
        {
            AudioManager.PlayDrop();
            SpawnFloat(_ballX, Math.Min(_ballY, H - 30), "MISS", "#868E96");
        }

        if (_shotsLeft <= 0)
            GameOver();
        else
            ResetBall();

        Render();
    }

    // ---------- 发射 ----------
    private void Throw()
    {
        if (!_started || _flying || _gameOver) return;
        if (_power < 5) return;
        var angRad = _angle * Math.PI / 180;
        var speed = MinSpeed + _power / 100 * (MaxSpeed - MinSpeed);
        _ballVx = Math.Sin(angRad) * speed;
        _ballVy = -Math.Cos(angRad) * speed;   // 向上为负
        _ballX = LaunchX;
        _ballY = LaunchY;
        _flying = true;
        _flightTicks = 0;
        _trail.Clear();
        AudioManager.PlayLaunch();
    }

    // ---------- 指针 / 键盘 ----------
    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        this.Focus();
        if (!_started || _flying || _gameOver) return;
        _aiming = true;
        _lastDrag = e.GetPosition(_canvas);
        AudioManager.PlayCharge();
        try { e.Pointer.Capture(_canvas); } catch (Exception) { }
        Render();
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_aiming) return;
        _lastDrag = e.GetPosition(_canvas);
        UpdateAimFromDrag();
        Render();
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_aiming) return;
        _aiming = false;
        try { e.Pointer.Capture(null); } catch (Exception) { }
        UpdateAimFromDrag();
        Render();
        if (_power >= 5) Throw();
    }

    private void UpdateAimFromDrag()
    {
        var vxDir = LaunchX - _lastDrag.X;      // 弹弓式：发射方向 = 从拖拽点指向发射点
        var vyDir = LaunchY - _lastDrag.Y;
        var len = Math.Sqrt(vxDir * vxDir + vyDir * vyDir);
        if (len < 4) { _power = 0; return; }
        var ang = Math.Atan2(vxDir, -vyDir) * 180 / Math.PI;
        _angle = Math.Clamp(ang, -78, 78);
        _power = Math.Clamp(len / MaxDragPx * 100, 0, 100);
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (!_started || _gameOver) return;
        switch (KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.Left: _angle = Math.Clamp(_angle - 2, -78, 78); Render(); break;
            case Key.Right: _angle = Math.Clamp(_angle + 2, -78, 78); Render(); break;
            case Key.Up: _power = Math.Clamp(_power + 3, 0, 100); Render(); break;
            case Key.Down: _power = Math.Clamp(_power - 3, 0, 100); Render(); break;
            case Key.Space: Throw(); break;
        }
    }

    // ---------- 特效 ----------
    private void SpawnFloat(double x, double y, string text, string color)
        => _floats.Add((text, x, y, 0, color));

    private void UpdateFloats()
    {
        for (var i = _floats.Count - 1; i >= 0; i--)
        {
            var f = _floats[i];
            var age = f.age + 1;
            if (age >= 40) _floats.RemoveAt(i);
            else _floats[i] = (f.text, f.x, f.y - age * 0.6, age, f.color);
        }
    }

    private void SimulateTrajectory(out List<Point> pts)
    {
        pts = new List<Point>();
        var angRad = _angle * Math.PI / 180;
        var speed = MinSpeed + _power / 100 * (MaxSpeed - MinSpeed);
        double x = LaunchX, y = LaunchY;
        double vx = Math.Sin(angRad) * speed;
        double vy = -Math.Cos(angRad) * speed;
        for (var i = 0; i < 120; i++)
        {
            vy += Gravity;
            x += vx;
            y += vy;
            if (x < BallR || x > W - BallR || y < BallR)
            {
                pts.Add(new Point(Math.Clamp(x, BallR, W - BallR), Math.Clamp(y, BallR, H)));
                break;
            }
            if (y > H) break;
            if (i % 4 == 0) pts.Add(new Point(x, y));
        }
    }

    // ---------- 渲染 ----------
    private void Render()
    {
        if (_canvas == null) return;
        _canvas.Children.Clear();

        DrawBasket();

        // 进球闪光
        if (_flashAge > 0)
        {
            var fl = new Ellipse
            {
                Width = RimHalf * 2 + 16,
                Height = 30,
                Fill = Brushes.White,
                Opacity = (_flashAge / 16.0) * 0.85
            };
            Canvas.SetLeft(fl, _basketX - RimHalf - 8);
            Canvas.SetTop(fl, RimY - 15);
            _canvas.Children.Add(fl);
        }

        // 瞄准预测轨迹
        if (!_flying && !_gameOver && _started)
        {
            SimulateTrajectory(out var pts);
            if (pts.Count > 1)
            {
                var poly = new Polyline
                {
                    Stroke = Brush.Parse("#495057"),
                    StrokeThickness = 2,
                    Opacity = 0.45,
                    StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 4, 4 }
                };
                poly.Points = new Avalonia.Collections.AvaloniaList<Point>(pts);
                _canvas.Children.Add(poly);
            }
        }

        // 飞行轨迹
        if (_flying && _trail.Count > 1)
        {
            var tpoly = new Polyline
            {
                Stroke = Brush.Parse("#E8590C"),
                StrokeThickness = 3,
                Opacity = 0.35
            };
            tpoly.Points = new Avalonia.Collections.AvaloniaList<Point>(_trail);
            _canvas.Children.Add(tpoly);
        }

        // 篮球
        var bx = _flying ? _ballX : LaunchX;
        var by = _flying ? _ballY : LaunchY;
        var ball = new Ellipse
        {
            Width = BallR * 2,
            Height = BallR * 2,
            Fill = Brush.Parse("#E8590C"),
            Stroke = Brush.Parse("#343A40"),
            StrokeThickness = 1.2
        };
        Canvas.SetLeft(ball, bx - BallR);
        Canvas.SetTop(ball, by - BallR);
        if (!_flying) ball.Cursor = new Cursor(StandardCursorType.Hand);
        _canvas.Children.Add(ball);

        // 发射点标记
        var pad = new Line
        {
            StartPoint = new Point(LaunchX - 16, LaunchY + BallR),
            EndPoint = new Point(LaunchX + 16, LaunchY + BallR),
            Stroke = Brush.Parse("#CED4DA"),
            StrokeThickness = 3
        };
        _canvas.Children.Add(pad);

        // 飘分文字
        foreach (var f in _floats)
        {
            var tb = new TextBlock
            {
                Text = f.text,
                FontSize = 16,
                FontWeight = FontWeight.Bold,
                Foreground = Brush.Parse(f.color),
                TextAlignment = TextAlignment.Center
            };
            tb.Opacity = Math.Max(0, 1 - f.age / 40.0);
            Canvas.SetLeft(tb, f.x - 12);
            Canvas.SetTop(tb, f.y - 8);
            _canvas.Children.Add(tb);
        }

        // HUD
        if (_scoreText != null)
            _scoreText.Text = Localization.Pick(
                $"得分 {_score}　最高 {_settings.GetBest(SettingsKey)}　剩余投篮 {Math.Max(0, _shotsLeft)}",
                $"Score {_score}  Best {_settings.GetBest(SettingsKey)}  Shots {Math.Max(0, _shotsLeft)}");
        if (_powerFill != null)
            _powerFill.Width = PowerTrackW * (_power / 100.0);
        if (_statusText != null)
        {
            if (!_started)
                _statusText.Text = Localization.Pick("点击「开始游戏」开始投篮挑战。", "Tap 'Start Game' to begin.");
            else if (_flying)
                _statusText.Text = Localization.Pick("篮球飞行中…", "Ball in flight…");
            else if (_gameOver)
                _statusText.Text = Localization.Pick("游戏结束，点击「再来一局」或上方「重新开局」。", "Game over. Tap 'Play Again' or 'Restart'.");
            else
                _statusText.Text = Localization.Pick(
                    $"向后拖拽蓄力、松手垂直投出；篮筐移动时稍微预判提前量。剩余 {_shotsLeft} 次机会。",
                    $"Drag back & release to lob up; lead the moving hoop a bit. {_shotsLeft} shots left.");
        }
    }

    private void DrawBasket()
    {
        // 篮板
        var board = new Rectangle
        {
            Width = 46,
            Height = 30,
            Fill = Brush.Parse("#FFFFFF"),
            Stroke = Brush.Parse("#ADB5BD"),
            StrokeThickness = 2
        };
        Canvas.SetLeft(board, _basketX - 23);
        Canvas.SetTop(board, RimY - 40);
        _canvas!.Children.Add(board);

        // 网（漏斗状斜线）
        var netBottom = RimY + 24;
        foreach (var off in new[] { -RimHalf, -RimHalf / 2, 0, RimHalf / 2, RimHalf })
        {
            var net = new Line
            {
                StartPoint = new Point(_basketX + off, RimY),
                EndPoint = new Point(_basketX, netBottom),
                Stroke = Brush.Parse("#ADB5BD"),
                StrokeThickness = 1
            };
            _canvas.Children.Add(net);
        }
        var netBottomLine = new Line
        {
            StartPoint = new Point(_basketX - RimHalf / 2, netBottom),
            EndPoint = new Point(_basketX + RimHalf / 2, netBottom),
            Stroke = Brush.Parse("#ADB5BD"),
            StrokeThickness = 1
        };
        _canvas.Children.Add(netBottomLine);

        // 筐口（极简线条）
        var rim = new Line
        {
            StartPoint = new Point(_basketX - RimHalf, RimY),
            EndPoint = new Point(_basketX + RimHalf, RimY),
            Stroke = Brush.Parse("#E8590C"),
            StrokeThickness = 3
        };
        _canvas.Children.Add(rim);

        // 筐沿两端小柱
        foreach (var sign in new[] { -1, 1 })
        {
            var post = new Ellipse { Width = 6, Height = 6, Fill = Brush.Parse("#E8590C") };
            Canvas.SetLeft(post, _basketX + sign * RimHalf - 3);
            Canvas.SetTop(post, RimY - 3);
            _canvas.Children.Add(post);
        }
    }
}
