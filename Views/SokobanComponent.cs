using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Models;
using GameIsland.Helpers;
using System.Collections.Generic;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-001C-4AAA-8AAA-00000000001C",
    "Sokoban 推箱子",
    description: "把箱子推到目标点，关卡递进 / Push boxes onto target tiles; levels progress")]
public class SokobanComponent : ComponentBase
{
    // 关卡定义: '#'墙 ' '地板 '$'箱子 '.'目标 '@'玩家 '*'箱子在目标上 '+'玩家在目标上
    private static readonly List<string[]> Levels = new()
    {
        new[]
        {
            "#####",
            "#@  #",
            "# $.#",
            "#   #",
            "#####"
        },
        new[]
        {
            "#######",
            "#     #",
            "# $.$ #",
            "# .@. #",
            "# $.$ #",
            "#     #",
            "#######"
        },
        new[]
        {
            "#######",
            "#.$ $.#",
            "#  @  #",
            "#.$ $.#",
            "#     #",
            "#######"
        }
    };

    private readonly GameSettings _settings = GameSettings.Load();

    private int _level;          // 当前关卡索引
    private int _moves;          // 已完成关卡的累计步数
    private int _levelMoves;     // 当前关卡步数
    private char[,] _grid = new char[0, 0];
    private int _cols;
    private int _rows;
    private (int x, int y) _player;

    private readonly List<Border?> _cells = new();
    private Grid? _board;
    private TextBlock? _scoreText;
    private TextBlock? _statusText;

