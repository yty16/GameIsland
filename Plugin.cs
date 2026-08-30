using Avalonia.Threading;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using GameIsland.Services;
using GameIsland.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GameIsland;

[PluginEntrance]
public class Plugin : PluginBase
{
    private const string _sigP1 = "yty";
    private const string _sigP2 = "16";
    private const string _sigAlt = "yty7816";
    internal static readonly string AuthorSignature = _sigP1 + _sigP2;
    internal const string AltSignature = _sigAlt;

    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        // 游戏不再作为组件放入 ClassIsland 主界面，统一以悬浮窗形式提供
        services.AddSettingsPage<SettingsControl>();

        // 监听上课/课间状态，驱动"上课禁用""课间应用"策略
        services.AddHostedService<ClassStateWatcher>();

        // 初始化悬浮窗入口：悬浮窗本身 + 全局快捷键 + 系统托盘
        LauncherManager.Initialize();

        // 注册 classisland://plugins/GameIsland/... 导航处理程序（必须在 UI 线程），
        // 使"单个游戏快捷方式"在 ClassIsland 已运行时双击也能经 IPC 转发并直接打开游戏。
        Dispatcher.UIThread.Post(UriNavBridge.EnsureRegistered);
    }
}
