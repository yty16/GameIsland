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

[ComponentInfo("A1B2C3D4-0016-4AAA-8AAA-000000000016", "Breakout 打砖块", description: "挡板接球，击碎所有砖块闯关 / Paddle catches ball, smash all bricks to advance")]
public class BreakoutComponent : ComponentBase
{
    private const double FieldW = 320;
    private const double FieldH = 400;
    private const int Cols = 10;
    private const int MaxRows = 8;
    private const double BrickW = FieldW / Cols;   // 32
    private const double BrickH = 16;
    private const double BrickTop = 28;
    private const double BallR = 6;
    private const double PaddleW = 56;
    private const double PaddleH = 10;
    private const double PaddleY = FieldH - 18;
    private const double SpeedMin = 2.5;
    private const double SpeedMax = 6.5;

    // 马卡龙配色（8 行循环）
    private static readonly string[] RowColors =
    {
        "#FFADAD", "#FFD6A5", "#FDFFB6", "#CAFFBF",
        "#9BF6FF", "#A0C4FF", "#BDB2FF", "#FFC6FF"
    };

    private const int HitFrames = 12;   // 砖块消失动画总帧
    private const int FlashFrames = 3;  // 其中前几帧为白闪

    private readonly DispatcherTimer _timer = new();
    private readonly GameSettings _settings = GameSettings.Load();

    private readonly Border?[,] _bricks = new Border?[MaxRows, Cols];
    private readonly bool[,] _alive = new bool[MaxRows, Cols];
    private readonly int[,] _hitAge = new int[MaxRows, Cols];
    private readonly string[,] _brickColor = new string[MaxRows, Cols];

    private double _ballX = FieldW / 2;
    private double _ballY = PaddleY - BallR - 1;
    private double _prevX = FieldW / 2;
    private double _prevY = PaddleY - BallR - 1;
    private double _vx, _vy;
    private double _paddleX = FieldW / 2 - PaddleW / 2;

    private double _speed = SpeedMin;
    private int _score;
    private int _lives = 3;
    private int _level = 1;
    private int _rows;            // 当前关卡砖块行数

    private bool _started;        // 球已发射
    private bool _paused;         // 弹窗暂停中

    private bool _keyLeft, _keyRight, _btnLeft, _btnRight;

    private Canvas? _field;
    private Border? _ball;
    private Border? _paddle;
    private TextBlock? _scoreText;
    private TextBlock? _statusText;
    private Button? _launchBtn;
    private Slider? _speedSlider;
    private TextBlock? _speedLabel;

    private Border? _overlay;
    private TextBlock? _overlayTitle;
    private TextBlock? _overlaySub;
    private Button? _overlayBtn;

    private readonly List<(TextBlock tb, double x, double y, int age)> _floats = new();

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        _timer.Tick += (_, _) => Tick();
        _timer.Interval = TimeSpan.FromMilliseconds(16);
        _timer.Start();
        ShowStartOverlay();
        Render();

        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.KeyDown += OnKeyDown;
        this.PointerPressed += (_, _) => this.Focus();
        this.Unloaded += (_, _) => { _timer.Stop(); };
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
            Content = Localization.Pick("重新开始", "Restart"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#3A3A4A"),
            Foreground = Brushes.White,
            CornerRadius = new CornerRadius(4)
        };
        restart.Click += (_, _) => NewGame();
        header.Children.Add(restart);

