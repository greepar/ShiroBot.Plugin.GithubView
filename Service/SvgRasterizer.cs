using SkiaSharp;
using Svg;
using Svg.Skia;

namespace ShiroBot.Plugin.GithubView.Service;

/// <summary>
/// 把 README 里的 SVG 图片（socialify 横幅、contributors-img 贡献者头像、各种徽章）渲染成 PNG。
/// 在下载图片的工作线程上运行，不占用卡片渲染线程。
/// </summary>
internal static class SvgRasterizer
{
    /// <summary>卡片按 192 DPI（2 倍）渲染，SVG 也按 2 倍像素渲染才清晰。</summary>
    public const double Density = 2;

    /// <summary>渲染结果单边最多这么多像素；更大的 SVG 降低倍数，显示尺寸不变。</summary>
    private const int MaxPixels = 4096;

    /// <summary>超过这个大小的 SVG 不渲染（一般的横幅、徽章只有几 KB 到几百 KB）。</summary>
    public const int MaxSvgBytes = 2 * 1024 * 1024;

    static SvgRasterizer()
    {
        // SVG 可以引用外部图片、外部元素和外部实体；默认设置下渲染时会去请求这些地址（实测会访问任意 URL）。
        // 一律不加载外部资源，只渲染内嵌内容（data: 图片照常显示）。DTD 保留：内部实体（Illustrator 导出的 SVG 常用）
        // 能正常解析，实体展开有库自带的上限，外部 DTD 和外部实体都不会被下载。
        // Svg 库被合并进插件程序集，这些静态设置只影响本插件。
        SvgDocument.ResolveExternalImages = ExternalType.None;
        SvgDocument.ResolveExternalElements = ExternalType.None;
        SvgDocument.ResolveExternalXmlEntites = ExternalType.None;
    }

    /// <summary>
    /// 渲染成 PNG，返回图片和像素密度（每个显示单位几个像素）；无法解析或尺寸无效时返回 null。
    /// </summary>
    public static (byte[] Png, double Density)? ToPng(byte[] svgBytes)
    {
        if (svgBytes.Length is 0 or > MaxSvgBytes)
        {
            return null;
        }

        try
        {
            using var svg = new SKSvg();
            using var input = new MemoryStream(svgBytes, writable: false);
            var picture = svg.Load(input);
            if (picture is null)
            {
                return null;
            }

            var bounds = picture.CullRect;
            if (!(bounds.Width > 0 && bounds.Height > 0) || float.IsInfinity(bounds.Width) || float.IsInfinity(bounds.Height))
            {
                return null;
            }

            var scale = (float)Math.Min(Density, MaxPixels / Math.Max(bounds.Width, bounds.Height));
            using var output = new MemoryStream();
            return svg.Save(output, SKColors.Transparent, SKEncodedImageFormat.Png, 100, scale, scale) && output.Length > 0
                ? (output.ToArray(), scale)
                : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>内容是否像 SVG（有的服务器把 SVG 标成 text/plain 或 text/xml）。</summary>
    public static bool LooksLikeSvg(byte[] bytes)
    {
        var head = System.Text.Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 1024)).TrimStart('﻿', ' ', '\n', '\r', '\t');
        return head.StartsWith("<svg", StringComparison.OrdinalIgnoreCase)
               || head.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) && head.Contains("<svg", StringComparison.OrdinalIgnoreCase);
    }
}
