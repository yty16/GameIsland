using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Models;
using System;
using System.Collections.Generic;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-0022-4AAA-8AAA-000000000022",
    "Solitaire 纸牌接龙",
    description: "经典单机纸牌接龙（Klondike）/ Classic single-player Klondike solitaire")]
public class SolitaireComponent : ComponentBase
{
    // ---- 布局常量 ----
    private const int CARD_W = 48;
    private const int CARD_H = 80;
    private const int GAP = 8;
    private const int MARGIN = 8;
    private const int FACE_DOWN_STEP = 14;
    private const int FACE_UP_STEP = 22;
    private const int TOP_Y = MARGIN;
    private const int TABLEAU_Y = MARGIN + CARD_H + 12;

    // ---- 牌模型 ----
    private sealed class Card
    {
        public int Suit;   // 0♠ 1♥ 2♦ 3♣
        public int Rank;   // 1..13
        public bool FaceUp;
    }

    private enum Src { None, Stock, Waste, Tableau, Foundation }

    private sealed class Snapshot
    {
        public List<Card> Stock = new();
        public List<Card> Waste = new();
        public List<Card>[] Found = new List<Card>[4];
        public List<Card>[] Tab = new List<Card>[7];
        public int Moves;
        public bool Won;
    }

    // ---- 游戏状态 ----
    private readonly List<Card> _stock = new();
    private readonly List<Card> _waste = new();
    private readonly List<Card>[] _found = { new(), new(), new(), new() };
    private readonly List<Card>[] _tab = { new(), new(), new(), new(), new(), new(), new() };
    private readonly Stack<Snapshot> _undo = new();
    private readonly GameSettings _settings = GameSettings.Load();

    private int _moves;
    private bool _won;

    // ---- 选择状态 ----
    private List<Card>? _selCards;
    private Src _selSrc = Src.None;
    private int _selCol = -1;
    private int _selIndex = -1;

    private Card? _lastCard;
    private DateTime _lastTick = DateTime.MinValue;

    // ---- UI 元素 ----
    private Canvas? _canvas;
    private TextBlock? _movesText;
    private TextBlock? _bestText;
    private TextBlock? _statusText;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();

        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();

        NewGame();
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        var title = new TextBlock
        {
            Text = Localization.Pick("纸牌接龙 (Klondike)", "Solitaire (Klondike)"),
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(title);

        _movesText = new TextBlock { FontSize = 12, Foreground = Brush.Parse("#555555"), VerticalAlignment = VerticalAlignment.Center };
        header.Children.Add(_movesText);

        _bestText = new TextBlock { FontSize = 12, Foreground = Brush.Parse("#888888"), VerticalAlignment = VerticalAlignment.Center };
        header.Children.Add(_bestText);

        var newBtn = new Button
        {
            Content = Localization.Pick("新游戏", "New Game"),
            FontSize = 11,
            Padding = new Thickness(8, 3),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        newBtn.Click += (_, _) => NewGame();
        header.Children.Add(newBtn);

        var undoBtn = new Button
        {
            Content = Localization.Pick("撤销", "Undo"),
            FontSize = 11,
            Padding = new Thickness(8, 3),
            Background = Brush.Parse("#E8F5E9"),
            CornerRadius = new CornerRadius(4)
        };
        undoBtn.Click += (_, _) => Undo();
        header.Children.Add(undoBtn);

        root.Children.Add(header);

        _canvas = new Canvas
        {
            Width = MARGIN * 2 + 6 * (CARD_W + GAP) + CARD_W,
            Background = Brush.Parse("#0B6E4F"),
            ClipToBounds = false
        };

        var scroller = new ScrollViewer
        {
            Content = _canvas,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 560
        };
        root.Children.Add(scroller);

        _statusText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#888888"),
            TextWrapping = TextWrapping.Wrap
        };
        root.Children.Add(_statusText);

        Content = root;
    }

