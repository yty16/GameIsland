using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Audio;
using GameIsland.Models;
using System.Collections.Generic;
using System.Linq;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-0011-4AAA-8AAA-000000000011",
    "Suika 合成大西瓜",
    description: "相同水果合并进化，合出大西瓜 / Merge identical fruits to evolve; grow the giant watermelon")]
public class SuikaComponent : ComponentBase
{
    private const int Cols = 7;
    private const int Rows = 12;
    private const int CellPx = 22;
    private const int MaxLevel = 11;

    // 等级 1-11 对应的 emoji（下标 0 无用）
    private static readonly string[] FruitEmoji =
    {
        "", "🍒", "🍓", "🍇", "🍊", "🍋",
        "🍎", "🍐", "🍑", "🍍", "🍈", "🍉"
    };

    // 每个等级对应的底色
    private static readonly string[] FruitColor =
    {
        "#2E7D32", // 空（棋盘底）
        "#E57373", // 1 樱桃
        "#EF5350", // 2 草莓
        "#AB47BC", // 3 葡萄
        "#FB8C00", // 4 柑橘
        "#FDD835", // 5 柠檬
        "#FF5252", // 6 苹果
        "#9CCC65", // 7 梨
        "#FF8A80", // 8 桃
        "#FFB300", // 9 菠萝
        "#7CB342", // 10 甜瓜
        "#43A047"  // 11 西瓜
    };

    // 棋盘状态：0 为空，1-11 为水果等级。index = row * Cols + col，row 0 在顶部
    private readonly int[] _board = new int[Cols * Rows];
    private readonly Border?[] _cells = new Border?[Cols * Rows];
    private readonly TextBlock?[] _cellText = new TextBlock?[Cols * Rows];

    private readonly System.Random _rnd = new();
    private readonly GameSettings _settings = GameSettings.Load();

    private int _score;
    private int _current; // 当前待投放水果等级
    private int _next;    // 下一个水果等级
    private bool _over;

