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
using GameIsland.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-0012-4AAA-8AAA-000000000012",
    "Tetris 俄罗斯方块",
    description: "经典下落方块，消行得分 / Classic falling-block puzzle: clear lines to score")]
public class TetrisComponent : ComponentBase
{
    private const int Cols = 10;
    private const int Rows = 18;
    private const int CellPx = 16;
    private const int FallMs = 500;

    // 颜色：索引 0..6 对应 7 种方块；棋盘存 colorIndex = 方块类型 + 1
    private static readonly string[] PieceColors =
    {
        "#00E5FF", // I
        "#FFEB3B", // O
        "#AB47BC", // T
        "#76FF03", // S
        "#FF5252", // Z
        "#2979FF", // J
        "#FF9100"  // L
    };

    // 7 种方块的初始相对坐标（旋转时公式变换并归一化）
    private static readonly List<(int x, int y)>[] PieceShapes =
    {
        new() { (0, 0), (1, 0), (2, 0), (3, 0) }, // I
        new() { (0, 0), (1, 0), (0, 1), (1, 1) }, // O
        new() { (0, 0), (1, 0), (2, 0), (1, 1) }, // T
        new() { (1, 0), (2, 0), (0, 1), (1, 1) }, // S
        new() { (0, 0), (1, 0), (1, 1), (2, 1) }, // Z
        new() { (0, 0), (0, 1), (1, 1), (2, 1) }, // J
        new() { (2, 0), (0, 1), (1, 1), (2, 1) }  // L
    };

    private readonly int[,] _board = new int[Cols, Rows];
    private List<(int x, int y)> _cur = new();
    private int _curType;
    private int _curX;
    private int _curY;
    private int _score;
    private bool _over;