    // ---- 新游戏 ----
    private void NewGame()
    {
        _undo.Clear();
        _selCards = null;
        _selSrc = Src.None;
        _won = false;
        _moves = 0;

        _stock.Clear();
        _waste.Clear();
        for (var i = 0; i < 4; i++) _found[i].Clear();
        for (var i = 0; i < 7; i++) _tab[i].Clear();

        var deck = new List<Card>();
        for (var s = 0; s < 4; s++)
            for (var r = 1; r <= 13; r++)
                deck.Add(new Card { Suit = s, Rank = r, FaceUp = false });

        // 洗牌 (Fisher–Yates)
        var rnd = new Random();
        for (var i = deck.Count - 1; i > 0; i--)
        {
            var j = rnd.Next(i + 1);
            (deck[i], deck[j]) = (deck[j], deck[i]);
        }

        // 发牌: 第 i 列 (0-based) 有 i 张背面 + 1 张正面
        var d = 0;
        for (var col = 0; col < 7; col++)
        {
            for (var k = 0; k < col; k++)
            {
                _tab[col].Add(new Card { Suit = deck[d].Suit, Rank = deck[d].Rank, FaceUp = false });
                d++;
            }
            _tab[col].Add(new Card { Suit = deck[d].Suit, Rank = deck[d].Rank, FaceUp = true });
            d++;
        }
        // 余牌进牌库
        for (; d < deck.Count; d++)
            _stock.Add(new Card { Suit = deck[d].Suit, Rank = deck[d].Rank, FaceUp = false });

        Render();
    }

    // ---- 撤销 ----
    private void PushUndo()
    {
        _undo.Push(new Snapshot
        {
            Stock = Clone(_stock),
            Waste = Clone(_waste),
            Found = new[] { Clone(_found[0]), Clone(_found[1]), Clone(_found[2]), Clone(_found[3]) },
            Tab = new[] { Clone(_tab[0]), Clone(_tab[1]), Clone(_tab[2]), Clone(_tab[3]), Clone(_tab[4]), Clone(_tab[5]), Clone(_tab[6]) },
            Moves = _moves,
            Won = _won
        });
    }

    private static List<Card> Clone(List<Card> l)
    {
        var r = new List<Card>(l.Count);
        foreach (var c in l) r.Add(new Card { Suit = c.Suit, Rank = c.Rank, FaceUp = c.FaceUp });
        return r;
    }

    private void Undo()
    {
        if (_undo.Count == 0) return;
        var s = _undo.Pop();
        _stock.Clear(); _stock.AddRange(s.Stock);
        _waste.Clear(); _waste.AddRange(s.Waste);
        for (var i = 0; i < 4; i++) { _found[i].Clear(); _found[i].AddRange(s.Found[i]); }
        for (var i = 0; i < 7; i++) { _tab[i].Clear(); _tab[i].AddRange(s.Tab[i]); }
        _moves = s.Moves;
        _won = s.Won;
        ClearSelection();
        Render();
    }

    // ---- 牌库操作 ----
    private void DrawStock()
    {
        if (_won) return;
        PushUndo();
        if (_stock.Count > 0)
        {
            var c = _stock[^1];
            _stock.RemoveAt(_stock.Count - 1);
            c.FaceUp = true;
            _waste.Add(c);
        }
        else if (_waste.Count > 0)
        {
            // 回收: 弃牌堆翻面回到牌库
            for (var i = _waste.Count - 1; i >= 0; i--)
            {
                var c = _waste[i];
                c.FaceUp = false;
                _stock.Add(c);
            }
            _waste.Clear();
        }
        _moves++;
        Render();
    }

    // ---- 选择逻辑 ----
    private void ClearSelection()
    {
        _selCards = null;
        _selSrc = Src.None;
        _selCol = -1;
        _selIndex = -1;
    }

    private static bool IsRed(int suit) => suit is 1 or 2;

    private static bool IsValidRun(List<Card> col, int index)
    {
        for (var k = index; k < col.Count; k++)
        {
            if (!col[k].FaceUp) return false;
            if (k > index)
            {
                if (col[k - 1].Rank != col[k].Rank + 1) return false;
                if (IsRed(col[k - 1].Suit) != IsRed(col[k].Suit)) return false;
            }
        }
        return true;
    }

    private void HandleCardPress(Card card, Src src, int col, int index)
    {
        if (_won) return;

        var now = DateTime.Now;
        if (_lastCard == card && (now - _lastTick).TotalMilliseconds < 350)
        {
            _lastCard = null;
            DoubleClickAction(card, src, col, index);
            return;
        }
        _lastCard = card;
        _lastTick = now;

        SingleClickAction(card, src, col, index);
    }

