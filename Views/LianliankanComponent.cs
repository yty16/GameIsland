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

[ComponentInfo("A1B2C3D4-0015-4AAA-8AAA-000000000015", "Lianliankan 连连看", description: "连通相同图案即可消除 / Match identical tiles to clear them")]
public class LianliankanComponent : ComponentBase
{
    // 内部网格：含一圈空白边框，便于边界外连线
    private const int COLS = 12; // 可玩列 1..10 (10 列)
    private const int ROWS = 10; // 可玩行 1..8  (8 行)
    private const int CellPx = 26;

    private static readonly string[] Emojis =
    {
        "🍎", "🍌", "🍇", "🍉", "🍓", "🍒", "🥝", "🍑"
    };

    private readonly int[,] _grid = new int[ROWS, COLS]; // 0 = 空
    private readonly Border?[,] _cellBorders = new Border?[ROWS, COLS];
    private readonly TextBlock?[,] _cellTexts = new TextBlock?[ROWS, COLS];

    private readonly GameSettings _settings = GameSettings.Load();

    private int _score;
    private int _sel = -1;          // 选中的线性索引，未选为 -1
    private int _curR = 1, _curC = 1; // 键盘光标

    private TextBlock? _scoreText;
    private TextBlock? _statusText;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();

        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
        this.Unloaded += (s, e) => { };