        _launchBtn = new Button
        {
            Content = Localization.Pick("发射", "Launch"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#2E7D32"),
            Foreground = Brushes.White,
            CornerRadius = new CornerRadius(4)
        };
        _launchBtn.Click += (_, _) => Launch();
        header.Children.Add(_launchBtn);
        root.Children.Add(header);

        _field = new Canvas
        {
            Width = FieldW,
            Height = FieldH,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Brush.Parse("#0B0B12"),
            Margin = new Thickness(0, 4, 0, 0),
            ClipToBounds = true
        };

        for (var r = 0; r < MaxRows; r++)
            for (var c = 0; c < Cols; c++)
            {
                var color = RowColors[r % RowColors.Length];
                _brickColor[r, c] = color;
                var brick = new Border
                {
                    Width = BrickW - 2,
                    Height = BrickH - 2,
                    CornerRadius = new CornerRadius(3),
                    Background = Brush.Parse(color),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                    IsVisible = false
                };
                Canvas.SetLeft(brick, c * BrickW + 1);
                Canvas.SetTop(brick, BrickTop + r * BrickH + 1);
                _bricks[r, c] = brick;
                _field.Children.Add(brick);
            }

        _paddle = new Border
        {
            Width = PaddleW,
            Height = PaddleH,
            CornerRadius = new CornerRadius(4),
            Background = Brush.Parse("#E0E0E0"),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        _field.Children.Add(_paddle);

        _ball = new Border
        {
            Width = BallR * 2,
            Height = BallR * 2,
            CornerRadius = new CornerRadius(BallR),
            Background = Brush.Parse("#FFFFFF"),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        _field.Children.Add(_ball);

        // 覆盖层（开始 / 过关 / 结束）
        _overlay = new Border
        {
            Width = FieldW,
            Height = FieldH,
            Background = Brush.Parse("#000000"),
            Opacity = 0.72,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            IsVisible = false
        };
        Canvas.SetLeft(_overlay, 0);
        Canvas.SetTop(_overlay, 0);
        var overlayGrid = new Grid();
        var ovStack = new StackPanel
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
        ovStack.Children.Add(_overlayTitle);
        ovStack.Children.Add(_overlaySub);
        ovStack.Children.Add(_overlayBtn);
        overlayGrid.Children.Add(ovStack);
        _overlay.Child = overlayGrid;
        _field.Children.Add(_overlay);

        root.Children.Add(_field);

        // 触摸：拖动挡板跟随手指；未发射时左键/触摸点击即发射
        _field.PointerMoved += (_, e) => MovePaddleTo(e.GetPosition(_field).X);
        _field.PointerPressed += (_, e) =>
        {
            var pt = e.GetCurrentPoint(_field);
            MovePaddleTo(pt.Position.X);
            if (!_paused && !_started) Launch();
        };

        // 屏幕按钮
        var left = MakeBtn("←");
        left.PointerPressed += (_, _) => _btnLeft = true;
        left.PointerReleased += (_, _) => _btnLeft = false;
        left.PointerExited += (_, _) => _btnLeft = false;

        var right = MakeBtn("→");
        right.PointerPressed += (_, _) => _btnRight = true;
        right.PointerReleased += (_, _) => _btnRight = false;
        right.PointerExited += (_, _) => _btnRight = false;

        var padRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        padRow.Children.Add(left);
        padRow.Children.Add(right);
        root.Children.Add(padRow);

        // 速度调节
        var spd = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        spd.Children.Add(new TextBlock
        {
            Text = Localization.Pick("速度", "Speed"),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brush.Parse("#AAAAAA")
        });
        _speedSlider = new Slider
        {
            Minimum = SpeedMin,
            Maximum = SpeedMax,
            Value = _speed,
            Width = 150,
            VerticalAlignment = VerticalAlignment.Center
        };
        _speedSlider.ValueChanged += (_, args) => SetSpeed(args.NewValue, true);
        _speedLabel = new TextBlock
        {
            FontSize = 11,
            Width = 52,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brush.Parse("#AAAAAA")
        };
        spd.Children.Add(_speedSlider);
        spd.Children.Add(_speedLabel);
        root.Children.Add(spd);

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

    private static Button MakeBtn(string label) => new()
    {
        Content = label,
        FontSize = 16,
        FontWeight = FontWeight.Bold,
        Width = 48,
        Height = 30,
        Background = Brush.Parse("#2E7D32"),
        Foreground = Brushes.White,
        CornerRadius = new CornerRadius(4)
    };

    private void MovePaddleTo(double x)
    {
        if (_paddle == null) return;
        _paddleX = Math.Clamp(x - PaddleW / 2, 0, FieldW - PaddleW);
        Canvas.SetLeft(_paddle, _paddleX);
    }

    // ---------- 关卡 / 流程 ----------
    private static int RowsForLevel(int level) => Math.Min(4 + (level - 1), MaxRows);
    private static double SpeedForLevel(int level) => Math.Min(SpeedMin + (level - 1) * 0.55, SpeedMax);

    private void NewGame()
    {
        _score = 0;
        _lives = 3;
        _level = 1;
        SetupLevel(_level);
        _paused = false;
        if (_overlay != null) _overlay.IsVisible = false;
        BeginReady();
    }

    private void SetupLevel(int level)
    {
        _rows = RowsForLevel(level);
        _speed = SpeedForLevel(level);
        if (_speedSlider != null) _speedSlider.Value = _speed;

        for (var r = 0; r < MaxRows; r++)
            for (var c = 0; c < Cols; c++)
            {
                var on = r < _rows;
                _alive[r, c] = on;
                _hitAge[r, c] = -1;
                if (_bricks[r, c] != null)
                {
                    _bricks[r, c]!.IsVisible = on;
                    _bricks[r, c]!.Opacity = 1;
                    _bricks[r, c]!.Background = Brush.Parse(_brickColor[r, c]);
                }
            }
    }

    // 准备发射：球停在挡板上，等待发射
    private void BeginReady()
    {
        _started = false;
        _paddleX = FieldW / 2 - PaddleW / 2;
        _ballX = _paddleX + PaddleW / 2;
        _ballY = PaddleY - BallR - 1;
        _prevX = _ballX;
        _prevY = _ballY;
        _vx = 0;
        _vy = 0;
        if (_launchBtn != null) _launchBtn.IsEnabled = true;
        Render();
    }

    private void Launch()
    {
        if (_started || _paused) return;
        _started = true;
        _vx = (new Random().NextDouble() < 0.5 ? -1 : 1) * _speed * 0.5;
        _vy = -Math.Sqrt(Math.Max(_speed * _speed - _vx * _vx, 0.5));
        if (_launchBtn != null) _launchBtn.IsEnabled = false;
    }

    private void ShowStartOverlay()
    {
        _paused = true;
        if (_overlayTitle != null) _overlayTitle.Text = Localization.Pick("打砖块 Breakout", "Breakout");
        if (_overlaySub != null) _overlaySub.Text = Localization.Pick(
            "鼠标 / 方向键 / 触摸移动挡板，空格 / 左键 / 发射按钮发球。\n击碎全部砖块进入下一关，别让球掉落！",
            "Mouse / arrows / touch to move paddle; Space / left-click / Launch to serve.\nClear all bricks to advance. Don't drop the ball!");
        if (_overlayBtn != null)
        {
            _overlayBtn.Content = Localization.Pick("开始游戏", "Start Game");
            _overlayBtn.Click -= OnOverlayNext;
            _overlayBtn.Click -= OnOverlayRestart;
            _overlayBtn.Click += OnOverlayStart;
        }
        if (_overlay != null) _overlay.IsVisible = true;
    }

    private void OnOverlayStart(object? sender, RoutedEventArgs e)
    {
        _score = 0;
        _lives = 3;
        _level = 1;
        SetupLevel(_level);
        _paused = false;
        if (_overlay != null) _overlay.IsVisible = false;
        BeginReady();
    }

    private void ShowLevelClear()
    {
        _paused = true;
        if (_overlayTitle != null) _overlayTitle.Text = Localization.Pick($"关卡 {_level} 通过！", $"Level {_level} Cleared!");
        if (_overlaySub != null) _overlaySub.Text = Localization.Pick($"当前得分 {_score}　下一关砖块更多、球更快。", $"Score {_score}　Next level: more bricks, faster ball.");
        if (_overlayBtn != null)
        {
            _overlayBtn.Content = Localization.Pick("下一关", "Next Level");
            _overlayBtn.Click -= OnOverlayStart;
            _overlayBtn.Click -= OnOverlayRestart;
            _overlayBtn.Click += OnOverlayNext;
        }
        if (_overlay != null) _overlay.IsVisible = true;
    }

    private void OnOverlayNext(object? sender, RoutedEventArgs e)
    {
        _level++;
        SetupLevel(_level);
        _paused = false;
        if (_overlay != null) _overlay.IsVisible = false;
        BeginReady();
    }

    private void ShowGameOver()
    {
        _paused = true;
        SaveBest();
        if (_overlayTitle != null) _overlayTitle.Text = Localization.Pick("游戏结束", "Game Over");
        if (_overlaySub != null) _overlaySub.Text = Localization.Pick(
            $"到达关卡 {_level}　得分 {_score}　最高 {_settings.GetBest("breakout")}。",
            $"Reached level {_level}　Score {_score}　Best {_settings.GetBest("breakout")}.");
        if (_overlayBtn != null)
        {
            _overlayBtn.Content = Localization.Pick("重新开始", "Restart");
            _overlayBtn.Click -= OnOverlayStart;
            _overlayBtn.Click -= OnOverlayNext;
            _overlayBtn.Click += OnOverlayRestart;
        }
        if (_overlay != null) _overlay.IsVisible = true;
    }

    private void OnOverlayRestart(object? sender, RoutedEventArgs e) => NewGame();

    // ---------- 输入 ----------
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        switch (GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.Left: _keyLeft = true; break;
            case Key.Right: _keyRight = true; break;
        }
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        switch (GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.Left: _keyLeft = false; break;
            case Key.Right: _keyRight = false; break;
            case Key.Space: Launch(); break;
        }
    }

    private void SetSpeed(double s, bool fromSlider = false)
    {
        _speed = Math.Max(SpeedMin, Math.Min(SpeedMax, s));
        if (!fromSlider && _speedSlider != null) _speedSlider.Value = _speed;
        if (_speedLabel != null) _speedLabel.Text = $"{_speed:F1}";
    }

    // ---------- 主循环 ----------
    private void Tick()
    {
        UpdateFloats();
        UpdateBrickAnims();

        if (_paused) return;

        // 挡板移动
        var dir = (_btnRight || _keyRight ? 1 : 0) - (_btnLeft || _keyLeft ? 1 : 0);
        if (dir != 0)
        {
            _paddleX += dir * 6.5;
            if (_paddleX < 0) _paddleX = 0;
            if (_paddleX > FieldW - PaddleW) _paddleX = FieldW - PaddleW;
        }

        // 发射前球跟随挡板
        if (!_started)
        {
            _ballX = _paddleX + PaddleW / 2;
            _ballY = PaddleY - BallR - 1;
            Render();
            return;
        }

        _prevX = _ballX;
        _prevY = _ballY;
        _ballX += _vx;
        _ballY += _vy;

        // 墙碰撞
        if (_ballX - BallR <= 0) { _ballX = BallR; _vx = Math.Abs(_vx); }
        else if (_ballX + BallR >= FieldW) { _ballX = FieldW - BallR; _vx = -Math.Abs(_vx); }
        if (_ballY - BallR <= 0) { _ballY = BallR; _vy = Math.Abs(_vy); }

        // 挡板碰撞
        if (_vy > 0 &&
            _ballY + BallR >= PaddleY &&
            _ballY - BallR <= PaddleY + PaddleH &&
            _ballX >= _paddleX - BallR &&
            _ballX <= _paddleX + PaddleW + BallR)
        {
            _ballY = PaddleY - BallR;
            var offset = (_ballX - (_paddleX + PaddleW / 2)) / (PaddleW / 2);
            if (offset < -1) offset = -1;
            if (offset > 1) offset = 1;
            _vx = offset * _speed * 0.75;
            _vy = -Math.Sqrt(Math.Max(_speed * _speed - _vx * _vx, 0.5));
        }

        CheckBricks();

        // 落底
        if (_ballY - BallR > FieldH)
        {
            _lives--;
            AudioManager.PlayDrop();
            if (_lives <= 0)
            {
                ShowGameOver();
                Render();
                return;
            }
            BeginReady();
            return;
        }

        Render();
    }

    private void CheckBricks()
    {
        for (var r = 0; r < _rows; r++)
            for (var c = 0; c < Cols; c++)
            {
                if (!_alive[r, c]) continue;
                var bx = c * BrickW + 1;
                var by = BrickTop + r * BrickH + 1;
                var bw = BrickW - 2;
                var bh = BrickH - 2;

                var cx = Math.Max(bx, Math.Min(_ballX, bx + bw));
                var cy = Math.Max(by, Math.Min(_ballY, by + bh));
                var dx = _ballX - cx;
                var dy = _ballY - cy;
                if (dx * dx + dy * dy > BallR * BallR) continue;

                // 命中
                _alive[r, c] = false;
                _hitAge[r, c] = 0;
                _score += 10;
                AudioManager.PlayBrick();
                SpawnFloat(bx + bw / 2, by + bh / 2, "+10");

                // 据碰撞面决定反向轴
                var hitVertically = _prevX >= bx && _prevX <= bx + bw;
                if (hitVertically) _vy = -_vy;
                else _vx = -_vx;

                if (AllCleared()) { ShowLevelClear(); return; }
                return; // 每帧最多消一块，避免多重反弹异常
            }
    }

    private bool AllCleared()
    {
        for (var r = 0; r < _rows; r++)
            for (var c = 0; c < Cols; c++)
                if (_alive[r, c]) return false;
        return true;
    }

    // ---------- 特效 ----------
    private void SpawnFloat(double x, double y, string text)
    {
        if (_field == null) return;
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 13,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#FFE08A"),
            TextAlignment = TextAlignment.Center
        };
        Canvas.SetLeft(tb, x - 12);
        Canvas.SetTop(tb, y - 8);
        _field.Children.Add(tb);
        _floats.Add((tb, x, y, 0));
    }

    private void UpdateFloats()
    {
        for (var i = _floats.Count - 1; i >= 0; i--)
        {
            var (tb, x, y, age) = _floats[i];
            var a = age + 1;
            var ny = y - a * 0.7;
            Canvas.SetTop(tb, ny - 8);
            tb.Opacity = Math.Max(0, 1 - a / 36.0);
            if (a >= 36)
            {
                _field?.Children.Remove(tb);
                _floats.RemoveAt(i);
            }
            else
                _floats[i] = (tb, x, ny, a);
        }
    }

    private void UpdateBrickAnims()
    {
        for (var r = 0; r < MaxRows; r++)
            for (var c = 0; c < Cols; c++)
            {
                var brick = _bricks[r, c];
                if (brick == null) continue;
                var age = _hitAge[r, c];
                if (age < 0) continue;
                if (age >= HitFrames)
                {
                    brick.IsVisible = false;
                    brick.Opacity = 1;
                    brick.RenderTransform = null;
                    _hitAge[r, c] = -1;
                    continue;
                }

                if (age < FlashFrames)
                {
                    // 闪烁：白闪
                    brick.Background = Brushes.White;
                    brick.Opacity = 1;
                    brick.RenderTransform = null;
                }
                else
                {
                    var p = (age - FlashFrames) / (double)(HitFrames - FlashFrames);
                    brick.Background = Brush.Parse(_brickColor[r, c]);
                    brick.Opacity = 1 - p;
                    var scale = 1 + 0.5 * p;
                    brick.RenderTransform = new ScaleTransform(scale, scale);
                }
                _hitAge[r, c] = age + 1;
            }
    }

    private void SaveBest()
    {
        if (_settings.UpdateBest("breakout", _score))
            _settings.Save();
    }

    // ---------- 渲染 ----------
    private void Render()
    {
        if (_ball != null)
        {
            Canvas.SetLeft(_ball, _ballX - BallR);
            Canvas.SetTop(_ball, _ballY - BallR);
        }
        if (_paddle != null)
        {
            Canvas.SetLeft(_paddle, _paddleX);
            Canvas.SetTop(_paddle, PaddleY);
        }

        if (_scoreText != null)
        {
            var hearts = _lives > 0 ? new string('♥', _lives) : "—";
            _scoreText.Text = Localization.Pick(
                $"得分 {_score}　最高 {_settings.GetBest("breakout")}　命 {hearts}　关卡 {_level}",
                $"Score {_score}  Best {_settings.GetBest("breakout")}  Lives {hearts}  Level {_level}");
        }

        if (_statusText != null && !_paused)
            _statusText.Text = _started
                ? Localization.Pick("← → / 拖动 / 触摸 移动挡板，接住小球。", "← → / drag / touch to move the paddle.")
                : Localization.Pick("按空格 / 鼠标左键 / 点「发射」发球，下方可调速度。", "Space / left-click / 'Launch' to serve; speed below.");
    }
}