    private void SingleClickAction(Card card, Src src, int col, int index)
    {
        if (_selCards == null)
        {
            // 选择
            if (src == Src.Stock) { DrawStock(); return; }
            if (src == Src.Tableau)
            {
                if (!card.FaceUp) return;
                if (!IsValidRun(_tab[col], index)) return;
                SelectRun(Src.Tableau, col, _tab[col].GetRange(index, _tab[col].Count - index));
            }
            else if (src == Src.Waste)
            {
                if (_waste.Count == 0) return;
                SelectRun(Src.Waste, -1, new List<Card> { _waste[^1] });
            }
            else if (src == Src.Foundation)
            {
                if (_found[col].Count == 0) return;
                SelectRun(Src.Foundation, col, new List<Card> { _found[col][^1] });
            }
            Render();
            return;
        }

        // 已有选择
        if (_selSrc == Src.Tableau && src == Src.Tableau && col == _selCol && index == _selIndex)
        {
            ClearSelection();
            Render();
            return;
        }

        if (src == Src.Tableau)
        {
            if (TryMoveToTableau(col)) return;
            // 移动失败 -> 尝试改选
            if (card.FaceUp && IsValidRun(_tab[col], index))
                SelectRun(Src.Tableau, col, _tab[col].GetRange(index, _tab[col].Count - index));
            else
                ClearSelection();
            Render();
            return;
        }

        if (src == Src.Foundation)
        {
            TryMoveToFoundation(col);
            return;
        }

        if (src == Src.Waste || src == Src.Stock)
        {
            // 无效落点, 取消选择
            ClearSelection();
            Render();
        }
    }

    private void SelectRun(Src src, int col, List<Card> cards)
    {
        _selCards = cards;
        _selSrc = src;
        _selCol = col;
        _selIndex = src == Src.Tableau ? _tab[col].Count - cards.Count : -1;
    }

    private void HandleColumnDrop(int col)
    {
        if (_won || _selCards == null) return;
        TryMoveToTableau(col);
    }

    private bool TryMoveToTableau(int col)
    {
        if (_selCards == null) return false;
        var lead = _selCards[0];
        var dest = _tab[col];
        bool ok;
        if (dest.Count == 0)
            ok = lead.Rank == 13; // 空列只接受 K
        else
        {
            var top = dest[^1];
            ok = top.FaceUp && top.Rank == lead.Rank + 1 && IsRed(top.Suit) != IsRed(lead.Suit);
        }
        if (!ok) return false;

        PushUndo();
        RemoveSelectionFromSource();
        dest.AddRange(_selCards);
        _moves++;
        ClearSelection();
        AfterMove();
        return true;
    }

    private bool TryMoveToFoundation(int fi)
    {
        if (_selCards == null || _selCards.Count != 1) return false;
        var c = _selCards[0];
        if (c.Suit != fi) return false;
        var f = _found[fi];
        bool ok = f.Count == 0 ? c.Rank == 1 : f[^1].Rank == c.Rank - 1;
        if (!ok) return false;

        PushUndo();
        RemoveSelectionFromSource();
        f.Add(c);
        _moves++;
        ClearSelection();
        AfterMove();
        return true;
    }

    private void DoubleClickAction(Card card, Src src, int col, int index)
    {
        Card? target = null;
        if (src == Src.Waste)
        {
            if (_waste.Count > 0) target = _waste[^1];
        }
        else if (src == Src.Tableau)
        {
            var l = _tab[col];
            if (index == l.Count - 1) target = l[^1];
        }
        else if (src == Src.Foundation)
        {
            if (_found[col].Count > 0) target = _found[col][^1];
        }
        if (target == null) return;

        var fi = target.Suit;
        var f = _found[fi];
        bool ok = f.Count == 0 ? target.Rank == 1 : f[^1].Rank == target.Rank - 1;
        if (!ok) return;

        PushUndo();
        if (src == Src.Waste) _waste.RemoveAt(_waste.Count - 1);
        else if (src == Src.Tableau)
        {
            _tab[col].RemoveAt(_tab[col].Count - 1);
            var l = _tab[col];
            if (l.Count > 0 && !l[^1].FaceUp) l[^1].FaceUp = true;
        }
        else if (src == Src.Foundation)
        {
            _found[col].RemoveAt(_found[col].Count - 1);
        }
        f.Add(target);
        _moves++;
        ClearSelection();
        AfterMove();
    }

    private void RemoveSelectionFromSource()
    {
        if (_selSrc == Src.Waste)
        {
            _waste.RemoveAt(_waste.Count - 1);
        }
        else if (_selSrc == Src.Tableau)
        {
            var l = _tab[_selCol];
            l.RemoveRange(_selIndex, l.Count - _selIndex);
            if (l.Count > 0 && !l[^1].FaceUp) l[^1].FaceUp = true;
        }
        else if (_selSrc == Src.Foundation)
        {
            _found[_selCol].RemoveAt(_found[_selCol].Count - 1);
        }
    }

