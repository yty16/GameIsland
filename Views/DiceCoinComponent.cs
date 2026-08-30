using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using System;
using System.Collections.Generic;
using System.Linq;
using GameIsland.Models;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-0008-4AAA-8AAA-000000000008",
    "Dice & Coin 扔骰子抛硬币",
    description: "掷骰子看点数，抛硬币看正反面 / Roll dice for pips, flip a coin for heads or tails")]
public class DiceCoinComponent : ComponentBase
{
    private readonly Random _rand = new();

    private StackPanel? _diceRow;
    private ComboBox? _diceCountBox;
    private TextBlock? _sumText;
    private TextBlock? _coinText;
    private TextBlock? _lastText;

    private readonly List<Grid> _diceBoards = new();

    private readonly IBrush _pipOn = Brush.Parse("#2B2B2B");
    private readonly IBrush _pipOff = Brush.Parse("#E8E8E8");
    private readonly IBrush _coinHeads = Brush.Parse("#FF8F00");   // 正面：金色
    private readonly IBrush _coinTails = Brush.Parse("#9E9E9E");   // 反面：银色

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 8, Margin = new Thickness(10) };

        var title = new TextBlock
        {
            Text = Localization.Pick("🎲 扔骰子抛硬币 🪙", "🎲 Roll Dice & Flip Coin 🪙"),
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        root.Children.Add(title);

        // 骰子区域（动态根据个数重建）
        _diceRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        root.Children.Add(_diceRow);

        // 骰子个数选择
        var countRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        countRow.Children.Add(new TextBlock
        {
            Text = Localization.Pick("骰子个数：", "Dice count:"),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brush.Parse("#666666")
        });
        _diceCountBox = new ComboBox
        {
            Width = 64,
            FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        for (var i = 1; i <= 6; i++)
            _diceCountBox.Items.Add(i);
        _diceCountBox.SelectedIndex = 1; // 默认 2 个
        _diceCountBox.SelectionChanged += (_, _) => RebuildDiceRow();
        countRow.Children.Add(_diceCountBox);
        root.Children.Add(countRow);

        _sumText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#1565C0"),
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Text = Localization.Pick("点数之和：—", "Sum of pips: —")
        };
        root.Children.Add(_sumText);

        // 硬币区域
        _coinText = new TextBlock
        {
            FontSize = 20,
            FontWeight = FontWeight.Bold,
            Foreground = _coinHeads,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Text = "🪙 ？"
        };
        root.Children.Add(_coinText);

        // 按钮
        var rollDice = new Button
        {
            Content = Localization.Pick("掷骰子", "Roll Dice"),
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Padding = new Thickness(14, 6),
            Background = Brush.Parse("#E3F2FD"),
            Foreground = Brush.Parse("#1565C0"),
            CornerRadius = new CornerRadius(6)
        };
        rollDice.Click += (_, _) => RollDice();

        var flipCoin = new Button
        {
            Content = Localization.Pick("抛硬币", "Flip Coin"),
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Padding = new Thickness(14, 6),
            Background = Brush.Parse("#FFF3E0"),
            Foreground = Brush.Parse("#E65100"),
            CornerRadius = new CornerRadius(6)
        };
        flipCoin.Click += (_, _) => FlipCoin();

        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        btnRow.Children.Add(rollDice);
        btnRow.Children.Add(flipCoin);
        root.Children.Add(btnRow);

        _lastText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#777777"),
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Text = Localization.Pick("点击按钮试试手气吧～", "Tap a button and try your luck~")
        };
        root.Children.Add(_lastText);

        Content = root;

        RebuildDiceRow();
    }

    private Grid MakeDice(int value)
    {
        var g = new Grid
        {
            Width = 54,
            Height = 54,
            RowDefinitions = new RowDefinitions("* * *"),
            ColumnDefinitions = new ColumnDefinitions("* * *")
        };
        for (var r = 0; r < 3; r++)
            for (var c = 0; c < 3; c++)
            {
                var dot = new Border
                {
                    Width = 11,
                    Height = 11,
                    CornerRadius = new CornerRadius(5.5),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = Brush.Parse("#E8E8E8")
                };
                Grid.SetRow(dot, r);
                Grid.SetColumn(dot, c);
                g.Children.Add(dot);
            }
        PaintDice(g, value);
        return g;
    }

    private static Border WrapDice(Grid dice) => new()
    {
        Child = dice,
        Padding = new Thickness(6),
        Background = Brushes.White,
        BorderBrush = Brush.Parse("#CFD8DC"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8)
    };

    // 骰点布局：3x3 的 (row,col) 坐标，0-2
    private static readonly (int r, int c)[][] PipMap =
    {
        // 1
        new[] { (1, 1) },
        // 2
        new[] { (0, 0), (2, 2) },
        // 3
        new[] { (0, 0), (1, 1), (2, 2) },
        // 4
        new[] { (0, 0), (0, 2), (2, 0), (2, 2) },
        // 5
        new[] { (0, 0), (0, 2), (1, 1), (2, 0), (2, 2) },
        // 6
        new[] { (0, 0), (0, 2), (1, 0), (1, 2), (2, 0), (2, 2) }
    };

    private void PaintDice(Grid dice, int value)
    {
        // 重置全部为关闭
        for (var i = 0; i < dice.Children.Count; i++)
            if (dice.Children[i] is Border b)
                b.Background = _pipOff;

        if (value < 1 || value > 6) return;
        foreach (var (r, c) in PipMap[value - 1])
        {
            var idx = r * 3 + c;
            if (idx < dice.Children.Count && dice.Children[idx] is Border b)
                b.Background = _pipOn;
        }
    }

    private void RebuildDiceRow()
    {
        if (_diceRow == null || _diceCountBox == null) return;
        var count = _diceCountBox.SelectedIndex + 1;
        _diceRow.Children.Clear();
        _diceBoards.Clear();
        for (var i = 0; i < count; i++)
        {
            var d = MakeDice(0);
            _diceBoards.Add(d);
            _diceRow.Children.Add(WrapDice(d));
        }
        if (_sumText != null)
            _sumText.Text = Localization.Pick("点数之和：—", "Sum of pips: —");
    }

    private void RollDice()
    {
        if (_diceCountBox != null && _diceCountBox.SelectedIndex + 1 != _diceBoards.Count)
            RebuildDiceRow();

        var values = new List<int>();
        for (var i = 0; i < _diceBoards.Count; i++)
        {
            var d = _rand.Next(1, 7);
            values.Add(d);
            PaintDice(_diceBoards[i], d);
        }
        var sum = values.Sum();
        var joined = string.Join(" + ", values);

        if (_sumText != null)
            _sumText.Text = Localization.Pick($"点数之和：{sum}", $"Sum of pips: {sum}");
        if (_lastText != null)
            _lastText.Text = Localization.Pick($"最近：掷出 {joined} = {sum}", $"Last: rolled {joined} = {sum}");
    }

    private void FlipCoin()
    {
        var heads = _rand.Next(2) == 0;
        if (_coinText != null)
        {
            _coinText.Foreground = heads ? _coinHeads : _coinTails;
            _coinText.Text = heads ? Localization.Pick("🪙 正面", "🪙 Heads") : Localization.Pick("🪙 反面", "🪙 Tails");
        }
        if (_lastText != null)
            _lastText.Text = Localization.Pick($"最近：硬币「{(heads ? "正面" : "反面")}」", $"Last: coin \"{(heads ? "Heads" : "Tails")}\"");
    }
}
