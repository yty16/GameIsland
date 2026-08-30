using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.Core.Abstractions.Controls;
using System;
using System.Collections.Generic;
using GameIsland.Models;

namespace GameIsland.Views;

// 已被 TwentyFourComponent（完整版：含输入、计时、计分、提示）取代。
// 保留本类供内部引用，但移除 ComponentInfo 避免启动器重复列出。
public class Make24Component : ComponentBase
{
    private const double Target = 24.0;
    private const double Eps = 1e-6;

    private readonly int[] _nums = new int[4];
    private readonly Random _rng = new();

    private readonly TextBlock[] _cardTexts = new TextBlock[4];
    private TextBlock? _answerText;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        NewRound();
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 8, Margin = new Thickness(10) };

        // 标题与目标
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        header.Children.Add(new TextBlock
        {
            Text = Localization.Pick("用四个数凑出", "Make with four numbers"),
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center
        });
        header.Children.Add(new Border
        {
            Background = Brush.Parse("#FF7043"),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 2, 10, 2),
            Child = new TextBlock
            {
                Text = "24",
                FontSize = 16,
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            }
        });
        header.Children.Add(new TextBlock
        {
            Text = Localization.Pick("(可加减乘除及括号)", "(using +, −, ×, ÷ and parentheses)"),
            FontSize = 11,
            Foreground = Brush.Parse("#888888"),
            VerticalAlignment = VerticalAlignment.Center
        });
        root.Children.Add(header);

        // 四张卡片
        var cards = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        var cardColors = new[] { "#42A5F5", "#66BB6A", "#FFA726", "#AB47BC" };
        for (var i = 0; i < 4; i++)
        {
            var tb = new TextBlock
            {
                FontSize = 22,
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _cardTexts[i] = tb;

            var card = new Border
            {
                Width = 52,
                Height = 64,
                Background = Brush.Parse(cardColors[i]),
                CornerRadius = new CornerRadius(8),
                BoxShadow = new BoxShadows(new BoxShadow
                {
                    OffsetX = 0,
                    OffsetY = 2,
                    Blur = 4,
                    Color = Color.Parse("#40000000")
                }),
                Child = tb
            };
            cards.Children.Add(card);
        }
        root.Children.Add(cards);

        // 按钮
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        var swap = new Button
        {
            Content = Localization.Pick("换一组", "New Set"),
            FontSize = 12,
            Padding = new Thickness(12, 4, 12, 4),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        swap.Click += (_, _) => NewRound();
        buttons.Children.Add(swap);

        var answer = new Button
        {
            Content = Localization.Pick("看答案", "Show Answer"),
            FontSize = 12,
            Padding = new Thickness(12, 4, 12, 4),
            Background = Brush.Parse("#FFF3E0"),
            CornerRadius = new CornerRadius(4)
        };
        answer.Click += (_, _) => ShowAnswer();
        buttons.Children.Add(answer);

        root.Children.Add(buttons);

        // 答案区域
        _answerText = new TextBlock
        {
            FontSize = 13,
            Foreground = Brush.Parse("#1565C0"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Text = Localization.Pick("点「看答案」获取解法", "Tap 'Show Answer' for a solution")
        };
        root.Children.Add(_answerText);

        Content = root;
    }

    private void NewRound()
    {
        for (var i = 0; i < 4; i++)
        {
            _nums[i] = _rng.Next(1, 14); // 1-13
            _cardTexts[i].Text = _nums[i].ToString();
        }

        if (_answerText != null)
            _answerText.Text = Localization.Pick("点「看答案」获取解法", "Tap 'Show Answer' for a solution");

        // 极少数组合本身无解，直接换新的一组
        if (!HasSolution(_nums))
        {
            NewRound();
        }
    }

    private void ShowAnswer()
    {
        if (!Solve(_nums, out var expr))
        {
            NewRound();
            if (_answerText != null)
                _answerText.Text = Localization.Pick("这组无解，已换新的一组", "No solution for this set; a new set was drawn");
            return;
        }

        if (_answerText != null)
            _answerText.Text = $"{expr}";
    }

    private static bool HasSolution(int[] nums)
    {
        var items = new List<(double val, string expr)>();
        foreach (var n in nums) items.Add((n, n.ToString()));
        return SolveInternal(items, out _);
    }

    private static bool Solve(int[] nums, out string result)
    {
        var items = new List<(double val, string expr)>();
        foreach (var n in nums) items.Add((n, n.ToString()));
        return SolveInternal(items, out result);
    }

    private static bool SolveInternal(List<(double val, string expr)> items, out string result)
    {
        result = "";
        if (items.Count == 1)
        {
            if (Math.Abs(items[0].val - Target) < Eps)
            {
                result = $"{items[0].expr}=24";
                return true;
            }
            return false;
        }

        for (var i = 0; i < items.Count; i++)
        {
            for (var j = 0; j < items.Count; j++)
            {
                if (i == j) continue;

                var a = items[i];
                var b = items[j];

                // 候选组合：加、乘、减(a-b)、除(a/b，避免除零)
                var candidates = new List<(double val, string expr)>
                {
                    (a.val + b.val, $"({a.expr}+{b.expr})"),
                    (a.val * b.val, $"({a.expr}*{b.expr})"),
                    (a.val - b.val, $"({a.expr}-{b.expr})")
                };
                if (Math.Abs(b.val) > 1e-9)
                    candidates.Add((a.val / b.val, $"({a.expr}/{b.expr})"));

                foreach (var c in candidates)
                {
                    var rest = new List<(double val, string expr)>(items.Count - 1);
                    for (var k = 0; k < items.Count; k++)
                        if (k != i && k != j) rest.Add(items[k]);
                    rest.Add(c);

                    if (SolveInternal(rest, out result)) return true;
                }
            }
        }

        return false;
    }
}
