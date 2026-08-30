using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Layout;
using GameIsland.Models;
using GameIsland.Helpers;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using System;
using System.Linq;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-002E-4AAA-8AAA-00000000002E",
    "Jigsaw 拼图",
    description: "把色块拼回原位 / Slide the colored tiles back to their correct positions")]
public class JigsawComponent : ComponentBase
{
    private const int N = 3; // 3x3 网格
    private const int Cells = N * N;

    // 每个格子应有的正确颜色（彩虹渐变），索引 = 正确位置
    private readonly IBrush[] _solvedColors = new IBrush[Cells];

    // 当前网格：下标 = 格子位置，值 = 该位置的 tile 编号（0..Cells-1）
    private readonly int[] _order = new int[Cells];

    private readonly Border?[] _tiles = new Border?[Cells];
    private readonly TextBlock?[] _labels = new TextBlock?[Cells];

    private int _selected = -1;       // 当前选中的格子位置，-1 表示未选
    private int _moves;
    private bool _solved;

    private readonly GameSettings _settings = GameSettings.Load();
    private TextBlock? _infoText;
    private TextBlock? _bestText;

    protected override void OnInitialized()
    {
        base.OnInitialized();

        // 生成彩虹渐变颜色，按行列从左到右、从上到下
        for (var i = 0; i < Cells; i++)
        {
            var r = (i % N) * (255 / (N - 1));
            var g = (i / N) * (255 / (N - 1));
            var b = 128 + ((i * 37) % 128);
            _solvedColors[i] = Brush.Parse($"#FF{r:X2}{g:X2}{b:X2}");
        }

        BuildUI();

        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();

        NewGame();
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _infoText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_infoText);

        var shuffle = new Button
        {
            Content = Localization.Pick("洗牌", "Shuffle"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        shuffle.Click += (_, _) => NewGame();
        header.Children.Add(shuffle);
        root.Children.Add(header);

        _bestText = new TextBlock
        {
            FontSize = 11,
            Foreground = Brush.Parse("#888888")
        };
        root.Children.Add(_bestText);

        var board = new Grid
        {
            Width = 240,
            Height = 240,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
            Background = Brush.Parse("#222222"),
            RowDefinitions = new RowDefinitions(string.Join(" ", Enumerable.Repeat("*", N))),
            ColumnDefinitions = new ColumnDefinitions(string.Join(" ", Enumerable.Repeat("*", N)))
        };

        for (var i = 0; i < Cells; i++)
        {
            var label = new TextBlock
            {
                FontSize = 22,
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _labels[i] = label;

            var tile = new Border
            {
                Margin = new Thickness(2),
                CornerRadius = new CornerRadius(4),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Child = label
            };
            var pos = i;
            _tiles[i] = tile;
            Grid.SetRow(tile, i / N);
            Grid.SetColumn(tile, i % N);
            board.Children.Add(tile);
        }
        root.Children.Add(board);

        // 触摸：滑动聚焦相邻块并交换，点击块直接选择/交换
        var pitchJ = 240.0 / N;
        SwipeInput.Attach(board,
            dir =>
            {
                var move = dir switch
                {
                    SwipeDir.Up => MoveFocus(0, -1),
                    SwipeDir.Down => MoveFocus(0, 1),
                    SwipeDir.Left => MoveFocus(-1, 0),
                    SwipeDir.Right => MoveFocus(1, 0),
                    _ => -1
                };
                if (move < 0) return;
                if (_selected == -1) _selected = 0;
                else OnTileClick(move);
            },
            pt =>
            {
                var c = (int)(pt.X / pitchJ);
                var r = (int)(pt.Y / pitchJ);
                var pos = r * N + c;
                if (r >= 0 && r < N && c >= 0 && c < N) OnTileClick(pos);
            });

        Content = root;
    }

    private void NewGame()
    {
        // 复位到已解状态
        for (var i = 0; i < Cells; i++) _order[i] = i;

        // Fisher–Yates 洗牌，保证不是已解状态
        var rng = new Random();
        do
        {
            for (var i = Cells - 1; i > 0; i--)
            {
                var j = rng.Next(i + 1);
                (_order[i], _order[j]) = (_order[j], _order[i]);
            }
        } while (IsSolved());

        _selected = -1;
        _moves = 0;
        _solved = false;
        Render();
    }

    private void OnTileClick(int pos)
    {
        if (_solved) return;

        if (_selected == -1)
        {
            _selected = pos;
        }
        else if (_selected == pos)
        {
            _selected = -1; // 取消选择
        }
        else
        {
            (_order[_selected], _order[pos]) = (_order[pos], _order[_selected]);
            _selected = -1;
            _moves++;
            if (IsSolved()) OnSolved();
        }
        Render();
    }

    private bool IsSolved()
    {
        for (var i = 0; i < Cells; i++)
            if (_order[i] != i) return false;
        return true;
    }

    private void OnSolved()
    {
        _solved = true;
        _selected = -1;
        // 步数越少越好：存 moves 正数，取较小者
        if (_settings.UpdateBestMin("jigsaw", _moves))
            _settings.Save();
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (_solved) return;
        int move = -1;
        switch (GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.Left: move = MoveFocus(-1, 0); break;
            case Key.Right: move = MoveFocus(1, 0); break;
            case Key.Up: move = MoveFocus(0, -1); break;
            case Key.Down: move = MoveFocus(0, 1); break;
            case Key.Enter:
            case Key.Space:
                if (_selected >= 0) OnTileClick(_selected);
                return;
        }
        if (move >= 0)
        {
            if (_selected == -1) _selected = 0;
            else OnTileClick(move);
        }
    }

    // 根据方向返回移动后的目标位置（越界则保持原选）
    private int MoveFocus(int dx, int dy)
    {
        if (_selected < 0) return 0;
        var x = _selected % N + dx;
        var y = _selected / N + dy;
        if (x < 0 || y < 0 || x >= N || y >= N) return _selected;
        return y * N + x;
    }

    private void Render()
    {
        var best = _settings.GetBest("jigsaw");
        if (_bestText != null)
            _bestText.Text = best == 0 ? Localization.Pick("最佳: --", "Best: --") : Localization.Pick($"最佳(最少步): {best}", $"Best (fewest moves): {best}");

        for (var i = 0; i < Cells; i++)
        {
            var tileNo = _order[i];
            var tile = _tiles[i]!;
            tile.Background = _solvedColors[tileNo];

            var label = _labels[i]!;
            label.Text = (tileNo + 1).ToString();

            if (_selected == i)
                tile.BorderBrush = Brush.Parse("#FFFFFF");
            else
                tile.BorderBrush = Brush.Parse("#00000000");
            tile.BorderThickness = new Thickness(3);
        }

        if (_infoText != null)
        {
            _infoText.Text = _solved
                ? Localization.Pick($"完成! 共 {_moves} 步", $"Solved! {_moves} moves")
                : Localization.Pick($"步数: {_moves}  (点一个色块，再点另一个交换)", $"Moves: {_moves}  (tap one tile, then another to swap)");
        }
    }
}
