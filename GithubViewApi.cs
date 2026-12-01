using System.ComponentModel;
using ShiroBot.SDK.Plugin;

namespace ShiroBot.Plugin.GithubView.Contracts;

/// <summary>会话类型，与 SDK 的 ChannelType 同名同义。</summary>
public enum GithubCardChannelType
{
    Direct,
    Group,
    Thread,
    Other
}

/// <summary>渲染一张卡片。</summary>
public sealed record GithubCardRenderRequest(
    [property: Description("GitHub 仓库、Issue 或 Pull Request 链接，例如 https://github.com/owner/repo/issues/1")]
    string Url,
    [property: Description("Issue / PR 卡片展示的评论条数，0-10；不填使用 GithubView 的配置")]
    int? CommentCount = null);

/// <summary>渲染结果：PNG 写在宿主临时目录，约 10 分钟后自动清理。</summary>
public sealed record GithubCardImage(
    [property: Description("repository、issue 或 pull_request")] string Kind,
    [property: Description("仓库全名或 Issue / PR 标题")] string Title,
    [property: Description("PNG 文件的绝对路径")] string PngPath);

/// <summary>渲染卡片并由 GithubView 直接发到指定会话。</summary>
public sealed record GithubCardSendRequest(
    [property: Description("GitHub 仓库、Issue 或 Pull Request 链接")] string Url,
    [property: Description("发送用的适配器实例 ID")] string InstanceId,
    [property: Description("会话 ID：群号、用户 ID 或频道 ID")] string ChannelId,
    [property: Description("会话类型")] GithubCardChannelType ChannelType = GithubCardChannelType.Group,
    [property: Description("所属服务器 / 群组 ID，Discord 子频道等场景需要")] string? GuildId = null,
    [property: Description("与卡片一起发送的文字，放在图片前面")] string? Text = null,
    [property: Description("Issue / PR 卡片展示的评论条数，0-10；不填使用 GithubView 的配置")]
    int? CommentCount = null);

public sealed record GithubCardSent(
    [property: Description("发出的消息 ID；平台未返回时为空")] string MessageId);

/// <summary>
///     GithubView 对其他插件开放的接口。调用方把 GithubView 的 DLL 放进自己的 contracts 目录，
///     用 <c>GithubViewApi.Send.TryCallAsync(Context, ...)</c> 调用；GithubView 未加载时返回 null。
/// </summary>
[PluginContract]
public static partial class GithubViewApi
{
    /// <summary>渲染卡片为 PNG 文件，由调用方自行发送。</summary>
    [PluginService("githubview.card.render")]
    public static partial PluginService<GithubCardRenderRequest, GithubCardImage> Render { get; }

    /// <summary>渲染卡片并发送到指定会话；仓库卡片同样支持回复 readme。</summary>
    [PluginService("githubview.card.send")]
    public static partial PluginService<GithubCardSendRequest, GithubCardSent> Send { get; }
}