    public SokobanComponent()
    {
        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        LoadLevel(_level);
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

        var reset = new Button
        {
            Content = Localization.Pick("重置", "Reset"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        reset.Click += (_, _) => { LoadLevel(_level); };
        header.Children.Add(reset);
        root.Children.Add(header);

        // 方向按钮
        var up = MakeDir("↑"); up.Click += (_, _) => Move(0, -1);
        var down = MakeDir("↓"); down.Click += (_, _) => Move(0, 1);
        var left = MakeDir("←"); left.Click += (_, _) => Move(-1, 0);
        var right = MakeDir("→"); right.Click += (_, _) => Move(1, 0);

        var center = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
        center.Children.Add(left);
        center.Children.Add(up);
        center.Children.Add(down);
        center.Children.Add(right);
        root.Children.Add(center);

        _board = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 0)
        };
        root.Children.Add(_board);

        // 触摸：在棋盘上滑动即朝该方向移动
        SwipeInput.Attach(_board, dir =>
        {
            switch (dir)
            {
                case SwipeDir.Left: Move(-1, 0); break;
                case SwipeDir.Right: Move(1, 0); break;
                case SwipeDir.Up: Move(0, -1); break;
                case SwipeDir.Down: Move(0, 1); break;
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
        FontSize = 16,
        FontWeight = FontWeight.Bold,
        Width = 32,
        Height = 28,
        Background = Brush.Parse("#5D4037"),
        Foreground = Brushes.White,
        CornerRadius = new CornerRadius(4)
    };

    private void LoadLevel(int index)
    {
        _level = index;
        _levelMoves = 0;
        var map = Levels[index];
        _rows = map.Length;
        _cols = map[0].Length;
        _grid = new char[_rows, _cols];
        for (var y = 0; y < _rows; y++)
            for (var x = 0; x < _cols; x++)
            {
                var c = map[y][x];
                _grid[y, x] = c;
                if (c == '@' || c == '+')
                    _player = (x, y);
            }

        BuildBoard();
        Render();
    }

    private void BuildBoard()
    {
        if (_board == null) return;
        _board.Children.Clear();
        _board.RowDefinitions.Clear();
        _board.ColumnDefinitions.Clear();
        _cells.Clear();
        for (var r = 0; r < _rows; r++)
            _board.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var c = 0; c < _cols; c++)
            _board.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var cellPx = 26;
        for (var i = 0; i < _rows * _cols; i++)
        {
            var cell = new Border
            {
                Width = cellPx,
                Height = cellPx,
                Margin = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Background = Brush.Parse("#EFEBE9")
            };
            Grid.SetRow(cell, i / _cols);
            Grid.SetColumn(cell, i % _cols);
            _cells.Add(cell);
            _board.Children.Add(cell);
        }
    }

    private void Move(int dx, int dy)
    {
        var (px, py) = _player;
        var tx = px + dx;
        var ty = py + dy;
        if (tx < 0 || ty < 0 || tx >= _cols || ty >= _rows) return;

        var target = _grid[ty, tx];
        if (target == '#') return;

        if (target == '$' || target == '*')
        {
            // 试图推箱子
            var bx = tx + dx;
            var by = ty + dy;
            if (bx < 0 || by < 0 || bx >= _cols || by >= _rows) return;
            var beyond = _grid[by, bx];
            if (beyond == '#' || beyond == '$' || beyond == '*') return; // 推不动

            // 目标格: 原是目标点则保留 '.'，否则 ' '
            _grid[ty, tx] = target == '*' ? '.' : ' ';
            // 落点: 原是目标点则 '*'，否则 '$'
            _grid[by, bx] = beyond == '.' ? '*' : '$';
        }

        // 玩家离开原格: 原是目标点则保留 '.'
        _grid[py, px] = _grid[py, px] == '+' ? '.' : ' ';
        // 玩家进入目标点?
        _grid[ty, tx] = _grid[ty, tx] == '.' ? '+' : '@';
        _player = (tx, ty);

        _levelMoves++;
        Render();

        if (IsWin())
        {
            _moves += _levelMoves;
            if (_level + 1 < Levels.Count)
            {
                if (_statusText != null)
                    _statusText.Text = Localization.Pick($"过关！进入第 {_level + 2} 关", $"Cleared! Moving to level {_level + 2}");
                LoadLevel(_level + 1);
            }
            else
            {
                Finish();
            }
        }
    }

    private bool IsWin()
    {
        for (var y = 0; y < _rows; y++)
            for (var x = 0; x < _cols; x++)
                if (_grid[y, x] == '$') return false;
        return true;
    }

    private void Finish()
    {
        var total = _moves;
        _settings.UpdateBestMin("sokoban", total);
        var best = _settings.GetBest("sokoban");
        _settings.Save();
        if (_statusText != null)
            _statusText.Text = Localization.Pick($"全部通关！总步数 {total}。最佳步数 {best}（再点重置重玩）", $"All levels cleared! Total moves {total}. Best moves {best} (click Reset to replay)");
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        switch (GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.Left: Move(-1, 0); break;
            case Key.Right: Move(1, 0); break;
            case Key.Up: Move(0, -1); break;
            case Key.Down: Move(0, 1); break;
        }
    }

    private void Render()
    {
        for (var y = 0; y < _rows; y++)
            for (var x = 0; x < _cols; x++)
            {
                var cell = _cells[y * _cols + x];
                if (cell == null) continue;
                var c = _grid[y, x];
                IBrush bg;
                switch (c)
                {
                    case '#': bg = Brush.Parse("#3E2723"); break;           // 墙 深棕
                    case '$': bg = Brush.Parse("#8D6E63"); break;           // 箱子 棕
                    case '*': bg = Brush.Parse("#6D4C41"); break;           // 箱子在目标 深棕
                    case '.': bg = Brush.Parse("#FFF9C4"); break;           // 目标 淡黄
                    case '@': bg = Brush.Parse("#2196F3"); break;           // 玩家 蓝
                    case '+': bg = Brush.Parse("#90CAF9"); break;           // 玩家在目标 浅蓝
                    default: bg = Brush.Parse("#EFEBE9"); break;            // 地板
                }
                cell.Background = bg;
            }

        var best = _settings.GetBest("sokoban");
        if (_scoreText != null)
            _scoreText.Text = Localization.Pick($"关卡 {_level + 1}/{Levels.Count}  步数 {_moves + _levelMoves}", $"Level {_level + 1}/{Levels.Count}  Moves {_moves + _levelMoves}") +
                              (best > 0 ? Localization.Pick($"  最佳 {best}", $"  Best {best}") : "");

        if (_statusText != null && string.IsNullOrEmpty(_statusText.Text))
            _statusText.Text = Localization.Pick("方向键或屏幕按钮移动，把所有箱子推到黄点。", "Use arrow keys or the on-screen buttons to push all boxes onto the yellow dots.");
    }
}
