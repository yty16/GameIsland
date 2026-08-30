using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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
using System.Linq;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-002B-4AAA-8AAA-00000000002B",
    "Bowling 保龄球",
    description: "拖动调整角度与力度掷球，标准 10 局计分 / Drag to aim & power; standard 10-frame scoring")]
public class BowlingComponent : ComponentBase
{
    private const double Cw = 320;
    private const double Ch = 440;
    private const double LaneLeft = 40;
    private const double LaneRight = Cw - 40;
    private const double PinR = 6;
    private const double BallR = 8;
    private const double KnockR = PinR + BallR + 1;
    private const double MeterMax = 140;
    private const double MaxDragPx = 150;

    private readonly double[] _pinX = new double[10];
    private readonly double[] _pinY = new double[10];
    private readonly bool[] _standing = new bool[10];

    private readonly List<int> _rolls = new();
    private readonly int[] _cumulative = new int[10];
    private readonly bool[] _scored = new bool[10];

    private readonly GameSettings _settings = GameSettings.Load();

    private readonly DispatcherTimer _timer = new();

    private double _ballX;
    private double _ballY;
    private double _bvx;
    private double _bvy;
    private int _before;

    private int _frame;
    private int _throwsInFrame;
    private int _total;
    private bool _throwing;
    private bool _gameOver;
    private bool _started;

    private double _angle = 0;
    private int _power = 60;

    private bool _dragging;
    private Point _dragStart;

    private Canvas? _canvas;
    private Ellipse? _ball;
    private Line? _aimLine;
    private readonly Ellipse?[] _pinShapes = new Ellipse?[10];
    private readonly Ellipse?[] _pinShadows = new Ellipse?[10];
    private Rectangle? _powerMeter;
    private Slider? _angleSlider;
    private Slider? _powerSlider;
    private TextBlock? _angleLabel;
    private TextBlock? _powerLabel;
    private TextBlock? _scoreText;
    private TextBlock? _statusText;
    private TextBlock? _popup;
    private Border? _startOverlay;
    private Border? _resultOverlay;
    private TextBlock? _resultText;
    private readonly TextBlock?[] _frameMarksTb = new TextBlock?[10];
    private readonly TextBlock?[] _frameCumTb = new TextBlock?[10];
    private readonly Border?[] _frameCell = new Border?[10];
    private readonly DispatcherTimer _popupTimer = new();

    public BowlingComponent()
    {
        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.Unloaded += (s, e) =>
        {
            _timer.Stop();
            _popupTimer.Stop();
        };
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        _timer.Tick += (_, _) => BallTick();
        _popupTimer.Interval = TimeSpan.FromMilliseconds(650);
        _popupTimer.Tick += (_, _) =>
        {
            _popupTimer.Stop();
            if (_popup != null) _popup.Opacity = 0;
        };
        ResetToStart();
    }

    private void BuildUI()
    {
        var root = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(10),
            HorizontalAlignment = HorizontalAlignment.Center
        };

        // 顶部：总分 + 重置
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _scoreText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#1F2A44"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_scoreText);

