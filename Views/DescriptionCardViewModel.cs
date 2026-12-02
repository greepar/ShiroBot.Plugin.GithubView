using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace ShiroBot.Plugin.GithubView.Views;

/// <summary>
/// GitHub 仓库卡片 ViewModel：纯 POCO，AXAML 通过 compiled binding 读取属性。
/// 无需 INotifyPropertyChanged，因为这是一次性渲染场景。
/// </summary>
public sealed class DescriptionCardViewModel
{
    public string Owner { get; init; } = "ShirokaProject";
    public string Repository { get; init; } = "ShiroBot";
    public string Description { get; init; } =
        "C# 实现的插件化机器人框架，支持多平台运行，提供丰富的 SDK 和示例，助力开发者轻松构建功能强大的机器人应用。";

    public string Contributors { get; init; } = "1";
    public string Issues { get; init; } = "0";
    public string Watchers { get; init; } = "3";
    public string Stars { get; init; } = "0";
    public string Forks { get; init; } = "0";
    public string PrimaryLanguage { get; init; } = "C#";

    /// <summary>许可证简称（MIT、Apache-2.0……）；为空时不显示。</summary>
    public string License { get; init; } = "MIT";
    public bool HasLicense => !string.IsNullOrEmpty(License);
    public byte[]? AvatarBytes { get; init; } = LoadDefaultAvatarBytes();

    public GridLength Language1Width { get; init; } = new(308801, GridUnitType.Star);
    public GridLength Language2Width { get; init; } = new(4085, GridUnitType.Star);
    public GridLength Language3Width { get; init; } = new(1704, GridUnitType.Star);
    public GridLength Language4Width { get; init; } = new(0, GridUnitType.Star);
    public GridLength Language5Width { get; init; } = new(0, GridUnitType.Star);
    public Color Language1Color { get; init; } = Color.Parse("#178600");
    public Color Language2Color { get; init; } = Color.Parse("#012456");
    public Color Language3Color { get; init; } = Color.Parse("#89E051");
    public Color Language4Color { get; init; } = Colors.Transparent;
    public Color Language5Color { get; init; } = Colors.Transparent;
    
    /// <summary>非空时在简介下方显示“回复 readme”提示。</summary>
    public string? ReadmeHint { get; set; }

    public bool HasReadmeHint => !string.IsNullOrEmpty(ReadmeHint);
    public string OwnerDisplay => Owner + "/";
    public string OwnerInitial => string.IsNullOrWhiteSpace(Owner) ? "?" : Owner[..1].ToUpperInvariant();
    public Bitmap? Avatar => AvatarBytes is null ? null : new Bitmap(new MemoryStream(AvatarBytes));
    public bool HasAvatar => AvatarBytes is not null;
    public bool HasNoAvatar => AvatarBytes is null;

    public static byte[]? LoadDefaultAvatarBytes()
    {
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://ShiroBot.Plugin.GithubView/Assets/shiroka-project-avatar.jpg"));
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }
        catch
        {
            return null;
        }
    }
}
