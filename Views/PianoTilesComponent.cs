using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Models;
using System;
using System.Collections.Generic;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-002A-4AAA-8AAA-00000000002A",
    "Piano Tiles 钢琴块",
    description: "点中下落黑块，漏掉即结束 / Tap the falling black tiles; miss one and it's over")]
public class PianoTilesComponent : ComponentBase
{
    private const int Cols = 4;
    private const double ColW = 46;
    private const double BoardH = 340;
    private const double TileH = 66;
    private const double BoardW = Cols * ColW;
    private const string BestKey = "pianotiles";

    private readonly List<Tile> _tiles = new();
    private readonly Random _rng = new();
    private int _score;
    private bool _over;
    private int _ticks;
    private readonly DispatcherTimer _timer = new();
    private readonly GameSettings _settings = GameSettings.Load();

    private Canvas? _canvas;
    private TextBlock? _scoreText;
    private TextBlock? _statusText;

    public PianoTilesComponent()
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
            Width = BoardW,
            Height = BoardH,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Brush.Parse("#FAFAFA"),
            ClipToBounds = true,
            Margin = new Thickness(0, 2, 0, 2)
        };

        IBrush colLine = Brush.Parse("#E0E0E0");
        for (var c = 0; c < Cols; c++)
        {
            var colBg = new Rectangle
            {
                Width = ColW,
                Height = BoardH,
                Fill = (c % 2 == 0) ? Brush.Parse("#F2F2F2") : Brush.Parse("#ECECEC"),
                Stroke = colLine,
                StrokeThickness = 0.5
            };
            Canvas.SetLeft(colBg, c * ColW);
            Canvas.SetTop(colBg, 0);
            _canvas.Children.Add(colBg);
        }
        root.Children.Add(_canvas);

        // 4 列按钮 + 提示
        var keys = new[] { "A", "S", "D", "F" };
        var colRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        for (var c = 0; c < Cols; c++)
        {
            var b = MakeCol(keys[c]);
            var col = c;
            b.Click += (_, _) => TapColumn(col);
            colRow.Children.Add(b);
        }
        root.Children.Add(colRow);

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

    private static Button MakeCol(string label) => new()
    {
        Content = label,
        FontSize = 15,
        FontWeight = FontWeight.Bold,
        Width = ColW - 4,
        Height = 30,
        Background = Brush.Parse("#37474F"),
        Foreground = Brushes.White,
        CornerRadius = new CornerRadius(4)
    };

    private void StartGame()
    {
        if (_canvas != null)
        {
            foreach (var t in _tiles)
                _canvas.Children.Remove(t.Rect);
        }
        _tiles.Clear();
        _score = 0;
        _over = false;
        _ticks = 0;
        _timer.Interval = System.TimeSpan.FromMilliseconds(40);
        _timer.Start();
        Render();
        if (_statusText != null)
            _statusText.Text = Localization.Pick("点中下落黑块，漏掉即结束。(A/S/D/F 或 方向键)", "Tap the falling black tiles; miss one and it's over. (A/S/D/F or arrow keys)");
    }

    private double Speed() => Math.Min(2 + _score * 0.12, 9);

    private int SpawnEvery() => Math.Max(9, 20 - _score / 8);

    private void Tick()
    {
        if (_over) return;
        _ticks++;

        var sp = Speed();
        for (var i = _tiles.Count - 1; i >= 0; i--)
        {
            var t = _tiles[i];
            t.Y += sp;
            if (t.Y > BoardH) // 黑块越过底部未被点中
            {
                GameOver();
                return;
            }
        }

        if (_ticks % SpawnEvery() == 0)
            Spawn();

        Render();
    }

    private void Spawn()
    {
        if (_canvas == null) return;
        var avail = new List<int>();
        for (var c = 0; c < Cols; c++)
        {
            var minY = double.MaxValue;
            foreach (var t in _tiles)
                if (t.Col == c) minY = Math.Min(minY, t.Y);
            if (minY >= TileH || minY == double.MaxValue)
                avail.Add(c);
        }
        if (avail.Count == 0) return;

        var c2 = avail[_rng.Next(avail.Count)];
        IBrush black = Brush.Parse("#1A1A1A");
        var rect = new Rectangle
        {
            Width = ColW,
            Height = TileH,
            Fill = black,
            RadiusX = 5,
            RadiusY = 5
        };
        Canvas.SetLeft(rect, c2 * ColW);
        Canvas.SetTop(rect, -TileH);
        _canvas.Children.Add(rect);
        _tiles.Add(new Tile { Rect = rect, Col = c2, Y = -TileH });
    }

    private void TapColumn(int c)
    {
        if (_over) return;

        var inCol = new List<Tile>();
        foreach (var t in _tiles)
            if (t.Col == c) inCol.Add(t);

        if (inCol.Count == 0) // 该列没有黑块 -> 点空，结束
        {
            GameOver();
            return;
        }

        // 取该列最底部的黑块（最低的一块）
        Tile? lowest = null;
        foreach (var t in inCol)
            if (lowest == null || t.Y > lowest.Y) lowest = t;

        if (lowest != null)
        {
            if (_canvas != null)
                _canvas.Children.Remove(lowest.Rect);
            _tiles.Remove(lowest);
            _score++;
        }
        Render();
    }

    private void GameOver()
    {
        _over = true;
        _timer.Stop();
        var best = _settings.GetBest(BestKey);
        var isNew = _settings.UpdateBest(BestKey, _score);
        _settings.Save();
        if (_statusText != null)
            _statusText.Text = isNew
                ? Localization.Pick($"游戏结束！得分 {_score}，新纪录！点击「重开」再来。", $"Game over! Score {_score}, new record! Tap 'Restart' to play again.")
                : Localization.Pick($"游戏结束！得分 {_score} (最高 {best})。点击「重开」再来。", $"Game over! Score {_score} (best {best}). Tap 'Restart' to play again.");
        Render();
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.A:
            case Key.Left:
                TapColumn(0); break;
            case Key.S:
            case Key.Down:
                TapColumn(1); break;
            case Key.D:
            case Key.Up:
                TapColumn(2); break;
            case Key.F:
            case Key.Right:
                TapColumn(3); break;
        }
    }

    private void Render()
    {
        if (_canvas == null) return;
        foreach (var t in _tiles)
            Canvas.SetTop(t.Rect, t.Y);

        if (_scoreText != null)
            _scoreText.Text = Localization.Pick($"得分: {_score}  (最高 {_settings.GetBest(BestKey)})", $"Score: {_score}  (Best {_settings.GetBest(BestKey)})");
    }

    private class Tile
    {
        public Rectangle Rect = null!;
        public int Col;
        public double Y;
    }
}
