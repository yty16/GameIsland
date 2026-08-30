using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using System.Collections.Generic;
using GameIsland.Models;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-000B-4AAA-8AAA-00000000000B",
    "Holiday Countdown 节假日倒计时",
    description: "看看距离下一个假期还有几天 / See how many days until the next holiday")]
public class HolidayCountdownComponent : ComponentBase
{
    // 内置节假日：固定月日（春节/端午/中秋使用近似固定日期，仅供娱乐参考）
    private static readonly List<(string Name, int Month, int Day)> Holidays = new()
    {
        (Localization.Pick("元旦", "New Year's Day"), 1, 1),
        (Localization.Pick("春节", "Spring Festival"), 1, 29),   // 近似固定值，农历正月初一在不同年份会浮动
        (Localization.Pick("清明", "Qingming"), 4, 4),
        (Localization.Pick("劳动", "Labor Day"), 5, 1),
        (Localization.Pick("端午", "Dragon Boat Festival"), 6, 10),   // 近似固定值，农历五月初五在不同年份会浮动
        (Localization.Pick("儿童", "Children's Day"), 6, 1),
        (Localization.Pick("中秋", "Mid-Autumn Festival"), 9, 17),   // 近似固定值，农历八月十五在不同年份会浮动
        (Localization.Pick("国庆", "National Day"), 10, 1)
    };

    private readonly DispatcherTimer _timer = new();
    private TextBlock? _highlightText;
    private StackPanel? _listPanel;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();

        // 每 60 秒刷新一次（节假日为静态展示，刷新只是为了跨天自动更新）
        _timer.Interval = System.TimeSpan.FromSeconds(60);
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();

        this.Unloaded += OnUnloaded;
        Refresh();
    }

    private void OnUnloaded(object? sender, System.EventArgs e)
    {
        _timer.Stop();
        this.Unloaded -= OnUnloaded;
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 8, Margin = new Thickness(10) };

        // 顶部高亮：距离最近假期还有 N 天
        _highlightText = new TextBlock
        {
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#FFFFFF"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Padding = new Thickness(10, 8),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var highlightBorder = new Border
        {
            Background = Brush.Parse("#FF6B6B"),
            CornerRadius = new CornerRadius(8),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        highlightBorder.Child = _highlightText;
        root.Children.Add(highlightBorder);

        // 列表标题
        var listTitle = new TextBlock
        {
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#607D8B"),
            Text = Localization.Pick("各节假日剩余天数", "Days left for each holiday")
        };
        root.Children.Add(listTitle);

        // 各节假日列表
        _listPanel = new StackPanel { Spacing = 4 };
        root.Children.Add(_listPanel);

        Content = root;
    }

    // 计算某节假日下一次出现（今年或明年）与今天的天数差
    private static int DaysUntil(int month, int day)
    {
        var today = DateTime.Today;
        var date = new DateTime(today.Year, month, day);
        if (date < today)
            date = date.AddYears(1); // 已过期，取明年
        return (date - today).Days;
    }

    private void Refresh()
    {
        // 找出最近（最小非负天数）的节假日
        var nearestName = Holidays[0].Name;
        var nearestDays = DaysUntil(Holidays[0].Month, Holidays[0].Day);
        foreach (var h in Holidays)
        {
            var d = DaysUntil(h.Month, h.Day);
            if (d < nearestDays)
            {
                nearestDays = d;
                nearestName = h.Name;
            }
        }

        if (_highlightText != null)
        {
            _highlightText.Text = nearestDays == 0
                ? Localization.Pick($"【{nearestName}】就是今天，好好享受！", $"[{nearestName}] is today—enjoy it!")
                : Localization.Pick($"距离【{nearestName}】还有 {nearestDays} 天", $"{nearestDays} days until [{nearestName}]");
        }

        if (_listPanel == null) return;
        _listPanel.Children.Clear();
        foreach (var h in Holidays)
        {
            var d = DaysUntil(h.Month, h.Day);
            var line = new TextBlock
            {
                FontSize = 13,
                Foreground = Brush.Parse("#333333"),
                Text = d == 0
                    ? Localization.Pick($"{h.Name} {h.Month}/{h.Day} · 就是今天", $"{h.Name} {h.Month}/{h.Day} · Today")
                    : Localization.Pick($"{h.Name} {h.Month}/{h.Day} · 还有 {d} 天", $"{h.Name} {h.Month}/{h.Day} · {d} days left")
            };
            _listPanel.Children.Add(line);
        }
    }
}
