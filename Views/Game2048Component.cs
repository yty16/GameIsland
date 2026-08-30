using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Models;
using GameIsland.Helpers;
using System.Text.Json;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-0002-4AAA-8AAA-000000000002",
    "2048 Number Merge 2048 数字合成",
    description: "合并相同数字，挑战 2048 / Merge identical numbers to reach 2048")]
public class Game2048Component : ComponentBase
{
    private int[,] _grid = new int[4, 4];
    private int _score;
    private bool _over;
    private bool _won;

    private readonly TextBlock?[] _tiles = new TextBlock?[16];
    private TextBlock? _scoreText;
    private TextBlock? _statusText;
    private Grid? _boardGrid;
    private readonly GameSettings _settings = GameSettings.Load();

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        Reset();

        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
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
        restart.Click += (_, _) => Reset();
        header.Children.Add(restart);
        root.Children.Add(header);

        // 方向按钮：十字布局
        var dirGrid = new Grid
        {
            RowDefinitions = new RowDefinitions("* *"),
            ColumnDefinitions = new ColumnDefinitions("* * *"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Width = 140
        };
        var up = MakeDir("↑");
        up.Click += (_, _) => DoMove(2);
        Grid.SetRow(up, 0);
        Grid.SetColumn(up, 1);
        dirGrid.Children.Add(up);

        var left = MakeDir("←");
        left.Click += (_, _) => DoMove(0);
        Grid.SetRow(left, 1);
        Grid.SetColumn(left, 0);
        dirGrid.Children.Add(left);

        var down = MakeDir("↓");
        down.Click += (_, _) => DoMove(3);
        Grid.SetRow(down, 1);
        Grid.SetColumn(down, 1);
        dirGrid.Children.Add(down);

        var right = MakeDir("→");
        right.Click += (_, _) => DoMove(1);
        Grid.SetRow(right, 1);
        Grid.SetColumn(right, 2);
        dirGrid.Children.Add(right);
        root.Children.Add(dirGrid);

        _boardGrid = new Grid
        {
            Width = 168,
            Height = 168,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
            Background = Brush.Parse("#BBADA0"),
            RowDefinitions = new RowDefinitions("* * * *"),
            ColumnDefinitions = new ColumnDefinitions("* * * *")
        };

        for (var i = 0; i < 16; i++)
        {
            var cell = new Border
            {
                Margin = new Thickness(3),
                CornerRadius = new CornerRadius(4),
                Background = Brush.Parse("#CDC1B4"),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            var tb = new TextBlock
            {
                FontSize = 22,
                FontWeight = FontWeight.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Brushes.Black
            };
            cell.Child = tb;
            _tiles[i] = tb;
            Grid.SetRow(cell, i / 4);
            Grid.SetColumn(cell, i % 4);
            _boardGrid.Children.Add(cell);
        }
        root.Children.Add(_boardGrid);

        // 触摸：在棋盘上滑动即方向键
        SwipeInput.Attach(_boardGrid, dir =>
        {
            switch (dir)
            {
                case SwipeDir.Left: DoMove(0); break;
                case SwipeDir.Right: DoMove(1); break;
                case SwipeDir.Up: DoMove(2); break;
                case SwipeDir.Down: DoMove(3); break;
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

    private static Button MakeDir(string label) => new()
    {
        Content = label,
        FontSize = 18,
        FontWeight = FontWeight.Bold,
        Width = 40,
        Height = 40,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        Background = Brush.Parse("#BBADA0"),
        Foreground = Brushes.White,
        CornerRadius = new CornerRadius(4)
    };

    // dir: 0 左, 1 右, 2 上, 3 下
    private void DoMove(int dir)
    {
        if (_over) return;
        var before = (int[,])_grid.Clone();

        switch (dir)
        {
            case 0: MoveLeft(); break;
            case 1: MoveRight(); break;
            case 2: MoveUp(); break;
            case 3: MoveDown(); break;
        }

        var changed = false;
        for (var r = 0; r < 4; r++)
            for (var c = 0; c < 4; c++)
                if (before[r, c] != _grid[r, c]) changed = true;

        if (changed)
        {
            SpawnTile();
            if (_score > _settings.Best2048Score)
            {
                _settings.Best2048Score = _score;
                _settings.Save();
            }
            CheckOver();
        }
        Render();
    }

    private void MoveLeft()
    {
        for (var r = 0; r < 4; r++)
        {
            var row = new int[4];
            for (var c = 0; c < 4; c++) row[c] = _grid[r, c];
            var merged = MergeLine(row);
            for (var c = 0; c < 4; c++) _grid[r, c] = merged[c];
        }
    }

    private void MoveRight()
    {
        for (var r = 0; r < 4; r++)
        {
            var row = new int[4];
            for (var c = 0; c < 4; c++) row[c] = _grid[r, 3 - c];
            var merged = MergeLine(row);
            for (var c = 0; c < 4; c++) _grid[r, 3 - c] = merged[c];
        }
    }

    private void MoveUp()
    {
        for (var c = 0; c < 4; c++)
        {
            var col = new int[4];
            for (var r = 0; r < 4; r++) col[r] = _grid[r, c];
            var merged = MergeLine(col);
            for (var r = 0; r < 4; r++) _grid[r, c] = merged[r];
        }
    }

    private void MoveDown()
    {
        for (var c = 0; c < 4; c++)
        {
            var col = new int[4];
            for (var r = 0; r < 4; r++) col[r] = _grid[3 - r, c];
            var merged = MergeLine(col);
            for (var r = 0; r < 4; r++) _grid[3 - r, c] = merged[r];
        }
    }

    private int[] MergeLine(int[] line)
    {
        var list = System.Linq.Enumerable.ToList(line.Where(v => v != 0));
        for (var i = 0; i < list.Count - 1; i++)
        {
            if (list[i] == list[i + 1])
            {
                list[i] *= 2;
                _score += list[i];
                if (list[i] == 2048) _won = true;
                list.RemoveAt(i + 1);
            }
        }
        while (list.Count < 4) list.Add(0);
        return list.ToArray();
    }

    private void SpawnTile()
    {
        var empties = new System.Collections.Generic.List<(int, int)>();
        for (var r = 0; r < 4; r++)
            for (var c = 0; c < 4; c++)
                if (_grid[r, c] == 0) empties.Add((r, c));
        if (empties.Count == 0) return;
        var (fr, fc) = empties[new Random().Next(empties.Count)];
        _grid[fr, fc] = new Random().Next(10) < 9 ? 2 : 4;
    }

    private void CheckOver()
    {
        for (var r = 0; r < 4; r++)
            for (var c = 0; c < 4; c++)
                if (_grid[r, c] == 0) return;

        for (var r = 0; r < 4; r++)
            for (var c = 0; c < 4; c++)
            {
                var v = _grid[r, c];
                if (c < 3 && _grid[r, c + 1] == v) return;
                if (r < 3 && _grid[r + 1, c] == v) return;
            }
        _over = true;
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        switch (GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.Left: DoMove(0); break;
            case Key.Right: DoMove(1); break;
            case Key.Up: DoMove(2); break;
            case Key.Down: DoMove(3); break;
        }
    }

    private static readonly System.Collections.Generic.Dictionary<int, string> TileColors = new()
    {
        { 0, "#CDC1B4" }, { 2, "#EEE4DA" }, { 4, "#EDE0C8" },
        { 8, "#F2B179" }, { 16, "#F59563" }, { 32, "#F67C5F" },
        { 64, "#F65E3B" }, { 128, "#EDCF72" }, { 256, "#EDCC61" },
        { 512, "#EDC850" }, { 1024, "#EDC53F" }, { 2048, "#EDC22E" }
    };

    private void Render()
    {
        for (var i = 0; i < 16; i++)
        {
            var v = _grid[i / 4, i % 4];
            var tb = _tiles[i]!;
            tb.Text = v == 0 ? "" : v.ToString();
            var bg = TileColors.TryGetValue(v, out var col) ? col : "#3C3A32";
            if (tb.Parent is Border b) b.Background = Brush.Parse(bg);
            tb.Foreground = v is >= 8 ? Brushes.White : Brush.Parse("#776E65");
        }

        if (_scoreText != null)
            _scoreText.Text = Localization.Pick($"分数: {_score}  (最高 {_settings.Best2048Score})", $"Score: {_score}  (Best {_settings.Best2048Score})");

        if (_statusText != null)
        {
            if (_over) _statusText.Text = Localization.Pick("游戏结束！点击「重开」再来一局。", "Game over! Tap 'Restart' to play again.");
            else if (_won) _statusText.Text = Localization.Pick("达成 2048！可继续挑战。", "You reached 2048! Keep going.");
            else _statusText.Text = Localization.Pick("方向键、屏幕按钮或滑动棋盘移动方块。", "Use arrow keys, on-screen buttons, or swipe the board to move tiles.");
        }
    }

    private void Reset()
    {
        _grid = new int[4, 4];
        _score = 0;
        _over = false;
        _won = false;
        SpawnTile();
        SpawnTile();
        Render();
    }
}
