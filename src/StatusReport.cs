using System.Globalization;
using System.Reflection;
using ShiroBot.Model.QQ;
using ShiroBot.SDK.Models;
using ShiroBot.SDK.Plugin;

namespace ShiroStatus;

/// <summary>当前消息所在的适配器实例、机器人账号、全部已加载实例与可选 QQ 协议信息，供 #moshiro 卡片使用。</summary>
internal sealed record AdapterReport(AdapterInstanceInfo? Instance, User? Self, IReadOnlyList<AdapterInstanceInfo> Instances,
    QImplInfo? QqImpl = null);

internal static class StatusReport
{
    internal static string Create(HostStatus status, AdapterInstanceInfo? adapter = null, QImplInfo? qqImpl = null)
    {
        var runtime = status.Runtime;
        var lines = new List<string>
        {
            "==== ShiroBot 状态 ====",
            $"版本: {FormatVersion(status.Version, Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion)}",
            $"环境: {runtime.OperatingSystem} {runtime.Architecture} && {runtime.Framework}",
            $"运行时长: {FormatUptime(status.Uptime)}",
            $"内存占用: {(runtime.MemoryBytes / 1024d / 1024d).ToString("F1", CultureInfo.InvariantCulture)} MB",
            $"接收消息: {status.MessageCount.ToString(CultureInfo.InvariantCulture)} 条",
        };
        if (adapter is not null)
        {
            var title = AdapterTitle(adapter);
            var qqProtocol = FormatQqProtocol(qqImpl);
            lines.Add(string.IsNullOrEmpty(qqProtocol) ? "适配器: " + title : $"适配器: {title} && {qqProtocol}");
        }
        return string.Join('\n', lines);
    }

    internal static string? FormatQqProtocol(QImplInfo? impl)
    {
        if (impl is null) return null;
        var type = FormatQqProtocolType(impl.QqProtocolType);
        var version = impl.QqProtocolVersion?.Trim();
        if (string.IsNullOrEmpty(type) && string.IsNullOrEmpty(version)) return null;
        if (string.IsNullOrEmpty(type)) return version;
        if (string.IsNullOrEmpty(version)) return type;
        return $"{type} {version}";
    }

    internal static string FormatQqProtocolType(string? protocolType)
    {
        var trimmed = protocolType?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return string.Empty;
        return trimmed.ToLowerInvariant() switch
        {
            "macos" or "mac" => "macOS",
            "ipad" => "iPad",
            "iphone" or "ios" => "iOS",
            "windows" or "win" => "Windows",
            "linux" => "Linux",
            "harmony" or "harmonyos" => "Harmony",
            "android_phone" or "androidphone" => "Android Phone",
            "android_pad" or "androidpad" => "Android Pad",
            "android_watch" or "androidwatch" or "watch" => "Android Watch",
            "android" => "Android",
            _ => trimmed,
        };
    }

    internal static string AdapterTitle(AdapterInstanceInfo instance)
    {
        var name = string.IsNullOrWhiteSpace(instance.AdapterName) ? instance.PackageId : instance.AdapterName;
        return string.IsNullOrWhiteSpace(instance.Version) ? name : $"{name} v{instance.Version.TrimStart('v', 'V')}";
    }

    private static string FormatVersion(string version, string? hostInformationalVersion)
    {
        // Match the host startup log: commit metadata follows '+'; show its first six characters.
        var parts = hostInformationalVersion?.Split('+', 2);
        var commit = parts is { Length: 2 } ? parts[1] : null;
        return string.IsNullOrWhiteSpace(commit)
            ? version
            : $"{version} ({commit[..Math.Min(6, commit.Length)]})";
    }

    private static string FormatUptime(TimeSpan uptime)
    {
        if (uptime < TimeSpan.Zero) uptime = TimeSpan.Zero;
        return $"{uptime.Days}天 {uptime.Hours}小时 {uptime.Minutes}分钟";
    }
}
