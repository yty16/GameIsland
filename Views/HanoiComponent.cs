using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Layout;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Models;
using System.Collections.Generic;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-001F-4AAA-8AAA-00000000001F",
    "Tower of Hanoi 汉诺塔",
    description: "经典递归谜题，可选 3~6 层，计步数 / Classic recursive puzzle; 3–6 disks, move-counted")]
public class HanoiComponent : ComponentBase
{
    private const double ColW = 100d;
    private const double BoardW = ColW * 3d;
    private const double BoardH = 200d;
    private const double BaseY = 180d;
    private const double TopY = 24d;
    private const double DiskH = 16d;
    private const double MaxDiskW = 86d;
    private const double MinDiskW = 26d;

    private static readonly string[] Palette =
    {
        "#EF5350", "#AB47BC", "#5C6BC0", "#29B6F6",
        "#26A69A", "#9CCC65", "#FFA726", "#FF7043"
    };

    private int _diskCount = 4;
    private readonly List<int>[] _pegs = { new(), new(), new() };
    private int _moves;
    private int? _selectedPeg;
    private bool _won;

    // 提示开关：用 Button + bool 字段实现（禁止使用 ToggleButton）
    private bool _showHelp = true;

    private readonly GameSettings _settings = GameSettings.Load();
    private readonly Canvas _canvas = new();
    private readonly TextBlock _info = new();
    private readonly TextBlock _status = new();
    private Button _helpBtn = null!;
    private readonly Button[] _countBtns = new Button[4];

    public HanoiComponent()
    {
        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
        BuildUI();
        Reset();
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        // 顶部工具条
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        header.Children.Add(new TextBlock
        {
            Text = Localization.Pick("层数:", "Disks:"),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brush.Parse("#333333")
        });

        for (var n = 3; n <= 6; n++)
        {
            var btn = new Button
            {
                Content = n.ToString(),
                FontSize = 11,
                Width = 30,
                Padding = new Thickness(4, 2),
                Background = Brush.Parse("#E3F2FD"),
                CornerRadius = new CornerRadius(4)
            };
            var count = n;
            btn.Click += (_, _) =>
            {
                _diskCount = count;
                Reset();
            };
            _countBtns[n - 3] = btn;
            header.Children.Add(btn);
        }

        var reset = new Button
        {
            Content = Localization.Pick("重开", "Restart"),
            FontSize = 11,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#FFE0B2"),
            CornerRadius = new CornerRadius(4)
        };
        reset.Click += (_, _) => Reset();
        header.Children.Add(reset);

        _helpBtn = new Button
        {
            Content = Localization.Pick("提示:开", "Hint:On"),
            FontSize = 11,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#E8EAF6"),
            CornerRadius = new CornerRadius(4)
        };
        _helpBtn.Click += (_, _) =>
        {
            _showHelp = !_showHelp;
            _helpBtn.Content = _showHelp ? Localization.Pick("提示:开", "Hint:On") : Localization.Pick("提示:关", "Hint:Off");
            Render();
        };
        header.Children.Add(_helpBtn);
        root.Children.Add(header);

        _info.FontSize = 13;
        _info.FontWeight = FontWeight.SemiBold;
        _info.Foreground = Brush.Parse("#333333");
        root.Children.Add(_info);

        // 棋盘：Canvas 绘制 + 透明按钮捕获点击
        _canvas.Width = BoardW;
        _canvas.Height = BoardH;
        _canvas.Background = Brush.Parse("#FAFAFA");

        var grid = new Grid
        {
            Width = BoardW,
            Height = BoardH,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        grid.ColumnDefinitions = new ColumnDefinitions("* * *");
        Grid.SetColumn(_canvas, 0);
        Grid.SetColumnSpan(_canvas, 3);
        grid.Children.Add(_canvas);

        for (var p = 0; p < 3; p++)
        {
            var b = new Button
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = new Cursor(StandardCursorType.Hand),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            var peg = p;
            b.Click += (_, _) => ClickPeg(peg);
            Grid.SetColumn(b, p);
            grid.Children.Add(b);
        }
        root.Children.Add(grid);

        _status.FontSize = 12;
        _status.Foreground = Brush.Parse("#888888");
        _status.TextWrapping = TextWrapping.Wrap;
        _status.TextAlignment = TextAlignment.Center;
        root.Children.Add(_status);

        Content = root;
    }

    private void Reset()
    {
        _pegs[0].Clear();
        _pegs[1].Clear();
        _pegs[2].Clear();
        for (var s = _diskCount; s >= 1; s--)
            _pegs[0].Add(s);
        _moves = 0;
        _selectedPeg = null;
        _won = false;

        for (var i = 0; i < _countBtns.Length; i++)
        {
            if (_countBtns[i] == null) continue;
            _countBtns[i].Background = (i + 3) == _diskCount
                ? Brush.Parse("#90CAF9")
                : Brush.Parse("#E3F2FD");
        }
        Render();
    }

    private void ClickPeg(int p)
    {
        if (_won) return;

        if (_selectedPeg == null)
        {
            if (_pegs[p].Count == 0) return; // 空柱无可取盘
            _selectedPeg = p;
        }
        else if (_selectedPeg == p)
        {
            _selectedPeg = null; // 再次点击取消选择
        }
        else
        {
            TryMove(_selectedPeg.Value, p);
            _selectedPeg = null;
        }
        Render();
    }

    private void TryMove(int from, int to)
    {
        var src = _pegs[from];
        if (src.Count == 0) return;
        var top = src[^1];
        var dst = _pegs[to];
        if (dst.Count > 0 && dst[^1] < top) return; // 目标盘更小，非法

        src.RemoveAt(src.Count - 1);
        dst.Add(top);
        _moves++;

        if (_pegs[2].Count == _diskCount)
        {
            _won = true;
            var key = "hanoi" + _diskCount;
            _settings.UpdateBestMin(key, _moves);
            _settings.Save();
        }
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.D1: case Key.NumPad1: ClickPeg(0); break;
            case Key.D2: case Key.NumPad2: ClickPeg(1); break;
            case Key.D3: case Key.NumPad3: ClickPeg(2); break;
        }
    }

