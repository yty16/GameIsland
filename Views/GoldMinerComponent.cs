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
    "A1B2C3D4-0027-4AAA-8AAA-000000000027",
    "Gold Miner 黄金矿工",
    description: "放出钩子抓取金块钻石，限时赚分 / Lower the hook to grab gold and gems; score within the time limit")]
public class GoldMinerComponent : ComponentBase
{
    private const double CanvasW = 300;
    private const double CanvasH = 340;
    private const double PivotX = 150;
    private const double PivotY = 36;
    private const double MinLen = 24;
    private const double MaxLen = 282;
    private const double SwingSpeed = 1.6;     // 度/帧
    private const double MaxAngle = 78;        // 偏离竖直的最大角
    private const double ExtendSpeed = 6.5;    // 钩子伸出速度
    private const double HookR = 6;
    private const int GameSeconds = 60;

    private enum HookState { Swing, Extend, Retract }

    private class Item
    {
        public double Cx;
        public double Cy;
        public double Radius;
        public int Value;
        public double RetractSpeed;
        public string Type = "";
        public Control Shape = null!;
        public bool Collected = false;
    }

    private readonly DispatcherTimer _timer = new();
    private readonly GameSettings _settings = GameSettings.Load();
    private readonly Random _rnd = new();

    private readonly List<Item> _items = new();
    private readonly Canvas _canvas = new();
    private Line _rope = null!;
    private Ellipse _hookTip = null!;

    private double _angle = 0;
    private int _angleDir = 1;
    private double _len = MinLen;
    private HookState _state = HookState.Swing;
    private Item? _grabbed;

    private int _score;
    private int _timeLeftMs = GameSeconds * 1000;
    private bool _over;

    private TextBlock? _scoreText;
    private TextBlock? _timeText;
    private TextBlock? _statusText;

