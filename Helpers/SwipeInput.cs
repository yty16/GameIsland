using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using System;

namespace GameIsland.Helpers;

/// <summary>
/// 滑动方向枚举。
/// </summary>
public enum SwipeDir
{
    Up,
    Down,
    Left,
    Right
}

/// <summary>
/// 触摸手势辅助类。
/// 给任意控件（通常是游戏棋盘/画布）附加统一的触摸交互：
///  - 滑动：松手时根据位移主轴方向回调 <see cref="SwipeDir"/>。
///  - 点击：位移小于阈值时回调 <see cref="onTap"/>（传入释放点坐标，控件坐标系）。
/// 二者互斥：一次手势只会触发其中之一，从而避免“滑动起点落在格子上时误触点击”的问题。
/// </summary>
public static class SwipeInput
{
    /// <summary>
    /// 为控件附加触摸手势检测。
    /// </summary>
    /// <param name="target">要检测手势的控件。</param>
    /// <param name="onSwipe">检测到有效滑动时回调，参数为方向。</param>
    /// <param name="onTap">检测到点击（位移过小）时回调，参数为释放点在 target 坐标系中的位置；可为 null。</param>
    /// <param name="threshold">触发滑动所需的最小位移（设备无关像素），默认 24。</param>
    public static void Attach(Control target, Action<SwipeDir> onSwipe, Action<Point>? onTap = null, double threshold = 24)
    {
        if (target == null || onSwipe == null) return;

        Point? start = null;

        target.PointerPressed += (_, e) => { start = e.GetPosition(target); };

        target.PointerReleased += (_, e) =>
        {
            if (start == null) return;
            var s = start.Value;
            start = null;

            var end = e.GetPosition(target);
            var dx = end.X - s.X;
            var dy = end.Y - s.Y;
            var adx = Math.Abs(dx);
            var ady = Math.Abs(dy);

            // 位移太小：视为点击，转发给 onTap（如有）。
            if (Math.Max(adx, ady) < threshold)
            {
                onTap?.Invoke(end);
                return;
            }

            if (adx > ady)
                onSwipe(dx > 0 ? SwipeDir.Right : SwipeDir.Left);
            else
                onSwipe(dy > 0 ? SwipeDir.Down : SwipeDir.Up);
        };
    }
}
