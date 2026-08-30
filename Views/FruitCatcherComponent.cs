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

[ComponentInfo("A1B2C3D4-0018-4AAA-8AAA-000000000018", "Fruit Catcher 接水果", description: "移动篮子接住掉落的水果 / Move the basket to catch falling fruit")]
public class FruitCatcherComponent : ComponentBase
{
    private const double BoardW = 280;
    private const double BoardH = 360;
    private const double BasketW = 50;
    private const double BasketH = 28;
    private const double BasketSpeed = 7;   // 篮子每 tick 移动像素
    private const double FruitSize = 28;
    private const double BasketMarginBottom = 8;

    private readonly List<Fruit> _fruits = new();
    private readonly string[] _emojis = { "🍎", "🍊", "🍇", "🍉", "🍓", "🍌", "🍑", "🍐" };
    private readonly Random _rnd = new();
    private readonly DispatcherTimer _timer = new();
    private readonly GameSettings _settings = GameSettings.Load();

    private double _basketX;
    private int _basketDir;       // -1 左, 0 停, 1 右
    private int _score;
    private int _lives = 3;
    private int _ticksToNextSpawn;
    private bool _over;

    private Canvas? _board;
    private Border? _basket;
    private TextBlock? _scoreText;
    private TextBlock? _statusText;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        _timer.Tick += (_, _) => Tick();
        StartGame();

        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.KeyDown += OnKeyDown;
        this.PointerPressed += (_, _) => this.Focus();
        this.Unloaded += (s, e) => { _timer.Stop(); };
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        // 顶部：分数 / 最高分 / 剩余命数
        _scoreText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        root.Children.Add(_scoreText);