    private void Render()
    {
        _canvas.Children.Clear();

        // 底座
        var baseLine = new Rectangle
        {
            Width = BoardW - 8,
            Height = 6,
            Fill = Brush.Parse("#6D4C41"),
            RadiusX = 2,
            RadiusY = 2
        };
        Canvas.SetLeft(baseLine, 4);
        Canvas.SetTop(baseLine, BaseY);
        _canvas.Children.Add(baseLine);

        for (var p = 0; p < 3; p++)
        {
            var cx = ColW * p + ColW / 2d;

            // 选中高亮
            if (_selectedPeg == p)
            {
                var hl = new Rectangle
                {
                    Width = ColW - 8,
                    Height = BoardH - TopY,
                    Fill = Brush.Parse("#FFF9C4"),
                    RadiusX = 4,
                    RadiusY = 4
                };
                Canvas.SetLeft(hl, cx - (ColW - 8) / 2d);
                Canvas.SetTop(hl, TopY);
                _canvas.Children.Add(hl);
            }

            // 柱子
            var peg = new Rectangle
            {
                Width = 5,
                Height = BaseY - TopY,
                Fill = Brush.Parse("#8D6E63"),
                RadiusX = 2,
                RadiusY = 2
            };
            Canvas.SetLeft(peg, cx - 2.5);
            Canvas.SetTop(peg, TopY);
            _canvas.Children.Add(peg);

            // 圆盘（从底向上绘制）
            for (var i = 0; i < _pegs[p].Count; i++)
            {
                var size = _pegs[p][i];
                var w = DiskWidth(size);
                var rect = new Rectangle
                {
                    Width = w,
                    Height = DiskH - 2,
                    Fill = Brush.Parse(Palette[(size - 1) % Palette.Length]),
                    Stroke = Brush.Parse("#37474F"),
                    StrokeThickness = 1,
                    RadiusX = 3,
                    RadiusY = 3
                };
                Canvas.SetLeft(rect, cx - w / 2d);
                Canvas.SetTop(rect, BaseY - (i + 1) * DiskH);
                _canvas.Children.Add(rect);
            }
        }

        var bestNeg = _settings.GetBest("hanoi" + _diskCount);
        var best = bestNeg == 0 ? "—" : bestNeg.ToString();
        _info.Text = Localization.Pick($"步数: {_moves}    最佳步数: {best}", $"Moves: {_moves}    Best: {best}");

        if (_won)
        {
            _status.Foreground = Brush.Parse("#2E7D32");
            _status.Text = Localization.Pick($"完成！用了 {_moves} 步（最少理论 {Pow2(_diskCount) - 1} 步）。点「重开」再来。", $"Done! Used {_moves} moves (theoretical minimum {Pow2(_diskCount) - 1}). Tap 'Restart' to play again.");
        }
        else if (_showHelp)
        {
            _status.Foreground = Brush.Parse("#888888");
            _status.Text = Localization.Pick("点击柱 1 取盘再点柱 2/3 放置；键盘 1/2/3 同理。只能把小盘放到大盘上。", "Click peg 1 to pick up a disk, then click peg 2/3 to place it; keys 1/2/3 work the same. Only place a smaller disk onto a larger one.");
        }
        else
        {
            _status.Text = "";
        }
    }

    private double DiskWidth(int size) =>
        MinDiskW + (size - 1) * (MaxDiskW - MinDiskW) / (_diskCount - 1);

    private static int Pow2(int n) => n <= 0 ? 1 : 1 << n;
}
