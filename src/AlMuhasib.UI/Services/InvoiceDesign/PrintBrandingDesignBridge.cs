using AlMuhasib.Core;
using AlMuhasib.Core.Models;
using AlMuhasib.UI.Models.InvoiceDesign;

namespace AlMuhasib.UI.Services.InvoiceDesign;

/// <summary>
/// Builds locked designer bands that mirror the current sales-invoice print header/footer.
/// </summary>
public static class PrintBrandingDesignBridge
{
    public const string HeaderBandKey = "BrandingHeaderBand";
    public const string FooterBandKey = "BrandingFooterBand";

    public static bool IsBrandingBand(DesignElement el) =>
        el.FieldKey is HeaderBandKey or FooterBandKey;

    public static double EstimateHeaderHeight(PrintBrandingSnapshot? branding = null)
    {
        branding ??= PrintBrandingProvider.Current;
        if (!branding.HasHeaderContent)
            return 8;

        double height = 10;
        if (branding.ShowHeaderImage && branding.HeaderImageData is { Length: > 0 })
            height += 92;
        if (branding.ShowHeaderText)
        {
            if (!string.IsNullOrWhiteSpace(branding.CompanyName))
                height += 28;
            if (!string.IsNullOrWhiteSpace(branding.Email))
                height += 16;
            if (!string.IsNullOrWhiteSpace(branding.Details))
                height += 16;
        }

        return height + 12;
    }

    public static double EstimateFooterHeight(PrintBrandingSnapshot? branding = null)
    {
        branding ??= PrintBrandingProvider.Current;
        if (!branding.HasFooterContent)
            return 28;

        double height = 16;
        if (branding.ShowFooterImage && branding.FooterImageData is { Length: > 0 })
            height += 56;
        if (branding.ShowFooterText && !string.IsNullOrWhiteSpace(branding.FooterText))
            height += 16;
        if (!string.IsNullOrWhiteSpace(branding.Address) ||
            !string.IsNullOrWhiteSpace(branding.PhonePrimary) ||
            !string.IsNullOrWhiteSpace(branding.PhoneSecondary))
            height += 16;
        return height + 10;
    }

