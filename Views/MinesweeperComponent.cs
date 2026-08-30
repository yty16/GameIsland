using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Layout;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Audio;
using GameIsland.Models;
using System;
using System.Linq;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-0010-4AAA-8AAA-000000000010",
    "Minesweeper 扫雷",
    description: "经典扫雷，标记模式切换挖开/插旗 / Classic minesweeper: toggle flag/reveal with mark mode")]
public class MinesweeperComponent : ComponentBase
{
    // 难度配置: (行, 列, 雷数)
    private const int EasyRows = 9, EasyCols = 9, EasyMines = 10;
    private const int MidRows = 12, MidCols = 12, MidMines = 25;

    private int _rows = EasyRows;
    private int _cols = EasyCols;
    private int _mines = EasyMines;
    private int _cellPx = 24;

    private bool[] _isMine = Array.Empty<bool>();
    private int[] _adj = Array.Empty<int>();
    private bool[] _revealed = Array.Empty<bool>();
    private bool[] _flagged = Array.Empty<bool>();

    private Border[] _cells = Array.Empty<Border>();
    private TextBlock[] _cellTexts = Array.Empty<TextBlock>();

    private bool _markMode;
    private bool _over;
    private bool _minesPlaced;

    private readonly GameSettings _settings = GameSettings.Load();

