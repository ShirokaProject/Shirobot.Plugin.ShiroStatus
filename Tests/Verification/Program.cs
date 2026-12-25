using System.Reflection;
using ShiroStatus;
using ShiroStatus.Cards;
using ShiroStatus.SystemInfo;
using ShiroBot.Model.QQ;
using ShiroBot.SDK.Abstractions;
using ShiroBot.SDK.Models;
using ShiroBot.SDK.Plugin;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

foreach (var (uptime, expectedUptime) in new[]
{
    (new TimeSpan(12, 3, 4, 5), "12天 3小时 4分钟"),
    (TimeSpan.Zero, "0天 0小时 0分钟"),
    (TimeSpan.FromSeconds(-1), "0天 0小时 0分钟")
})
{
    var report = StatusReport.Create(new HostStatus { Uptime = uptime });
    Check(report.Contains($"运行时长: {expectedUptime}\n"), "Report must handle multi-day, zero and negative uptime.");
}

// Exercise optional host commit metadata without exposing formatting helpers in the plugin API.
var formatVersion = typeof(StatusReport).GetMethod("FormatVersion", BindingFlags.Static | BindingFlags.NonPublic)!
    .CreateDelegate<Func<string, string?, string>>();
Check(formatVersion("1.0.2", "1.0.2+abcdef123456") == "1.0.2 (abcdef)", "Commit must use the host build's short hash.");
Check(formatVersion("1.0.2", null) == "1.0.2", "Missing commit must not produce an empty suffix.");
Check(formatVersion("1.0.2", "1.0.2+") == "1.0.2", "Empty commit must be omitted.");

HostStatus? status = new()
{
    Version = "1.0.2",
    Uptime = new TimeSpan(19, 20, 25, 42),
    MessageCount = 256,
    Runtime = new HostRuntimeInfo
    {
        OperatingSystem = "macOS 27.0.1", Architecture = "arm64", Framework = ".NET 10.0.13",
        MemoryBytes = 134742016
    }
};
var replies = new List<string>();
var messages = DispatchProxy.Create<IMessageContext, TestProxy>();
((TestProxy)(object)messages).Call = (method, arguments) =>
{
    Check(method.Name == "ReplyAsync", "Status must use the SDK text reply API.");
    var segments = arguments!.OfType<IEnumerable<MessageSegment>>().Single().ToArray();
    Check(segments.Length == 0, "Text reply must have no additional rich segments.");
    replies.Add(arguments!.OfType<string>().Single());
    return Task.FromResult(new SentMessage("reply"));
};
var users = DispatchProxy.Create<ShiroBot.SDK.Adapter.IUserService, TestProxy>();
((TestProxy)(object)users).Call = (method, _) => method.Name == "GetSelfAsync"
    ? Task.FromResult(new User("10001") { Name = "Shiro", AvatarUrl = "file:///nonexistent/avatar.png" })
    : throw new NotSupportedException(method.Name);
var adapterInstance = new AdapterInstanceInfo("qq-main", "主号", "ShiroBot.Adapter.OneBot", "OneBot", "1.2.3", "qq", "onebot-v11");
var telegramInstance = new AdapterInstanceInfo("tg", "TG", "TgOfficialAdapter", "TgOfficialAdapter", "0.1.1", "telegram", "telegram");
var currentAdapter = adapterInstance;
Func<Task<QImplInfo>>? implProvider = null;
var qqSystem = DispatchProxy.Create<IQSystemApi, TestProxy>();
((TestProxy)(object)qqSystem).Call = (method, _) => method.Name == "GetImplInfoAsync"
    ? implProvider!()
    : throw new NotSupportedException(method.Name);
