using System;
using System.Collections.Generic;
using GameIsland.Models;

namespace GameIsland.Models;

/// <summary>
/// 游戏分类，用于首页网格的分类筛选标签。
/// </summary>
public enum GameCategory
{
    Casual,   // 休闲益智
    Arcade,   // 动作街机
    Board,    // 棋牌卡牌
    Match,    // 消除合成
    Puzzle,   // 数字逻辑
    Reaction, // 反应音游
    Tools     // 工具其它
}

/// <summary>
/// 单个游戏的展示元数据：图标 emoji 与所属分类。
/// </summary>
public class GameEntry
{
    public string Icon { get; }
    public GameCategory Category { get; }

    public GameEntry(string icon, GameCategory category)
    {
        Icon = icon;
        Category = category;
    }
}

/// <summary>
/// 游戏目录：将每个游戏组件类名映射到展示元数据，供首页卡片网格与分类筛选使用。
/// 未登记的游戏回退到默认图标与"休闲益智"分类，保证不会漏显示。
/// </summary>
public static class GameCatalog
{
    private static readonly Dictionary<string, GameEntry> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        // 工具其它
        ["AnswerBookComponent"] = new("📖", GameCategory.Tools),
        ["DiceCoinComponent"] = new("🎲", GameCategory.Tools),
        ["HolidayCountdownComponent"] = new("📅", GameCategory.Tools),

        // 棋牌卡牌
        ["BlackjackComponent"] = new("🃏", GameCategory.Board),
        ["CheckersComponent"] = new("♟️", GameCategory.Board),
        ["GomokuComponent"] = new("⚫", GameCategory.Board),
        ["ReversiComponent"] = new("⚪", GameCategory.Board),
        ["SolitaireComponent"] = new("🂠", GameCategory.Board),
        ["TicTacToeComponent"] = new("❌", GameCategory.Board),

        // 动作街机
        ["BreakoutComponent"] = new("🧱", GameCategory.Arcade),
        ["FlappyComponent"] = new("🐤", GameCategory.Arcade),
        ["SnakeComponent"] = new("🐍", GameCategory.Arcade),
        ["SpaceShooterComponent"] = new("🚀", GameCategory.Arcade),
        ["StickHeroComponent"] = new("🦘", GameCategory.Arcade),
        ["TetrisComponent"] = new("🟪", GameCategory.Arcade),

        // 消除合成
        ["BubbleShooterComponent"] = new("🫧", GameCategory.Match),
        ["LianliankanComponent"] = new("🔗", GameCategory.Match),
        ["SuikaComponent"] = new("🍉", GameCategory.Match),
        ["ZumaComponent"] = new("🟢", GameCategory.Match),

        // 数字逻辑
        ["Game2048Component"] = new("🔢", GameCategory.Puzzle),
        ["HanoiComponent"] = new("🗼", GameCategory.Puzzle),
        ["KlotskiComponent"] = new("🚚", GameCategory.Puzzle),
        ["Make24Component"] = new("🧮", GameCategory.Puzzle),
        ["MastermindComponent"] = new("🔍", GameCategory.Puzzle),
        ["MinesweeperComponent"] = new("💣", GameCategory.Puzzle),
        ["NumberGuessComponent"] = new("❓", GameCategory.Puzzle),
        ["Puzzle15Component"] = new("🟦", GameCategory.Puzzle),
        ["SudokuComponent"] = new("📊", GameCategory.Puzzle),
        ["TwentyFourComponent"] = new("📐", GameCategory.Puzzle),
        ["SokobanComponent"] = new("📦", GameCategory.Puzzle),

        // 反应音游
        ["ColorChallengeComponent"] = new("🎨", GameCategory.Reaction),
        ["ColorMatchComponent"] = new("🌈", GameCategory.Reaction),
        ["PianoTilesComponent"] = new("🎹", GameCategory.Reaction),
        ["ReactionTestComponent"] = new("⚡", GameCategory.Reaction),
        ["SimonComponent"] = new("🎵", GameCategory.Reaction),
        ["TypingComponent"] = new("⌨️", GameCategory.Reaction),
        ["WhackMoleComponent"] = new("🔨", GameCategory.Reaction),

        // 休闲益智
        ["BowlingComponent"] = new("🎳", GameCategory.Casual),
        ["FruitCatcherComponent"] = new("🍎", GameCategory.Casual),
        ["GoldMinerComponent"] = new("⛏️", GameCategory.Casual),
        ["JigsawComponent"] = new("🧩", GameCategory.Casual),
        ["MazeComponent"] = new("🌀", GameCategory.Casual),
        ["PoolComponent"] = new("🎱", GameCategory.Casual),
        ["RpsComponent"] = new("✊", GameCategory.Casual),
        ["ShootBallComponent"] = new("🏀", GameCategory.Casual),
        ["SlotMachineComponent"] = new("🎰", GameCategory.Casual),
        ["WoodenFishComponent"] = new("🙏", GameCategory.Casual),
        ["MemoryCardComponent"] = new("🧠", GameCategory.Casual)
    };

    public static GameEntry GetEntry(Type? type)
    {
        if (type != null && Map.TryGetValue(type.Name, out var e))
            return e;
        return new GameEntry("🎮", GameCategory.Casual);
    }

    public static string CategoryLabel(GameCategory c) => c switch
    {
        GameCategory.Casual => Localization.Pick("休闲益智", "Casual"),
        GameCategory.Arcade => Localization.Pick("动作街机", "Arcade"),
        GameCategory.Board => Localization.Pick("棋牌卡牌", "Board"),
        GameCategory.Match => Localization.Pick("消除合成", "Match"),
        GameCategory.Puzzle => Localization.Pick("数字逻辑", "Puzzle"),
        GameCategory.Reaction => Localization.Pick("反应音游", "Reaction"),
        GameCategory.Tools => Localization.Pick("工具其它", "Tools"),
        _ => ""
    };

    public static IReadOnlyList<GameCategory> Categories { get; } = new[]
    {
        GameCategory.Casual, GameCategory.Arcade, GameCategory.Board,
        GameCategory.Match, GameCategory.Puzzle, GameCategory.Reaction, GameCategory.Tools
    };
}
