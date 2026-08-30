using Avalonia;
using Avalonia.Controls;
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
    "A1B2C3D4-000D-4AAA-8AAA-00000000000D",
    "Stick Hero 小人过桥",
    description: "按住生长木杆，搭桥过沟得分 / Hold to grow the stick, bridge the gap for points")]
public class StickHeroComponent : ComponentBase
{
    // ---- 画布与尺寸常量 ----
    private const double CanvasW = 400;
    private const double CanvasH = 340;
    private const double PlatformTop = 230;   // 平台顶部 y（世界坐标）
    private const double PlatformHeight = 110;
    private const double HeroSize = 20;
    private const double HeroScreenX = 150;    // 小人固定屏幕 x，世界随镜头滚动
    private const double StickWidth = 6;

    // ---- 节奏常量（每 tick） ----
    private const double GrowPerTick = 3.0;    // 木杆生长速度
    private const double FallPerTick = 7.0;    // 木杆倒下角速度（度）
    private const double WalkPerTick = 4.5;    // 小人行走速度

    private enum Phase { Idle, Growing, Falling, Walking, Over }

    // ---- 游戏状态 ----
    private readonly System.Collections.Generic.List<(double left, double width)> _platforms = new();
    private int _currentIndex;
    private double _heroX;          // 小人世界 x（位于当前平台右端）
    private double _camX;           // 镜头偏移
    private double _stickLen;       // 木杆长度
    private double _stickAngle;     // 木杆角度（0=竖直向上，90=水平向右）
    private double _heroTargetX;    // 行走目标
    private Phase _phase = Phase.Idle;
    private int _score;
    private readonly System.Random _rnd = new();

    private readonly DispatcherTimer _timer = new();
    private readonly GameSettings _settings = GameSettings.Load();

    private Canvas? _canvas;
    private TextBlock? _scoreText;
    private TextBlock? _statusText;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        StartGame();

        _timer.Interval = TimeSpan.FromMilliseconds(16);
        _timer.Tick += (_, _) => Tick();
        _timer.Start();

        this.Unloaded += (_, _) => _timer.Stop();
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
        restart.Click += (_, _) => StartGame();
        header.Children.Add(restart);
        root.Children.Add(header);

        _canvas = new Canvas
        {
            Width = CanvasW,
            Height = CanvasH,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Brush.Parse("#BBDEFB"),
            ClipToBounds = true
        };
        _canvas.PointerPressed += OnPointerPressed;
        _canvas.PointerReleased += OnPointerReleased;
        _canvas.Cursor = new Cursor(StandardCursorType.Hand);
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

    private void StartGame()
    {
        _platforms.Clear();
        _platforms.Add((40, 90));          // 起始平台
        _currentIndex = 0;
        GenerateNextPlatform();            // 生成下一平台

        _heroX = _platforms[0].left + _platforms[0].width;
        _camX = _heroX - HeroScreenX;
        _stickLen = 0;
        _stickAngle = 0;
        _score = 0;
        _phase = Phase.Idle;

        UpdateScoreText();
        if (_statusText != null)
            _statusText.Text = Localization.Pick("按住画面生长木杆，松开搭桥。长度正好搭到下一平台即可过关。", "Hold to grow the stick, release to drop the bridge. Land exactly on the next platform to pass.");
        Render();
    }