        NewGame();
    }

    private static int Idx(int r, int c) => r * COLS + c;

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
        restart.Click += (_, _) => NewGame();
        header.Children.Add(restart);

        var shuffle = new Button
        {
            Content = Localization.Pick("洗牌", "Shuffle"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#E8F5E9"),
            CornerRadius = new CornerRadius(4)
        };
        shuffle.Click += (_, _) => { Reshuffle(); Render(); };
        header.Children.Add(shuffle);
        root.Children.Add(header);

        var board = new Grid
        {
            Width = COLS * CellPx + 2,
            Height = ROWS * CellPx + 2,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
            Background = Brush.Parse("#E8E8E8"),
            RowDefinitions = new RowDefinitions(string.Join(" ", Enumerable.Repeat("*", ROWS))),
            ColumnDefinitions = new ColumnDefinitions(string.Join(" ", Enumerable.Repeat("*", COLS)))
        };

        for (var r = 0; r < ROWS; r++)
        {
            for (var c = 0; c < COLS; c++)
            {
                var tb = new TextBlock
                {
                    FontSize = 15,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextAlignment = TextAlignment.Center
                };
                var cell = new Border
                {
                    Margin = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Background = Brush.Parse("#F5F5F5"),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    Child = tb
                };
                var rr = r;
                var cc = c;
                _cellBorders[r, c] = cell;
                _cellTexts[r, c] = tb;
                Grid.SetRow(cell, r);
                Grid.SetColumn(cell, c);
                board.Children.Add(cell);
            }
        }
        root.Children.Add(board);

        // 触摸：滑动移动光标，点击格子直接选择
        SwipeInput.Attach(board,
            dir =>
            {
                switch (dir)
                {
                    case SwipeDir.Up: _curR = Math.Max(1, _curR - 1); break;
                    case SwipeDir.Down: _curR = Math.Min(ROWS - 2, _curR + 1); break;
                    case SwipeDir.Left: _curC = Math.Max(1, _curC - 1); break;
                    case SwipeDir.Right: _curC = Math.Min(COLS - 2, _curC + 1); break;
                }
                Render();
            },
            pt =>
            {
                var c = (int)(pt.X / CellPx);
                var r = (int)(pt.Y / CellPx);
                if (r >= 0 && r < ROWS && c >= 0 && c < COLS) CellClick(r, c);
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

    private void NewGame()
    {
        var rnd = new System.Random();
        var vals = new List<int>();
        var types = Emojis.Length;
        var playable = (ROWS - 2) * (COLS - 2); // 80
        var pairs = playable / 2;               // 40 对
        var perType = pairs / types;            // 每种 5 对
        for (var t = 0; t < types; t++)
            for (var k = 0; k < perType; k++)
            {
                vals.Add(t);
                vals.Add(t);
            }
        // 余数均摊（保证成对且总数为偶数）
        var rem = pairs - perType * types;
        for (var k = 0; k < rem; k++)
        {
            vals.Add(k % types);
            vals.Add(k % types);
        }

        // 清空整盘
        for (var r = 0; r < ROWS; r++)
            for (var c = 0; c < COLS; c++)
                _grid[r, c] = 0;

        // 洗牌后填入可玩区
        for (var i = vals.Count - 1; i > 0; i--)
        {
            var j = rnd.Next(i + 1);
            (vals[i], vals[j]) = (vals[j], vals[i]);
        }
        var idx = 0;
        for (var r = 1; r <= ROWS - 2; r++)
            for (var c = 1; c <= COLS - 2; c++)
                _grid[r, c] = vals[idx++];

        _score = 0;
        _sel = -1;
        _curR = 1;
        _curC = 1;
        if (_statusText != null)
            _statusText.Text = Localization.Pick("点击两个相同图案，路径可连通即消除。方向键移动光标，回车选择。", "Click two identical tiles; if a path connects them, they clear. Arrow keys move cursor, Enter selects.");
        Render();
    }

    private void CellClick(int r, int c)
    {
        if (_grid[r, c] == 0)
        {
            _sel = -1;
            Render();
            return;
        }

        if (_sel < 0)
        {
            _sel = Idx(r, c);
            Render();
            return;
        }

        if (_sel == Idx(r, c))
        {
            _sel = -1; // 取消选中
            Render();
            return;
        }

        var sr = _sel / COLS;
        var sc = _sel % COLS;

        if (_grid[sr, sc] == _grid[r, c] && CanLink(sr, sc, r, c))
        {
            _grid[sr, sc] = 0;
            _grid[r, c] = 0;
            _score += 10;
            _sel = -1;
            _settings.UpdateBest("lianliankan", _score);
            _settings.Save();

            if (CountFilled() == 0)
            {
                if (_statusText != null)
                    _statusText.Text = Localization.Pick($"🎉 通关！得分 {_score}。点击「重开」再来。", $"🎉 Cleared! Score {_score}. Tap 'Restart' to play again.");
            }
            else if (!HasAnyMove())
            {
                Reshuffle();
                if (_statusText != null)
                    _statusText.Text = Localization.Pick("无可连对，已自动洗牌。", "No matches available; auto-shuffled.");
            }
        }
        else
        {
            _sel = Idx(r, c); // 改选新图案
        }

        Render();
    }

    private int CountFilled()
    {
        var n = 0;
        for (var r = 1; r <= ROWS - 2; r++)
            for (var c = 1; c <= COLS - 2; c++)
                if (_grid[r, c] != 0) n++;
        return n;
    }

    private bool HasAnyMove()
    {
        for (var r1 = 1; r1 <= ROWS - 2; r1++)
            for (var c1 = 1; c1 <= COLS - 2; c1++)
            {
                if (_grid[r1, c1] == 0) continue;
                for (var r2 = r1; r2 <= ROWS - 2; r2++)
                    for (var c2 = (r2 == r1 ? c1 + 1 : 1); c2 <= COLS - 2; c2++)
                    {
                        if (_grid[r2, c2] == 0) continue;
                        if (_grid[r1, c1] == _grid[r2, c2] && CanLink(r1, c1, r2, c2))
                            return true;
                    }
            }
        return false;
    }

    private void Reshuffle()
    {
        var vals = new List<int>();
        for (var r = 1; r <= ROWS - 2; r++)
            for (var c = 1; c <= COLS - 2; c++)
                if (_grid[r, c] != 0) vals.Add(_grid[r, c]);

        if (vals.Count == 0) return;

        var rnd = new System.Random();
        var tries = 0;
        do
        {
            for (var i = vals.Count - 1; i > 0; i--)
            {
                var j = rnd.Next(i + 1);
                (vals[i], vals[j]) = (vals[j], vals[i]);
            }
            var idx = 0;
            for (var r = 1; r <= ROWS - 2; r++)
                for (var c = 1; c <= COLS - 2; c++)
                    if (_grid[r, c] != 0) _grid[r, c] = vals[idx++];
            tries++;
        } while (!HasAnyMove() && tries < 60);

        _sel = -1;
    }

    private bool LineClear(int r1, int c1, int r2, int c2)
    {
        if (r1 == r2)
        {
            var lo = Math.Min(c1, c2);
            var hi = Math.Max(c1, c2);
            for (var c = lo + 1; c < hi; c++)
                if (_grid[r1, c] != 0) return false;
            return true;
        }
        if (c1 == c2)
        {
            var lo = Math.Min(r1, r2);
            var hi = Math.Max(r1, r2);
            for (var r = lo + 1; r < hi; r++)
                if (_grid[r, c1] != 0) return false;
            return true;
        }
        return false;
    }

    private bool CanLink(int r1, int c1, int r2, int c2)
    {
        if (LineClear(r1, c1, r2, c2)) return true;

        // 从 A 出发直线可达的空格集合 L1，从 B 出发直线可达的空格集合 L2
        var l1 = new List<(int, int)>();
        for (var r = 0; r < ROWS; r++)
            for (var c = 0; c < COLS; c++)
                if (_grid[r, c] == 0 && LineClear(r1, c1, r, c))
                    l1.Add((r, c));

        var l2 = new List<(int, int)>();
        for (var r = 0; r < ROWS; r++)
            for (var c = 0; c < COLS; c++)
                if (_grid[r, c] == 0 && LineClear(r, c, r2, c2))
                    l2.Add((r, c));

        // 取 p1∈L1, p2∈L2，若 p1→p2 直线连通即构成 1~2 个拐角
        foreach (var p1 in l1)
            foreach (var p2 in l2)
                if (LineClear(p1.Item1, p1.Item2, p2.Item1, p2.Item2))
                    return true;

        return false;
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        switch (GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.Left:
                _curC = Math.Max(1, _curC - 1);
                Render();
                break;
            case Key.Right:
                _curC = Math.Min(COLS - 2, _curC + 1);
                Render();
                break;
            case Key.Up:
                _curR = Math.Max(1, _curR - 1);
                Render();
                break;
            case Key.Down:
                _curR = Math.Min(ROWS - 2, _curR + 1);
                Render();
                break;
            case Key.Enter:
            case Key.Space:
                CellClick(_curR, _curC);
                break;
        }
    }

    private void Render()
    {
        for (var r = 0; r < ROWS; r++)
        {
            for (var c = 0; c < COLS; c++)
            {
                var cell = _cellBorders[r, c]!;
                var tb = _cellTexts[r, c]!;
                var isBorder = r == 0 || r == ROWS - 1 || c == 0 || c == COLS - 1;
                var v = _grid[r, c];

                tb.Text = (!isBorder && v != 0) ? Emojis[v] : "";

                var isSel = _sel == Idx(r, c);
                var isCur = !isBorder && r == _curR && c == _curC;

                if (isSel)
                {
                    cell.Background = Brush.Parse("#FFF8E1");
                    cell.BorderBrush = Brush.Parse("#FFC107");
                    cell.BorderThickness = new Thickness(2);
                }
                else if (isCur)
                {
                    cell.Background = Brush.Parse("#E3F2FD");
                    cell.BorderBrush = Brush.Parse("#2196F3");
                    cell.BorderThickness = new Thickness(2);
                }
                else
                {
                    cell.Background = isBorder ? Brush.Parse("#E8E8E8") : Brush.Parse("#FFFFFF");
                    cell.BorderThickness = new Thickness(0);
                }
            }
        }

        if (_scoreText != null)
            _scoreText.Text = Localization.Pick($"得分: {_score}  (最高 {_settings.GetBest("lianliankan")})", $"Score: {_score}  (Best {_settings.GetBest("lianliankan")})");
    }
}