var context = DispatchProxy.Create<IBotContext, TestProxy>();
((TestProxy)(object)context).Call = (method, _) => method.Name switch
{
    "get_Message" => messages,
    "GetHostStatus" => status,
    "get_AdapterInstance" => currentAdapter,
    "get_User" => users,
    "GetAdapterInstances" => new[] { adapterInstance, adapterInstance with { Id = "qq-alt" }, telegramInstance },
    "GetAdapterExtension" => implProvider is not null && method.GetGenericArguments().Single() == typeof(IQSystemApi) ? qqSystem : null,
    _ => throw new NotSupportedException(method.Name)
};
var plugin = new Plugin();
await plugin.OnLoad(context);
var flags = BindingFlags.Instance | BindingFlags.NonPublic;
foreach (var name in new[] { "GroupCommands", "DirectCommands" })
{
    var router = (CommandRouter<MessageEvent>)typeof(PluginBase).GetProperty(name, flags)!.GetValue(plugin)!;
    var message = new MessageEvent
    {
        Platform = adapterInstance.Platform, InstanceId = adapterInstance.Id, SelfId = "bot", MessageId = "1", Sender = new User("user"),
        Channel = name == "GroupCommands" ? Channel.Group("group") : Channel.Direct("user"),
        Segments = [new TextSegment("#Shiro状态")]
    };
    Check(await router.DispatchAsync("#Shiro状态", message), name + " must handle #Shiro状态.");
    Check(!await router.DispatchAsync("#Shiro状态 extra", message), "Extra arguments must not match the exact command.");
    Check(!await router.DispatchAsync("hello #Shiro状态", message), "Ordinary messages must not match.");
    Check(await router.DispatchAsync("#shiro", message), "The original #shiro command must keep working.");
}
Check(replies.Count == 4, "Each matching message must get exactly one reply.");
const string expected = "==== ShiroBot 状态 ====\n版本: 1.0.2 (abcdef)\n环境: macOS 27.0.1 arm64 && .NET 10.0.13\n运行时长: 19天 20小时 25分钟\n内存占用: 128.5 MB\n接收消息: 256 条" +
    "\n适配器: OneBot v1.2.3";
Check(replies.All(r => r == expected), "The report must show the current adapter alongside the host snapshot.");
var directRouter = (CommandRouter<MessageEvent>)typeof(PluginBase).GetProperty("DirectCommands", flags)!.GetValue(plugin)!;
var directMessage = new MessageEvent
{
    Platform = telegramInstance.Platform, InstanceId = telegramInstance.Id, SelfId = "bot", MessageId = "2", Sender = new User("user"),
    Channel = Channel.Direct("user"), Segments = [new TextSegment("#shiro状态")]
};
status = status! with { Uptime = TimeSpan.FromMinutes(9), MessageCount = 257, Runtime = status.Runtime with { MemoryBytes = 0 } };
currentAdapter = telegramInstance;
await directRouter.DispatchAsync("#shiro状态", directMessage);
Check(replies[^1].Contains("运行时长: 0天 0小时 9分钟\n内存占用: 0.0 MB\n接收消息: 257 条"), "Each command must read a fresh host snapshot, matching Dashboard uptime.");
Check(replies[^1].Split('\n').Single(line => line.StartsWith("适配器: ", StringComparison.Ordinal)) == "适配器: TgOfficialAdapter v0.1.1",
    "A Telegram reply must show only the Telegram adapter.");
status = null;
await directRouter.DispatchAsync("#shiro状态", directMessage);
Check(replies.Count == 5, "Old hosts with no status support must not emit guessed status.");
Check(await directRouter.DispatchAsync("#moshiro", directMessage), "#moshiro must be routed.");
Check(replies.Count == 6 && replies[^1] == "机器状态卡片生成失败，请稍后重试。", "Render failures must fall back to a short text reply.");
Check(ShiroStatus.Cards.AvatarAccent.ResolveAvatarUrl(null, "qq", "10001") == "https://q1.qlogo.cn/g?b=qq&nk=10001&s=100",
    "Personal QQ accounts fall back to the qlogo avatar by QQ number.");
Check(ShiroStatus.Cards.AvatarAccent.ResolveAvatarUrl(null, "qq-official", "5756337207113435206") is null,
    "QQ official bot ids are not QQ numbers and must not be turned into qlogo URLs.");
Check(ShiroStatus.Cards.AvatarAccent.ResolveAvatarUrl(null, "qq", "55C88F86C7E7BF9F9F53615CDAAA493F") is null,
    "Openids are not QQ numbers.");
Check(ShiroStatus.Cards.AvatarAccent.ResolveAvatarUrl("https://example.org/a.png", "qq-official", "x") == "https://example.org/a.png",
    "An adapter-provided avatar always wins.");

