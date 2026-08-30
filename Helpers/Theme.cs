using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace GameIsland.Helpers;

internal static class UiTheme
{
    public static bool IsDark => Application.Current?.ActualThemeVariant == ThemeVariant.Dark;

    public static IBrush TextBrush => IsDark ? Brushes.White : Brush.Parse("#1F1F1F");
    public static IBrush SecondaryTextBrush => IsDark ? Brush.Parse("#B0B0B0") : Brush.Parse("#666666");
    public static IBrush MutedTextBrush => IsDark ? Brush.Parse("#888888") : Brush.Parse("#999999");
    public static IBrush HeaderTextBrush => IsDark ? Brushes.White : Brush.Parse("#333333");
    public static IBrush SeparatorBrush => IsDark ? Brush.Parse("#505050") : Brush.Parse("#E0E0E0");
    public static IBrush AccentBackgroundBrush => IsDark ? Brush.Parse("#1E5AA8") : Brush.Parse("#E3F2FD");
    public static IBrush AccentForegroundBrush => IsDark ? Brushes.White : Brush.Parse("#0D47A1");
}
