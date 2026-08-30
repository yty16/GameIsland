using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using System;
using GameIsland.Models;

namespace GameIsland.Views;

[ComponentInfo("A1B2C3D4-0006-4AAA-8AAA-000000000006", "Answer Book 答案之书", description: "心有疑惑？问问答案之书 / Ask the book when you have a doubt")]
public class AnswerBookComponent : ComponentBase
{
    private static readonly string[] Answers =
    {
        Localization.Pick("时机已到", "The time has come"), Localization.Pick("再等等", "Wait a bit longer"), Localization.Pick("大胆去做", "Go for it boldly"), Localization.Pick("不太妙", "Not looking good"), Localization.Pick("顺其自然", "Let it be"), Localization.Pick("答案是肯定的", "The answer is yes"),
        Localization.Pick("再想想", "Think again"), Localization.Pick("相信直觉", "Trust your instinct"), Localization.Pick("今天不宜行动", "Not a good day to act"), Localization.Pick("好运正在路上", "Good luck is on the way"), Localization.Pick("静观其变", "Wait and see"),
        Localization.Pick("机会稍纵即逝", "The chance will pass"), Localization.Pick("不要犹豫", "Don't hesitate"), Localization.Pick("先稳一手", "Play it safe first"), Localization.Pick("水到渠成", "Things will fall into place"), Localization.Pick("凶中带吉", "Misfortune with a silver lining"),
        Localization.Pick("且听下回分解", "To be continued"), Localization.Pick("值得一试", "Worth a try"), Localization.Pick("时机未到", "The time isn't right"), Localization.Pick("放手一搏", "Take the plunge"), Localization.Pick("三思而后行", "Think thrice before acting"),
        Localization.Pick("顺心而为", "Follow your heart")
    };

    private readonly DispatcherTimer _revealTimer = new();
    private readonly Random _rand = new();

    private TextBox? _questionBox;
    private TextBlock? _answerText;
    private Button? _askButton;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();

        _revealTimer.Interval = TimeSpan.FromMilliseconds(600);
        _revealTimer.Tick += (_, _) => RevealAnswer();
        this.Unloaded += OnUnloaded;
    }

    private void OnUnloaded(object? sender, EventArgs e)
    {
        _revealTimer.Stop();
        this.Unloaded -= OnUnloaded;
    }

    private void BuildUI()
    {
        var root = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(10),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        _questionBox = new TextBox
        {
            Watermark = Localization.Pick("在心里想好你的问题…", "Think of your question in your heart…"),
            FontSize = 12,
            Height = 28,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Background = Brush.Parse("#F5F5F5"),
            CornerRadius = new CornerRadius(6)
        };
        root.Children.Add(_questionBox);

        _askButton = new Button
        {
            Content = Localization.Pick("问问答案之书", "Ask the Book"),
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            Padding = new Thickness(18, 8),
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Brush.Parse("#6A1B9A"),
            Foreground = Brushes.White,
            CornerRadius = new CornerRadius(8)
        };
        _askButton.Click += (_, _) => Ask();
        root.Children.Add(_askButton);

        _answerText = new TextBlock
        {
            FontSize = 19,
            FontWeight = FontWeight.Bold,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(12, 14),
            Text = Localization.Pick("写下你的问题，然后点击按钮。", "Write your question, then click the button."),
            Foreground = Brush.Parse("#666666"),
            Background = Brush.Parse("#EEEEEE")
        };
        root.Children.Add(_answerText);

        Content = root;
    }

    private void Ask()
    {
        if (_revealTimer.IsEnabled)
            _revealTimer.Stop();

        if (_askButton != null)
            _askButton.IsEnabled = false;

        if (_answerText != null)
        {
            _answerText.Text = Localization.Pick("书中正在显现……", "The book is revealing…");
            _answerText.Foreground = Brush.Parse("#555555");
            _answerText.Background = Brush.Parse("#E0E0E0");
        }

        _revealTimer.Start();
    }

    private void RevealAnswer()
    {
        _revealTimer.Stop();

        var answer = Answers[_rand.Next(Answers.Length)];

        if (_answerText != null)
        {
            _answerText.Text = answer;
            _answerText.Foreground = Brushes.White;
            _answerText.Background = Brush.Parse("#4A148C");
        }

        if (_askButton != null)
            _askButton.IsEnabled = true;
    }
}
