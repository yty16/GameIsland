using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Layout;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Models;
using GameIsland.Helpers;
using System.Collections.Generic;
using System.Linq;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-001E-4AAA-8AAA-00000000001E",
    "Klotski 华容道",
    description: "挪动木块，送曹操逃出华容道 / Slide the blocks to help Cao Cao escape")]
public class KlotskiComponent : ComponentBase
{
    private const int Cols = 4;
    private const int Rows = 5;
    private const int CellPx = 30;

    private readonly GameSettings _settings = GameSettings.Load();

    // 木块定义：col, row, w(宽,列数), h(高,行数), 标签, 颜色
    private class Block
    {
        public int Col;
        public int Row;
        public int W;
        public int H;
        public string Label = "";
        public string Color = "";
    }

    private readonly List<Block> _blocks = new();
    private Block? _selected;
    private int _moves;
    private bool _won;

    private Canvas? _canvas;
    private readonly List<(Rectangle rect, TextBlock text)> _views = new();
    private TextBlock? _infoText;
    private TextBlock? _statusText;

    public KlotskiComponent()
    {
        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        ResetLayout();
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

        var reset = new Button
        {
            Content = Localization.Pick("重开", "Restart"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        reset.Click += (_, _) => ResetLayout();
        header.Children.Add(reset);
        root.Children.Add(header);

        _canvas = new Canvas
        {
            Width = Cols * CellPx,
            Height = Rows * CellPx,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Brush.Parse("#3E2723"),
            Margin = new Thickness(0, 4, 0, 0)
        };
        _canvas.PointerPressed += OnCanvasPointerPressed;

        // 触摸：在棋盘上滑动即挪动选中的木块
        SwipeInput.Attach(_canvas, dir =>
        {
            if (_won || _selected == null) return;
            var (dx, dy) = dir switch
            {
                SwipeDir.Left => (-1, 0),
                SwipeDir.Right => (1, 0),
                SwipeDir.Up => (0, -1),
                SwipeDir.Down => (0, 1),
                _ => (0, 0)
            };
            if (dx == 0 && dy == 0) return;
            if (TryMove(_selected, dx, dy))
            {
                _moves++;
                Render();
                CheckWin();
            }
        });
        root.Children.Add(_canvas);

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

    // 经典“横刀立马”开局
    private void ResetLayout()
    {
        _moves = 0;
        _won = false;
        _selected = null;
        _blocks.Clear();
        _blocks.Add(new Block { Col = 1, Row = 0, W = 2, H = 2, Label = Localization.Pick("曹操", "Cao Cao"), Color = "#EF5350" }); // 0 曹操
        _blocks.Add(new Block { Col = 0, Row = 0, W = 1, H = 2, Label = Localization.Pick("将", "Gen"), Color = "#FFA726" });   // 张飞
        _blocks.Add(new Block { Col = 3, Row = 0, W = 1, H = 2, Label = Localization.Pick("将", "Gen"), Color = "#FFA726" });   // 马超
        _blocks.Add(new Block { Col = 1, Row = 2, W = 2, H = 1, Label = Localization.Pick("将", "Gen"), Color = "#FFA726" });   // 关羽(横)
        _blocks.Add(new Block { Col = 0, Row = 2, W = 1, H = 1, Label = Localization.Pick("兵", "Sol"), Color = "#78909C" });   // 兵
        _blocks.Add(new Block { Col = 3, Row = 2, W = 1, H = 1, Label = Localization.Pick("兵", "Sol"), Color = "#78909C" });   // 兵
        _blocks.Add(new Block { Col = 0, Row = 3, W = 1, H = 2, Label = Localization.Pick("将", "Gen"), Color = "#FFA726" });   // 赵云
        _blocks.Add(new Block { Col = 3, Row = 3, W = 1, H = 2, Label = Localization.Pick("将", "Gen"), Color = "#FFA726" });   // 黄忠
        _blocks.Add(new Block { Col = 1, Row = 3, W = 1, H = 1, Label = Localization.Pick("兵", "Sol"), Color = "#78909C" });   // 兵
        _blocks.Add(new Block { Col = 2, Row = 3, W = 1, H = 1, Label = Localization.Pick("兵", "Sol"), Color = "#78909C" });   // 兵

        SyncViews();
        Render();
    }

    private void SyncViews()
    {
        if (_canvas == null) return;
        foreach (var v in _views)
        {
            _canvas.Children.Remove(v.rect);
            _canvas.Children.Remove(v.text);
        }
        _views.Clear();

        foreach (var b in _blocks)
        {
            var rect = new Rectangle
            {
                RadiusX = 4,
                RadiusY = 4,
                StrokeThickness = 3,
                Stroke = Brush.Parse("#00000000"),
                Fill = Brush.Parse(b.Color)
            };
            _canvas.Children.Add(rect);

            var text = new TextBlock
            {
                Text = b.Label,
                FontSize = b.W == 2 && b.H == 2 ? 16 : 12,
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _canvas.Children.Add(text);

            _views.Add((rect, text));
        }
    }

    private void OnCanvasPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        this.Focus();
        if (_canvas == null || _won) return;

        var pt = e.GetPosition(_canvas);
        var col = System.Math.Clamp((int)(pt.X / CellPx), 0, Cols - 1);
        var row = System.Math.Clamp((int)(pt.Y / CellPx), 0, Rows - 1);

        var hit = _blocks.FirstOrDefault(x =>
            col >= x.Col && col < x.Col + x.W && row >= x.Row && row < x.Row + x.H);

        if (hit != null)
        {
            _selected = hit;
            Render();
        }
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (_won || _selected == null) return;
        var (dx, dy) = GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key) switch
        {
            Key.Left => (-1, 0),
            Key.Right => (1, 0),
            Key.Up => (0, -1),
            Key.Down => (0, 1),
            _ => (0, 0)
        };
        if (dx == 0 && dy == 0) return;
        if (TryMove(_selected, dx, dy))
        {
            _moves++;
            Render();
            CheckWin();
        }
    }

    private static bool Overlaps(int c1, int r1, int w1, int h1, int c2, int r2, int w2, int h2)
        => c1 < c2 + w2 && c1 + w1 > c2 && r1 < r2 + h2 && r1 + h1 > r2;

    private bool TryMove(Block b, int dx, int dy)
    {
        var nc = b.Col + dx;
        var nr = b.Row + dy;
        if (nc < 0 || nr < 0 || nc + b.W > Cols || nr + b.H > Rows) return false;
        foreach (var o in _blocks)
        {
            if (o == b) continue;
            if (Overlaps(nc, nr, b.W, b.H, o.Col, o.Row, o.W, o.H)) return false;
        }
        b.Col = nc;
        b.Row = nr;
        return true;
    }

    private void CheckWin()
    {
        var cao = _blocks[0];
        if (cao.Col == 1 && cao.Row == 3)
        {
            _won = true;
            _settings.UpdateBestMin("klotski", _moves);
            _settings.Save();
            Render();
        }
    }

    private void Render()
    {
        if (_canvas == null) return;

        for (var i = 0; i < _blocks.Count; i++)
        {
            var b = _blocks[i];
            var (rect, text) = _views[i];
            var x = b.Col * CellPx;
            var y = b.Row * CellPx;
            // 方块紧贴网格坐标（不留人工间隙）
            Canvas.SetLeft(rect, x);
            Canvas.SetTop(rect, y);
            rect.Width = b.W * CellPx;
            rect.Height = b.H * CellPx;
            rect.Stroke = b == _selected ? Brush.Parse("#FFEB3B") : Brush.Parse("#00000000");

            // 文字与方块同坐标、同尺寸，靠 HorizontalAlignment=Center / VerticalAlignment=Center 居中
            Canvas.SetLeft(text, x);
            Canvas.SetTop(text, y);
            text.Width = b.W * CellPx;
            text.Height = b.H * CellPx;
        }

        var best = _settings.GetBest("klotski");
        var bestStr = best > 0 ? best.ToString() : "—";

        if (_infoText != null)
            _infoText.Text = Localization.Pick($"步数: {_moves}   最佳步数: {bestStr}", $"Moves: {_moves}   Best: {bestStr}");

        if (_statusText != null)
        {
            if (_won)
                _statusText.Text = Localization.Pick($"胜利！曹操逃出华容道，用了 {_moves} 步。点「重开」再来一局。", $"Victory! Cao Cao escaped in {_moves} moves. Tap 'Restart' to play again.");
            else
                _statusText.Text = _selected == null
                    ? Localization.Pick("点击木块选中，再点相邻空格或按方向键挪动，送曹操到下方出口。", "Tap a block to select it, then tap an adjacent empty cell or use arrow keys to slide it; guide Cao Cao to the exit at the bottom.")
                    : Localization.Pick("已选中木块，点相邻空格或按方向键移动。", "Block selected; tap an adjacent empty cell or use arrow keys to move it.");
        }
    }
}
