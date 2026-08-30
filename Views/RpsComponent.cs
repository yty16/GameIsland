using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Models;
using System;
using GameIsland.Audio;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-0029-4AAA-8AAA-000000000029",
    "Rock Paper Scissors 石头剪刀布",
    description: "和 AI 对战石头剪刀布，统计战绩 / Play rock-paper-scissors against the AI and track your record")]
public class RpsComponent : ComponentBase
{
    private enum Move { Rock = 0, Scissors = 1, Paper = 2 }

    private readonly GameSettings _settings = GameSettings.Load();
    private readonly System.Random _rng = new();

    private int _wins;
    private int _losses;
    private int _draws;

    private TextBlock? _resultText;
    private TextBlock? _totalsText;
    private TextBlock? _bestText;

    public RpsComponent()
    {
        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        Render();
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 8, Margin = new Thickness(10), Width = 200 };

        var title = new TextBlock
        {
            Text = Localization.Pick("石头剪刀布", "Rock Paper Scissors"),
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            TextAlignment = TextAlignment.Center
        };
        root.Children.Add(title);

        _resultText = new TextBlock
        {
            FontSize = 13,
            Foreground = Brush.Parse("#1565C0"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 36
        };
        root.Children.Add(_resultText);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        buttons.Children.Add(MakeChoice(Localization.Pick("石头", "Rock"), "1", Move.Rock));
        buttons.Children.Add(MakeChoice(Localization.Pick("剪刀", "Scissors"), "2", Move.Scissors));
        buttons.Children.Add(MakeChoice(Localization.Pick("布", "Paper"), "3", Move.Paper));
        root.Children.Add(buttons);

        _totalsText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#555555"),
            TextAlignment = TextAlignment.Center
        };
        root.Children.Add(_totalsText);

        _bestText = new TextBlock
        {
            FontSize = 11,
            Foreground = Brush.Parse("#888888"),
            TextAlignment = TextAlignment.Center
        };
        root.Children.Add(_bestText);

        Content = root;
    }

    private Button MakeChoice(string label, string key, Move move)
    {
        var btn = new Button
        {
            Content = $"{label}\n({key})",
            FontSize = 12,
            Padding = new Thickness(8, 4),
            Width = 56,
            Height = 44,
            Background = Brush.Parse("#E3F2FD"),
            Foreground = Brush.Parse("#0D47A1"),
            CornerRadius = new CornerRadius(6),
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        btn.Click += (_, _) => Play(move);
        return btn;
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.D1 or Key.NumPad1: Play(Move.Rock); break;
            case Key.D2 or Key.NumPad2: Play(Move.Scissors); break;
            case Key.D3 or Key.NumPad3: Play(Move.Paper); break;
        }
    }

    private void Play(Move player)
    {
        var ai = (Move)_rng.Next(3);
        var outcome = Judge(player, ai);

        if (outcome == 1) { _wins++; _settings.UpdateBest("rps_win", _wins); _settings.Save(); AudioManager.PlayWin(); }
        else if (outcome == -1) { _losses++; AudioManager.PlayGameOver(); }
        else { _draws++; AudioManager.PlayMove(); }

        if (_resultText != null)
        {
            var resultLabel = outcome == 1 ? Localization.Pick("胜", "Win") : outcome == -1 ? Localization.Pick("负", "Loss") : Localization.Pick("平", "Draw");
            var color = outcome == 1 ? "#2E7D32" : outcome == -1 ? "#C62828" : "#777777";
            _resultText.Foreground = Brush.Parse(color);
            _resultText.Text = Localization.Pick($"你出{MoveName(player)}，AI 出{MoveName(ai)} → {resultLabel}", $"You played {MoveName(player)}, AI played {MoveName(ai)} → {resultLabel}");
        }

        Render();
    }

    // 返回 1=玩家胜, -1=玩家负, 0=平
    private static int Judge(Move p, Move a)
    {
        if (p == a) return 0;
        // 胜组合：石头>剪刀，剪刀>布，布>石头
        if ((p == Move.Rock && a == Move.Scissors) ||
            (p == Move.Scissors && a == Move.Paper) ||
            (p == Move.Paper && a == Move.Rock))
            return 1;
        return -1;
    }

    private static string MoveName(Move m) => m switch
    {
        Move.Rock => Localization.Pick("石头", "Rock"),
        Move.Scissors => Localization.Pick("剪刀", "Scissors"),
        _ => Localization.Pick("布", "Paper")
    };

    private void Render()
    {
        if (_totalsText != null)
            _totalsText.Text = Localization.Pick($"胜 {_wins}  ·  负 {_losses}  ·  平 {_draws}", $"Wins {_wins}  ·  Losses {_losses}  ·  Draws {_draws}");
        if (_bestText != null)
            _bestText.Text = Localization.Pick($"累计最高胜场: {_settings.GetBest("rps_win")}", $"All-time best win streak: {_settings.GetBest("rps_win")}");
    }
}
