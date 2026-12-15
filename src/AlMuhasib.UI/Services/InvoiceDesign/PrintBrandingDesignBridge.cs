using AlMuhasib.Core;
using AlMuhasib.Core.Models;
using AlMuhasib.UI.Models.InvoiceDesign;

namespace AlMuhasib.UI.Services.InvoiceDesign;

/// <summary>
/// Builds locked designer bands that mirror Print Settings header/footer.
/// Preview-only — does not alter the live sales print pipeline.
/// </summary>
public static class PrintBrandingDesignBridge
{
    public const string HeaderBandKey = "BrandingHeaderBand";
    public const string FooterBandKey = "BrandingFooterBand";

    public static bool IsBrandingBand(DesignElement el) =>
        el.FieldKey is HeaderBandKey or FooterBandKey;

    public static IReadOnlyList<DesignElement> CreateBands(
        double pageWidth,
        double pageHeight,
        PrintBrandingSnapshot? branding = null)
    {
        branding ??= PrintBrandingProvider.Current;
        var list = new List<DesignElement>();
        const double margin = 36;
        var contentW = Math.Max(200, pageWidth - (margin * 2));

        var headerH = branding.HasHeaderContent ? 110.0 : 56.0;
        list.Add(new DesignElement
        {
            Type = DesignElementType.Frame,
            Name = "هيدر الإعدادات (مثبت)",
            FieldKey = HeaderBandKey,
            X = margin,
            Y = 16,
            Width = contentW,
            Height = headerH,
            IsLocked = true,
            ZIndex = -20,
            StrokeColor = "#3D6F9A",
            StrokeThickness = 1.4,
            FillColor = "#E6EEF5",
            CornerRadius = 10,
            Background = "#E6EEF5",
            Foreground = "#0B2C4A",
            Text = BuildHeaderPreviewText(branding),
            FontSize = 12,
            IsBold = true,
            TextAlignment = DesignTextAlignment.Center,
            Padding = 10
        });

        if (branding.ShowHeaderImage && branding.HeaderImageData is { Length: > 0 })
        {
            list.Add(new DesignElement
            {
                Type = DesignElementType.Image,
                Name = "صورة هيدر الإعدادات",
                FieldKey = HeaderBandKey,
                X = margin + 12,
                Y = 28,
                Width = Math.Max(160, contentW - 24),
                Height = Math.Min(72, headerH - 20),
                IsLocked = true,
                ZIndex = -19,
                ImageData = $"data:image/png;base64,{Convert.ToBase64String(branding.HeaderImageData)}",
                ImageStretch = ImageStretchKind.Uniform,
                BorderThickness = 0
            });
        }

        var footerH = branding.HasFooterContent ? 72.0 : 44.0;
        list.Add(new DesignElement
        {
            Type = DesignElementType.Frame,
            Name = "فوتر الإعدادات (مثبت)",
            FieldKey = FooterBandKey,
            X = margin,
            Y = Math.Max(headerH + 40, pageHeight - footerH - 20),
            Width = contentW,
            Height = footerH,
            IsLocked = true,
            ZIndex = -18,
            StrokeColor = "#8A9BAD",
            StrokeThickness = 1.2,
            FillColor = "#F7FBFE",
            CornerRadius = 8,
            Background = "#F7FBFE",
            Foreground = "#455A64",
            Text = BuildFooterPreviewText(branding),
            FontSize = 11,
            TextAlignment = DesignTextAlignment.Center,
            Padding = 8
        });

        return list;
    }

    public static InvoiceDesignTemplate StripBrandingBands(InvoiceDesignTemplate template)
    {
        template.Elements = template.Elements.Where(e => !IsBrandingBand(e)).ToList();
        return template;
    }

    public static InvoiceDesignTemplate ApplyBrandingBands(InvoiceDesignTemplate template)
    {
        StripBrandingBands(template);
        var bands = CreateBands(template.Page.GetWidth(), template.Page.GetHeight());
        var body = template.Elements;
        template.Elements = bands.Concat(body).ToList();
        for (var i = 0; i < template.Elements.Count; i++)
            template.Elements[i].ZIndex = i;
        return template;
    }

    private static string BuildHeaderPreviewText(PrintBrandingSnapshot branding)
    {
        if (!branding.HasHeaderContent)
            return "هيدر إعدادات الطباعة\n(لا يوجد محتوى حالياً — عدّل إعدادات الطباعة أو اختر التخصيص اليدوي)";

        var lines = new List<string>();
        if (branding.ShowHeaderText)
        {
            if (!string.IsNullOrWhiteSpace(branding.CompanyName))
                lines.Add(branding.CompanyName);
            if (!string.IsNullOrWhiteSpace(branding.Details))
                lines.Add(branding.Details);
            if (!string.IsNullOrWhiteSpace(branding.Email))
                lines.Add(branding.Email);
        }

        if (branding.ShowHeaderImage && branding.HeaderImageData is { Length: > 0 })
            lines.Add("🖼 صورة الهيدر من الإعدادات");

        return string.Join('\n', lines);
    }

    private static string BuildFooterPreviewText(PrintBrandingSnapshot branding)
    {
        if (!branding.HasFooterContent)
            return "فوتر إعدادات الطباعة — جاهز للربط عند الطباعة لاحقاً";

        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(branding.Address))
            parts.Add(branding.Address);
        if (!string.IsNullOrWhiteSpace(branding.PhonePrimary))
            parts.Add(branding.PhonePrimary);
        if (!string.IsNullOrWhiteSpace(branding.PhoneSecondary))
            parts.Add(branding.PhoneSecondary);
        if (branding.ShowFooterText && !string.IsNullOrWhiteSpace(branding.FooterText))
            parts.Add(branding.FooterText);
        return string.Join("  ·  ", parts);
    }
}
