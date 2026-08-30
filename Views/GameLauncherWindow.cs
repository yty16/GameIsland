using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using ClassIsland.Core.Attributes;
using GameIsland.Audio;
using GameIsland.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace GameIsland.Views;

public class GameLauncherWindow : Window
{
    private readonly List<(Type type, ComponentInfo info)> _games = new();
    private readonly Grid _contentHost = new();

    // 页面切换淡入淡出
    private readonly DispatcherTimer _fadeOut = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly DispatcherTimer _fadeIn = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private Control? _fadeOld;
    private Control? _pendingNew;
    private Action? _onShown;
    private bool _switching;

    // 首页引用
    private ScrollViewer? _homeScroll;
    private WrapPanel? _cardGrid;
    private WrapPanel? _categoryBar;
    private string _activeCategory = "All";
    private bool _isHome = true;
    private bool _launching;
    private bool _resetArmed;

    public GameLauncherWindow()
    {
        Title = Localization.Pick("GameIsland 小游戏", "GameIsland Games");
        Icon = LoadPluginIcon();
        RequestedThemeVariant = ThemeVariant.Light;
        Width = 720;
        Height = 780;
        MinWidth = 520;
        MinHeight = 600;
        Topmost = true;
        ShowInTaskbar = true;
        Background = MakeBackdrop();
        Closing += OnClosing;

        CollectGames();
        Content = _contentHost;
        ShowLauncher();

        this.KeyUp += OnWindowKeyUp;
    }

    private static WindowIcon? LoadPluginIcon()
    {
        try
        {
            var dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            if (string.IsNullOrEmpty(dir)) return null;
            var iconPath = Path.Combine(dir, "icon.png");
            if (!File.Exists(iconPath)) return null;
            var bytes = File.ReadAllBytes(iconPath);
            using var ms = new MemoryStream(bytes);
            return new WindowIcon(ms);
        }
        catch
        {
            return null;
        }
    }