        var reset = new Button
        {
            Content = Localization.Pick("重置", "Reset"),
            FontSize = 11,
            Padding = new Thickness(10, 4),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        reset.Click += (_, _) => NewGame();
        header.Children.Add(reset);
        root.Children.Add(header);

        // 计分面板（10 局）
        var board = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, HorizontalAlignment = HorizontalAlignment.Center };
        for (var i = 0; i < 10; i++)
        {
            var cell = new Border
            {
                Width = 30,
                BorderBrush = Brush.Parse("#C7D2E0"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Background = Brush.Parse("#FFFFFF"),
                Padding = new Thickness(1)
            };
            var sp = new StackPanel { Spacing = 0 };
            var marks = new TextBlock
            {
                FontSize = 10,
                TextAlignment = TextAlignment.Center,
                Height = 14,
                Foreground = Brush.Parse("#37474F")
            };
            var cum = new TextBlock
            {
                FontSize = 11,
                FontWeight = FontWeight.Bold,
                TextAlignment = TextAlignment.Center,
                Height = 16,
                Foreground = Brush.Parse("#0D47A1")
            };
            sp.Children.Add(marks);
            sp.Children.Add(cum);
            cell.Child = sp;
            _frameMarksTb[i] = marks;
            _frameCumTb[i] = cum;
            _frameCell[i] = cell;
            board.Children.Add(cell);
        }
        root.Children.Add(board);

        // 角度控制
        var aim = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
        var aimLeft = MakeBtn("◄");
        aimLeft.Click += (_, _) => SetAngle(_angle - 3);
        _angleSlider = new Slider
        {
            Minimum = -45,
            Maximum = 45,
            Value = 0,
            Width = 160,
            VerticalAlignment = VerticalAlignment.Center
        };
        _angleSlider.ValueChanged += (_, args) => SetAngle(args.NewValue, true);
        var aimRight = MakeBtn("►");
        aimRight.Click += (_, _) => SetAngle(_angle + 3);
        _angleLabel = new TextBlock { FontSize = 11, Width = 52, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush.Parse("#555555") };
        aim.Children.Add(aimLeft);
        aim.Children.Add(_angleSlider);
        aim.Children.Add(aimRight);
        aim.Children.Add(_angleLabel);
        root.Children.Add(aim);

        // 力度进度条
        var pow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
        var powLabel = new TextBlock
        {
            Text = Localization.Pick("力度", "Power"),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brush.Parse("#555555")
        };
        pow.Children.Add(powLabel);
        var meterTrack = new Border
        {
            Width = MeterMax,
            Height = 14,
            Background = Brush.Parse("#E3E9F0"),
            CornerRadius = new CornerRadius(4),
            VerticalAlignment = VerticalAlignment.Center,
            ClipToBounds = true
        };
        _powerMeter = new Rectangle
        {
            Height = 14,
            Width = MeterMax * 0.6,
            Fill = Brush.Parse("#FF7043"),
            HorizontalAlignment = HorizontalAlignment.Left,
            RadiusX = 4,
            RadiusY = 4
        };
        meterTrack.Child = _powerMeter;
        pow.Children.Add(meterTrack);
        _powerSlider = new Slider
        {
            Minimum = 0,
            Maximum = 100,
            Value = 60,
            Width = 120,
            VerticalAlignment = VerticalAlignment.Center
        };
        _powerSlider.ValueChanged += (_, args) => SetPower((int)args.NewValue, true);
        _powerLabel = new TextBlock { FontSize = 11, Width = 40, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush.Parse("#555555") };
        pow.Children.Add(_powerSlider);
        pow.Children.Add(_powerLabel);
        root.Children.Add(pow);

        // 球道画布
        _canvas = new Canvas
        {
            Width = Cw,
            Height = Ch,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Brush.Parse("#DCE6EC"),
            ClipToBounds = true
        };
        BuildLane();
        AttachDrag();
        root.Children.Add(_canvas);

        // 操作提示
        _statusText = new TextBlock
        {
            FontSize = 11,
            Foreground = Brush.Parse("#7A8794"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center,
            MaxWidth = Cw
        };
        root.Children.Add(_statusText);

        Content = root;
    }

    private static Button MakeBtn(string label) => new()
    {
        Content = label,
        FontSize = 13,
        Width = 30,
        Height = 26,
        Background = Brush.Parse("#90CAF9"),
        Foreground = Brush.Parse("#0D1B2A"),
        CornerRadius = new CornerRadius(4)
    };

    private void BuildLane()
    {
        // 透视球道（俯视+侧视结合：近宽远窄的梯形，营造纵深）
        var lane = new Polygon
        {
            Fill = Brush.Parse("#F6E3C5"),
            Stroke = Brush.Parse("#E0C79A"),
            StrokeThickness = 1
        };
        lane.Points.Add(new Point(LaneLeft, Ch - 22));
        lane.Points.Add(new Point(LaneRight, Ch - 22));
        lane.Points.Add(new Point(Cw - 100, 58));
        lane.Points.Add(new Point(100, 58));
        _canvas!.Children.Add(lane);

        // 球瓶区底板
        var deck = new Rectangle
        {
            Width = 150,
            Height = 86,
            Fill = Brush.Parse("#EAD3A6"),
            RadiusX = 4,
            RadiusY = 4
        };
        Canvas.SetLeft(deck, Cw / 2 - 75);
        Canvas.SetTop(deck, 86);
        _canvas.Children.Add(deck);

        BuildPins();

        // 瞄准虚线（置于球上方）
        _aimLine = new Line
        {
            Stroke = Brush.Parse("#FF7043"),
            StrokeThickness = 2,
            StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 5, 4 },
            IsVisible = false
        };
        _canvas.Children.Add(_aimLine);

        // 得分弹出文字
        _popup = new TextBlock
        {
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#FF7043"),
            TextAlignment = TextAlignment.Center,
            Opacity = 0,
            IsVisible = true
        };
        _popup.Transitions = new Transitions
        {
            new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(220) }
        };
        Canvas.SetLeft(_popup, Cw / 2 - 22);
        Canvas.SetTop(_popup, 120);
        _canvas.Children.Add(_popup);