    public GoldMinerComponent()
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
        _timer.Interval = TimeSpan.FromMilliseconds(30);
        _timer.Tick += (_, _) => Tick();
        StartGame();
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
            VerticalAlignment = VerticalAlignment.Center,
            Text = Localization.Pick("得分: 0", "Score: 0")
        };
        header.Children.Add(_scoreText);

        _timeText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#C62828"),
            VerticalAlignment = VerticalAlignment.Center,
            Text = Localization.Pick("时间: 60", "Time: 60")
        };
        header.Children.Add(_timeText);

        var drop = new Button
        {
            Content = Localization.Pick("放钩", "Drop Hook"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#FFF3E0"),
            CornerRadius = new CornerRadius(4)
        };
        drop.Click += (_, _) => DropHook();
        header.Children.Add(drop);

        var restart = new Button
        {
            Content = Localization.Pick("重开", "Restart"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        restart.Click += (_, _) => StartGame();
        header.Children.Add(restart);
        root.Children.Add(header);

        _canvas.Width = CanvasW;
        _canvas.Height = CanvasH;
        _canvas.HorizontalAlignment = HorizontalAlignment.Center;
        _canvas.Background = Brush.Parse("#3E2723");
        _canvas.PointerPressed += (_, _) => DropHook();

        _rope = new Line
        {
            Stroke = Brush.Parse("#FFE0B2"),
            StrokeThickness = 3,
            StartPoint = new Point(PivotX, PivotY)
        };
        _canvas.Children.Add(_rope);

        _hookTip = new Ellipse
        {
            Width = HookR * 2,
            Height = HookR * 2,
            Fill = Brush.Parse("#FFCC80"),
            Stroke = Brush.Parse("#BF360C"),
            StrokeThickness = 1.5
        };
        _canvas.Children.Add(_hookTip);

        root.Children.Add(_canvas);

        _statusText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#888888"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Text = Localization.Pick("空格/点击放钩，钩中金块钻石加分，限时 60 秒。", "Space or tap to drop the hook; catch gold and gems for points, 60s limit.")
        };
        root.Children.Add(_statusText);

        Content = root;
    }

    private void StartGame()
    {
        _score = 0;
        _timeLeftMs = GameSeconds * 1000;
        _over = false;
        _angle = 0;
        _angleDir = 1;
        _len = MinLen;
        _state = HookState.Swing;
        _grabbed = null;

        GenerateItems();
        _timer.Start();
        Render();
    }

    private void GenerateItems()
    {
        foreach (var it in _items)
            _canvas.Children.Remove(it.Shape);
        _items.Clear();

        var defs = new (string type, int value, double r, double rspeed, string color)[]
        {
            ("diamond", 600, 12, 4.5, "#00E5FF"),
            ("gold", 300, 18, 3.5, "#FFD700"),
            ("small", 150, 12, 5.0, "#FFC107"),
            ("rock", 40, 22, 1.8, "#9E9E9E")
        };

        var count = 11;
        var attempts = 0;
        while (_items.Count < count && attempts < 400)
        {
            attempts++;
            var def = defs[_rnd.Next(defs.Length)];
            var cx = 18 + _rnd.NextDouble() * (CanvasW - 36);
            var cy = 150 + _rnd.NextDouble() * (CanvasH - 175);
            var ok = true;
            foreach (var ex in _items)
                if (Math.Sqrt((ex.Cx - cx) * (ex.Cx - cx) + (ex.Cy - cy) * (ex.Cy - cy)) < ex.Radius + def.r + 6)
                { ok = false; break; }
            if (!ok) continue;

            Control shape;
            if (def.type == "diamond")
            {
                shape = new Rectangle
                {
                    Width = def.r * 2,
                    Height = def.r * 2,
                    Fill = Brush.Parse(def.color),
                    Stroke = Brush.Parse("#006064"),
                    StrokeThickness = 1.5,
                    RadiusX = 2,
                    RadiusY = 2
                };
            }
            else
            {
                shape = new Ellipse
                {
                    Width = def.r * 2,
                    Height = def.r * 2,
                    Fill = Brush.Parse(def.color),
                    Stroke = Brush.Parse("#000000"),
                    StrokeThickness = 1
                };
            }
            Canvas.SetLeft(shape, cx - def.r);
            Canvas.SetTop(shape, cy - def.r);
            _canvas.Children.Add(shape);

            _items.Add(new Item
            {
                Cx = cx,
                Cy = cy,
                Radius = def.r,
                Value = def.value,
                RetractSpeed = def.rspeed,
                Type = def.type,
                Shape = shape
            });
        }
    }

    private void DropHook()
    {
        if (_over || _state != HookState.Swing) return;
        _state = HookState.Extend;
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space) DropHook();
    }

    private void Tick()
    {
        if (_over) return;

        _timeLeftMs -= 30;
        if (_timeLeftMs <= 0)
        {
            _timeLeftMs = 0;
            GameOver();
            return;
        }

        switch (_state)
        {
            case HookState.Swing:
                _angle += SwingSpeed * _angleDir;
                if (_angle >= MaxAngle) { _angle = MaxAngle; _angleDir = -1; }
                else if (_angle <= -MaxAngle) { _angle = -MaxAngle; _angleDir = 1; }
                break;

            case HookState.Extend:
                _len += ExtendSpeed;
                if (CheckGrab()) { _state = HookState.Retract; }
                else if (_len >= MaxLen) { _len = MaxLen; _state = HookState.Retract; }
                break;

            case HookState.Retract:
                var speed = _grabbed?.RetractSpeed ?? 5.0;
                _len -= speed;
                if (_grabbed != null)
                {
                    var (tx, ty) = Tip();
                    _grabbed.Cx = tx;
                    _grabbed.Cy = ty;
                    Canvas.SetLeft(_grabbed.Shape, tx - _grabbed.Radius);
                    Canvas.SetTop(_grabbed.Shape, ty - _grabbed.Radius);
                }
                if (_len <= MinLen)
                {
                    _len = MinLen;
                    if (_grabbed != null)
                    {
                        _score += _grabbed.Value;
                        AudioManager.PlayScore();
                        _canvas.Children.Remove(_grabbed.Shape);
                        _items.Remove(_grabbed);
                        _grabbed = null;
                    }
                    _state = HookState.Swing;
                }
                break;
        }

        Render();
    }

    private bool CheckGrab()
    {
        var (tx, ty) = Tip();
        foreach (var it in _items)
        {
            var d = Math.Sqrt((it.Cx - tx) * (it.Cx - tx) + (it.Cy - ty) * (it.Cy - ty));
            if (d <= it.Radius + HookR)
            {
                _grabbed = it;
                return true;
            }
        }
        return false;
    }

    private (double x, double y) Tip()
    {
        var rad = _angle * Math.PI / 180.0;
        return (PivotX + _len * Math.Sin(rad), PivotY + _len * Math.Cos(rad));
    }

    private void GameOver()
    {
        _over = true;
        AudioManager.PlayGameOver();
        _timer.Stop();
        var best = _settings.GetBest("goldminer");
        var isNew = _settings.UpdateBest("goldminer", _score);
        _settings.Save();
        if (_statusText != null)
            _statusText.Text = isNew
                ? Localization.Pick($"时间到！得分 {_score}，新纪录！点击「重开」再来。", $"Time's up! Score {_score}, new record! Tap 'Restart' to play again.")
                : Localization.Pick($"时间到！得分 {_score}，最高 {best}。点击「重开」再来。", $"Time's up! Score {_score}, best {best}. Tap 'Restart' to play again.");
        Render();
    }

    private void Render()
    {
        var (tx, ty) = Tip();
        _rope.EndPoint = new Point(tx, ty);
        Canvas.SetLeft(_hookTip, tx - HookR);
        Canvas.SetTop(_hookTip, ty - HookR);

        if (_scoreText != null)
            _scoreText.Text = Localization.Pick($"得分: {_score}  (最高 {_settings.GetBest("goldminer")})", $"Score: {_score}  (Best: {_settings.GetBest("goldminer")})");
        if (_timeText != null)
            _timeText.Text = Localization.Pick($"时间: {(_timeLeftMs + 999) / 1000}", $"Time: {(_timeLeftMs + 999) / 1000}");
        if (_statusText != null && !_over)
            _statusText.Text = _state == HookState.Swing
                ? Localization.Pick("空格/点击放钩，钩中金块钻石加分，限时 60 秒。", "Space or tap to drop the hook; catch gold and gems for points, 60s limit.")
                : Localization.Pick("钩子收放中…", "Retracting hook…");
    }
}
