using Avalonia.Controls;

namespace GameIsland.Models;

/// <summary>
/// 可选：游戏组件实现此接口后，可在游戏内显示专属设置面板。
/// 返回 null 表示该游戏没有额外设置项。
/// </summary>
public interface IGamePanel
{
    Control? BuildSettingsPanel();
}