    private void AfterMove()
    {
        CheckWin();
        Render();
    }

    private void CheckWin()
    {
        var won = true;
        for (var i = 0; i < 4; i++)
            if (_found[i].Count != 13) { won = false; break; }
        if (won && !_won)
        {
            _won = true;
            _settings.UpdateBestMin("solitaire", _moves);
            _settings.Save();
        }
    }

    // ---- 键盘 ----
    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.N) NewGame();
        else if (e.Key == Key.U) Undo();
        else if (e.Key == Key.D) DrawStock();
    }

    // ---- 渲染 ----
    private static string SuitChar(int suit) => suit switch { 0 => "♠", 1 => "♥", 2 => "♦", 3 => "♣", _ => "?" };
    private static string RankStr(int rank) => rank switch { 1 => "A", 11 => "J", 12 => "Q", 13 => "K", _ => rank.ToString() };

    private void Render()
    {
        if (_canvas == null) return;
        _canvas.Children.Clear();

        // 顶部: 牌库 / 弃牌 / 四个基础堆
        // 牌库
        var stockX = MARGIN;
        var stockBorder = new Border
        {
            Width = CARD_W,
            Height = CARD_H,
            CornerRadius = new CornerRadius(5),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        if (_stock.Count > 0)
        {
            stockBorder.Background = Brush.Parse("#1565C0");
            stockBorder.BorderBrush = Brush.Parse("#0D47A1");
            stockBorder.BorderThickness = new Thickness(1);
            var bc = new TextBlock { Text = "★", FontSize = 26, Foreground = Brush.Parse("#90CAF9"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            stockBorder.Child = bc;
        }
        else
        {
            stockBorder.Background = Brush.Parse("#ECEFF1");
            stockBorder.BorderBrush = Brush.Parse("#CFD8DC");
            stockBorder.BorderThickness = new Thickness(1);
            var bc = new TextBlock { Text = "↻", FontSize = 26, Foreground = Brush.Parse("#90A4AE"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            stockBorder.Child = bc;
        }
        stockBorder.PointerPressed += (_, _) => { if (_selCards == null) DrawStock(); else { ClearSelection(); Render(); } };
        Canvas.SetLeft(stockBorder, stockX);
        Canvas.SetTop(stockBorder, TOP_Y);
        _canvas.Children.Add(stockBorder);

        // 弃牌堆
        var wasteX = MARGIN + (CARD_W + GAP);
        if (_waste.Count > 0)
        {
            var c = _waste[^1];
            var cb = MakeCard(c, true, false);
            cb.PointerPressed += (_, _) => HandleCardPress(c, Src.Waste, -1, -1);
            Canvas.SetLeft(cb, wasteX);
            Canvas.SetTop(cb, TOP_Y);
            _canvas.Children.Add(cb);
        }
        else
        {
            _canvas.Children.Add(MakePlaceholder(wasteX, TOP_Y, Localization.Pick("弃", "Dis")));
        }

        // 基础堆 (列 3..6)
        for (var i = 0; i < 4; i++)
        {
            var fx = MARGIN + (3 + i) * (CARD_W + GAP);
            if (_found[i].Count > 0)
            {
                var c = _found[i][^1];
                var fb = MakeCard(c, true, false);
                fb.PointerPressed += (_, _) => HandleCardPress(c, Src.Foundation, i, -1);
                Canvas.SetLeft(fb, fx);
                Canvas.SetTop(fb, TOP_Y);
                _canvas.Children.Add(fb);
            }
            else
            {
                var ph = MakePlaceholder(fx, TOP_Y, SuitChar(i));
                var suit = i;
                ph.PointerPressed += (_, _) =>
                {
                    if (_selCards != null) TryMoveToFoundation(suit);
                };
                _canvas.Children.Add(ph);
            }
        }

        // 牌桌七列
        var maxBottom = TABLEAU_Y + CARD_H;
        for (var col = 0; col < 7; col++)
        {
            var cx = MARGIN + col * (CARD_W + GAP);
            var colList = _tab[col];
            double y = TABLEAU_Y;
            double lastBottom = TABLEAU_Y + CARD_H;
            for (var idx = 0; idx < colList.Count; idx++)
            {
                var c = colList[idx];
                var selected = _selCards != null && _selSrc == Src.Tableau && col == _selCol && idx >= _selIndex;
                var cb = MakeCard(c, c.FaceUp, selected);
                var curCol = col;
                var curIdx = idx;
                cb.PointerPressed += (_, _) => HandleCardPress(c, Src.Tableau, curCol, curIdx);
                Canvas.SetLeft(cb, cx);
                Canvas.SetTop(cb, y);
                _canvas.Children.Add(cb);

                lastBottom = y + CARD_H;
                if (idx < colList.Count - 1)
                    y += (colList[idx + 1].FaceUp ? FACE_UP_STEP : FACE_DOWN_STEP);
            }
            // 该列的落点背景 (用于把牌放到空列/牌列下方)
            var dropH = Math.Max(CARD_H, lastBottom - TABLEAU_Y);
            var drop = new Border
            {
                Width = CARD_W,
                Height = dropH,
                Background = Brush.Parse("#0B6E4F"),
                IsVisible = true
            };
            var dcol = col;
            drop.PointerPressed += (_, _) => HandleColumnDrop(dcol);
            Canvas.SetLeft(drop, cx);
            Canvas.SetTop(drop, TABLEAU_Y);
            _canvas.Children.Insert(0, drop); // 置于最底层

            if (lastBottom > maxBottom) maxBottom = (int)lastBottom;
        }

        _canvas.Height = maxBottom + MARGIN;

        if (_movesText != null)
            _movesText.Text = Localization.Pick($"步数: {_moves}", $"Moves: {_moves}");
        if (_bestText != null)
        {
            var best = _settings.GetBest("solitaire");
            _bestText.Text = best == 0 ? Localization.Pick("最少: —", "Best: —") : Localization.Pick($"最少: {best} 步", $"Best: {best} moves");
        }
        if (_statusText != null)
        {
            if (_won)
                _statusText.Text = Localization.Pick($"🎉 恭喜通关！共用 {_moves} 步。点击「新游戏」再来一局。", $"🎉 Congratulations! Cleared in {_moves} moves. Click 'New Game' to play again.");
            else
                _statusText.Text = Localization.Pick("点击牌库发牌 · 单击选中可移动牌堆 · 双击自动归位 · 也可点列落牌。空列只接 K。", "Click the stock to deal · single-click to select a movable pile · double-click to auto-home · or click a column to drop. Empty columns take K only.");
        }
    }

    private Border MakePlaceholder(double x, double y, string label)
    {
        var ph = new Border
        {
            Width = CARD_W,
            Height = CARD_H,
            Background = Brush.Parse("#ECEFF1"),
            BorderBrush = Brush.Parse("#CFD8DC"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        ph.Child = new TextBlock
        {
            Text = label,
            FontSize = 22,
            Foreground = Brush.Parse("#B0BEC5"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        Canvas.SetLeft(ph, x);
        Canvas.SetTop(ph, y);
        return ph;
    }

    private Border MakeCard(Card card, bool faceUp, bool selected)
    {
        IBrush fg = IsRed(card.Suit) ? Brush.Parse("#D32F2F") : Brush.Parse("#212121");
        var border = new Border
        {
            Width = CARD_W,
            Height = CARD_H,
            CornerRadius = new CornerRadius(5),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            BorderThickness = selected ? new Thickness(3) : new Thickness(1),
            BorderBrush = selected ? Brush.Parse("#FFC107") : Brush.Parse("#B0BEC5")
        };

        if (!faceUp)
        {
            border.Background = Brush.Parse("#1565C0");
            border.Child = new TextBlock
            {
                Text = "★",
                FontSize = 24,
                Foreground = Brush.Parse("#90CAF9"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            return border;
        }

        border.Background = Brush.Parse("#FFFFFF");
        var grid = new Grid { Margin = new Thickness(4) };
        var corner = new TextBlock
        {
            Text = $"{RankStr(card.Rank)}\n{SuitChar(card.Suit)}",
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            Foreground = fg,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        var center = new TextBlock
        {
            Text = SuitChar(card.Suit),
            FontSize = 30,
            Foreground = fg,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var cornerBr = new TextBlock
        {
            Text = $"{RankStr(card.Rank)}{SuitChar(card.Suit)}",
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            Foreground = fg,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom
        };
        grid.Children.Add(corner);
        grid.Children.Add(center);
        grid.Children.Add(cornerBr);
        border.Child = grid;
        return border;
    }
}