    public static IReadOnlyList<DesignElement> CreateBands(
        double pageWidth,
        double pageHeight,
        PrintBrandingSnapshot? branding = null)
    {
        branding ??= PrintBrandingProvider.Current;
        var list = new List<DesignElement>();
        const double margin = 36;
        var contentW = Math.Max(200, pageWidth - (margin * 2));
        var y = 10.0;

        if (branding.ShowHeaderImage && branding.HeaderImageData is { Length: > 0 })
        {
            list.Add(new DesignElement
            {
                Type = DesignElementType.Image,
                Name = "صورة هيدر الإعدادات",
                FieldKey = HeaderBandKey,
                X = margin,
                Y = y,
                Width = contentW,
                Height = 88,
                IsLocked = true,
                ZIndex = -20,
                ImageData = $"data:image/png;base64,{Convert.ToBase64String(branding.HeaderImageData)}",
                ImageStretch = ImageStretchKind.Uniform,
                BorderThickness = 0,
                Background = "Transparent"
            });
            y += 92;
        }

        if (branding.ShowHeaderText)
        {
            if (!string.IsNullOrWhiteSpace(branding.CompanyName))
            {
                list.Add(LockedText("اسم الشركة من الإعدادات", branding.CompanyName, margin, y, contentW, 26, 20, "#0D47A1", true));
                y += 28;
            }

            if (!string.IsNullOrWhiteSpace(branding.Email))
            {
                list.Add(LockedText("بريد الشركة من الإعدادات", branding.Email, margin, y, contentW, 16, 11, "#616161", false));
                y += 16;
            }

            if (!string.IsNullOrWhiteSpace(branding.Details))
            {
                list.Add(LockedText("تفاصيل الشركة من الإعدادات", branding.Details, margin, y, contentW, 16, 10, "#757575", false));
                y += 16;
            }
        }

        if (branding.HasHeaderContent)
        {
            list.Add(new DesignElement
            {
                Type = DesignElementType.Line,
                Name = "فاصل هيدر الإعدادات",
                FieldKey = HeaderBandKey,
                X = margin,
                Y = y + 4,
                Width = contentW,
                Height = 2,
                IsLocked = true,
                ZIndex = -18,
                StrokeColor = "#E0E0E0",
                StrokeThickness = 2
            });
        }

        var footerH = EstimateFooterHeight(branding);
        var footerY = Math.Max(EstimateHeaderHeight(branding) + 40, pageHeight - footerH - 12);

        list.Add(new DesignElement
        {
            Type = DesignElementType.Line,
            Name = "فاصل فوتر الإعدادات",
            FieldKey = FooterBandKey,
            X = margin,
            Y = footerY,
            Width = contentW,
            Height = 2,
            IsLocked = true,
            ZIndex = -17,
            StrokeColor = "#E0E0E0",
            StrokeThickness = 2
        });

        var fy = footerY + 8;
        if (branding.ShowFooterImage && branding.FooterImageData is { Length: > 0 })
        {
            list.Add(new DesignElement
            {
                Type = DesignElementType.Image,
                Name = "صورة فوتر الإعدادات",
                FieldKey = FooterBandKey,
                X = margin,
                Y = fy,
                Width = contentW,
                Height = 50,
                IsLocked = true,
                ZIndex = -16,
                ImageData = $"data:image/png;base64,{Convert.ToBase64String(branding.FooterImageData)}",
                ImageStretch = ImageStretchKind.Uniform,
                BorderThickness = 0,
                Background = "Transparent"
            });
            fy += 54;
        }

        if (branding.ShowFooterText && !string.IsNullOrWhiteSpace(branding.FooterText))
        {
            list.Add(LockedFooterText("نص فوتر الإعدادات", branding.FooterText, margin, fy, contentW));
            fy += 16;
        }

        var contact = BuildFooterContactLine(branding);
        if (!string.IsNullOrWhiteSpace(contact))
            list.Add(LockedFooterText("بيانات تواصل الفوتر", contact, margin, fy, contentW));
        else if (!branding.HasFooterContent)
            list.Add(LockedFooterText("سطر الطباعة", $"طُبع بتاريخ: {DateTime.Now:yyyy/MM/dd HH:mm}", margin, fy, contentW));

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

    private static DesignElement LockedText(
        string name, string text, double x, double y, double width, double height,
        double fontSize, string color, bool bold) => new()
    {
        Type = DesignElementType.Text,
        Name = name,
        FieldKey = HeaderBandKey,
        X = x,
        Y = y,
        Width = width,
        Height = height,
        IsLocked = true,
        ZIndex = -19,
        Text = text,
        FontSize = fontSize,
        IsBold = bold,
        Foreground = color,
        TextAlignment = DesignTextAlignment.Center,
        Background = "Transparent",
        BorderThickness = 0
    };

    private static DesignElement LockedFooterText(string name, string text, double x, double y, double width) => new()
    {
        Type = DesignElementType.Text,
        Name = name,
        FieldKey = FooterBandKey,
        X = x,
        Y = y,
        Width = width,
        Height = 16,
        IsLocked = true,
        ZIndex = -15,
        Text = text,
        FontSize = 10,
        Foreground = "#757575",
        TextAlignment = DesignTextAlignment.Center,
        Background = "Transparent",
        BorderThickness = 0
    };

    private static string BuildFooterContactLine(PrintBrandingSnapshot branding)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(branding.Address))
            parts.Add(branding.Address);
        if (!string.IsNullOrWhiteSpace(branding.PhonePrimary))
            parts.Add($"هاتف: {branding.PhonePrimary}");
        if (!string.IsNullOrWhiteSpace(branding.PhoneSecondary))
            parts.Add($"هاتف: {branding.PhoneSecondary}");
        return string.Join("  |  ", parts);
    }
}
