using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ShiroBot.Plugin.GithubView.Views;

/// <summary>README 卡片底部的仓库信息：贡献者和语言占比，样式参考 GitHub 仓库页右侧栏。</summary>
public sealed class RepositoryInsights
{
    /// <summary>贡献者总数（含匿名），例如 "3"、"1.2k"；为空时不显示数字。</summary>
    public string ContributorCount { get; init; } = string.Empty;

    /// <summary>贡献最多的前几位。</summary>
    public IReadOnlyList<ContributorItem> Contributors { get; init; } = [];

    /// <summary>语言图例：颜色、名称和占比，与比例条的分段一一对应。</summary>
    public IReadOnlyList<LanguageLegendItem> Languages { get; init; } = [];

    /// <summary>比例条固定 5 段（不足的补 0 宽），XAML 里按下标绑定到 5 列。</summary>
    public IReadOnlyList<LanguageLegendItem> BarSegments =>
        Languages.Concat(Enumerable.Repeat(LanguageLegendItem.Empty, 5)).Take(5).ToArray();

    public bool HasContributors => Contributors.Count > 0;
    public bool HasContributorCount => !string.IsNullOrEmpty(ContributorCount);
    public bool HasLanguages => Languages.Count > 0;
    public bool IsEmpty => !HasContributors && !HasLanguages;
    public bool IsNotEmpty => !IsEmpty;

    /// <summary>只有一栏时占满整行。</summary>
    public int LanguagesColumn => HasContributors ? 2 : 0;
    public int LanguagesColumnSpan => HasContributors ? 1 : 3;
    public int ContributorsColumnSpan => HasLanguages ? 1 : 3;

    /// <summary>设计器预览用的示例数据。</summary>
    public static RepositoryInsights Sample { get; } = new()
    {
        ContributorCount = "3",
        Contributors =
        [
            new() { Login = "greepar" },
            new() { Login = "PVPGOOD" },
            new() { Login = "SparrowAndSnow" }
        ],
        Languages =
        [
            new() { Name = "JavaScript", Percent = "89.7%", Weight = 897, Color = Color.Parse("#f1e05a") },
            new() { Name = "C#", Percent = "10.3%", Weight = 103, Color = Color.Parse("#178600") }
        ]
    };
}

/// <summary>一位贡献者：头像 + 用户名。</summary>
public sealed class ContributorItem
{
    public string Login { get; init; } = string.Empty;
    public byte[]? AvatarBytes { get; init; }
    public Bitmap? Avatar => AvatarBytes is null ? null : new Bitmap(new MemoryStream(AvatarBytes));
    public bool HasAvatar => AvatarBytes is not null;
    public bool HasNoAvatar => AvatarBytes is null;
    public string Initial => string.IsNullOrWhiteSpace(Login) ? "?" : Login[..1].ToUpperInvariant();
}

/// <summary>一种语言：颜色点、名称、占比，以及在比例条里的宽度。</summary>
public sealed class LanguageLegendItem
{
    public static LanguageLegendItem Empty { get; } = new() { Weight = 0, Color = Colors.Transparent };

    public string Name { get; init; } = string.Empty;
    public string Percent { get; init; } = string.Empty;
    public double Weight { get; init; }
    public Color Color { get; init; } = Colors.Gray;
    public IBrush Brush => new SolidColorBrush(Color);
    public GridLength Width => new(Weight, GridUnitType.Star);
}
