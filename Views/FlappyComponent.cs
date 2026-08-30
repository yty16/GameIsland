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

[ComponentInfo(
    "A1B2C3D4-0017-4AAA-8AAA-000000000017",
    "Flappy Bird 像素小鸟",
    description: "点击拍翅，穿过水管缝隙 / Tap to flap, pass through pipe gaps")]
public class FlappyComponent : ComponentBase
{
    // 游戏区逻辑尺寸
    private new const double Width = 280;
    private new const double Height = 380;
    private const double GroundHeight = 40;

    // 小鸟
    private const double BirdX = 60;
    private const double BirdSize = 20;
    private const double Gravity = 0.4;
    private const double Jump = -6.2;

    // 水管
    private const double PipeWidth = 46;
    private const double PipeGap = 110;
    private const double PipeSpeed = 2;
    private const double PipeSpacing = 170; // 相邻水管水平间距

    private double _birdY = (Height - GroundHeight) / 2;
    private double _vy;
    private readonly List<Pipe> _pipes = new();
    private int _score;
    private bool _started;
    private bool _over;

    private readonly DispatcherTimer _timer = new();
    private readonly GameSettings _settings = GameSettings.Load();
    private readonly Random _rnd = new();

    private Canvas? _canvas;
    private Border? _bird;
    private TextBlock? _scoreText;
    private TextBlock? _statusText;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        _timer.Interval = TimeSpan.FromMilliseconds(24);
        _timer.Tick += (_, _) => Tick();
        StartGame();

        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
        this.Unloaded += (s, e) => { _timer.Stop(); };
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