    private TextBlock? _topText;
    private Button? _markBtn;
    private Panel? _boardHolder;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        NewGame(_rows, _cols, _mines);
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        // 顶部信息栏
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        _topText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_topText);

        _markBtn = MakeBtn(Localization.Pick("标记模式：关", "Mark mode: OFF"), "#E3F2FD");
        _markBtn.Click += (_, _) =>
        {
            if (_over) return;
            _markMode = !_markMode;
            _markBtn!.Content = _markMode ? Localization.Pick("标记模式：开", "Mark mode: ON") : Localization.Pick("标记模式：关", "Mark mode: OFF");
            _markBtn.Background = _markMode ? Brush.Parse("#FFE082") : Brush.Parse("#E3F2FD");
            UpdateTop();
        };
        header.Children.Add(_markBtn);

        var restart = MakeBtn(Localization.Pick("重开", "Restart"), "#E8F5E9");
        restart.Click += (_, _) => NewGame(_rows, _cols, _mines);
        header.Children.Add(restart);
        root.Children.Add(header);

        // 难度按钮
        var diffRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
        var easy = MakeBtn(Localization.Pick("简单 9×9", "Easy 9×9"), "#E3F2FD");
        easy.Click += (_, _) => NewGame(EasyRows, EasyCols, EasyMines);
        diffRow.Children.Add(easy);
        var mid = MakeBtn(Localization.Pick("中等 12×12", "Medium 12×12"), "#E3F2FD");
        mid.Click += (_, _) => NewGame(MidRows, MidCols, MidMines);
        diffRow.Children.Add(mid);
        root.Children.Add(diffRow);

        // 棋盘容器 (按难度重建)
        _boardHolder = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        root.Children.Add(_boardHolder);

        Content = root;
    }

    private static Button MakeBtn(string label, string bg)
    {
        return new Button
        {
            Content = label,
            FontSize = 11,
            Padding = new Thickness(8, 3),
            Background = Brush.Parse(bg),
            CornerRadius = new CornerRadius(4)
        };
    }

    private void NewGame(int rows, int cols, int mines)
    {
        _rows = rows;
        _cols = cols;
        _mines = mines;
        _cellPx = rows <= 9 ? 24 : 20;
        _markMode = false;
        _over = false;
        _minesPlaced = false;
        if (_markBtn != null)
        {
            _markBtn.Content = Localization.Pick("标记模式：关", "Mark mode: OFF");
            _markBtn.Background = Brush.Parse("#E3F2FD");
        }

        var total = rows * cols;
        _isMine = new bool[total];
        _adj = new int[total];
        _revealed = new bool[total];
        _flagged = new bool[total];
        _cells = new Border[total];
        _cellTexts = new TextBlock[total];

        // 布雷推迟到第一次挖开时进行，确保首点及其邻域安全（首点必不踩雷）
        _minesPlaced = false;

        BuildBoard();
        UpdateTop();
    }

    /// <summary>
    /// 首次挖开时布雷，避开首点及其 3×3 邻域，使第一下点击永远安全且能展开一片。
    /// </summary>
    private void PlaceMines(int safeX, int safeY)
    {
        var rnd = new Random();
        var placed = 0;
        while (placed < _mines)
        {
            var idx = rnd.Next(_rows * _cols);
            if (_isMine[idx]) continue;
            var x = idx % _cols;
            var y = idx / _cols;
            if (Math.Abs(x - safeX) <= 1 && Math.Abs(y - safeY) <= 1) continue;
            _isMine[idx] = true;
            placed++;
        }
        for (var y = 0; y < _rows; y++)
            for (var x = 0; x < _cols; x++)
                _adj[y * _cols + x] = CountAdjMines(x, y);
        _minesPlaced = true;
    }

    private int CountAdjMines(int x, int y)
    {
        var c = 0;
        for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                var nx = x + dx;
                var ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= _cols || ny >= _rows) continue;
                if (_isMine[ny * _cols + nx]) c++;
            }
        return c;
    }

    private void BuildBoard()
    {
        _boardHolder!.Children.Clear();

        var board = new Grid
        {
            Width = _cols * _cellPx + 4,
            Height = _rows * _cellPx + 4,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Brush.Parse("#757575"),
            RowDefinitions = new RowDefinitions(string.Join(" ", Enumerable.Repeat("*", _rows))),
            ColumnDefinitions = new ColumnDefinitions(string.Join(" ", Enumerable.Repeat("*", _cols)))
        };

        for (var y = 0; y < _rows; y++)
            for (var x = 0; x < _cols; x++)
            {
                var idx = y * _cols + x;
                var txt = new TextBlock
                {
                    FontSize = _cellPx * 0.62,
                    FontWeight = FontWeight.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                _cellTexts[idx] = txt;

                var cell = new Border
                {
                    Margin = new Thickness(1),
                    CornerRadius = new CornerRadius(2),
                    Background = Brush.Parse("#BDBDBD"),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    Child = txt
                };

                var cx = x;
                var cy = y;
                cell.PointerPressed += (_, e) =>
                {
                    if (!e.GetCurrentPoint(cell).Properties.IsLeftButtonPressed) return;
                    OnCellClick(cx, cy);
                };

                _cells[idx] = cell;
                Grid.SetRow(cell, y);
                Grid.SetColumn(cell, x);
                board.Children.Add(cell);
            }

        _boardHolder.Children.Add(board);
    }

    private void OnCellClick(int x, int y)
    {
        if (_over) return;
        var idx = y * _cols + x;
        if (_revealed[idx]) return;

        if (_markMode)
        {
            // 标记模式：插旗 / 取消旗
            _flagged[idx] = !_flagged[idx];
            RenderCell(idx);
            UpdateTop();
            return;
        }

        // 挖开模式：已插旗的格不挖开
        if (_flagged[idx]) return;

        // 首次挖开时布雷（首点安全）
        if (!_minesPlaced) PlaceMines(x, y);

        if (_isMine[idx])
        {
            AudioManager.PlayHit();
            GameOver();
            return;
        }

        AudioManager.PlayMove();
        Reveal(idx);
        RenderAll();
        CheckWin();
        UpdateTop();
    }

    private void Reveal(int idx)
    {
        if (_revealed[idx] || _flagged[idx]) return;
        _revealed[idx] = true;
        if (_adj[idx] == 0 && !_isMine[idx])
        {
            var x = idx % _cols;
            var y = idx / _cols;
            for (var dy = -1; dy <= 1; dy++)
                for (var dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    var nx = x + dx;
                    var ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= _cols || ny >= _rows) continue;
                    var nIdx = ny * _cols + nx;
                    if (!_revealed[nIdx] && !_isMine[nIdx])
                        Reveal(nIdx);
                }
        }
    }

    private void CheckWin()
    {
        var total = _rows * _cols;
        var revealedSafe = 0;
        for (var i = 0; i < total; i++)
            if (_revealed[i] && !_isMine[i]) revealedSafe++;
        if (revealedSafe == total - _mines)
        {
            _over = true;
            AudioManager.PlayWin();
            // 自动给所有雷插旗
            for (var i = 0; i < total; i++)
                if (_isMine[i] && !_flagged[i])
                {
                    _flagged[i] = true;
                    RenderCell(i);
                }
            if (_topText != null)
                _topText.Text = Localization.Pick("🎉 胜利！已找出所有雷。点击「重开」再来。", "🎉 You win! All mines found. Tap 'Restart' to play again.");
            if (_settings.UpdateBest("Minesweeper", _mines))
                _settings.Save();
        }
    }

    private void GameOver()
    {
        _over = true;
        var total = _rows * _cols;
        for (var i = 0; i < total; i++)
        {
            if (_isMine[i])
            {
                _revealed[i] = true;
                RenderCell(i);
            }
        }
        if (_topText != null)
            _topText.Text = Localization.Pick("💥 踩雷了！游戏结束。点击「重开」再来。", "💥 Boom! Game over. Tap 'Restart' to play again.");
    }

    private void RenderCell(int idx)
    {
        var cell = _cells[idx];
        var txt = _cellTexts[idx];
        if (_revealed[idx])
        {
            if (_isMine[idx])
            {
                cell.Background = Brush.Parse("#C62828");
                txt.Text = "💣";
                txt.Foreground = Brushes.White;
            }
            else
            {
                cell.Background = Brush.Parse("#E0E0E0");
                var n = _adj[idx];
                txt.Text = n == 0 ? "" : n.ToString();
                txt.Foreground = NumberBrush(n);
            }
        }
        else if (_flagged[idx])
        {
            cell.Background = Brush.Parse("#FFE082");
            txt.Text = "🚩";
            txt.Foreground = Brushes.Black;
        }
        else
        {
            cell.Background = Brush.Parse("#BDBDBD");
            txt.Text = "";
        }
    }

    private void RenderAll()
    {
        for (var i = 0; i < _cells.Length; i++)
            RenderCell(i);
    }

    private static IBrush NumberBrush(int n)
    {
        return n switch
        {
            1 => Brush.Parse("#1565C0"),
            2 => Brush.Parse("#2E7D32"),
            3 => Brush.Parse("#C62828"),
            4 => Brush.Parse("#1A237E"),
            5 => Brush.Parse("#B71C1C"),
            6 => Brush.Parse("#00838F"),
            7 => Brush.Parse("#212121"),
            8 => Brush.Parse("#616161"),
            _ => Brushes.Black
        };
    }

    private void UpdateTop()
    {
        if (_over) return;
        var flags = 0;
        for (var i = 0; i < _flagged.Length; i++)
            if (_flagged[i]) flags++;
        var remain = _mines - flags;
        if (_topText != null)
            _topText.Text = Localization.Pick($"剩余雷数: {remain}   标记模式: {(_markMode ? "开" : "关")}", $"Mines left: {remain}   Mark mode: {(_markMode ? "ON" : "OFF")}");
    }
}