    private static LinearGradientBrush MakeBackdrop()
    {
        var g = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative)
        };
        g.GradientStops.Add(new GradientStop(Color.FromArgb(255, 253, 246, 251), 0)); // 马卡龙粉
        g.GradientStops.Add(new GradientStop(Color.FromArgb(255, 244, 248, 253), 1)); // 马卡龙蓝
        return g;
    }

    private void OnWindowKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !_isHome)
        {
            ShowLauncher();
            e.Handled = true;
        }
    }

    private void CollectGames()
    {
        var asm = typeof(GameLauncherWindow).Assembly;
        foreach (var t in asm.GetTypes())
        {
            if (t.IsAbstract || t.IsInterface) continue;
            if (!typeof(Control).IsAssignableFrom(t)) continue;
            var attr = (ComponentInfo?)Attribute.GetCustomAttribute(t, typeof(ComponentInfo));
            if (attr == null) continue;
            _games.Add((t, attr));
        }
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        e.Cancel = true;
        LauncherManager.Hide();
    }

    // ---------- 首页 ----------
    public void ShowLauncher()
    {
        _isHome = true;
        CrossFade(BuildHome());
    }

    private Control BuildHome()
    {
        _homeScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(18)
        };
        var stack = new StackPanel { Spacing = 14 };

        // 合集大标题 + 总说明
        stack.Children.Add(new TextBlock
        {
            Text = Localization.Pick("🎮 GameIsland 小游戏合集", "🎮 GameIsland Game Collection"),
            FontSize = 26,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#2B2B3A"),
            HorizontalAlignment = HorizontalAlignment.Center
        });
        stack.Children.Add(new TextBlock
        {
            Text = Localization.Pick(
                "课间十分钟的好伙伴 · 点亮你的每一段碎片时间",
                "Your pocket arcade for every little break"),
            FontSize = 13,
            Foreground = Brush.Parse("#8A8A99"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 2),
            TextWrapping = TextWrapping.Wrap
        });

        // 分类标签栏
        _categoryBar = (WrapPanel)BuildCategoryBar();
        stack.Children.Add(_categoryBar);

        // 卡片网格
        _cardGrid = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            ItemWidth = 168,
            ItemHeight = 162,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        RebuildCards();
        stack.Children.Add(_cardGrid);

        // 底部功能按钮
        stack.Children.Add(BuildHomeFooter());

        _homeScroll.Content = stack;
        return _homeScroll;
    }

    private Control BuildCategoryBar()
    {
        var bar = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 2)
        };
        bar.Children.Add(MakeCategoryChip("All", Localization.Pick("全部", "All")));
        foreach (var c in GameCatalog.Categories)
            bar.Children.Add(MakeCategoryChip(c.ToString(), GameCatalog.CategoryLabel(c)));
        return bar;
    }

    private Button MakeCategoryChip(string key, string label)
    {
        var btn = new Button
        {
            Content = label,
            Tag = key,
            Padding = new Thickness(14, 7),
            Margin = new Thickness(4),
            MinHeight = 32,
            FontSize = 12.5,
            CornerRadius = new CornerRadius(16),
            Focusable = true
        };
        StyleCategoryChip(btn, key == _activeCategory);
        btn.Click += (_, _) =>
        {
            if (_activeCategory == key) return;
            _activeCategory = key;
            AudioManager.PlayCardClick();
            RebuildCategoryBar();
            RebuildCards();
        };
        return btn;
    }

    private static void StyleCategoryChip(Button btn, bool active)
    {
        if (active)
        {
            btn.Background = Brush.Parse("#7C6FF0");
            btn.Foreground = Brushes.White;
            btn.BorderThickness = new Thickness(0);
        }
        else
        {
            btn.Background = Brush.Parse("#FFFFFF");
            btn.Foreground = Brush.Parse("#555568");
            btn.BorderBrush = Brush.Parse("#E2E2EA");
            btn.BorderThickness = new Thickness(1);
        }
    }

    private void RebuildCategoryBar()
    {
        if (_categoryBar?.Parent is not StackPanel sp) return;
        var idx = sp.Children.IndexOf(_categoryBar);
        if (idx < 0) return;
        sp.Children.RemoveAt(idx);
        _categoryBar = (WrapPanel)BuildCategoryBar();
        sp.Children.Insert(idx, _categoryBar);
    }

    private void RebuildCards()
    {
        if (_cardGrid == null) return;
        _cardGrid.Children.Clear();
        var list = _games
            .OrderBy(x => x.info.Name, StringComparer.Ordinal)
            .Where(x => _activeCategory == "All" ||
                        GameCatalog.GetEntry(x.type).Category.ToString() == _activeCategory);
        foreach (var (type, info) in list)
            _cardGrid.Children.Add(BuildCard(type, info));

        if (!_cardGrid.Children.Any())
        {
            _cardGrid.Children.Add(new TextBlock
            {
                Text = Localization.Pick("该分类暂无游戏", "No games in this category"),
                Foreground = Brush.Parse("#999999"),
                FontSize = 13,
                Margin = new Thickness(8)
            });
        }
    }

    private Border BuildCard(Type type, ComponentInfo info)
    {
        var entry = GameCatalog.GetEntry(type);
        var card = new Border
        {
            Width = 156,
            Height = 150,
            Margin = new Thickness(6),
            Background = Brushes.White,
            CornerRadius = new CornerRadius(14),
            BoxShadow = SoftShadow(2, 8, 38),
            Padding = new Thickness(12),
            Cursor = new Cursor(StandardCursorType.Hand),
            UseLayoutRounding = true
        };

        var inner = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        inner.Children.Add(new TextBlock
        {
            Text = entry.Icon,
            FontSize = 28,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 0)
        });
        inner.Children.Add(new TextBlock
        {
            Text = info.Name,
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#2B2B3A"),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            MaxLines = 1,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        var desc = Localization.PickDescription(info.Description);
        if (desc.Length > 14) desc = desc[..14] + "…";
        inner.Children.Add(new TextBlock
        {
            Text = desc,
            FontSize = 10.5,
            Foreground = Brush.Parse("#9A9AA8"),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            MaxLines = 1,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        inner.Children.Add(new Border
        {
            Background = Brush.Parse("#F0EDFF"),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(5, 2),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 0),
            Child = new TextBlock
            {
                Text = GameCatalog.CategoryLabel(entry.Category),
                FontSize = 9.5,
                Foreground = Brush.Parse("#7C6FF0")
            }
        });
        card.Child = inner;

        // hover 上浮放大高亮
        card.PointerEntered += (_, _) =>
        {
            card.RenderTransform = new ScaleTransform(1.06, 1.06);
            card.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
            card.BoxShadow = SoftShadow(6, 18, 60);
            card.ZIndex = 10;
        };
        card.PointerExited += (_, _) =>
        {
            card.RenderTransform = new ScaleTransform(1, 1);
            card.BoxShadow = SoftShadow(2, 8, 38);
            card.ZIndex = 0;
        };
        card.Tapped += (_, _) => LaunchGame(card, type);
        return card;
    }

    private static BoxShadows SoftShadow(double oy, double blur, byte alpha)
    {
        return new BoxShadows(new BoxShadow
        {
            OffsetX = 0,
            OffsetY = oy,
            Blur = blur,
            Spread = 0,
            Color = Color.FromArgb(alpha, 0, 0, 0)
        });
    }

    private void LaunchGame(Border card, Type type)
    {
        if (_launching) return;
        _launching = true;
        // 点击闪烁反馈
        var original = card.Background;
        card.Background = Brush.Parse("#D8ECFF");
        AudioManager.PlayCardClick();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(130) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            card.Background = original;
            ShowGame(type);
            _launching = false;
        };
        t.Start();
    }

    private Control BuildHomeFooter()
    {
        var dock = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };

        var homeBtn = new Button
        {
            Content = Localization.Pick("🏠 返回首页", "🏠 Home"),
            Padding = new Thickness(12, 8),
            MinHeight = 40,
            CornerRadius = new CornerRadius(10),
            Background = Brush.Parse("#FFFFFF"),
            Foreground = Brush.Parse("#555568"),
            BorderBrush = Brush.Parse("#E2E2EA"),
            BorderThickness = new Thickness(1),
            FontSize = 13,
            Focusable = true
        };
        DockPanel.SetDock(homeBtn, Dock.Left);
        homeBtn.Click += (_, _) =>
        {
            AudioManager.PlayCardClick();
            _homeScroll?.ScrollToHome();
        };

        var resetBtn = new Button
        {
            Content = Localization.Pick("🗑 重置全部游戏记录", "🗑 Reset all records"),
            Padding = new Thickness(12, 8),
            MinHeight = 40,
            CornerRadius = new CornerRadius(10),
            Background = Brush.Parse("#FFFFFF"),
            Foreground = Brush.Parse("#C0392B"),
            BorderBrush = Brush.Parse("#F0C9C4"),
            BorderThickness = new Thickness(1),
            FontSize = 13,
            Focusable = true,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        DockPanel.SetDock(resetBtn, Dock.Right);
        resetBtn.Click += (_, _) => OnResetClicked(resetBtn);

        dock.Children.Add(homeBtn);
        dock.Children.Add(resetBtn);
        return dock;
    }

    private void OnResetClicked(Button btn)
    {
        if (!_resetArmed)
        {
            _resetArmed = true;
            btn.Content = Localization.Pick("⚠ 再次点击确认重置", "⚠ Click again to confirm");
            btn.Background = Brush.Parse("#FDECEA");
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            t.Tick += (_, _) =>
            {
                t.Stop();
                _resetArmed = false;
                btn.Content = Localization.Pick("🗑 重置全部游戏记录", "🗑 Reset all records");
                btn.Background = Brush.Parse("#FFFFFF");
            };
            t.Start();
            return;
        }
        _resetArmed = false;
        btn.Content = Localization.Pick("✅ 已重置", "✅ Reset done");
        btn.Background = Brush.Parse("#E8F8EE");
        AudioManager.PlayWin();
        GameSettings.Load().ResetAllRecords();
    }

    // ---------- 游戏视图 ----------
    public void ShowGame(string gameName)
    {
        var entry = _games.FirstOrDefault(x =>
            x.info.Name.Equals(gameName, StringComparison.OrdinalIgnoreCase));
        if (entry.type != null)
            ShowGame(entry.type);
        else
            ShowLauncher();
    }

    public static System.Collections.Generic.IEnumerable<string> GetGameNames()
    {
        var asm = typeof(GameLauncherWindow).Assembly;
        foreach (var t in asm.GetTypes())
        {
            if (t.IsAbstract || t.IsInterface) continue;
            if (!typeof(Control).IsAssignableFrom(t)) continue;
            var attr = (ComponentInfo?)Attribute.GetCustomAttribute(t, typeof(ComponentInfo));
            if (attr == null) continue;
            yield return attr.Name;
        }
    }

    private void ShowGame(Type type)
    {
        _isHome = false;
        var view = BuildGameView(type, out var ctrl);
        CrossFade(view, () =>
        {
            if (ctrl.Focusable) ctrl.Focus();
            else view.Focus();
        });
    }

    private Control BuildGameView(Type type, out Control gameControl)
    {
        Control? ctrl;
        try
        {
            ctrl = Activator.CreateInstance(type) as Control;
        }
        catch (Exception ex)
        {
            var err = new Grid { Margin = new Thickness(16) };
            err.Children.Add(new TextBlock
            {
                Text = "该游戏加载失败：" + ex.Message,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush.Parse("#C0392B"),
                FontSize = 13
            });
            gameControl = err;
            return err;
        }
        if (ctrl is null)
        {
            var err = new Grid { Margin = new Thickness(16) };
            err.Children.Add(new TextBlock
            {
                Text = "该游戏不是有效的控件。",
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush.Parse("#C0392B"),
                FontSize = 13
            });
            gameControl = err;
            return err;
        }
        gameControl = ctrl;
        var info = (ComponentInfo?)Attribute.GetCustomAttribute(type, typeof(ComponentInfo));

        var rootGrid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto * Auto")
        };

        // 顶栏：返回、标题、设置、音乐
        var top = new DockPanel { Margin = new Thickness(10, 8) };
        var back = new Button
        {
            Content = Localization.Pick("← 返回", "← Back"),
            Padding = new Thickness(10, 6),
            MinHeight = 36,
            Background = Brush.Parse("#EDEBFF"),
            Foreground = Brush.Parse("#5B4FCF"),
            CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Left,
            Focusable = true
        };
        DockPanel.SetDock(back, Dock.Left);
        var audioPanel = MakeAudioPanel();
        DockPanel.SetDock(audioPanel, Dock.Right);
        var title = new TextBlock
        {
            Text = info?.Name ?? "",
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0)
        };
        top.Children.Add(back);
        top.Children.Add(audioPanel);
        top.Children.Add(title);
        Grid.SetRow(top, 0);
        rootGrid.Children.Add(top);

        // 游戏主体
        var gameScroll = new ScrollViewer
        {
            Content = ctrl,
            Padding = new Thickness(8),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        Grid.SetRow(gameScroll, 1);
        rootGrid.Children.Add(gameScroll);

        // 玩法说明 + 游戏设置（在单个游戏内部）
        var bottom = BuildInfoAndSettingsPanel(ctrl, info);
        Grid.SetRow(bottom, 2);
        rootGrid.Children.Add(bottom);

        back.Click += (_, _) => ShowLauncher();

        return rootGrid;
    }

    private Control BuildInfoAndSettingsPanel(Control gameControl, ComponentInfo? info)
    {
        var root = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(12, 6, 12, 12),
            Background = Brush.Parse("#FFFFFF"),
        };

        var border = new Border
        {
            Background = Brush.Parse("#FFFFFF"),
            BorderBrush = Brush.Parse("#E2E2E6"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Child = root
        };

        // 折叠玩法说明
        var helpHeader = new Button
        {
            Content = Localization.Pick("玩法说明 ▼", "How to play ▼"),
            Padding = new Thickness(10, 7),
            MinHeight = 38,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Background = Brush.Parse("#F5F5F7"),
            Foreground = Brush.Parse("#1F1F1F"),
            BorderBrush = Brush.Parse("#E2E2E6"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            FontSize = 13,
            Focusable = true
        };
        var helpText = new TextBlock
        {
            Text = Localization.PickDescription(info?.Description),
            FontSize = 12,
            Foreground = Brush.Parse("#555555"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0),
            IsVisible = true
        };
        helpHeader.Click += (_, _) =>
        {
            helpText.IsVisible = !helpText.IsVisible;
            helpHeader.Content = helpText.IsVisible
                ? Localization.Pick("玩法说明 ▼", "How to play ▼")
                : Localization.Pick("玩法说明 ▶", "How to play ▶");
        };
        root.Children.Add(helpHeader);
        root.Children.Add(helpText);

        // 游戏设置（单个游戏内部，非全局设置）；没有设置则不显示该栏目
        if (gameControl is IGamePanel panel && panel.BuildSettingsPanel() is Control settingsContent)
        {
            var settingsHeader = new Button
            {
                Content = Localization.Pick("游戏设置 ▶", "Game settings ▶"),
                Padding = new Thickness(10, 7),
                MinHeight = 38,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = Brush.Parse("#F5F5F7"),
                Foreground = Brush.Parse("#1F1F1F"),
                BorderBrush = Brush.Parse("#E2E2E6"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                FontSize = 13,
                Focusable = true,
                Margin = new Thickness(0, 6, 0, 0)
            };
            var settingsHost = new StackPanel
            {
                Spacing = 8,
                Margin = new Thickness(0, 8, 0, 0),
                IsVisible = false
            };
            settingsHost.Children.Add(settingsContent);
            settingsHeader.Click += (_, _) =>
            {
                settingsHost.IsVisible = !settingsHost.IsVisible;
                settingsHeader.Content = settingsHost.IsVisible
                    ? Localization.Pick("游戏设置 ▼", "Game settings ▼")
                    : Localization.Pick("游戏设置 ▶", "Game settings ▶");
            };
            root.Children.Add(settingsHeader);
            root.Children.Add(settingsHost);
        }

        return border;
    }

    private StackPanel MakeAudioPanel()
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };

        var soundBtn = new Button
        {
            Padding = new Thickness(10, 6),
            MinHeight = 34,
            Background = Brush.Parse("#EDEBFF"),
            Foreground = Brush.Parse("#5B4FCF"),
            CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Right,
            Content = SoundLabel(),
            Focusable = true
        };
        soundBtn.Click += (_, _) =>
        {
            AudioManager.ToggleSound();
            soundBtn.Content = SoundLabel();
        };

        panel.Children.Add(soundBtn);
        return panel;
    }

    private string SoundLabel() => AudioManager.IsSoundEnabled
        ? Localization.Pick("🔊 声音：开", "🔊 Sound: On")
        : Localization.Pick("🔇 声音：关", "🔇 Sound: Off");

    // ---------- 页面切换淡入淡出 ----------
    private void CrossFade(Control newContent, Action? onShown = null)
    {
        _pendingNew = newContent;
        _onShown = onShown;
        newContent.Opacity = 0;

        // 若正在切换中，直接截断旧过渡、立即切换到新内容
        if (_switching)
        {
            _fadeOut.Stop();
            _fadeIn.Stop();
            _fadeOut.Tick -= OnFadeOut;
            _fadeIn.Tick -= OnFadeIn;
            _contentHost.Children.Clear();
            _contentHost.Children.Add(_pendingNew!);
            _fadeOld = null;
            StartFadeIn();
            return;
        }

        _switching = true;
        var old = _contentHost.Children.Count > 0 ? _contentHost.Children[0] : null;
        if (old != null && old.Opacity > 0.01)
        {
            AudioManager.PlayPageSwitch();
            _fadeOld = old;
            _fadeOut.Tick += OnFadeOut;
            _fadeOut.Start();
        }
        else
        {
            SwapAndFadeIn();
        }
    }

    private void OnFadeOut(object? s, EventArgs e)
    {
        if (_fadeOld == null) return;
        var o = _fadeOld.Opacity - 0.18;
        if (o <= 0)
        {
            _fadeOut.Stop();
            _fadeOut.Tick -= OnFadeOut;
            SwapAndFadeIn();
        }
        else
        {
            _fadeOld.Opacity = o;
        }
    }

    private void SwapAndFadeIn()
    {
        _contentHost.Children.Clear();
        _contentHost.Children.Add(_pendingNew!);
        StartFadeIn();
    }

    private void StartFadeIn()
    {
        _fadeIn.Tick += OnFadeIn;
        _fadeIn.Start();
    }

    private void OnFadeIn(object? s, EventArgs e)
    {
        if (_pendingNew == null) return;
        var o = _pendingNew.Opacity + 0.18;
        if (o >= 1)
        {
            _pendingNew.Opacity = 1;
            _fadeIn.Stop();
            _fadeIn.Tick -= OnFadeIn;
            _switching = false;
            var cb = _onShown;
            _onShown = null;
            cb?.Invoke();
        }
        else
        {
            _pendingNew.Opacity = o;
        }
    }
}
