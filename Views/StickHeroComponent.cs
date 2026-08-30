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
    "A1B2C3D4-000D-4AAA-8AAA-00000000000D",
    "Stick Hero 小人过桥",
    description: "按住生长木杆，搭桥过沟得分 / Hold to grow the stick, bridge the gap for points")]
public class StickHeroComponent : ComponentBase
{
    private const double CanvasW = 400;
    private const double CanvasH = 340;
    private const double PlatformTop = 230;
    private const double PlatformHeight = 110;
    private const double PlatformW = 64;
    private const double AnchorX = 112;
    private const double StickWidth = 6;
    private const double StickMax = PlatformTop - 14;

    private const double GrowPerTick = 4.0;
    private const double FallPerTick = 8.0;
    private const double WalkPerTick = 3.0;
    private const double Gravity = 0.6;

    private const double HeroHeadR = 9;
    private const double HeroBodyW = 14;
    private const double HeroBodyH = 26;

    private enum Phase { Wait, Grow, Fall, Walk, Land, Dying, Over }

    private readonly List<(double left, double width)> _platforms = new();
    private readonly Random _rnd = new();
    private readonly DispatcherTimer _timer = new();
    private readonly GameSettings _settings = GameSettings.Load();

    private int _currentIndex;
    private double _footX;
    private double _heroX;
    private double _camX;
    private double _stickLen;
    private double _stickAngle;
    private double _landTarget;
    private double _heroFall;
    private double _fallV;
    private Phase _phase = Phase.Wait;
    private int _score;

    private Canvas? _canvas;
    private StackPanel? _root;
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
        _root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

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
        _root.Children.Add(header);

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
        _root.Children.Add(_canvas);

        _statusText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#888888"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        _root.Children.Add(_statusText);

        _root.PointerReleased += OnPointerReleased;

