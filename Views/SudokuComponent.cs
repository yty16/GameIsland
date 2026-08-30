using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Models;
using GameIsland.Helpers;
using System;
using System.Linq;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-001D-4AAA-8AAA-00000000001D",
    "Sudoku 数独",
    description: "9×9 填数，自动校验并提供提示 / Fill a 9×9 grid; auto-checks and offers hints")]
public class SudokuComponent : ComponentBase
{
    private const int N = 9;
    private const int CellPx = 30;

    // 唯一合法完整解
    private static readonly int[,] Solution =
    {
        { 5, 3, 4, 6, 7, 8, 9, 1, 2 },
        { 6, 7, 2, 1, 9, 5, 3, 4, 8 },
        { 1, 9, 8, 3, 4, 2, 5, 6, 7 },
        { 8, 5, 9, 7, 6, 1, 4, 2, 3 },
        { 4, 2, 6, 8, 5, 3, 7, 9, 1 },
        { 7, 1, 3, 9, 2, 4, 8, 5, 6 },
        { 9, 6, 1, 5, 3, 7, 2, 8, 4 },
        { 2, 8, 7, 4, 1, 9, 6, 3, 5 },
        { 3, 4, 5, 2, 8, 6, 1, 7, 9 }
    };

    // 初始盘面 (0 = 空格)，约 47 个提示空白
    private static readonly int[,] Puzzle =
    {
        { 5, 0, 0, 0, 7, 0, 0, 0, 0 },
        { 6, 0, 0, 1, 9, 5, 0, 0, 0 },
        { 0, 9, 8, 0, 0, 0, 0, 6, 0 },
        { 8, 0, 0, 0, 6, 0, 0, 0, 3 },
        { 4, 0, 0, 8, 0, 3, 0, 0, 1 },
        { 7, 0, 0, 0, 2, 0, 0, 0, 6 },
        { 0, 6, 0, 0, 0, 0, 2, 8, 0 },
        { 0, 0, 0, 4, 1, 9, 0, 0, 5 },
        { 0, 0, 0, 0, 8, 0, 0, 7, 9 }
    };

    private readonly int[,] _board = new int[N, N];
    private readonly bool[,] _given = new bool[N, N];
    private readonly Border?[,] _cells = new Border?[N, N];
    private readonly TextBlock?[,] _labels = new TextBlock?[N, N];

    private int _selR = -1;
    private int _selC = -1;

    private TextBlock? _statusText;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();

        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();

