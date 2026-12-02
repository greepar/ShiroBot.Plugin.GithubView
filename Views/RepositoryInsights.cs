using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ShiroBot.Plugin.GithubView.Views;

/// <summary>
/// README 卡片底部的仓库信息：左栏语言占比，右栏贡献者。
/// 右栏高度跟左栏对齐：放得下就每人一行（头像 + 用户名），放不下时最后一行只放头像，再放不下末尾显示 +N。
/// 为了事先算准高度，语言图例用固定行高的两列网格。
/// </summary>
public sealed class RepositoryInsights
{
    // 以下尺寸与 ReadmeCard.axaml 保持一致。
    private const double CardContentWidth = 860 - 40 * 2;
    private const double ColumnGap = 48;
    private const double BarHeight = 8;
    private const double BarToLegendGap = 14;
    public const double LegendRowHeight = 30;
    public const double ContributorRowHeight = 28;
    private const double MinContributorRowGap = 8;
    private const double AvatarSpacing = 6;
    private const double MoreBadgeWidth = 52;
    private const int MaxNamedRowsAlone = 3;

    /// <summary>贡献者总数（含匿名），例如 "3"、"1.2k"；为空时不显示数字。</summary>
    public string ContributorCount { get; init; } = string.Empty;

    /// <summary>贡献者总数的原始值，用来算末尾的 +N；未知时为 0。</summary>
    public int ContributorTotal { get; init; }

    /// <summary>贡献最多的前若干位（按贡献量排序）。</summary>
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

    /// <summary>语言在左、贡献者在右；只有一栏时占满整行。</summary>
    public int LanguagesColumnSpan => HasContributors ? 1 : 3;
    public int ContributorsColumn => HasLanguages ? 2 : 0;
    public int ContributorsColumnSpan => HasLanguages ? 1 : 3;

    /// <summary>独占整行时图例排三列，否则两列。</summary>
    public int LegendColumns => HasContributors ? 2 : 3;
    private int LegendRows => (Languages.Count + LegendColumns - 1) / LegendColumns;
    public double LegendHeight => LegendRows * LegendRowHeight;

    /// <summary>左栏标题以下的高度：比例条 + 间距 + 图例。右栏贡献者区域取同样的高度。</summary>
    private double LanguagesBodyHeight => BarHeight + BarToLegendGap + LegendHeight;

    private double ContributorsWidth => HasLanguages ? (CardContentWidth - ColumnGap) / 2 : CardContentWidth;

    private int ContributorRowCapacity => HasLanguages
        ? Math.Max(1, (int)((LanguagesBodyHeight + MinContributorRowGap) / (ContributorRowHeight + MinContributorRowGap)))
        : MaxNamedRowsAlone;

    /// <summary>右栏的实际高度；只有贡献者一栏时按行数自然排列。</summary>
    public double ContributorsHeight => HasLanguages
        ? LanguagesBodyHeight
        : ContributorRows.Count * ContributorRowHeight + (ContributorRows.Count - 1) * MinContributorRowGap;

    /// <summary>行间距：多行时把剩余高度均分，首行顶端、末行底端与左栏对齐。</summary>
    public double ContributorsSpacing
    {
        get
        {
            var rows = ContributorRows.Count;
            if (!HasLanguages || rows <= 1)
            {
                return MinContributorRowGap;
            }

            return Math.Max(MinContributorRowGap, (LanguagesBodyHeight - rows * ContributorRowHeight) / (rows - 1));
        }
    }

    /// <summary>只有一行时在右栏里垂直居中。</summary>
    public VerticalAlignment ContributorsVerticalAlignment =>
        HasLanguages && ContributorRows.Count == 1 ? VerticalAlignment.Center : VerticalAlignment.Top;

    private IReadOnlyList<ContributorRow>? _rows;

    public IReadOnlyList<ContributorRow> ContributorRows => _rows ??= BuildRows();

    private IReadOnlyList<ContributorRow> BuildRows()
    {
        var people = Contributors;
        var capacity = ContributorRowCapacity;
        var total = Math.Max(ContributorTotal, people.Count);
        if (people.Count <= capacity && total <= people.Count)
        {
            return people.Select(ContributorRow.Named).ToArray();
        }

        // 前 capacity-1 行带名字，最后一行只放头像；还放不下就在末尾显示 +N。
        var named = capacity - 1;
        var rows = people.Take(named).Select(ContributorRow.Named).ToList();
        var rest = people.Skip(named).ToArray();
        var restTotal = total - named;
        var fitAll = (int)((ContributorsWidth + AvatarSpacing) / (ContributorRowHeight + AvatarSpacing));
        var fitWithBadge = (int)((ContributorsWidth - MoreBadgeWidth + AvatarSpacing) / (ContributorRowHeight + AvatarSpacing));
        var shown = restTotal <= fitAll && rest.Length == restTotal ? rest.Length : Math.Min(rest.Length, fitWithBadge);
        var more = restTotal - shown;
        rows.Add(ContributorRow.Avatars(rest.Take(shown).ToArray(), more > 0 ? "+" + FormatMore(more) : null));
        return rows;
    }

    private static string FormatMore(int value) => value switch
    {
        >= 1_000_000 => (value / 1_000_000d).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "m",
        >= 1_000 => (value / 1_000d).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "k",
        _ => value.ToString(System.Globalization.CultureInfo.InvariantCulture)
    };

    /// <summary>设计器预览用的示例数据。</summary>
    public static RepositoryInsights Sample { get; } = new()
    {
        ContributorCount = "3",
        ContributorTotal = 3,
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

/// <summary>贡献者区域的一行：要么一个人（头像 + 用户名），要么一排头像（可带 +N）。</summary>
public sealed class ContributorRow
{
    public ContributorItem? Person { get; private init; }
    public IReadOnlyList<ContributorItem> Faces { get; private init; } = [];
    public string? More { get; private init; }

    public bool IsNamed => Person is not null;
    public bool IsFaces => Person is null;
    public bool HasMore => !string.IsNullOrEmpty(More);

    public static ContributorRow Named(ContributorItem person) => new() { Person = person };
    public static ContributorRow Avatars(IReadOnlyList<ContributorItem> faces, string? more) => new() { Faces = faces, More = more };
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
