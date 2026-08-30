using System;
using System.Linq;
using System.Net;
using System.Threading;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Models.UriNavigation;
using ClassIsland.Shared;
using GameIsland.Views;

namespace GameIsland.Services;

/// <summary>
/// GameIsland 的 classisland://plugins/GameIsland/... Uri 导航注册桥。
/// ClassIsland 单实例机制只会把 --uri 参数通过 IPC 转发给运行中的实例，
/// 因此单个游戏快捷方式必须借助本机制才能在"ClassIsland 已在运行时双击"生效。
/// 注册的处理程序在 UI 线程打开游戏合集悬浮窗或直接打开指定游戏。
/// 幂等：无论被组件还是设置页调用，只注册一次。
/// </summary>
public static class UriNavBridge
{
    private static int _registered;

    /// <summary>确保已注册 GameIsland 的 Uri 导航处理程序（线程安全、幂等；失败可重试）。</summary>
    public static void EnsureRegistered()
    {
        if (Interlocked.CompareExchange(ref _registered, 1, 0) == 1) return; // 已完成注册
        try
        {
            var nav = IAppHost.GetService<IUriNavigationService>();
            RegisterHandlers(nav);
        }
        catch (Exception ex)
        {
            _registered = 0; // 宿主尚未就绪或服务暂不可用：复位标记，等待下一次调用重试
            System.Diagnostics.Debug.WriteLine($"[GameIsland] URI 导航注册失败（将重试）: {ex.Message}");
        }
    }

    private static void RegisterHandlers(IUriNavigationService nav)
    {
        const string prefix = "GameIsland";
        nav.HandlePluginsNavigation($"{prefix}/launch", _ => LauncherManager.Show());
        nav.HandlePluginsNavigation($"{prefix}/game", args =>
        {
            var name = ResolveGameName(args);
            if (string.IsNullOrEmpty(name))
                LauncherManager.Show();
            else
                LauncherManager.ShowGame(name);
        });
    }

    /// <summary>
    /// 从 Uri 子路径还原游戏名。导航服务可能已做 URL 解码（直接拿到中文名），
    /// 也可能保留百分号编码，因此两路都尝试匹配。
    /// </summary>
    private static string? ResolveGameName(UriNavigationEventArgs args)
    {
        if (args.ChildrenPathPatterns.Count == 0) return null;
        var raw = args.ChildrenPathPatterns[0];
        if (TryResolve(raw, out var name)) return name;
        var decoded = WebUtility.UrlDecode(raw);
        return TryResolve(decoded, out name) ? name : null;
    }

    private static bool TryResolve(string s, out string? name)
    {
        name = GameLauncherWindow.GetGameNames()
            .FirstOrDefault(x => x.Equals(s, StringComparison.OrdinalIgnoreCase));
        return name != null;
    }
}
