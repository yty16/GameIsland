using Avalonia.Input;

namespace GameIsland.Helpers;

/// <summary>
/// 把 W/A/S/D 统一映射为对应的方向键，其余按键原样返回。
/// 这样所有基于方向键的游戏无需改动逻辑即可同时支持 WASD 操控。
/// </summary>
public static class KeyDirection
{
    public static Key ToDirectionKey(Key key) => key switch
    {
        Key.W => Key.Up,
        Key.A => Key.Left,
        Key.S => Key.Down,
        Key.D => Key.Right,
        _ => key
    };
}