    private TextBlock? _scoreText;
    private TextBlock? _bestText;
    private TextBlock? _currentText;
    private TextBlock? _nextText;
    private TextBlock? _statusText;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        StartGame();
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        // 顶部信息栏：分数 + 最高分 + 重开
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        _scoreText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_scoreText);

        _bestText = new TextBlock
        {
            FontSize = 11,
            Foreground = Brush.Parse("#888888"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_bestText);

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

        // 当前 / 下一个 水果预览
        var preview = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, HorizontalAlignment = HorizontalAlignment.Center };
        preview.Children.Add(MakePreview(Localization.Pick("待投放", "Next drop"), out _currentText));
        preview.Children.Add(MakePreview(Localization.Pick("下一个", "Upcoming"), out _nextText));
        root.Children.Add(preview);

        // 列投放按钮区（与棋盘列对齐）
        var dropRow = new Grid
        {
            Width = Cols * CellPx,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 2),
            ColumnDefinitions = new ColumnDefinitions(string.Join(" ", Enumerable.Repeat("*", Cols)))
        };
        for (var c = 0; c < Cols; c++)
        {
            var btn = new Button
            {
                Content = "↓",
                FontSize = 14,
                FontWeight = FontWeight.Bold,
                Height = 22,
                Background = Brush.Parse("#90CAF9"),
                Foreground = Brush.Parse("#0D47A1"),
                CornerRadius = new CornerRadius(4)
            };
            var col = c;
            btn.Click += (_, _) => Drop(col);
            Grid.SetColumn(btn, c);
            dropRow.Children.Add(btn);
        }
        root.Children.Add(dropRow);

        // 棋盘
        var board = new Grid
        {
            Width = Cols * CellPx,
            Height = Rows * CellPx,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Brush.Parse("#1B5E20"),
            RowDefinitions = new RowDefinitions(string.Join(" ", Enumerable.Repeat("*", Rows))),
            ColumnDefinitions = new ColumnDefinitions(string.Join(" ", Enumerable.Repeat("*", Cols)))
        };

        for (var i = 0; i < Cols * Rows; i++)
        {
            var txt = new TextBlock
            {
                FontSize = 15,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var cell = new Border
            {
                Margin = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                Background = Brush.Parse(FruitColor[0]),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Child = txt
            };
            _cells[i] = cell;
            _cellText[i] = txt;
            Grid.SetRow(cell, i / Cols);
            Grid.SetColumn(cell, i % Cols);
            board.Children.Add(cell);
        }
        root.Children.Add(board);

        _statusText = new TextBlock
        {
            FontSize = 11,
            Foreground = Brush.Parse("#888888"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        root.Children.Add(_statusText);

        Content = root;
    }

    private static StackPanel MakePreview(string label, out TextBlock fruitText)
    {
        var panel = new StackPanel { Spacing = 2, HorizontalAlignment = HorizontalAlignment.Center };
        var t = new TextBlock
        {
            FontSize = 10,
            Foreground = Brush.Parse("#888888"),
            TextAlignment = TextAlignment.Center
        };
        t.Text = label;
        fruitText = new TextBlock
        {
            FontSize = 22,
            TextAlignment = TextAlignment.Center
        };
        panel.Children.Add(t);
        panel.Children.Add(fruitText);
        return panel;
    }

    private void StartGame()
    {
        for (var i = 0; i < _board.Length; i++)
            _board[i] = 0;
        _score = 0;
        _over = false;
        _current = RandomFruit();
        _next = RandomFruit();
        Render();
    }

    private int RandomFruit() => _rnd.Next(1, 6); // 1-5 级

    private void Drop(int col)
    {
        if (_over) return;

        // 找到该列最低（最靠近底部）的空格作为落点
        var landing = -1;
        for (var r = Rows - 1; r >= 0; r--)
        {
            if (_board[r * Cols + col] == 0)
            {
                landing = r;
                break;
            }
        }

        if (landing == -1)
        {
            // 该列已满，水果溢出到顶部之外 -> 游戏结束
            GameOver();
            return;
        }

        _board[landing * Cols + col] = _current;

        // 投放后执行合并循环
        ResolveMerges();

        // 刷新待投放 / 下一个
        _current = _next;
        _next = RandomFruit();

        Render();
    }

    private void ResolveMerges()
    {
        var merged = true;
        while (merged)
        {
            merged = MergePass();
            if (merged) ApplyGravity();
        }
    }

    private bool MergePass()
    {
        var consumed = new bool[Cols * Rows];
        var changed = false;

        for (var r = 0; r < Rows; r++)
        {
            for (var c = 0; c < Cols; c++)
            {
                var i = r * Cols + c;
                if (_board[i] == 0 || consumed[i]) continue;

                var level = _board[i];
                // 已是最高级（西瓜=11）不再合并，避免 level+1 越界访问颜色/表情数组
                if (level >= 11) continue;

                // 检查右侧相邻
                if (c + 1 < Cols)
                {
                    var j = r * Cols + (c + 1);
                    if (!consumed[j] && _board[j] == level)
                    {
                        _board[i] = level + 1;
                        _board[j] = 0;
                        consumed[i] = true;
                        consumed[j] = true;
                        _score += (level + 1) * 2;
                        AudioManager.PlayScore();
                        AudioManager.PlayScore();
                        changed = true;
                        continue;
                    }
                }

                // 检查下方相邻
                if (r + 1 < Rows)
                {
                    var j = (r + 1) * Cols + c;
                    if (!consumed[j] && _board[j] == level)
                    {
                        _board[i] = level + 1;
                        _board[j] = 0;
                        consumed[i] = true;
                        consumed[j] = true;
                        _score += (level + 1) * 2;
                        AudioManager.PlayScore();
                        AudioManager.PlayScore();
                        changed = true;
                    }
                }
            }
        }

        return changed;
    }

    private void ApplyGravity()
    {
        for (var c = 0; c < Cols; c++)
        {
            var stack = new List<int>();
            // 从底向上收集非空水果，stack[0] 为最底部水果
            for (var r = Rows - 1; r >= 0; r--)
            {
                var v = _board[r * Cols + c];
                if (v != 0) stack.Add(v);
            }

            // 从底部回填
            for (var r = Rows - 1; r >= 0; r--)
            {
                var idx = Rows - 1 - r; // 0 表示最底行
                _board[r * Cols + c] = idx < stack.Count ? stack[idx] : 0;
            }
        }
    }

    private void GameOver()
    {
        _over = true;
        AudioManager.PlayGameOver();
        var isNew = _settings.UpdateBest("suika", _score);
        _settings.Save();

        if (_statusText != null)
        {
            var best = _settings.GetBest("suika");
            _statusText.Text = isNew
                ? Localization.Pick($"游戏结束！本局 {_score} 分，刷新纪录！点击「重开」再来。", $"Game over! This round {_score} points, new record! Tap 'Restart' to play again.")
                : Localization.Pick($"游戏结束！本局 {_score} 分。最高 {best} 分。点击「重开」再来。", $"Game over! This round {_score} points. Best {best}. Tap 'Restart' to play again.");
        }
        Render();
    }

    private void Render()
    {
        for (var i = 0; i < _cells.Length; i++)
        {
            var level = _board[i];
            _cells[i]!.Background = Brush.Parse(level == 0 ? FruitColor[0] : FruitColor[level]);
            _cellText[i]!.Text = level == 0 ? "" : FruitEmoji[level];
        }

        if (_scoreText != null)
            _scoreText.Text = Localization.Pick($"得分: {_score}", $"Score: {_score}");
        if (_bestText != null)
            _bestText.Text = Localization.Pick($"最高: {_settings.GetBest("suika")}", $"Best: {_settings.GetBest("suika")}");
        if (_currentText != null)
            _currentText.Text = FruitEmoji[_current];
        if (_nextText != null)
            _nextText.Text = FruitEmoji[_next];

        if (_statusText != null && !_over)
            _statusText.Text = Localization.Pick("点击列顶部 ↓ 投放水果，相同水果会合并进化。", "Tap the top of a column ↓ to drop fruit; identical fruits merge and evolve.");
    }
}
