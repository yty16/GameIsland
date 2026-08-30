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
using System;
using System.Collections.Generic;
using System.Linq;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-0013-4AAA-8AAA-000000000013",
    "Sliding Puzzle 数字华容道",
    description: "滑动方块还原 1-15 / Slide tiles to restore 1-15")]
public class Puzzle15Component : ComponentBase
{
    private const int N = 4;                 // 4x4 网格
    private const int CellPx = 34;           // 单格像素
    private const int ShuffleMoves = 200;    // 打乱用的随机合法移动次数

    // board[i] = 该格的数字，0 表示空格；i = row * N + col
    private readonly int[] _board = new int[N * N];
    private int _emptyIndex;                 // 空格所在下标
    private int _steps;
    private bool _solved;

    private readonly Border?[] _cells = new Border?[N * N];
    private readonly TextBlock?[] _labels = new TextBlock?[N * N];
    private readonly GameSettings _settings = GameSettings.Load();

    private TextBlock? _statsText;
    private TextBlock? _statusText;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        StartGame();

        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
        this.Unloaded += (s, e) => { };
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 4, Margin = new Thickness(4) };

        // 顶部：步数 + 最佳步数 + 重开
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _statsText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_statsText);

        var restart = new Button
        {
            Content = Localization.Pick("重开/打乱", "Restart/Shuffle"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        restart.Click += (_, _) => StartGame();
        header.Children.Add(restart);
        root.Children.Add(header);

        // 棋盘
        var board = new Grid
        {
            Width = N * CellPx + 6,
            Height = N * CellPx + 6,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 0),
            Background = Brush.Parse("#37474F"),
            RowDefinitions = new RowDefinitions(string.Join(" ", Enumerable.Repeat("*", N))),
            ColumnDefinitions = new ColumnDefinitions(string.Join(" ", Enumerable.Repeat("*", N)))
        };

        for (var i = 0; i < N * N; i++)
        {
            var cell = new Border
            {
                Margin = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Background = Brush.Parse("#CFD8DC"),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            var label = new TextBlock
            {
                FontSize = 16,
                FontWeight = FontWeight.Bold,
                Foreground = Brush.Parse("#263238"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            cell.Child = label;
            _cells[i] = cell;
            _labels[i] = label;

            var idx = i;

            Grid.SetRow(cell, i / N);
            Grid.SetColumn(cell, i % N);
            board.Children.Add(cell);
        }
        root.Children.Add(board);

        // 触摸：滑动棋盘滑动方块；点击方块直接交换
        var pitch15 = (double)(N * CellPx + 6) / N;
        SwipeInput.Attach(board,
            dir =>
            {
                var (dx, dy) = dir switch
                {
                    SwipeDir.Left => (-1, 0),
                    SwipeDir.Right => (1, 0),
                    SwipeDir.Up => (0, -1),
                    SwipeDir.Down => (0, 1),
                    _ => (0, 0)
                };
                MoveEmpty(dx, dy);
            },
            pt =>
            {
                var c = (int)(pt.X / pitch15);
                var r = (int)(pt.Y / pitch15);
                if (r >= 0 && r < N && c >= 0 && c < N) OnCellClick(r * N + c);
            });

        // 方向按钮
        var up = MakeDir("↑");
        up.Click += (_, _) => MoveEmpty(0, -1);
        var down = MakeDir("↓");
        down.Click += (_, _) => MoveEmpty(0, 1);
        var left = MakeDir("←");
        left.Click += (_, _) => MoveEmpty(-1, 0);
        var right = MakeDir("→");
        right.Click += (_, _) => MoveEmpty(1, 0);

        var center = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 0)
        };
        center.Children.Add(left);
        center.Children.Add(up);
        center.Children.Add(down);
        center.Children.Add(right);
        root.Children.Add(center);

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
        FontSize = 16,
        FontWeight = FontWeight.Bold,
        Width = 32,
        Height = 28,
        Background = Brush.Parse("#455A64"),
        Foreground = Brushes.White,
        CornerRadius = new CornerRadius(4)
    };

    private void StartGame()
    {
        // 还原为 1-15 + 空格(0)
        for (var i = 0; i < N * N; i++)
        {
            _board[i] = (i + 1) % (N * N);
        }
        _emptyIndex = N * N - 1;
        _steps = 0;
        _solved = false;

        Shuffle();
        Render();
    }

    private void Shuffle()
    {
        var rnd = new Random();
        var lastFrom = -1;   // 避免与上一回合互换回去，提升打乱质量（非必须）
        for (var m = 0; m < ShuffleMoves; m++)
        {
            var ex = _emptyIndex % N;
            var ey = _emptyIndex / N;
            var options = new List<int>();
            if (ey > 0) options.Add(_emptyIndex - N);       // 上方块下移
            if (ey < N - 1) options.Add(_emptyIndex + N);   // 下方块上移
            if (ex > 0) options.Add(_emptyIndex - 1);       // 左方块右移
            if (ex < N - 1) options.Add(_emptyIndex + 1);   // 右方块左移

            var pick = options[rnd.Next(options.Count)];
            if (pick == lastFrom && options.Count > 1)
            {
                options.Remove(pick);
                pick = options[rnd.Next(options.Count)];
            }
            lastFrom = _emptyIndex;
            SwapWithEmpty(pick);
        }
        _emptyIndex = Array.IndexOf(_board, 0);
    }

    private void OnCellClick(int idx)
    {
        if (_solved) return;
        var ex = _emptyIndex % N;
        var ey = _emptyIndex / N;
        var cx = idx % N;
        var cy = idx / N;
        // 必须同行或同列且相邻
        if ((cx == ex && Math.Abs(cy - ey) == 1) || (cy == ey && Math.Abs(cx - ex) == 1))
        {
            SwapWithEmpty(idx);
            AfterMove();
        }
    }

    private void MoveEmpty(int dx, int dy)
    {
        if (_solved) return;
        var ex = _emptyIndex % N;
        var ey = _emptyIndex / N;
        var nx = ex - dx;   // 目标块位置
        var ny = ey - dy;
        if (nx < 0 || ny < 0 || nx >= N || ny >= N) return;
        SwapWithEmpty(ny * N + nx);
        AfterMove();
    }

    private void SwapWithEmpty(int idx)
    {
        _board[_emptyIndex] = _board[idx];
        _board[idx] = 0;
        _emptyIndex = idx;
    }

    private void AfterMove()
    {
        _steps++;
        if (CheckSolved())
        {
            _solved = true;
            // 步数越少越好：存 steps 正数，取较小者
            if (_settings.UpdateBestMin("puzzle15", _steps))
                _settings.Save();
        }
        Render();
    }

    private bool CheckSolved()
    {
        for (var i = 0; i < N * N - 1; i++)
            if (_board[i] != i + 1) return false;
        return _board[N * N - 1] == 0;
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        switch (GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.Up: MoveEmpty(0, -1); break;
            case Key.Down: MoveEmpty(0, 1); break;
            case Key.Left: MoveEmpty(-1, 0); break;
            case Key.Right: MoveEmpty(1, 0); break;
        }
    }

    private void Render()
    {
        for (var i = 0; i < N * N; i++)
        {
            var v = _board[i];
            var label = _labels[i]!;
            var cell = _cells[i]!;
            if (v == 0)
            {
                label.Text = "";
                cell.Background = Brush.Parse("#263238");   // 空格：深色
            }
            else
            {
                label.Text = v.ToString();
                cell.Background = Brush.Parse("#CFD8DC");   // 数字格：浅色
            }
        }

        var best = _settings.GetBest("puzzle15");
        var bestStr = best == 0 ? "—" : best.ToString();
        if (_statsText != null)
            _statsText.Text = Localization.Pick($"步数: {_steps}  最佳: {bestStr}", $"Steps: {_steps}  Best: {bestStr}");

        if (_statusText != null)
        {
            if (_solved)
                _statusText.Text = Localization.Pick($"完成！用了 {_steps} 步。点击「重开/打乱」再来。", $"Solved! Took {_steps} steps. Tap 'Restart/Shuffle' to play again.");
            else
                _statusText.Text = Localization.Pick("点击相邻块或用 ↑↓←→ 滑动，还原 1-15。", "Tap adjacent tiles or use ↑↓←→ to slide; arrange 1-15.");
        }
    }
}