        // 屏幕按钮：← / 重开 / →
        var left = MakeMoveButton("←", -1);
        var right = MakeMoveButton("→", 1);
        var restart = new Button
        {
            Content = Localization.Pick("重开", "Restart"),
            FontSize = 11,
            Padding = new Thickness(10, 3),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        restart.Click += (_, _) => StartGame();

        var center = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        center.Children.Add(left);
        center.Children.Add(restart);
        center.Children.Add(right);
        root.Children.Add(center);

        // 游戏画布
        _board = new Canvas
        {
            Width = BoardW,
            Height = BoardH,
            Background = Brush.Parse("#E1F5FE"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
            ClipToBounds = true
        };

        _basket = new Border
        {
            Width = BasketW,
            Height = BasketH,
            Background = Brush.Parse("#FF9800"),
            CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        _basket.Child = new TextBlock
        {
            Text = "🧺",
            FontSize = 18,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center
        };
        Canvas.SetLeft(_basket, (BoardW - BasketW) / 2d);
        Canvas.SetTop(_basket, BoardH - BasketH - BasketMarginBottom);
        _board.Children.Add(_basket);
        root.Children.Add(_board);

        // 触摸：篮子跟随手指拖动
        _board.PointerMoved += (_, e) => MoveBasketTo(e.GetPosition(_board).X);
        _board.PointerPressed += (_, e) => MoveBasketTo(e.GetPosition(_board).X);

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

    private Button MakeMoveButton(string label, int dir)
    {
        var b = new Button
        {
            Content = label,
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            Width = 40,
            Height = 30,
            Background = Brush.Parse("#FFB74D"),
            Foreground = Brushes.White,
            CornerRadius = new CornerRadius(4)
        };
        b.PointerPressed += (_, _) => _basketDir = dir;
        b.PointerReleased += (_, _) => { if (_basketDir == dir) _basketDir = 0; };
        b.PointerExited += (_, _) => { if (_basketDir == dir) _basketDir = 0; };
        return b;
    }

    private void MoveBasketTo(double x)
    {
        if (_basket == null) return;
        _basketX = Math.Clamp(x - BasketW / 2, 0, BoardW - BasketW);
        Canvas.SetLeft(_basket, _basketX);
    }

    private void StartGame()
    {
        if (_board != null)
            foreach (var f in _fruits)
                _board.Children.Remove(f.Control);
        _fruits.Clear();

        _score = 0;
        _lives = 3;
        _over = false;
        _basketDir = 0;
        _basketX = (BoardW - BasketW) / 2d;
        if (_basket != null) Canvas.SetLeft(_basket, _basketX);

        _ticksToNextSpawn = 20;
        SpawnFruit();

        _timer.Interval = TimeSpan.FromMilliseconds(30);
        _timer.Start();

        RenderHeader();
        if (_statusText != null)
            _statusText.Text = Localization.Pick("← → 移动篮子，接住掉落的水果！", "← → Move the basket to catch the falling fruit!");
    }

    private void SpawnFruit()
    {
        if (_board == null) return;
        var emoji = _emojis[_rnd.Next(_emojis.Length)];
        var x = _rnd.Next(0, Math.Max(1, (int)(BoardW - FruitSize)));

        var border = new Border
        {
            Width = FruitSize,
            Height = FruitSize,
            Background = Brush.Parse("#FFF3E0"),
            CornerRadius = new CornerRadius(FruitSize / 2d),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        border.Child = new TextBlock
        {
            Text = emoji,
            FontSize = 20,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center
        };
        Canvas.SetLeft(border, x);
        Canvas.SetTop(border, -FruitSize);
        _board.Children.Add(border);
        _fruits.Add(new Fruit { X = x, Y = -FruitSize, Control = border });
    }

    private void Tick()
    {
        if (_over) return;

        // 篮子移动（速度恒定）
        _basketX += _basketDir * BasketSpeed;
        if (_basketX < 0) _basketX = 0;
        if (_basketX > BoardW - BasketW) _basketX = BoardW - BasketW;
        if (_basket != null) Canvas.SetLeft(_basket, _basketX);

        // 生成水果
        if (--_ticksToNextSpawn <= 0)
        {
            SpawnFruit();
            _ticksToNextSpawn = 30 + _rnd.Next(0, 25);
        }

        // 下落 + 碰撞检测
        var speed = 1.8 + Math.Min(_score / 60.0, 4.0);
        var basketTop = BoardH - BasketH - BasketMarginBottom;
        var basketLeft = _basketX;
        var basketRight = _basketX + BasketW;

        for (var i = _fruits.Count - 1; i >= 0; i--)
        {
            var f = _fruits[i];
            f.Y += speed;
            Canvas.SetTop(f.Control, f.Y);

            var fruitLeft = f.X;
            var fruitRight = f.X + FruitSize;
            var fruitBottom = f.Y + FruitSize;

            var caught = fruitBottom >= basketTop &&
                         f.Y <= basketTop + BasketH &&
                         fruitRight >= basketLeft &&
                         fruitLeft <= basketRight;

            if (caught)
            {
                _board!.Children.Remove(f.Control);
                _fruits.RemoveAt(i);
                AddScore(10);
                continue;
            }

            if (f.Y > BoardH)
            {
                _board!.Children.Remove(f.Control);
                _fruits.RemoveAt(i);
                LoseLife();
                if (_over) return;
            }
        }

        RenderHeader();
    }

    private void AddScore(int delta)
    {
        _score += delta;
        AudioManager.PlayScore();
        if (_settings.UpdateBest("fruit", _score))
            _settings.Save();
        RenderHeader();
    }

    private void LoseLife()
    {
        _lives--;
        if (_lives <= 0)
        {
            _lives = 0;
            GameOver();
        }
        RenderHeader();
    }

    private void GameOver()
    {
        _over = true;
        _timer.Stop();
        AudioManager.PlayGameOver();
        _settings.UpdateBest("fruit", _score);
        _settings.Save();
        RenderHeader();
        if (_statusText != null)
            _statusText.Text = Localization.Pick($"游戏结束！得分 {_score}。点击「重开」再来一次。", $"Game over! Score {_score}. Tap 'Restart' to play again.");
    }

    private void RenderHeader()
    {
        if (_scoreText == null) return;
        var hearts = _lives > 0 ? new string('❤', _lives) : "—";
        _scoreText.Text = Localization.Pick($"得分: {_score}   最高: {_settings.GetBest("fruit")}   命: {hearts}", $"Score: {_score}   Best: {_settings.GetBest("fruit")}   Lives: {hearts}");
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Left || e.Key == Key.A) _basketDir = -1;
        else if (e.Key == Key.Right || e.Key == Key.D) _basketDir = 1;
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (((e.Key == Key.Left || e.Key == Key.A) && _basketDir == -1) ||
            ((e.Key == Key.Right || e.Key == Key.D) && _basketDir == 1))
            _basketDir = 0;
    }

    private class Fruit
    {
        public double X;
        public double Y;
        public Border Control = null!;
    }
}