    private readonly DispatcherTimer _timer = new();
    private readonly Border?[] _cells = new Border?[Cols * Rows];
    private readonly GameSettings _settings = GameSettings.Load();
    private readonly System.Random _rng = new();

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
        this.PointerPressed += (_, _) => this.Focus();
        this.Unloaded += (s, e) => { _timer.Stop(); };
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 4, Margin = new Thickness(4) };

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

        // 屏幕按钮：← → ↓ ↻(旋转)
        var left = MakeBtn("←");
        left.Click += (_, _) => { if (!_over) { Move(-1, 0); Render(); } };
        var rotate = MakeBtn("↻");
        rotate.Click += (_, _) => { if (!_over) { RotatePiece(); Render(); } };
        var down = MakeBtn("↓");
        down.Click += (_, _) => { if (!_over) { if (!Move(0, 1)) LockPiece(); } };
        var right = MakeBtn("→");
        right.Click += (_, _) => { if (!_over) { Move(1, 0); Render(); } };

        var center = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        center.Children.Add(left);
        center.Children.Add(rotate);
        center.Children.Add(down);
        center.Children.Add(right);
        root.Children.Add(center);

        var board = new Grid
        {
            Width = Cols * CellPx + 2,
            Height = Rows * CellPx + 2,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 0),
            Background = Brush.Parse("#0A1929"),
            RowDefinitions = new RowDefinitions(string.Join(" ", Enumerable.Repeat("*", Rows))),
            ColumnDefinitions = new ColumnDefinitions(string.Join(" ", Enumerable.Repeat("*", Cols)))
        };

        for (var i = 0; i < Cols * Rows; i++)
        {
            var cell = new Border
            {
                Margin = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                Background = Brush.Parse("#102A43"),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            _cells[i] = cell;
            Grid.SetRow(cell, i / Cols);
            Grid.SetColumn(cell, i % Cols);
            board.Children.Add(cell);
        }
        root.Children.Add(board);

        // 触摸：在棋盘上滑动 = 左右移动 / 上旋转 / 下软降
        SwipeInput.Attach(board, dir =>
        {
            if (_over) return;
            switch (dir)
            {
                case SwipeDir.Left: Move(-1, 0); Render(); break;
                case SwipeDir.Right: Move(1, 0); Render(); break;
                case SwipeDir.Up: RotatePiece(); Render(); break;
                case SwipeDir.Down: if (!Move(0, 1)) LockPiece(); else Render(); break;
            }
        });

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

    private static Button MakeBtn(string label) => new()
    {
        Content = label,
        FontSize = 16,
        FontWeight = FontWeight.Bold,
        Width = 32,
        Height = 28,
        Background = Brush.Parse("#2E7D32"),
        Foreground = Brushes.White,
        CornerRadius = new CornerRadius(4)
    };

    private void StartGame()
    {
        for (var y = 0; y < Rows; y++)
            for (var x = 0; x < Cols; x++)
                _board[x, y] = 0;
        _score = 0;
        _over = false;
        SpawnPiece();
        _timer.Interval = TimeSpan.FromMilliseconds(FallMs);
        _timer.Start();
        Render();
    }

    private void SpawnPiece()
    {
        _curType = _rng.Next(PieceShapes.Length);
        _cur = new List<(int x, int y)>(PieceShapes[_curType]);
        _curX = Cols / 2 - 2;
        _curY = 0;
        if (Collides(_cur, _curX, _curY))
        {
            GameOver();
        }
    }

    private bool Collides(List<(int x, int y)> cells, int px, int py)
    {
        foreach (var (cx, cy) in cells)
        {
            var bx = px + cx;
            var by = py + cy;
            if (bx < 0 || bx >= Cols || by >= Rows) return true;
            if (by >= 0 && _board[bx, by] != 0) return true;
        }
        return false;
    }

    private static List<(int x, int y)> Rotate(List<(int x, int y)> cells)
    {
        var r = new List<(int x, int y)>(cells.Count);
        foreach (var (x, y) in cells) r.Add((-y, x));
        var minX = int.MaxValue;
        var minY = int.MaxValue;
        foreach (var (x, y) in r)
        {
            if (x < minX) minX = x;
            if (y < minY) minY = y;
        }
        for (var i = 0; i < r.Count; i++)
            r[i] = (r[i].x - minX, r[i].y - minY);
        return r;
    }

    private bool Move(int dx, int dy)
    {
        if (Collides(_cur, _curX + dx, _curY + dy)) return false;
        _curX += dx;
        _curY += dy;
        return true;
    }

    private void RotatePiece()
    {
        var rotated = Rotate(_cur);
        if (!Collides(rotated, _curX, _curY))
        {
            _cur = rotated;
            return;
        }
        // 简单踢墙：尝试左右偏移
        foreach (var off in new[] { -1, 1, -2, 2 })
        {
            if (!Collides(rotated, _curX + off, _curY))
            {
                _curX += off;
                _cur = rotated;
                return;
            }
        }
    }

    private void Tick()
    {
        if (_over) return;
        if (!Move(0, 1)) LockPiece();
        else Render();
    }

    private void HardDrop()
    {
        while (Move(0, 1)) { }
        LockPiece();
    }

    private void LockPiece()
    {
        foreach (var (cx, cy) in _cur)
        {
            var bx = _curX + cx;
            var by = _curY + cy;
            if (by >= 0 && by < Rows && bx >= 0 && bx < Cols)
                _board[bx, by] = _curType + 1;
        }
        ClearLines();
        SpawnPiece();
        Render();
    }

    private void ClearLines()
    {
        var kept = new List<int[]>();
        for (var y = 0; y < Rows; y++)
        {
            var full = true;
            for (var x = 0; x < Cols; x++)
            {
                if (_board[x, y] == 0) { full = false; break; }
            }
            if (!full)
            {
                var row = new int[Cols];
                for (var x = 0; x < Cols; x++) row[x] = _board[x, y];
                kept.Add(row);
            }
        }

        var cleared = Rows - kept.Count;
        if (cleared <= 0) return;

        for (var y = 0; y < Rows; y++)
            for (var x = 0; x < Cols; x++)
                _board[x, y] = 0;
        for (var i = 0; i < kept.Count; i++)
        {
            var y = Rows - kept.Count + i;
            for (var x = 0; x < Cols; x++) _board[x, y] = kept[i][x];
        }

        AudioManager.PlayScore();
        _score += cleared switch
        {
            1 => 100,
            2 => 300,
            3 => 500,
            _ => 800
        };
    }

    private void GameOver()
    {
        _over = true;
        _timer.Stop();
        AudioManager.PlayGameOver();
        if (_settings.UpdateBest("tetris", _score))
            _settings.Save();
        if (_statusText != null)
            _statusText.Text = Localization.Pick($"游戏结束！得分 {_score}，最高 {_settings.GetBest("tetris")}。点击「重开」再来。", $"Game over! Score {_score}, best {_settings.GetBest("tetris")}. Tap 'Restart' to play again.");
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (_over) return;
        switch (GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.Left: Move(-1, 0); Render(); break;
            case Key.Right: Move(1, 0); Render(); break;
            case Key.Down: if (!Move(0, 1)) LockPiece(); else Render(); break;
            case Key.Up: RotatePiece(); Render(); break;
            case Key.Space: HardDrop(); break;
        }
    }

    private void Render()
    {
        for (var i = 0; i < _cells.Length; i++)
            _cells[i]!.Background = Brush.Parse("#102A43");

        for (var y = 0; y < Rows; y++)
            for (var x = 0; x < Cols; x++)
            {
                var c = _board[x, y];
                if (c != 0)
                    _cells[y * Cols + x]!.Background = Brush.Parse(PieceColors[c - 1]);
            }

        if (!_over)
        {
            foreach (var (cx, cy) in _cur)
            {
                var bx = _curX + cx;
                var by = _curY + cy;
                if (by >= 0 && by < Rows && bx >= 0 && bx < Cols)
                    _cells[by * Cols + bx]!.Background = Brush.Parse(PieceColors[_curType]);
            }
        }

        if (_scoreText != null)
            _scoreText.Text = Localization.Pick($"得分: {_score}  (最高 {_settings.GetBest("tetris")})", $"Score: {_score}  (Best {_settings.GetBest("tetris")})");

        if (_statusText != null && !_over)
            _statusText.Text = Localization.Pick("方向键移动/旋转，空格硬降", "Arrow keys to move/rotate, Space to hard drop");
    }
}