        // 开始遮罩
        _startOverlay = MakeOverlay();
        var startPanel = MakeOverlayPanel();
        var startTitle = new TextBlock
        {
            Text = Localization.Pick("保龄球", "Bowling"),
            FontSize = 22,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#0D47A1"),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        var startBtn = new Button
        {
            Content = Localization.Pick("开始游戏", "Start Game"),
            FontSize = 14,
            Padding = new Thickness(20, 8),
            Background = Brush.Parse("#FF7043"),
            Foreground = Brushes.White,
            CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 10, 0, 0)
        };
        startBtn.Click += (_, _) => NewGame();
        startPanel.Children.Add(startTitle);
        startPanel.Children.Add(startBtn);
        _startOverlay.Child = startPanel;
        _canvas.Children.Add(_startOverlay);

        // 结算遮罩
        _resultOverlay = MakeOverlay();
        _resultOverlay.IsVisible = false;
        var resultPanel = MakeOverlayPanel();
        _resultText = new TextBlock
        {
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#0D47A1"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        var againBtn = new Button
        {
            Content = Localization.Pick("再玩一次", "Play Again"),
            FontSize = 14,
            Padding = new Thickness(20, 8),
            Background = Brush.Parse("#FF7043"),
            Foreground = Brushes.White,
            CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 12, 0, 0)
        };
        againBtn.Click += (_, _) => NewGame();
        resultPanel.Children.Add(_resultText);
        resultPanel.Children.Add(againBtn);
        _resultOverlay.Child = resultPanel;
        _canvas.Children.Add(_resultOverlay);
    }

    private static Border MakeOverlay()
    {
        return new Border
        {
            Width = Cw,
            Height = Ch,
            Background = Brush.Parse("#EAF2F8"),
            Opacity = 0.94,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
    }

    private static StackPanel MakeOverlayPanel()
    {
        return new StackPanel
        {
            Spacing = 4,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(20)
        };
    }

    private void BuildPins()
    {
        var cx = Cw / 2;
        var py = 100;
        var rg = 18.0;
        var cg = 22.0;
        var idx = 0;
        for (var row = 0; row < 4; row++)
        {
            var count = 4 - row;
            var y = py + row * rg;
            var startX = cx - (count - 1) * cg / 2;
            for (var i = 0; i < count; i++)
            {
                _pinX[idx] = startX + i * cg;
                _pinY[idx] = y;

                // 侧视阴影（俯视+侧视结合，制造 3D 厚度感）
                var shadow = new Ellipse
                {
                    Width = PinR * 2,
                    Height = PinR * 1.1,
                    Fill = Brush.Parse("#000000"),
                    Opacity = 0.16
                };
                Canvas.SetLeft(shadow, _pinX[idx] - PinR + 1);
                Canvas.SetTop(shadow, _pinY[idx] - PinR + 2);
                _pinShadows[idx] = shadow;
                _canvas!.Children.Add(shadow);

                var pin = new Ellipse
                {
                    Width = PinR * 2,
                    Height = PinR * 2,
                    Fill = Brush.Parse("#FFFFFF"),
                    Stroke = Brush.Parse("#E53935"),
                    StrokeThickness = 1.5
                };
                pin.Transitions = new Transitions
                {
                    new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(220) }
                };
                Canvas.SetLeft(pin, _pinX[idx] - PinR);
                Canvas.SetTop(pin, _pinY[idx] - PinR);
                _pinShapes[idx] = pin;
                _canvas!.Children.Add(pin);
                idx++;
            }
        }

        _ball = new Ellipse
        {
            Width = BallR * 2,
            Height = BallR * 2,
            Fill = Brush.Parse("#1565C0"),
            Stroke = Brush.Parse("#0D1B2A"),
            StrokeThickness = 1
        };
        _canvas!.Children.Add(_ball);
    }

    private void AttachDrag()
    {
        if (_canvas == null) return;
        _canvas.PointerPressed += (_, e) =>
        {
            this.Focus();
            if (!_started || _throwing || _gameOver) return;
            _dragging = true;
            _dragStart = e.GetPosition(_canvas);
        };
        _canvas.PointerMoved += (_, e) =>
        {
            if (!_dragging) return;
            UpdateAimFromDrag(e.GetPosition(_canvas));
        };
        _canvas.PointerReleased += (_, e) => EndDrag(e);
        _canvas.PointerExited += (_, e) => EndDrag(e);
    }

    private void UpdateAimFromDrag(Point cur)
    {
        var dx = cur.X - _dragStart.X;
        var dyUp = _dragStart.Y - cur.Y; // 向上为正
        if (dyUp <= 0)
        {
            SetAngle(0);
            SetPower(0);
            return;
        }
        var ang = Math.Atan2(dx, dyUp) * 180.0 / Math.PI;
        ang = Math.Max(-45, Math.Min(45, ang));
        var len = Math.Sqrt(dx * dx + dyUp * dyUp);
        var pw = Math.Max(0, Math.Min(100, len / MaxDragPx * 100));
        SetAngle(ang);
        SetPower((int)pw);
    }

    private void EndDrag(PointerEventArgs? e)
    {
        if (!_dragging) return;
        _dragging = false;
        if (e == null) return;
        var cur = e.GetPosition(_canvas);
        var dx = cur.X - _dragStart.X;
        var dyUp = _dragStart.Y - cur.Y;
        var len = Math.Sqrt(dx * dx + dyUp * dyUp);
        if (dyUp > 14 && len > 20) Throw();
    }

    private void ResetToStart()
    {
        _started = false;
        _gameOver = false;
        _throwing = false;
        _timer.Stop();
        NewMatchState();
        if (_startOverlay != null) _startOverlay.IsVisible = true;
        if (_resultOverlay != null) _resultOverlay.IsVisible = false;
        Render();
    }

    private void NewGame()
    {
        _started = true;
        _gameOver = false;
        _throwing = false;
        _timer.Stop();
        NewMatchState();
        if (_startOverlay != null) _startOverlay.IsVisible = false;
        if (_resultOverlay != null) _resultOverlay.IsVisible = false;
        Render();
    }

    private void NewMatchState()
    {
        _frame = 0;
        _throwsInFrame = 0;
        _total = 0;
        _rolls.Clear();
        for (var i = 0; i < 10; i++)
        {
            _cumulative[i] = 0;
            _scored[i] = false;
            _standing[i] = true;
        }
        SetAngle(0);
        SetPower(60);
    }

    private int CountStanding()
    {
        var c = 0;
        for (var i = 0; i < 10; i++)
            if (_standing[i]) c++;
        return c;
    }

    private void SetAngle(double a, bool fromSlider = false)
    {
        _angle = Math.Max(-45, Math.Min(45, a));
        if (!fromSlider && _angleSlider != null) _angleSlider.Value = _angle;
        if (_angleLabel != null) _angleLabel.Text = Localization.Pick($"角 {_angle:F0}°", $"Angle {_angle:F0}°");
    }

    private void SetPower(int p, bool fromSlider = false)
    {
        _power = Math.Max(0, Math.Min(100, p));
        if (!fromSlider && _powerSlider != null) _powerSlider.Value = _power;
        if (_powerMeter != null) _powerMeter.Width = MeterMax * _power / 100.0;
        if (_powerLabel != null) _powerLabel.Text = Localization.Pick($"{_power}", $"{_power}");
    }

    private void Throw()
    {
        if (!_started || _throwing || _gameOver) return;
        _throwing = true;
        var ang = _angle * Math.PI / 180.0;
        var speed = 2.6 + _power / 100.0 * 4.6;
        _bvx = Math.Sin(ang) * speed;
        _bvy = -Math.Cos(ang) * speed;
        _ballX = Cw / 2;
        _ballY = Ch - 36;
        _before = CountStanding();
        _timer.Interval = TimeSpan.FromMilliseconds(16);
        _timer.Start();
    }

    private void BallTick()
    {
        _ballX += _bvx;
        _ballY += _bvy;

        for (var i = 0; i < 10; i++)
        {
            if (_standing[i])
            {
                var dx = _ballX - _pinX[i];
                var dy = _ballY - _pinY[i];
                if (dx * dx + dy * dy < KnockR * KnockR)
                    _standing[i] = false;
            }
        }

        var done = _ballY < 56 || _ballX < LaneLeft - 4 || _ballX > LaneRight + 4;
        Render();
        if (done)
        {
            _timer.Stop();
            _throwing = false;
            var after = CountStanding();
            FinishThrow(_before - after);
        }
    }

    // 倒瓶判定：仅被球直接击中的瓶倒下（不连锁），避免"一次全倒"
    private void FinishThrow(int knocked)
    {
        if (knocked > 0) AudioManager.PlayImpact();
        if (knocked > 0) ShowScorePopup(knocked);

        _rolls.Add(knocked);

        if (_frame < 9)
        {
            if (_throwsInFrame == 0)
            {
                if (knocked == 10) { _frame++; _throwsInFrame = 0; ResetPins(); }
                else { _throwsInFrame = 1; }
            }
            else
            {
                _frame++;
                _throwsInFrame = 0;
                ResetPins();
            }
            if (_frame >= 10) GameEnd();
        }
        else
        {
            AdvanceTenth(knocked);
        }

        RecomputeScores();
        Render();
    }

    private void AdvanceTenth(int knocked)
    {
        _throwsInFrame++;
        var n = _throwsInFrame;
        if (n == 1)
        {
            if (knocked == 10) ResetPins();
        }
        else if (n == 2)
        {
            var r1 = _rolls[_rolls.Count - 2];
            if (r1 == 10)
            {
                if (knocked == 10) ResetPins();
            }
            else
            {
                if (r1 + knocked == 10) ResetPins();
                else { GameEnd(); return; }
            }
        }
        else
        {
            GameEnd();
        }
    }

    private void ResetPins()
    {
        for (var i = 0; i < 10; i++)
            _standing[i] = true;
    }

    private void RecomputeScores()
    {
        for (var i = 0; i < 10; i++)
        {
            _cumulative[i] = 0;
            _scored[i] = false;
        }
        var score = 0;
        var idx = 0;
        for (var f = 0; f < 10; f++)
        {
            if (idx >= _rolls.Count) break;
            if (_rolls[idx] == 10)
            {
                if (idx + 2 >= _rolls.Count && f < 9) break;
                var b1 = idx + 1 < _rolls.Count ? _rolls[idx + 1] : 0;
                var b2 = idx + 2 < _rolls.Count ? _rolls[idx + 2] : 0;
                score += 10 + b1 + b2;
                _cumulative[f] = score;
                _scored[f] = true;
                idx += 1;
            }
            else if (idx + 1 < _rolls.Count && _rolls[idx] + _rolls[idx + 1] == 10)
            {
                if (idx + 2 >= _rolls.Count && f < 9) break;
                var b1 = idx + 2 < _rolls.Count ? _rolls[idx + 2] : 0;
                score += 10 + b1;
                _cumulative[f] = score;
                _scored[f] = true;
                idx += 2;
            }
            else if (idx + 1 < _rolls.Count)
            {
                score += _rolls[idx] + _rolls[idx + 1];
                _cumulative[f] = score;
                _scored[f] = true;
                idx += 2;
            }
            else
            {
                break;
            }
        }
        _total = score;
    }

    private void GameEnd()
    {
        _gameOver = true;
        var isNew = _settings.UpdateBest("bowling", _total);
        _settings.Save();
        if (_resultOverlay != null) _resultOverlay.IsVisible = true;
        if (_resultText != null)
        {
            var perfect = _total == 300;
            var head = perfect
                ? Localization.Pick("完美通关！", "Perfect Game!")
                : Localization.Pick("通关！", "Game Clear!");
            _resultText.Text = Localization.Pick(
                $"{head}\n总分 {_total}　最高 {_settings.GetBest("bowling")}{(isNew ? "（新纪录!）" : "")}",
                $"{head}\nTotal {_total}　Best {_settings.GetBest("bowling")}{(isNew ? " (New Record!)" : "")}");
        }
    }

    private void ShowScorePopup(int n)
    {
        if (_popup == null) return;
        _popup.Text = Localization.Pick($"+{n}", $"+{n}");
        _popup.Opacity = 1;
        _popupTimer.Stop();
        _popupTimer.Start();
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (!_started || _gameOver) return;
        switch (GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.Left: SetAngle(_angle - 2); break;
            case Key.Right: SetAngle(_angle + 2); break;
            case Key.Up: SetPower(_power + 3); break;
            case Key.Down: SetPower(_power - 3); break;
            case Key.Space: Throw(); break;
        }
    }

    private void UpdateAim()
    {
        if (_aimLine == null) return;
        if (!_started || _throwing || _gameOver)
        {
            _aimLine.IsVisible = false;
            return;
        }
        _aimLine.IsVisible = true;

        var sx = Cw / 2;
        var sy = Ch - 36;
        var ang = _angle * Math.PI / 180.0;
        var sin = Math.Sin(ang);
        var cos = Math.Cos(ang);

        var tTop = (sy - 56) / cos;
        var tSide = double.MaxValue;
        if (sin < -1e-6) tSide = (LaneLeft - sx) / sin;
        else if (sin > 1e-6) tSide = (LaneRight - sx) / sin;
        var t = Math.Max(0, Math.Min(tTop, tSide));

        _aimLine.StartPoint = new Point(sx, sy);
        _aimLine.EndPoint = new Point(sx + sin * t, sy - cos * t);
    }

    private void Render()
    {
        UpdateAim();

        if (_ball != null)
        {
            Canvas.SetLeft(_ball, _ballX - BallR);
            Canvas.SetTop(_ball, _ballY - BallR);
        }

        for (var i = 0; i < 10; i++)
        {
            var pin = _pinShapes[i];
            var shadow = _pinShadows[i];
            if (pin == null) continue;
            if (_standing[i])
            {
                pin.Fill = Brush.Parse("#FFFFFF");
                pin.Opacity = 1;
                if (shadow != null) shadow.Opacity = 0.16;
            }
            else
            {
                pin.Fill = Brush.Parse("#B0BEC5");
                pin.Opacity = 0.25;
                if (shadow != null) shadow.Opacity = 0.05;
            }
        }

        if (_scoreText != null)
            _scoreText.Text = Localization.Pick(
                $"第 {Math.Min(_frame + 1, 10)}/10 局 · 总分 {_total} · 最高 {_settings.GetBest("bowling")}",
                $"Frame {Math.Min(_frame + 1, 10)}/10 · Total {_total} · Best {_settings.GetBest("bowling")}");

        UpdateScoreboard();

        if (_statusText != null && !_gameOver && _started)
            _statusText.Text = Localization.Pick(
                $"本投 {(_throwsInFrame == 0 ? "①" : "②")} · 剩瓶 {CountStanding()}　拖动球道瞄准并发力，松手投球；也可 ←→ 调角、↑↓ 调力、空格投",
                $"Throw {(_throwsInFrame == 0 ? "①" : "②")} · Pins {CountStanding()}　Drag the lane to aim & power; release to bowl. Or ←→ angle, ↑↓ power, Space");
    }

    private void UpdateScoreboard()
    {
        var marks = new string[10];
        var idx = 0;
        for (var f = 0; f < 9; f++)
        {
            if (idx >= _rolls.Count) { marks[f] = ""; continue; }
            if (_rolls[idx] == 10) { marks[f] = "X"; idx += 1; }
            else if (idx + 1 < _rolls.Count)
            {
                var a = _rolls[idx];
                var b = _rolls[idx + 1];
                if (a + b == 10) marks[f] = (a == 0 ? "-" : a.ToString()) + " /";
                else marks[f] = (a == 0 ? "-" : a.ToString()) + " " + (b == 0 ? "-" : b.ToString());
                idx += 2;
            }
            else { marks[f] = _rolls[idx] == 0 ? "-" : _rolls[idx].ToString(); }
        }
        if (idx < _rolls.Count)
        {
            var t = _rolls.Skip(idx).Take(3).ToList();
            var sb = new System.Text.StringBuilder();
            if (t.Count >= 1) sb.Append(t[0] == 10 ? "X" : (t[0] == 0 ? "-" : t[0].ToString()));
            if (t.Count >= 2)
            {
                if (t[0] == 10) sb.Append(" " + (t[1] == 10 ? "X" : (t[1] == 0 ? "-" : t[1].ToString())));
                else if (t[0] + t[1] == 10) sb.Append(" /");
                else sb.Append(" " + (t[1] == 0 ? "-" : t[1].ToString()));
            }
            if (t.Count >= 3)
            {
                if (t[0] == 10)
                {
                    if (t[1] == 10) sb.Append(" " + (t[2] == 10 ? "X" : (t[2] == 0 ? "-" : t[2].ToString())));
                    else if (t[1] + t[2] == 10) sb.Append(" /");
                    else sb.Append(" " + (t[2] == 0 ? "-" : t[2].ToString()));
                }
                else sb.Append(" " + (t[2] == 10 ? "X" : (t[2] == 0 ? "-" : t[2].ToString())));
            }
            marks[9] = sb.ToString();
        }

        for (var i = 0; i < 10; i++)
        {
            if (_frameMarksTb[i] != null) _frameMarksTb[i]!.Text = marks[i];
            if (_frameCumTb[i] != null) _frameCumTb[i]!.Text = _scored[i] ? _cumulative[i].ToString() : "";
            if (_frameCell[i] != null)
                _frameCell[i]!.BorderBrush = (!_gameOver && i == _frame) ? Brush.Parse("#FF7043") : Brush.Parse("#C7D2E0");
        }
    }
}
