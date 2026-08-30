using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using GameIsland.Audio;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-001B-4AAA-8AAA-00000000001B",
    "Gomoku 五子棋",
    description: "人机对战，先连成五子获胜 / Play vs AI; first to connect five wins")]
public class GomokuComponent : ComponentBase
{
    private const int Size = 15;
    private const int CellPx = 20;
    private const int Empty = 0;
    private const int Player = 1; // 黑棋
    private const int Ai = 2;      // 白棋

    private readonly int[,] _board = new int[Size, Size];
    private readonly Border?[] _cells = new Border?[Size * Size];
    private readonly Ellipse?[] _stones = new Ellipse?[Size * Size];

    private readonly GameSettings _settings = GameSettings.Load();
    private int _wins;
    private bool _gameOver;
    private bool _playerTurn;

    private TextBlock? _statusText;
    private TextBlock? _scoreText;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();

        this.Focusable = true;
        this.PointerPressed += (_, _) => this.Focus();
        this.Unloaded += (s, e) => { };
    }

    private void BuildUI()
    {
        _wins = _settings.GetBest("gomoku");

        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _statusText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_statusText);

        _scoreText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#666666"),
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
        restart.Click += (_, _) => ResetGame();
        header.Children.Add(restart);
        root.Children.Add(header);

        var board = new Grid
        {
            Width = Size * CellPx,
            Height = Size * CellPx,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
            Background = Brush.Parse("#DEB887"),
            RowDefinitions = new RowDefinitions(string.Join(" ", Enumerable.Repeat("*", Size))),
            ColumnDefinitions = new ColumnDefinitions(string.Join(" ", Enumerable.Repeat("*", Size)))
        };

        for (var r = 0; r < Size; r++)
        {
            for (var c = 0; c < Size; c++)
            {
                var idx = r * Size + c;
                var cell = new Border
                {
                    Margin = new Thickness(0),
                    BorderThickness = new Thickness(0.5),
                    BorderBrush = Brush.Parse("#8B5A2B"),
                    Background = Brush.Parse("#DEB887"),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    Tag = idx
                };
                var stone = new Ellipse
                {
                    Width = CellPx - 4,
                    Height = CellPx - 4,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Fill = Brushes.Transparent,
                    IsVisible = false
                };
                cell.Child = stone;
                cell.PointerPressed += OnCellPressed;

                _cells[idx] = cell;
                _stones[idx] = stone;
                Grid.SetRow(cell, r);
                Grid.SetColumn(cell, c);
                board.Children.Add(cell);
            }
        }
        root.Children.Add(board);

        var hint = new TextBlock
        {
            FontSize = 11,
            Foreground = Brush.Parse("#888888"),
            TextAlignment = TextAlignment.Center,
            Text = Localization.Pick("你执黑，点击空格落子；白棋由 AI 落子。", "You play black; click an empty cell to place. White is played by the AI.")
        };
        root.Children.Add(hint);

        Content = root;

        ResetGame();
    }

    private void OnCellPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border { Tag: int idx }) return;
        if (_gameOver || !_playerTurn) return;

        var r = idx / Size;
        var c = idx % Size;
        if (_board[r, c] != Empty) return;

        PlaceStone(r, c, Player);
        Render();

        if (CheckWin(r, c, Player))
        {
            _gameOver = true;
            _wins++;
            _settings.UpdateBest("gomoku", _wins);
            _settings.Save();
            _statusText!.Text = Localization.Pick("你赢了！🎉", "You win! 🎉");
            AudioManager.PlayWin();
            return;
        }

        if (IsBoardFull())
        {
            _gameOver = true;
            _statusText!.Text = Localization.Pick("平局！", "Draw!");
            return;
        }

        // 轮到 AI
        _playerTurn = false;
        _statusText!.Text = Localization.Pick("AI思考中…", "AI is thinking…");
        AiMove();
    }

    private void AiMove()
    {
        var (r, c) = BestMove();
        PlaceStone(r, c, Ai);
        Render();

        if (CheckWin(r, c, Ai))
        {
            _gameOver = true;
            _statusText!.Text = Localization.Pick("AI赢了", "AI wins");
            AudioManager.PlayGameOver();
            return;
        }

        if (IsBoardFull())
        {
            _gameOver = true;
            _statusText!.Text = Localization.Pick("平局！", "Draw!");
            return;
        }

        _playerTurn = true;
        _statusText!.Text = Localization.Pick("轮到你(黑)", "Your turn (Black)");
    }

    private void PlaceStone(int r, int c, int who)
    {
        _board[r, c] = who;
        AudioManager.PlayMove();
    }

    private int ScoreAt(int player, int r, int c)
    {
        if (_board[r, c] != Empty) return -1;

        var dirs = new (int dr, int dc)[] { (0, 1), (1, 0), (1, 1), (1, -1) };
        var total = 0;

        foreach (var (dr, dc) in dirs)
        {
            var count = 1; // 假设落子于此

            // 正方向
            var i = 1;
            while (InBounds(r + dr * i, c + dc * i) && _board[r + dr * i, c + dc * i] == player)
            {
                count++;
                i++;
            }
            var openEnd = InBounds(r + dr * (i), c + dc * (i)) && _board[r + dr * i, c + dc * i] == Empty;

            // 反方向
            i = 1;
            while (InBounds(r - dr * i, c - dc * i) && _board[r - dr * i, c - dc * i] == player)
            {
                count++;
                i++;
            }
            openEnd = openEnd || (InBounds(r - dr * i, c - dc * i) && _board[r - dr * i, c - dc * i] == Empty);

            total += LineScore(count, openEnd);
        }

        return total;
    }

    private static int LineScore(int count, bool openEnd)
    {
        // 连子越长价值越高；活（两端开放）额外加权
        var baseScore = count switch
        {
            >= 5 => 1000000,
            4 => 10000,
            3 => 1000,
            2 => 100,
            1 => 10,
            _ => 0
        };
        if (count >= 5) return baseScore;
        return openEnd ? baseScore * 2 : baseScore;
    }

    private (int r, int c) BestMove()
    {
        var bestScore = -1;
        var bestR = -1;
        var bestC = -1;

        for (var r = 0; r < Size; r++)
        {
            for (var c = 0; c < Size; c++)
            {
                if (_board[r, c] != Empty) continue;

                // 进攻：AI 在此落子的价值
                var offense = ScoreAt(Ai, r, c);
                // 防守：玩家在此落子的威胁
                var defense = ScoreAt(Player, r, c);

                // 进攻优先，防守略低权重（但仍能堵四活三）
                var score = offense + defense * 9 / 10;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestR = r;
                    bestC = c;
                }
            }
        }

        // 兜底：若没有可评估点（理论上不会到这），落中心
        if (bestR < 0)
        {
            var m = Size / 2;
            return (m, m);
        }
        return (bestR, bestC);
    }

    private bool CheckWin(int r, int c, int who)
    {
        var dirs = new (int dr, int dc)[] { (0, 1), (1, 0), (1, 1), (1, -1) };
        foreach (var (dr, dc) in dirs)
        {
            var count = 1;
            for (var s = 1; s < 5; s++)
            {
                if (InBounds(r + dr * s, c + dc * s) && _board[r + dr * s, c + dc * s] == who) count++;
                else break;
            }
            for (var s = 1; s < 5; s++)
            {
                if (InBounds(r - dr * s, c - dc * s) && _board[r - dr * s, c - dc * s] == who) count++;
                else break;
            }
            if (count >= 5) return true;
        }
        return false;
    }

    private bool IsBoardFull()
    {
        for (var r = 0; r < Size; r++)
            for (var c = 0; c < Size; c++)
                if (_board[r, c] == Empty) return false;
        return true;
    }

    private bool InBounds(int r, int c) => r >= 0 && c >= 0 && r < Size && c < Size;

    private void ResetGame()
    {
        for (var r = 0; r < Size; r++)
            for (var c = 0; c < Size; c++)
                _board[r, c] = Empty;

        _gameOver = false;
        _playerTurn = true;
        Render();
        _statusText!.Text = Localization.Pick("轮到你(黑)", "Your turn (Black)");
    }

    private void Render()
    {
        for (var r = 0; r < Size; r++)
        {
            for (var c = 0; c < Size; c++)
            {
                var idx = r * Size + c;
                var stone = _stones[idx]!;
                switch (_board[r, c])
                {
                    case Player:
                        stone.Fill = Brushes.Black;
                        stone.IsVisible = true;
                        break;
                    case Ai:
                        stone.Fill = Brushes.White;
                        stone.IsVisible = true;
                        break;
                    default:
                        stone.Fill = Brushes.Transparent;
                        stone.IsVisible = false;
                        break;
                }
            }
        }

        if (_scoreText != null)
            _scoreText.Text = Localization.Pick($"胜场: {_wins}", $"Wins: {_wins}");
    }
}