// QQ protocol display formatting and graceful degradation.
Check(StatusReport.FormatQqProtocolType("macos") == "macOS", "macos must render as macOS.");
Check(StatusReport.FormatQqProtocolType("ipad") == "iPad", "ipad must render as iPad.");
Check(StatusReport.FormatQqProtocolType("harmony") == "Harmony", "harmony must render as Harmony.");
Check(StatusReport.FormatQqProtocolType("android_phone") == "Android Phone", "android_phone must render as Android Phone.");
Check(StatusReport.FormatQqProtocolType("android_pad") == "Android Pad", "android_pad must render as Android Pad.");
Check(StatusReport.FormatQqProtocolType("windows") == "Windows", "windows must render as Windows.");
Check(StatusReport.FormatQqProtocolType("linux") == "Linux", "linux must render as Linux.");
Check(StatusReport.FormatQqProtocolType("CustomProto") == "CustomProto", "Unknown protocol types must keep their casing.");

status = new HostStatus
{
    Version = "1.0.7",
    Uptime = TimeSpan.FromMinutes(15),
    MessageCount = 10,
    Runtime = new HostRuntimeInfo { OperatingSystem = "macOS 27.0.1", Architecture = "arm64", Framework = ".NET 11.0.0", MemoryBytes = 64 * 1024 * 1024 }
};
currentAdapter = new AdapterInstanceInfo("111", "111", "lagrange", "Lagrange V2", "0.1.32", "qq", "lagrange-v2");
implProvider = () => Task.FromResult(new QImplInfo
{
    ImplName = "Lagrange.Core",
    ImplVersion = "1.0.0",
    QqProtocolType = "macos",
    QqProtocolVersion = "7.0.5-55173"
});
await directRouter.DispatchAsync("#shiro", directMessage);
Check(replies[^1].Split('\n').Single(line => line.StartsWith("适配器: ", StringComparison.Ordinal)) == "适配器: Lagrange V2 v0.1.32 && macOS 7.0.5-55173",
    "QQ adapters with GetImplInfoAsync must append formatted protocol type and version.");

implProvider = () => Task.FromException<QImplInfo>(new NotSupportedException("not supported"));
await directRouter.DispatchAsync("#shiro", directMessage);
Check(replies[^1].Split('\n').Single(line => line.StartsWith("适配器: ", StringComparison.Ordinal)) == "适配器: Lagrange V2 v0.1.32",
    "Adapters throwing from GetImplInfoAsync must gracefully omit the QQ protocol suffix.");

var snapshot = new SystemSnapshot
{
    HostName = "mac",
    KernelDescription = "Darwin",
    LogicalCores = 8,
    MemoryTotalBytes = 16L * 1024 * 1024 * 1024,
    MemoryUsedBytes = 8L * 1024 * 1024 * 1024
};
var cardWithQq = MachineCardViewModel.Create(snapshot, status, DateTimeOffset.Now,
    new AdapterReport(currentAdapter, new User("319824741") { Name = "Test" }, [currentAdapter],
        new QImplInfo { ImplName = "Lagrange.Core", ImplVersion = "1.0", QqProtocolType = "ipad", QqProtocolVersion = "9.3.86" }));
Check(cardWithQq.Adapters[0].Rows.Any(r => r.Label == "QQ 协议" && r.Value == "iPad 9.3.86"),
    "#moshiro card must display formatted QQ protocol row when available.");
var cardWithoutQq = MachineCardViewModel.Create(snapshot, status, DateTimeOffset.Now,
    new AdapterReport(telegramInstance, null, [telegramInstance], null));
Check(cardWithoutQq.Adapters[0].Rows.All(r => r.Label != "QQ 协议"),
    "#moshiro card must omit QQ protocol row for non-QQ adapters.");

await plugin.OnUnload();
Console.WriteLine("PASS: #shiro/#Shiro状态/#moshiro routes, avatar fallback, current adapter line, text replies, host snapshots, fresh uptime, old-host fallback, commit metadata, memory, message counts and uptime boundaries.");
Console.WriteLine(replies[2]);

public class TestProxy : DispatchProxy
{
    public Func<MethodInfo, object?[]?, object?> Call { get; set; } = null!;
    protected override object? Invoke(MethodInfo? method, object?[]? args) => Call(method!, args);
}
