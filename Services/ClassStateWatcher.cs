using System;
using System.Threading;
using System.Threading.Tasks;
using ClassIsland.Core.Abstractions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GameIsland.Services;

/// <summary>
/// 监听 ClassIsland 课程状态（上课/课间/放学），驱动"上课禁用""课间禁用"策略。
/// 延迟解析 ILessonsService（宿主注入），即使该服务不可用也不会影响插件其他功能。
/// </summary>
internal class ClassStateWatcher : IHostedService
{
    private readonly IServiceProvider _provider;
    private ILessonsService? _lessons;

    public ClassStateWatcher(IServiceProvider provider)
    {
        _provider = provider;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            _lessons = _provider.GetService(typeof(ILessonsService)) as ILessonsService;
        }
        catch
        {
            _lessons = null;
        }

        if (_lessons != null)
        {
            _lessons.OnClass += OnClass;
            _lessons.OnBreakingTime += OnBreaking;
            _lessons.OnAfterSchool += OnAfterSchool;
        }
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (_lessons != null)
        {
            _lessons.OnClass -= OnClass;
            _lessons.OnBreakingTime -= OnBreaking;
            _lessons.OnAfterSchool -= OnAfterSchool;
        }
        return Task.CompletedTask;
    }

    private void OnClass(object? sender, EventArgs e) => LauncherManager.OnClassStateChanged(true, false);

    private void OnBreaking(object? sender, EventArgs e) => LauncherManager.OnClassStateChanged(false, true);

    private void OnAfterSchool(object? sender, EventArgs e) => LauncherManager.OnClassStateChanged(false, false);
}