        Content = _root;
    }

    private void StartGame()
    {
        _platforms.Clear();
        _currentIndex = 0;
        _score = 0;
        _platforms.Add((CanvasW * 0.12, PlatformW));
        GenerateNextPlatform();

        _footX = _platforms[0].left + _platforms[0].width;
        _heroX = _footX;
        _camX = _heroX - AnchorX;
        _stickLen = 0;
        _stickAngle = 0;
        _landTarget = 0;
        _heroFall = 0;
        _fallV = 0;
        _phase = Phase.Wait;

        UpdateScoreText();
        SetStatus(Localization.Pick("按住画面蓄力伸长木棍，松手搭桥过桥。", "Hold to grow the stick, release to drop the bridge."));
        Render();
    }

    private void GenerateNextPlatform()
    {
        var last = _platforms[^1];
        var gap = 72 + _rnd.NextDouble() * 88;
        var width = 40 + _rnd.NextDouble() * 24;
        _platforms.Add((last.left + last.width + gap, width));
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_canvas == null) return;
        if (_phase == Phase.Wait)
        {
            _phase = Phase.Grow;
            _stickLen = 0;
            _stickAngle = 0;
            SetStatus(Localization.Pick("蓄力中…松手让木棍倒下搭桥。", "Growing… release to drop the stick."));
        }
        else if (_phase == Phase.Over)
        {
            StartGame();
        }
        e.Handled = true;
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_phase == Phase.Grow)
        {
            _phase = Phase.Fall;
            AudioManager.PlayMove();
        }
        e.Handled = true;
    }

    private void Tick()
    {
        switch (_phase)
        {
            case Phase.Grow:
                _stickLen += GrowPerTick;
                if (_stickLen >= StickMax) _stickLen = StickMax;
                break;

            case Phase.Fall:
                _stickAngle += FallPerTick;
                if (_stickAngle >= 90)
                {
                    _stickAngle = 90;
                    _phase = Phase.Walk;
                }
                break;

            case Phase.Walk:
                _heroX += WalkPerTick;
                if (_heroX >= _footX + _stickLen)
                {
                    _heroX = _footX + _stickLen;
                    EvaluateLanding();
                }
                break;

            case Phase.Land:
                _heroX += WalkPerTick;
                if (_heroX >= _landTarget)
                {
                    _heroX = _landTarget;
                    PassPlatform();
                }
                break;

            case Phase.Dying:
                _fallV += Gravity;
                _heroFall += _fallV;
                if (_heroFall > CanvasH)
                {
                    _phase = Phase.Over;
                    ShowOver();
                }
                break;
        }

        _camX = _heroX - AnchorX;
        Render();
    }

    private void EvaluateLanding()
    {
        var land = _footX + _stickLen;
        var next = _platforms[_currentIndex + 1];
        if (land >= next.left && land <= next.left + next.width)
        {
            _landTarget = next.left + next.width;
            _phase = Phase.Land;
        }
        else
        {
            _fallV = 0;
            _phase = Phase.Dying;
        }
    }

    private void PassPlatform()
    {
        _currentIndex++;
        _score++;
        AudioManager.PlayScore();
        if (_settings.UpdateBest("bridge", _score))
        {
            _settings.Save();
        }

        GenerateNextPlatform();
        if (_platforms.Count > 3)
        {
            _platforms.RemoveAt(0);
            _currentIndex--;
        }

        _footX = _platforms[_currentIndex].left + _platforms[_currentIndex].width;
        _heroX = _footX;
        _stickLen = 0;
        _stickAngle = 0;
        _heroFall = 0;
        _fallV = 0;
        _phase = Phase.Wait;

        UpdateScoreText();
        SetStatus(Localization.Pick("过桥！继续按住蓄力。", "Crossed! Hold again to grow the stick."));
    }

    private void ShowOver()
    {
        UpdateScoreText();
        SetStatus(Localization.Pick(
            $"掉下去了！过了 {_score} 座桥，最高 {_settings.GetBest("bridge")}。点击画面或「重开」再来。",
            $"Fell down! Crossed {_score} bridges, best {_settings.GetBest("bridge")}. Tap the screen or 'Restart' to retry."));
    }

    private void UpdateScoreText()
    {
        if (_scoreText != null)
            _scoreText.Text = Localization.Pick($"过桥: {_score}  (最高 {_settings.GetBest("bridge")})", $"Bridges: {_score}  (Best {_settings.GetBest("bridge")})");
    }

    private void SetStatus(string text)
    {
        if (_statusText != null) _statusText.Text = text;
    }

    private void Render()
    {
        if (_canvas == null) return;
        _canvas.Children.Clear();

        foreach (var p in _platforms)
        {
            var sx = p.left - _camX;
            if (sx > CanvasW || sx + p.width < 0) continue;
            AddRect(sx, PlatformTop, p.width, PlatformHeight, "#8D6E63");
            AddRect(sx, PlatformTop, p.width, 6, "#6DBE45");
        }

        if (_stickLen > 0)
        {
            var rad = _stickAngle * Math.PI / 180.0;
            var bx = _footX - _camX;
            var by = PlatformTop;
            var tx = bx + _stickLen * Math.Sin(rad);
            var ty = by - _stickLen * Math.Cos(rad);
            var dx = tx - bx;
            var dy = ty - by;
            var len = Math.Max(1.0, Math.Sqrt(dx * dx + dy * dy));
            var ang = Math.Atan2(dy, dx) * 180.0 / Math.PI;

            var stick = new Border
            {
                Width = len,
                Height = StickWidth,
                Background = Brush.Parse("#C8A165"),
                CornerRadius = new CornerRadius(2)
            };
            Canvas.SetLeft(stick, bx);
            Canvas.SetTop(stick, by - StickWidth / 2.0);
            stick.RenderTransform = new RotateTransform(ang, 0, StickWidth / 2.0);
            _canvas.Children.Add(stick);
        }

        var hx = _heroX - _camX;
        var hy = PlatformTop - HeroBodyH / 2.0 + _heroFall;

        var head = new Ellipse
        {
            Width = HeroHeadR * 2,
            Height = HeroHeadR * 2,
            Fill = Brush.Parse("#F2C9A0")
        };
        Canvas.SetLeft(head, hx - HeroHeadR);
        Canvas.SetTop(head, hy - HeroBodyH / 2.0 - HeroHeadR * 2 + 2);
        _canvas.Children.Add(head);

        var body = new Border
        {
            Width = HeroBodyW,
            Height = HeroBodyH,
            Background = Brush.Parse("#3E7BD1"),
            CornerRadius = new CornerRadius(3)
        };
        Canvas.SetLeft(body, hx - HeroBodyW / 2.0);
        Canvas.SetTop(body, hy - HeroBodyH / 2.0);
        _canvas.Children.Add(body);

        if (_phase == Phase.Over) RenderOverVeil();
    }

    private void RenderOverVeil()
    {
        if (_canvas == null) return;

        var veil = new Border
        {
            Width = CanvasW,
            Height = CanvasH,
            Background = Brush.Parse("#4D000000"),
            IsHitTestVisible = false
        };
        _canvas.Children.Add(veil);

        var panelW = 230.0;
        var panelH = 92.0;
        var panel = new Border
        {
            Width = panelW,
            Height = panelH,
            Background = Brush.Parse("#FAFAFA"),
            CornerRadius = new CornerRadius(10),
            IsHitTestVisible = false
        };
        var box = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 6
        };
        box.Children.Add(new TextBlock
        {
            Text = Localization.Pick("掉下去了！", "Fell down!"),
            FontSize = 18,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            HorizontalAlignment = HorizontalAlignment.Center
        });
        box.Children.Add(new TextBlock
        {
            Text = Localization.Pick($"过了 {_score} 座桥 · 最高 {_settings.GetBest("bridge")}", $"Crossed {_score} · Best {_settings.GetBest("bridge")}"),
            FontSize = 12,
            Foreground = Brush.Parse("#888888"),
            HorizontalAlignment = HorizontalAlignment.Center
        });
        box.Children.Add(new TextBlock
        {
            Text = Localization.Pick("点击画面再来一次", "Tap to retry"),
            FontSize = 11,
            Foreground = Brush.Parse("#3E7BD1"),
            HorizontalAlignment = HorizontalAlignment.Center
        });
        panel.Child = box;
        Canvas.SetLeft(panel, (CanvasW - panelW) / 2.0);
        Canvas.SetTop(panel, (CanvasH - panelH) / 2.0);
        _canvas.Children.Add(panel);
    }

    private void AddRect(double x, double y, double w, double h, string color)
    {
        if (_canvas == null) return;
        var r = new Border { Width = w, Height = h, Background = Brush.Parse(color) };
        Canvas.SetLeft(r, x);
        Canvas.SetTop(r, y);
        _canvas.Children.Add(r);
    }
}