        ResetGame();
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var title = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center,
            Text = Localization.Pick("数独", "Sudoku")
        };
        header.Children.Add(title);

        var restart = new Button
        {
            Content = Localization.Pick("重开", "Restart"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        restart.Click += (_, _) => ResetGame();
        header.Children.Add(restart);
        root.Children.Add(header);

        var board = new Grid
        {
            Width = N * CellPx + 8,
            Height = N * CellPx + 8,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
            Background = Brush.Parse("#555555"),
            RowDefinitions = new RowDefinitions(string.Join(" ", Enumerable.Repeat("*", N))),
            ColumnDefinitions = new ColumnDefinitions(string.Join(" ", Enumerable.Repeat("*", N)))
        };

        for (var r = 0; r < N; r++)
        {
            for (var c = 0; c < N; c++)
            {
                var cell = new Border
                {
                    CornerRadius = new CornerRadius(0),
                    Background = Brush.Parse("#FFFFFF"),
                    BorderBrush = Brush.Parse("#555555"),
                    BorderThickness = new Thickness(
                        (c % 3 == 0) ? 2 : 1,
                        (r % 3 == 0) ? 2 : 1,
                        (c == N - 1) ? 2 : 0,
                        (r == N - 1) ? 2 : 0),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch
                };
                var label = new TextBlock
                {
                    FontSize = 16,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brush.Parse("#222222"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                cell.Child = label;
                var rr = r;
                var cc = c;
                _cells[r, c] = cell;
                _labels[r, c] = label;
                Grid.SetRow(cell, r);
                Grid.SetColumn(cell, c);
                board.Children.Add(cell);
            }
        }
        root.Children.Add(board);

        // 触摸：滑动移动光标，点击格子选中
        var pitchS = (double)(N * CellPx + 8) / N;
        SwipeInput.Attach(board,
            dir =>
            {
                switch (dir)
                {
                    case SwipeDir.Left: Move(-1, 0); break;
                    case SwipeDir.Right: Move(1, 0); break;
                    case SwipeDir.Up: Move(0, -1); break;
                    case SwipeDir.Down: Move(0, 1); break;
                }
            },
            pt =>
            {
                var c = (int)(pt.X / pitchS);
                var r = (int)(pt.Y / pitchS);
                if (r >= 0 && r < N && c >= 0 && c < N) SelectCell(r, c);
            });

        // 数字按钮 1-9
        var numWrap = new WrapPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            MaxWidth = N * CellPx + 8,
            ItemSpacing = 4,
            LineSpacing = 4
        };
        for (var n = 1; n <= 9; n++)
        {
            var btn = new Button
            {
                Content = n.ToString(),
                FontSize = 14,
                FontWeight = FontWeight.Bold,
                Width = 30,
                Height = 28,
                Background = Brush.Parse("#90CAF9"),
                Foreground = Brush.Parse("#0D47A1"),
                CornerRadius = new CornerRadius(4)
            };
            var val = n;
            btn.Click += (_, _) => EnterDigit(val);
            numWrap.Children.Add(btn);
        }
        root.Children.Add(numWrap);

        // 擦除 / 提示
        var actionRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        var erase = new Button
        {
            Content = Localization.Pick("擦除", "Erase"),
            FontSize = 11,
            Padding = new Thickness(10, 3),
            Background = Brush.Parse("#FFE0B2"),
            CornerRadius = new CornerRadius(4)
        };
        erase.Click += (_, _) => EraseCell();
        actionRow.Children.Add(erase);

        var hint = new Button
        {
            Content = Localization.Pick("提示", "Hint"),
            FontSize = 11,
            Padding = new Thickness(10, 3),
            Background = Brush.Parse("#C8E6C9"),
            CornerRadius = new CornerRadius(4)
        };
        hint.Click += (_, _) => UseHint();
        actionRow.Children.Add(hint);
        root.Children.Add(actionRow);

        _statusText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#888888"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Text = Localization.Pick("点击格子，用数字键或下方按钮填数。", "Tap a cell, then enter a number with the keys or the buttons below.")
        };
        root.Children.Add(_statusText);

        Content = root;
    }

    private void ResetGame()
    {
        for (var r = 0; r < N; r++)
        {
            for (var c = 0; c < N; c++)
            {
                _board[r, c] = Puzzle[r, c];
                _given[r, c] = Puzzle[r, c] != 0;
            }
        }
        _selR = -1;
        _selC = -1;
        Render();
    }

    private void SelectCell(int r, int c)
    {
        _selR = r;
        _selC = c;
        this.Focus();
        Render();
    }

    private void EnterDigit(int n)
    {
        if (_selR < 0 || _selC < 0) return;
        if (_given[_selR, _selC]) return;
        _board[_selR, _selC] = n;
        Render();
    }

    private void EraseCell()
    {
        if (_selR < 0 || _selC < 0) return;
        if (_given[_selR, _selC]) return;
        _board[_selR, _selC] = 0;
        Render();
    }

    private void UseHint()
    {
        for (var r = 0; r < N; r++)
        {
            for (var c = 0; c < N; c++)
            {
                if (_board[r, c] == 0)
                {
                    _board[r, c] = Solution[r, c];
                    _selR = r;
                    _selC = c;
                    Render();
                    return;
                }
            }
        }
    }

    private bool IsConflict(int r, int c)
    {
        var v = _board[r, c];
        if (v == 0) return false;
        for (var i = 0; i < N; i++)
        {
            if (i != c && _board[r, i] == v) return true;
            if (i != r && _board[i, c] == v) return true;
        }
        var br = (r / 3) * 3;
        var bc = (c / 3) * 3;
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                var rr = br + i;
                var cc = bc + j;
                if ((rr != r || cc != c) && _board[rr, cc] == v) return true;
            }
        }
        return false;
    }

    private bool IsComplete()
    {
        for (var r = 0; r < N; r++)
            for (var c = 0; c < N; c++)
                if (_board[r, c] == 0 || IsConflict(r, c)) return false;
        return true;
    }

    private void Render()
    {
        for (var r = 0; r < N; r++)
        {
            for (var c = 0; c < N; c++)
            {
                var cell = _cells[r, c]!;
                var label = _labels[r, c]!;
                var val = _board[r, c];
                label.Text = val == 0 ? "" : val.ToString();

                var selected = r == _selR && c == _selC;
                var conflict = IsConflict(r, c);

                IBrush bg;
                if (conflict)
                    bg = Brush.Parse("#FFCDD2");
                else if (selected)
                    bg = _given[r, c] ? Brush.Parse("#B0BEC5") : Brush.Parse("#B3E5FC");
                else if (_given[r, c])
                    bg = Brush.Parse("#E0E0E0");
                else
                    bg = Brush.Parse("#FFFFFF");

                cell.Background = bg;
                label.Foreground = conflict ? Brush.Parse("#B71C1C") : Brush.Parse("#222222");
            }
        }

        if (_statusText != null)
        {
            _statusText.Foreground = IsComplete()
                ? Brush.Parse("#2E7D32")
                : Brush.Parse("#888888");
            _statusText.Text = IsComplete()
                ? Localization.Pick("完成!", "Solved!")
                : Localization.Pick("点击格子，用数字键或下方按钮填数。", "Tap a cell, then enter a number with the keys or the buttons below.");
        }
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        switch (GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.D1: case Key.NumPad1: EnterDigit(1); break;
            case Key.D2: case Key.NumPad2: EnterDigit(2); break;
            case Key.D3: case Key.NumPad3: EnterDigit(3); break;
            case Key.D4: case Key.NumPad4: EnterDigit(4); break;
            case Key.D5: case Key.NumPad5: EnterDigit(5); break;
            case Key.D6: case Key.NumPad6: EnterDigit(6); break;
            case Key.D7: case Key.NumPad7: EnterDigit(7); break;
            case Key.D8: case Key.NumPad8: EnterDigit(8); break;
            case Key.D9: case Key.NumPad9: EnterDigit(9); break;
            case Key.Back: case Key.Delete: EraseCell(); break;
            case Key.Left: Move(-1, 0); break;
            case Key.Right: Move(1, 0); break;
            case Key.Up: Move(0, -1); break;
            case Key.Down: Move(0, 1); break;
        }
    }

    private void Move(int dc, int dr)
    {
        if (_selR < 0) { SelectCell(0, 0); return; }
        var nr = Math.Clamp(_selR + dr, 0, N - 1);
        var nc = Math.Clamp(_selC + dc, 0, N - 1);
        SelectCell(nr, nc);
    }
}