    private void GenerateNextPlatform()
    {
        var last = _platforms[^1];
        var gap = _rnd.Next(60, 181);       // 沟宽
        var width = _rnd.Next(45, 121);     // 平台宽
        var left = last.left + last.width + gap;
        _platforms.Add((left, width));
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_phase == Phase.Idle)
        {
            _phase = Phase.Growing;
            _stickLen = 0;
            _stickAngle = 0;
            if (_statusText != null) _statusText.Text = Localization.Pick("生长中…松开让木杆倒下搭桥。", "Growing… release to drop the stick.");
        }
        e.Handled = true;
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_phase == Phase.Growing)
        {
            _phase = Phase.Falling;
        }
        e.Handled = true;
    }

    private void Tick()
    {
        switch (_phase)
        {
            case Phase.Growing:
                _stickLen += GrowPerTick;
                if (_stickLen > 400) _stickLen = 400; // 安全上限
                break;

            case Phase.Falling:
                _stickAngle += FallPerTick;
                if (_stickAngle >= 90)
                {
                    _stickAngle = 90;
                    Evaluate();
                }
                break;

            case Phase.Walking:
                _heroX += WalkPerTick;
                if (_heroX >= _heroTargetX)
                {
                    _heroX = _heroTargetX;
                    OnReachNext();
                }
                break;
        }

        _camX = _heroX - HeroScreenX; // 镜头始终跟随小人
        Render();
    }

    private void Evaluate()
    {
        var tipX = _heroX + _stickLen;                  // 木杆顶端世界 x
        var next = _platforms[_currentIndex + 1];
        if (tipX >= next.left && tipX <= next.left + next.width)
        {
            _heroTargetX = next.left + next.width;      // 走到下一平台右端
            _phase = Phase.Walking;
        }
        else
        {
            GameOver();
        }
    }

    private void OnReachNext()
    {
        _currentIndex++;
        _score++;
        AudioManager.PlayScore();
        if (_settings.UpdateBest("bridge", _score))
        {
            _settings.Save();
        }
        GenerateNextPlatform();
        _stickLen = 0;
        _stickAngle = 0;
        _phase = Phase.Idle;
        UpdateScoreText();
        if (_statusText != null) _statusText.Text = Localization.Pick("过关！继续按住生长木杆。", "Passed! Hold again to grow the stick.");
    }

    private void GameOver()
    {
        _phase = Phase.Over;
        AudioManager.PlayGameOver();
        UpdateScoreText();
        if (_statusText != null)
            _statusText.Text = Localization.Pick($"游戏结束！本次得分 {_score}，最高 {_settings.GetBest("bridge")}。点击「重开」再来。", $"Game over! Score this run {_score}, best {_settings.GetBest("bridge")}. Tap 'Restart' to retry.");
    }

    private void UpdateScoreText()
    {
        if (_scoreText != null)
            _scoreText.Text = Localization.Pick($"得分: {_score}  (最高 {_settings.GetBest("bridge")})", $"Score: {_score}  (Best {_settings.GetBest("bridge")})");
    }

    private void Render()
    {
        if (_canvas == null) return;
        _canvas.Children.Clear();

        // 平台（棕色矩形）
        foreach (var p in _platforms)
        {
            var screenLeft = p.left - _camX;
            if (screenLeft > CanvasW || screenLeft + p.width < 0) continue;

            var plat = new Border
            {
                Width = p.width,
                Height = PlatformHeight,
                Background = Brush.Parse("#8D6E63"),
                CornerRadius = new CornerRadius(2)
            };
            Canvas.SetLeft(plat, screenLeft);
            Canvas.SetTop(plat, PlatformTop);
            _canvas.Children.Add(plat);
        }

        // 木杆（用三角函数直接算两端坐标，避免 RotateTransform 原点歧义）
        if (_stickLen > 0)
        {
            // 木杆根部固定在当前平台右端边缘（世界坐标）
            var baseWorldX = _heroX;
            var baseWorldY = PlatformTop;
            var rad = _stickAngle * Math.PI / 180.0;
            // 角度定义：0=竖直向上生长，90°=水平向右倒下搭桥
            var tipWorldX = baseWorldX + _stickLen * Math.Sin(rad);
            var tipWorldY = baseWorldY - _stickLen * Math.Cos(rad);

            var baseScreenX = baseWorldX - _camX;
            var baseScreenY = baseWorldY;  // 平台顶部，不需要减 cam（无纵向滚动）
            var tipScreenX = tipWorldX - _camX;
            var tipScreenY = tipWorldY;

            var stick = new Border
            {
                Width = Math.Max(1.0, Math.Sqrt((tipScreenX - baseScreenX) * (tipScreenX - baseScreenX) +
                                                  (tipScreenY - baseScreenY) * (tipScreenY - baseScreenY))),
                Height = StickWidth,
                Background = Brush.Parse("#5D4037"),
                CornerRadius = new CornerRadius(2)
            };
            // 定位到起点，再按方向旋转
            var cx = tipScreenX - baseScreenX;
            var cy = tipScreenY - baseScreenY;
            var angleDeg = Math.Atan2(cy, cx) * 180.0 / Math.PI;
            Canvas.SetLeft(stick, baseScreenX);
            Canvas.SetTop(stick, baseScreenY - StickWidth / 2);
            stick.RenderTransform = new RotateTransform(angleDeg, 0, StickWidth / 2);
            _canvas.Children.Add(stick);
        }

        // 小人（方块 + emoji）
        var hero = new TextBlock
        {
            Text = "🧍",
            FontSize = HeroSize,
            LineHeight = HeroSize
        };
        Canvas.SetLeft(hero, _heroX - _camX - HeroSize / 2);
        Canvas.SetTop(hero, PlatformTop - HeroSize);
        _canvas.Children.Add(hero);
    }
}