        var flap = new Button
        {
            Content = Localization.Pick("拍翅", "Flap"),
            FontSize = 11,
            FontWeight = FontWeight.Bold,
            Padding = new Thickness(10, 3),
            Background = Brush.Parse("#FFE082"),
            CornerRadius = new CornerRadius(4)
        };
        flap.Click += (_, _) => Flap();
        header.Children.Add(flap);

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
            Width = Width,
            Height = Height,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
            Background = Brush.Parse("#E1F5FE"),
            ClipToBounds = true
        };

        // 地面
        var ground = new Border
        {
            Width = Width,
            Height = GroundHeight,
            Background = Brush.Parse("#C8E6C9")
        };
        Canvas.SetLeft(ground, 0);
        Canvas.SetTop(ground, Height - GroundHeight);
        _canvas.Children.Add(ground);

        // 小鸟
        _bird = new Border
        {
            Width = BirdSize,
            Height = BirdSize,
            CornerRadius = new CornerRadius(4),
            Background = Brush.Parse("#FDD835"),
            BorderBrush = Brush.Parse("#F9A825"),
            BorderThickness = new Thickness(1)
        };
        Canvas.SetLeft(_bird, BirdX);
        Canvas.SetTop(_bird, _birdY);
        _canvas.Children.Add(_bird);

        root.Children.Add(_canvas);

        // 触摸：点击画布即拍翅
        if (_canvas != null) _canvas.PointerPressed += (_, _) => Flap();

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
        foreach (var p in _pipes)
        {
            _canvas!.Children.Remove(p.Top);
            _canvas.Children.Remove(p.Bottom);
        }
        _pipes.Clear();

        _birdY = (Height - GroundHeight) / 2;
        _vy = 0;
        _score = 0;
        _started = false;
        _over = false;
        _timer.Stop();

        if (_bird != null)
            Canvas.SetTop(_bird, _birdY);

        Render();
    }

    private void Flap()
    {
        if (_over) return;
        if (!_started)
        {
            _started = true;
            _timer.Start();
        }
        _vy = Jump;
        AudioManager.PlayFlap();
    }

    private void SpawnPipe(double x)
    {
        var minTop = 40;
        var maxTop = Height - GroundHeight - PipeGap - 40;
        var gapTop = minTop + _rnd.NextDouble() * (maxTop - minTop);

        var top = new Border
        {
            Width = PipeWidth,
            Height = gapTop,
            Background = Brush.Parse("#43A047"),
            BorderBrush = Brush.Parse("#2E7D32"),
            BorderThickness = new Thickness(0, 0, 0, 2)
        };
        var bottom = new Border
        {
            Width = PipeWidth,
            Height = Height - GroundHeight - (gapTop + PipeGap),
            Background = Brush.Parse("#43A047"),
            BorderBrush = Brush.Parse("#2E7D32"),
            BorderThickness = new Thickness(0, 2, 0, 0)
        };
        Canvas.SetLeft(top, x);
        Canvas.SetTop(top, 0);
        Canvas.SetLeft(bottom, x);
        Canvas.SetTop(bottom, gapTop + PipeGap);
        _canvas!.Children.Add(top);
        _canvas.Children.Add(bottom);
        _pipes.Add(new Pipe { X = x, GapTop = gapTop, Top = top, Bottom = bottom });
    }

    private void Tick()
    {
        if (!_started || _over) return;

        // 物理
        _vy += Gravity;
        _birdY += _vy;

        // 移动水管
        foreach (var p in _pipes)
            p.X -= PipeSpeed;

        // 生成新水管
        var lastX = _pipes.Count > 0 ? _pipes[_pipes.Count - 1].X : double.NegativeInfinity;
        if (lastX < Width - PipeSpacing)
            SpawnPipe(Width);

        // 移除离屏水管
        for (var i = _pipes.Count - 1; i >= 0; i--)
        {
            if (_pipes[i].X + PipeWidth < 0)
            {
                _canvas!.Children.Remove(_pipes[i].Top);
                _canvas.Children.Remove(_pipes[i].Bottom);
                _pipes.RemoveAt(i);
            }
        }

        // 计分：水管右边缘越过小鸟
        foreach (var p in _pipes)
        {
            if (!p.Counted && p.X + PipeWidth < BirdX)
            {
                p.Counted = true;
                _score++;
                AudioManager.PlayScore();
                if (_settings.UpdateBest("flappy", _score))
                    _settings.Save();
            }
        }

        // 碰撞检测
        if (_birdY < 0 || _birdY + BirdSize >= Height - GroundHeight)
        {
            GameOver();
            return;
        }
        foreach (var p in _pipes)
        {
            var overlapX = BirdX + BirdSize > p.X && BirdX < p.X + PipeWidth;
            if (overlapX && (_birdY < p.GapTop || _birdY + BirdSize > p.GapTop + PipeGap))
            {
                GameOver();
                return;
            }
        }

        Render();
    }

    private void GameOver()
    {
        _over = true;
        _timer.Stop();
        AudioManager.PlayGameOver();
        if (_settings.UpdateBest("flappy", _score))
            _settings.Save();
        if (_statusText != null)
            _statusText.Text = Localization.Pick($"游戏结束！穿过 {_score} 个水管。点击「重开」再来。", $"Game over! Passed {_score} pipes. Tap 'Restart' to play again.");
        if (_scoreText != null)
            _scoreText.Text = Localization.Pick($"得分: {_score}  (最高 {_settings.GetBest("flappy")})", $"Score: {_score}  (Best {_settings.GetBest("flappy")})");
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space || e.Key == Key.Up || e.Key == Key.W)
            Flap();
    }

    private void Render()
    {
        if (_bird != null)
            Canvas.SetTop(_bird, _birdY);

        foreach (var p in _pipes)
        {
            Canvas.SetLeft(p.Top, p.X);
            Canvas.SetLeft(p.Bottom, p.X);
        }

        if (_scoreText != null)
            _scoreText.Text = Localization.Pick($"得分: {_score}  (最高 {_settings.GetBest("flappy")})", $"Score: {_score}  (Best {_settings.GetBest("flappy")})");

        if (_statusText != null && !_over)
            _statusText.Text = _started ? Localization.Pick("空格 / ↑ / 拍翅 按钮控制", "Space / ↑ / Flap button to control") : Localization.Pick("点击 / 空格 拍翅起飞", "Tap / Space to flap and take off");
    }

    private sealed class Pipe
    {
        public double X;
        public double GapTop;
        public bool Counted;
        public Border Top = null!;
        public Border Bottom = null!;
    }
}
