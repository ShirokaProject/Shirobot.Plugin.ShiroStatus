using ShiroBot.AvaloniaSdk;
using ShiroBot.Model.QQ;
using ShiroBot.SDK.Abstractions;
using ShiroBot.SDK.Core;
using ShiroBot.SDK.Models;
using ShiroBot.SDK.Plugin;
using ShiroStatus.Cards;
using ShiroStatus.SystemInfo;

[assembly: ShiroBotApiCompatibility("1.0", "1.0")]

namespace ShiroStatus;

[BotPlugin("ShiroStatus",
    Name = "ShiroStatus",
    Version = "0.2.5",
    Author = "ShirokaProject",
    GithubRepo = "ShirokaProject/Shirobot.Plugin.ShiroStatus",
    Description = "查询Shiro的运行状态与宿主机器信息",
    Models = [],
    Category = PluginCategory.Utility,
    IsPluginSingleFile = true)]
public sealed class Plugin : PluginBase
{
    internal static readonly string[] StatusCommands = ["#shiro", "#Shiro", "#Shiro状态", "#shiro状态"];
    internal static readonly string[] MachineCommands = ["#moshiro", "#Moshiro"];

    protected override void ConfigureRoutes()
    {
        foreach (var command in StatusCommands)
        {
            GroupCommands.MapExact(command, HandleStatusAsync);
            DirectCommands.MapExact(command, HandleStatusAsync);
        }

        foreach (var command in MachineCommands)
        {
            GroupCommands.MapExact(command, HandleMachineAsync);
            DirectCommands.MapExact(command, HandleMachineAsync);
        }
    }

    private async Task HandleStatusAsync(MessageEvent message)
    {
        if (Context.GetHostStatus() is not { } status) return;
        var qqImpl = await TryGetQqImplInfoAsync().ConfigureAwait(false);
        await Context.Message.ReplyAsync(message, StatusReport.Create(status, Context.AdapterInstance, qqImpl)).ConfigureAwait(false);
    }

    private async Task HandleMachineAsync(MessageEvent message)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var machine = await SystemSnapshotCollector.CollectAsync(timeout.Token).ConfigureAwait(false);
            var current = Context.AdapterInstance;
            var self = await TryGetSelfAsync().ConfigureAwait(false);
            var qqImpl = await TryGetQqImplInfoAsync(timeout.Token).ConfigureAwait(false);
            var adapter = new AdapterReport(current, self, SafeInstances(), qqImpl);
            // 左下角和主题色都用机器人自己的头像，下载一次共用
            var platform = current?.Platform;
            var botAvatar = self is null ? null : await AvatarAccent.DownloadAsync(
                AvatarAccent.ResolveAvatarUrl(self.AvatarUrl, platform, self.Id), timeout.Token).ConfigureAwait(false);
            var theme = self is null ? null
                : await AvatarAccent.GetAsync($"{platform}:{self.Id}", botAvatar, PluginDirectoryOrNull()).ConfigureAwait(false);
            var model = MachineCardViewModel.Create(machine, Context.GetHostStatus(), DateTimeOffset.Now, adapter, theme, botAvatar);
            var png = await Context.RenderControlPngAsync<MachineCard>(model, new ControlRenderOptions(RenderTheme.Auto), timeout.Token)
                .ConfigureAwait(false);
            await Context.Message.ReplyAsync(message, new ImageSegment("base64://" + Convert.ToBase64String(png))).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            BotLog.Warning($"ShiroStatus 机器状态卡片生成失败: {ex.GetType().Name}: {ex.Message}");
            await Context.Message.ReplyAsync(message, "机器状态卡片生成失败，请稍后重试。").ConfigureAwait(false);
        }
    }

    private string? PluginDirectoryOrNull()
    {
        try { return Context.PluginDirectory; }
        catch (Exception) { return null; }
    }

    private async Task<User?> TryGetSelfAsync()
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            return await Context.User.GetSelfAsync(timeout.Token).WaitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task<QImplInfo?> TryGetQqImplInfoAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (Context.GetAdapterExtension<IQSystemApi>() is not { } qqSystem) return null;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            return await qqSystem.GetImplInfoAsync(timeout.Token).WaitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private IReadOnlyList<AdapterInstanceInfo> SafeInstances()
    {
        try { return Context.GetAdapterInstances() ?? []; }
        catch (Exception) { return []; }
    }
}
