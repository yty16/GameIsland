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
using System.Collections.Generic;
using GameIsland.Audio;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-0023-4AAA-8AAA-000000000023",
    "Blackjack 21点",
    description: "和庄家比点数，要牌或停牌 / Beat the dealer: hit (H) or stand (S)")]
public class BlackjackComponent : ComponentBase
{
    private sealed record Card(int Rank, char Suit);

    private readonly List<Card> _deck = new();
    private readonly List<Card> _player = new();
    private readonly List<Card> _dealer = new();
    private readonly GameSettings _settings = GameSettings.Load();

    private bool _dealerHoleHidden = true;
    private bool _inProgress;
    private int _wins;

    private StackPanel? _dealerPanel;
    private StackPanel? _playerPanel;
    private TextBlock? _dealerTotal;
    private TextBlock? _playerTotal;
    private TextBlock? _statusText;
    private TextBlock? _scoreText;
    private Button? _dealBtn;
    private Button? _hitBtn;
    private Button? _standBtn;

    public BlackjackComponent()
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
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8), Width = 260 };

        _scoreText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            TextAlignment = TextAlignment.Center
        };
        root.Children.Add(_scoreText);

        var info = new TextBlock
        {
            FontSize = 11,
            Foreground = Brush.Parse("#888888"),
            TextAlignment = TextAlignment.Center,
            Text = Localization.Pick("点「发牌」开始，要牌(H)或停牌(S)", "Tap 'Deal' to start. Hit (H) or Stand (S)")
        };
        root.Children.Add(info);

        _dealerTotal = MakeTotalText();
        root.Children.Add(_dealerTotal);
        _dealerPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 4)
        };
        root.Children.Add(_dealerPanel);

        var sep = new Border
        {
            Height = 1,
            Background = Brush.Parse("#E0E0E0"),
            Margin = new Thickness(0, 2)
        };
        root.Children.Add(sep);

        _playerTotal = MakeTotalText();
        root.Children.Add(_playerTotal);
        _playerPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 4)
        };
        root.Children.Add(_playerPanel);

        _statusText = new TextBlock
        {
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#1565C0"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 18
        };
        root.Children.Add(_statusText);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 6,
            Margin = new Thickness(0, 4, 0, 0)
        };
        _dealBtn = MakeBtn(Localization.Pick("发牌", "Deal"), "#1976D2");
        _dealBtn.Click += (_, _) => Deal();
        _hitBtn = MakeBtn(Localization.Pick("要牌", "Hit"), "#388E3C");
        _hitBtn.Click += (_, _) => Hit();
        _standBtn = MakeBtn(Localization.Pick("停牌", "Stand"), "#C62828");
        _standBtn.Click += (_, _) => Stand();
        buttons.Children.Add(_dealBtn);
        buttons.Children.Add(_hitBtn);
        buttons.Children.Add(_standBtn);
        root.Children.Add(buttons);

        Content = root;
    }

    private static TextBlock MakeTotalText() => new()
    {
        FontSize = 13,
        FontWeight = FontWeight.Bold,
        Foreground = Brush.Parse("#424242"),
        TextAlignment = TextAlignment.Center
    };

    private static Button MakeBtn(string label, string color) => new()
    {
        Content = label,
        FontSize = 12,
        FontWeight = FontWeight.Bold,
        Width = 70,
        Height = 30,
        Foreground = Brushes.White,
        Background = Brush.Parse(color),
        CornerRadius = new CornerRadius(5)
    };

    // ---- 牌堆 ----

    private static List<Card> BuildDeck()
    {
        var deck = new List<Card>();
        foreach (var suit in new[] { '♠', '♥', '♦', '♣' })
            for (var r = 1; r <= 13; r++)
                deck.Add(new Card(r, suit));
        return deck;
    }

    private static void Shuffle(List<Card> deck)
    {
        var rnd = new Random();
        for (var i = deck.Count - 1; i > 0; i--)
        {
            var j = rnd.Next(i + 1);
            (deck[i], deck[j]) = (deck[j], deck[i]);
        }
    }

    private Card Draw()
    {
        if (_deck.Count == 0) { _deck.AddRange(BuildDeck()); Shuffle(_deck); }
        var c = _deck[^1];
        _deck.RemoveAt(_deck.Count - 1);
        return c;
    }

    // ---- 点数计算 ----

    private static int CardPoint(Card c) => c.Rank switch
    {
        >= 11 => 10,          // J Q K
        1 => 11,              // A 先算 11
        _ => c.Rank
    };

    private static int HandValue(IList<Card> hand)
    {
        var total = 0;
        var aces = 0;
        foreach (var c in hand)
        {
            total += CardPoint(c);
            if (c.Rank == 1) aces++;
        }
        while (total > 21 && aces > 0) { total -= 10; aces--; }
        return total;
    }

    private static string RankStr(int rank) => rank switch
    {
        1 => "A",
        11 => "J",
        12 => "Q",
        13 => "K",
        _ => rank.ToString()
    };

    // ---- 流程 ----

    private void Deal()
    {
        AudioManager.PlayMove();
        _deck.Clear();
        _deck.AddRange(BuildDeck());
        Shuffle(_deck);
        _player.Clear();
        _dealer.Clear();
        _player.Add(Draw());
        _dealer.Add(Draw());
        _player.Add(Draw());
        _dealer.Add(Draw());
        _dealerHoleHidden = true;
        _inProgress = true;
        Render();
        if (_statusText != null) _statusText.Text = Localization.Pick("要牌还是停牌？", "Hit or stand?");
    }

    private void Hit()
    {
        if (!_inProgress) return;
        AudioManager.PlayMove();
        _player.Add(Draw());
        if (HandValue(_player) > 21)
        {
            EndGame(Localization.Pick("爆牌（超过21），你输了！", "Bust (over 21), you lose!"), false);
        }
        else
        {
            Render();
        }
    }

    private void Stand()
    {
        if (!_inProgress) return;
        AudioManager.PlayMove();
        _dealerHoleHidden = false;
        while (HandValue(_dealer) < 17) _dealer.Add(Draw());

        var pv = HandValue(_player);
        var dv = HandValue(_dealer);
        if (dv > 21)
        {
            EndGame(Localization.Pick("庄家爆牌，你赢了！", "Dealer busts, you win!"), true);
        }
        else if (pv > dv)
        {
            EndGame(Localization.Pick("你的点数更高，你赢了！", "Your hand is higher, you win!"), true);
        }
        else if (pv < dv)
        {
            EndGame(Localization.Pick("庄家点数更高，你输了。", "Dealer's hand is higher, you lose."), false);
        }
        else
        {
            EndGame(Localization.Pick("平局。", "Tie."), false);
        }
    }

    private void EndGame(string message, bool won)
    {
        _inProgress = false;
        _dealerHoleHidden = false;
        if (won) AudioManager.PlayWin();
        else if (!message.Contains("平局") && !message.Contains("Tie")) AudioManager.PlayGameOver();
        if (won)
        {
            _wins++;
            _settings.UpdateBest("blackjack_win", _wins);
            _settings.Save();
        }
        Render();
        if (_statusText != null) _statusText.Text = message;
    }

    // ---- 渲染 ----

    private void Render()
    {
        if (_dealerPanel != null)
        {
            _dealerPanel.Children.Clear();
            for (var i = 0; i < _dealer.Count; i++)
            {
                var hidden = _dealerHoleHidden && i == 1;
                _dealerPanel.Children.Add(MakeCard(_dealer[i], hidden));
            }
        }
        if (_playerPanel != null)
        {
            _playerPanel.Children.Clear();
            foreach (var c in _player) _playerPanel.Children.Add(MakeCard(c, false));
        }

        if (_playerTotal != null)
            _playerTotal.Text = _player.Count == 0 ? Localization.Pick("你", "You") : Localization.Pick($"你: {HandValue(_player)}", $"You: {HandValue(_player)}");

        if (_dealerTotal != null)
        {
            if (_dealer.Count == 0)
                _dealerTotal.Text = Localization.Pick("庄家", "Dealer");
            else if (_dealerHoleHidden)
                _dealerTotal.Text = Localization.Pick($"庄家: {CardPoint(_dealer[0])} + ?", $"Dealer: {CardPoint(_dealer[0])} + ?");
            else
                _dealerTotal.Text = Localization.Pick($"庄家: {HandValue(_dealer)}", $"Dealer: {HandValue(_dealer)}");
        }

        if (_scoreText != null)
            _scoreText.Text = Localization.Pick($"本局胜场: {_wins}  (历史最多 {_settings.GetBest("blackjack_win")})", $"Wins this session: {_wins}  (Best ever: {_settings.GetBest("blackjack_win")})");

        if (_dealBtn != null) _dealBtn.IsEnabled = !_inProgress;
        if (_hitBtn != null) _hitBtn.IsEnabled = _inProgress;
        if (_standBtn != null) _standBtn.IsEnabled = _inProgress;
    }

    private static Border MakeCard(Card c, bool hidden)
    {
        var tb = new TextBlock
        {
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Text = hidden ? "★" : $"{RankStr(c.Rank)}{c.Suit}"
        };
        if (hidden)
        {
            tb.Foreground = Brush.Parse("#607D8B");
        }
        else
        {
            var red = c.Suit == '♥' || c.Suit == '♦';
            tb.Foreground = red ? Brush.Parse("#D32F2F") : Brush.Parse("#222222");
        }
        return new Border
        {
            Width = 40,
            Height = 56,
            Margin = new Thickness(3),
            Background = hidden ? Brush.Parse("#B0BEC5") : Brush.Parse("#FFFFFF"),
            BorderBrush = Brush.Parse("#90A4AE"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Child = tb
        };
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.H: Hit(); break;
            case Key.S: Stand(); break;
            case Key.D: Deal(); break;
            case Key.Enter:
                if (_inProgress) Stand();
                else Deal();
                break;
        }
    }
}
