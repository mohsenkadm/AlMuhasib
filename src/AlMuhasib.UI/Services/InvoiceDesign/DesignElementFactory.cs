using AlMuhasib.UI.Models.InvoiceDesign;

namespace AlMuhasib.UI.Services.InvoiceDesign;

public static class DesignElementFactory
{
    // Colors aligned with SalesInvoiceCardDocumentBuilder
    private const string Navy = "#0E4D8B";
    private const string NavyText = "#0B2C4A";
    private const string Ink = "#1A1A1A";
    private const string CardFill = "#F7FBFE";
    private const string HeaderFill = "#E6EEF5";
    private const string AltRow = "#F4F7FB";
    private const string NoteFill = "#FFF8E6";
    private const string NoteBorder = "#8A6A12";
    private const string TotalFill = "#E7F1FA";
    private const string Remain = "#6D1B1B";

    public static DesignElement Create(
        DesignElementType type,
        string? fieldKey = null,
        string? defaultText = null,
        double x = 40,
        double y = 40)
    {
        var element = new DesignElement
        {
            Type = type,
            FieldKey = fieldKey,
            X = x,
            Y = y,
            Text = defaultText ?? string.Empty
        };

        switch (type)
        {
            case DesignElementType.Heading:
                element.Name = "عنوان رئيسي";
                element.FontSize = 22;
                element.IsBold = true;
                element.Width = 260;
                element.Height = 36;
                element.Foreground = NavyText;
                if (string.IsNullOrWhiteSpace(element.Text))
                    element.Text = "عنوان رئيسي";
                break;

            case DesignElementType.Subheading:
                element.Name = "عنوان فرعي";
                element.FontSize = 16;
                element.IsBold = true;
                element.Width = 220;
                element.Height = 30;
                element.Foreground = NavyText;
                if (string.IsNullOrWhiteSpace(element.Text))
                    element.Text = "عنوان فرعي";
                break;

            case DesignElementType.MultilineText:
                element.Name = "نص متعدد الأسطر";
                element.Width = 280;
                element.Height = 72;
                if (string.IsNullOrWhiteSpace(element.Text))
                    element.Text = "نص متعدد الأسطر";
                break;

            case DesignElementType.PlaceholderField:
                element.Name = ResolveFieldTitle(fieldKey);
                element.Width = 200;
                element.Height = 28;
                element.FontSize = 13;
                element.IsBold = true;
                element.Foreground = Navy;
                if (string.IsNullOrWhiteSpace(element.Text))
                    element.Text = $"{{{{{element.Name}}}}}";
                break;

            case DesignElementType.TotalsField:
                element.Name = ResolveFieldTitle(fieldKey);
                element.Width = 220;
                element.Height = 28;
                element.FontSize = 13;
                element.IsBold = true;
                element.Foreground = fieldKey switch
                {
                    "Tax" => "#C62828",
                    "PaidAmount" => "#2E7D32",
                    "RemainingAmount" => Remain,
                    "GrandTotal" => Navy,
                    _ => Ink
                };
                if (string.IsNullOrWhiteSpace(element.Text))
                    element.Text = $"{element.Name}: 0.00";
                break;

            case DesignElementType.ItemsTable:
                element.Name = "جدول البنود";
                element.Width = 535;
                element.Height = 260;
                element.Columns = CreateDefaultColumns();
                element.HeaderBackground = HeaderFill;
                element.HeaderForeground = NavyText;
                element.AlternatingRowBackground = AltRow;
                element.RowBackground = "#FFFFFF";
                element.TableBorderColor = Navy;
                break;

            case DesignElementType.Image:
                element.Name = fieldKey == "CompanyLogo" ? "شعار الشركة" : "صورة";
                element.Width = 96;
                element.Height = 96;
                element.BorderColor = "#BDBDBD";
                element.BorderThickness = 1;
                element.Background = "#FAFAFA";
                break;

            case DesignElementType.Line:
                element.Name = fieldKey == "Vertical" ? "خط عمودي" : "خط أفقي";
                if (fieldKey == "Vertical")
                {
                    element.Width = 2;
                    element.Height = 120;
                }
                else
                {
                    element.Width = 400;
                    element.Height = 2;
                }
                element.StrokeColor = Navy;
                element.StrokeThickness = 2.4;
                break;

            case DesignElementType.Rectangle:
                element.Name = fieldKey == "Square" ? "مربع" : "مستطيل";
                element.Width = fieldKey == "Square" ? 100 : 180;
                element.Height = 100;
                element.StrokeColor = Navy;
                element.StrokeThickness = 1.4;
                element.FillColor = "Transparent";
                break;

            case DesignElementType.Ellipse:
                element.Name = "دائرة";
                element.Width = 100;
                element.Height = 100;
                element.StrokeColor = Navy;
                element.StrokeThickness = 1.5;
                break;

            case DesignElementType.Frame:
                element.Name = "إطار";
                element.Width = 220;
                element.Height = 120;
                element.StrokeColor = Navy;
                element.StrokeThickness = 1.4;
                element.CornerRadius = 12;
                element.FillColor = CardFill;
                break;

            case DesignElementType.Separator:
                element.Name = "فاصل";
                element.Width = 400;
                element.Height = 8;
                element.FillColor = HeaderFill;
                break;

            case DesignElementType.QrCode:
                element.Name = "QR Code";
                element.Width = 90;
                element.Height = 90;
                if (string.IsNullOrWhiteSpace(element.Text))
                    element.Text = "QAID-DEMO";
                break;

            case DesignElementType.Barcode:
                element.Name = "باركود";
                element.Width = 180;
                element.Height = 56;
                if (string.IsNullOrWhiteSpace(element.Text))
                    element.Text = "123456789012";
                break;

            default:
                element.Name = "نص";
                element.Width = 160;
                element.Height = 28;
                element.Foreground = Ink;
                if (string.IsNullOrWhiteSpace(element.Text))
                    element.Text = "نص تجريبي";
                break;
        }

        return element;
    }

    /// <summary>
    /// Full-bleed A4 layout mirroring SalesInvoiceCardDocumentBuilder printable area.
    /// </summary>
    public static InvoiceDesignTemplate CreateStarterTemplate(
        string name = InvoiceDesignTemplate.DefaultTemplateName,
        InvoiceDesignBrandingMode brandingMode = InvoiceDesignBrandingMode.UsePrintSettings)
    {
        const double margin = 36;
        var pageW = PaperMetrics.A4Width;
        var contentW = pageW - (margin * 2); // ≈ 721.7 DIP على A4
        var left = margin;
        var gap = 12.0;
        var cardW = (contentW - gap) / 2;

        var template = new InvoiceDesignTemplate
        {
            Name = string.IsNullOrWhiteSpace(name) ? InvoiceDesignTemplate.DefaultTemplateName : name.Trim(),
            Description = "مستوحى من طباعة فاتورة المبيعات الحالية — عرض كامل لورقة A4",
            IsDefault = true,
            IsSystemDefault = true,
            BrandingMode = brandingMode,
            SchemaVersion = InvoiceDesignTemplate.CurrentSchemaVersion,
            Page = new PageSettings
            {
                PaperSize = PaperSizeKind.A4,
                Orientation = PageOrientationKind.Portrait,
                MarginLeft = margin,
                MarginTop = 20,
                MarginRight = margin,
                MarginBottom = 20,
                PageBackground = "#FFFFFF",
                WorkspaceBackground = "#E8EEF5"
            }
        };

        // Body starts below branding header band when using print settings.
        var top = brandingMode == InvoiceDesignBrandingMode.UsePrintSettings ? 140.0 : 28.0;
        var elements = new List<DesignElement>();

        if (brandingMode == InvoiceDesignBrandingMode.Custom)
        {
            elements.Add(Create(DesignElementType.Image, "CompanyLogo", null, left, 24));
            elements[^1].Width = 72;
            elements[^1].Height = 72;
            elements.Add(Create(DesignElementType.Heading, "CompanyName", "شركة قيد للتجارة", left + 88, 28));
            elements[^1].Width = contentW - 100;
            elements[^1].FontSize = 22;
            elements.Add(Create(DesignElementType.Text, null, "بغداد — العراق | هاتف: 0770 000 0000", left + 88, 64));
            elements[^1].Width = contentW - 100;
            elements[^1].FontSize = 11;
            elements[^1].Foreground = "#546E7A";
            elements[^1].IsBold = false;
            top = 112;
        }

        // Masthead: badge | title | spacer balance
        const double badgeW = 150;
        var badge = Create(DesignElementType.Frame, "InvoiceNumberBadge", null, left, top);
        badge.Name = "شارة رقم الفاتورة";
        badge.Width = badgeW;
        badge.Height = 72;
        badge.CornerRadius = 14;
        badge.StrokeColor = Navy;
        badge.StrokeThickness = 2;
        badge.FillColor = "#FFFFFF";
        elements.Add(badge);

        var badgeCaption = Create(DesignElementType.Text, null, "رقم الفاتورة", left + 12, top + 10);
        badgeCaption.Width = badgeW - 24;
        badgeCaption.FontSize = 11;
        badgeCaption.Foreground = NavyText;
        badgeCaption.TextAlignment = DesignTextAlignment.Center;
        badgeCaption.IsBold = false;
        elements.Add(badgeCaption);

        var badgeValue = Create(DesignElementType.PlaceholderField, "InvoiceNumber", "INV-2026-0042", left + 12, top + 32);
        badgeValue.Width = badgeW - 24;
        badgeValue.FontSize = 15;
        badgeValue.Foreground = NavyText;
        badgeValue.TextAlignment = DesignTextAlignment.Center;
        badgeValue.Background = "Transparent";
        badgeValue.BorderThickness = 0;
        elements.Add(badgeValue);

        var titleW = contentW - badgeW - gap;
        var titleX = left + badgeW + gap;
        var title = Create(DesignElementType.PlaceholderField, "InvoiceType", "فاتورة مبيعات", titleX, top + 4);
        title.Width = titleW;
        title.Height = 34;
        title.FontSize = 22;
        title.Foreground = NavyText;
        title.TextAlignment = DesignTextAlignment.Center;
        title.Background = "Transparent";
        title.BorderThickness = 0;
        elements.Add(title);

        var pillW = Math.Min(260, titleW);
        var pill = Create(DesignElementType.PlaceholderField, "InvoiceDate", "2026/05/06", titleX + (titleW - pillW) / 2, top + 44);
        pill.Width = pillW;
        pill.Height = 28;
        pill.FontSize = 12;
        pill.Foreground = NavyText;
        pill.Background = TotalFill;
        pill.BorderColor = Navy;
        pill.BorderThickness = 1.4;
        pill.CornerRadius = 16;
        pill.TextAlignment = DesignTextAlignment.Center;
        elements.Add(pill);

        var divider = Create(DesignElementType.Line, null, null, left, top + 92);
        divider.Width = contentW;
        divider.Height = 3;
        divider.StrokeColor = Navy;
        divider.StrokeThickness = 2.4;
        elements.Add(divider);

        // Two equal info cards spanning full content width
        var cardsY = top + 110;
        var customerCard = Create(DesignElementType.Frame, null, null, left, cardsY);
        customerCard.Name = "بطاقة العميل";
        customerCard.Width = cardW;
        customerCard.Height = 150;
        customerCard.CornerRadius = 12;
        customerCard.StrokeColor = Navy;
        customerCard.StrokeThickness = 1.4;
        customerCard.FillColor = CardFill;
        elements.Add(customerCard);

        var custTitle = Create(DesignElementType.Subheading, null, "بيانات العميل", left + 12, cardsY + 8);
        custTitle.Width = cardW - 24;
        custTitle.FontSize = 14;
        custTitle.TextAlignment = DesignTextAlignment.Center;
        elements.Add(custTitle);
        elements.Add(MakeCardLine("CustomerName", "الاسم: مؤسسة النور", left + 14, cardsY + 42, cardW - 28));
        elements.Add(MakeCardLine("CustomerPhone", "الهاتف: 0770 000 0000", left + 14, cardsY + 72, cardW - 28));
        elements.Add(MakeCardLine("CustomerAddress", "العنوان: بغداد - الكرادة", left + 14, cardsY + 102, cardW - 28));

        var invX = left + cardW + gap;
        var invoiceCard = Create(DesignElementType.Frame, null, null, invX, cardsY);
        invoiceCard.Name = "بطاقة الفاتورة";
        invoiceCard.Width = cardW;
        invoiceCard.Height = 150;
        invoiceCard.CornerRadius = 12;
        invoiceCard.StrokeColor = Navy;
        invoiceCard.StrokeThickness = 1.4;
        invoiceCard.FillColor = CardFill;
        elements.Add(invoiceCard);

        var invTitle = Create(DesignElementType.Subheading, null, "بيانات الفاتورة", invX + 12, cardsY + 8);
        invTitle.Width = cardW - 24;
        invTitle.FontSize = 14;
        invTitle.TextAlignment = DesignTextAlignment.Center;
        elements.Add(invTitle);
        elements.Add(MakeCardLine("InvoiceNumber", "رقم الفاتورة: INV-2026-0042", invX + 14, cardsY + 42, cardW - 28));
        elements.Add(MakeCardLine("InvoiceDate", "التاريخ: 2026/05/06", invX + 14, cardsY + 72, cardW - 28));
        elements.Add(MakeCardLine("EmployeeName", "المندوب: أحمد المحاسبي", invX + 14, cardsY + 102, cardW - 28));

        var itemsHeading = Create(DesignElementType.Subheading, null, "بنود الفاتورة", left, cardsY + 166);
        itemsHeading.Width = contentW;
        itemsHeading.FontSize = 15;
        elements.Add(itemsHeading);

        // Full-width items table
        var table = Create(DesignElementType.ItemsTable, "ItemsTable", null, left, cardsY + 200);
        table.Width = contentW;
        table.Height = 280;
        table.Columns =
        [
            new() { Header = "ت", FieldKey = "Number", Width = 40, Alignment = DesignTextAlignment.Center },
            new() { Header = "الوصف", FieldKey = "Description", Width = 260, Alignment = DesignTextAlignment.Right },
            new() { Header = "الكمية", FieldKey = "Quantity", Width = 70, Alignment = DesignTextAlignment.Center },
            new() { Header = "سعر الوحدة", FieldKey = "Price", Width = 110, Alignment = DesignTextAlignment.Center },
            new() { Header = "خصم %", FieldKey = "Discount", Width = 70, Alignment = DesignTextAlignment.Center },
            new() { Header = "الإجمالي", FieldKey = "LineTotal", Width = 120, Alignment = DesignTextAlignment.Center },
        ];
        elements.Add(table);

        var afterTable = cardsY + 500;

        // Notes (left half) + totals (right half)
        var noteBox = Create(DesignElementType.MultilineText, "Notes",
            "شكراً لتعاملكم معنا — بيانات تجريبية للمعاينة فقط.", left, afterTable);
        noteBox.Name = "ملاحظة";
        noteBox.Width = cardW;
        noteBox.Height = 170;
        noteBox.Background = NoteFill;
        noteBox.BorderColor = NoteBorder;
        noteBox.BorderThickness = 1.2;
        noteBox.CornerRadius = 10;
        noteBox.Padding = 10;
        noteBox.FontSize = 12;
        noteBox.Foreground = Ink;
        elements.Add(noteBox);

        var totalsX = invX;
        var totalsW = cardW;
        elements.Add(MakeTotal("Subtotal", "المجموع الفرعي: 250,000", totalsX, afterTable, totalsW));
        elements.Add(MakeTotal("DiscountTotal", "إجمالي الخصم: 10,000", totalsX, afterTable + 32, totalsW));
        elements.Add(MakeTotal("Tax", "الضريبة: 12,000", totalsX, afterTable + 64, totalsW));
        var grand = MakeTotal("GrandTotal", "المبلغ النهائي: 252,000", totalsX, afterTable + 96, totalsW);
        grand.Background = TotalFill;
        grand.BorderColor = Navy;
        grand.BorderThickness = 1.4;
        grand.CornerRadius = 8;
        grand.FontSize = 14;
        elements.Add(grand);
        elements.Add(MakeTotal("PaidAmount", "المبلغ المدفوع: 200,000", totalsX, afterTable + 134, totalsW));
        var remain = MakeTotal("RemainingAmount", "المبلغ المتبقي: 52,000", totalsX, afterTable + 166, totalsW);
        remain.Foreground = Remain;
        remain.BorderColor = "#8E2424";
        remain.BorderThickness = 1.2;
        remain.CornerRadius = 8;
        elements.Add(remain);

        // Signatures across full width
        var sigY = afterTable + 210;
        var sigW = 180.0;
        var sigGap = (contentW - sigW * 2) / 3;

        var sigLine1 = Create(DesignElementType.Line, null, null, left + sigGap, sigY);
        sigLine1.Width = sigW;
        sigLine1.Height = 2;
        sigLine1.StrokeColor = "#8A9BAD";
        elements.Add(sigLine1);
        var sig1 = Create(DesignElementType.Text, null, "توقيع المستلم", left + sigGap, sigY + 8);
        sig1.Width = sigW;
        sig1.FontSize = 11;
        sig1.Foreground = "#546E7A";
        sig1.TextAlignment = DesignTextAlignment.Center;
        sig1.IsBold = false;
        elements.Add(sig1);

        var sig2X = left + sigGap * 2 + sigW;
        var sigLine2 = Create(DesignElementType.Line, null, null, sig2X, sigY);
        sigLine2.Width = sigW;
        sigLine2.Height = 2;
        sigLine2.StrokeColor = "#8A9BAD";
        elements.Add(sigLine2);
        var sig2 = Create(DesignElementType.Text, null, "توقيع المحاسب", sig2X, sigY + 8);
        sig2.Width = sigW;
        sig2.FontSize = 11;
        sig2.Foreground = "#546E7A";
        sig2.TextAlignment = DesignTextAlignment.Center;
        sig2.IsBold = false;
        elements.Add(sig2);

        for (var i = 0; i < elements.Count; i++)
            elements[i].ZIndex = i;

        template.Elements = elements;

        if (brandingMode == InvoiceDesignBrandingMode.UsePrintSettings)
            PrintBrandingDesignBridge.ApplyBrandingBands(template);

        return template;
    }

    public static List<TableColumnDefinition> CreateDefaultColumns() =>
    [
        new() { Header = "ت", FieldKey = "Number", Width = 40, Alignment = DesignTextAlignment.Center },
        new() { Header = "الوصف", FieldKey = "Description", Width = 260, Alignment = DesignTextAlignment.Right },
        new() { Header = "الكمية", FieldKey = "Quantity", Width = 70, Alignment = DesignTextAlignment.Center },
        new() { Header = "سعر الوحدة", FieldKey = "Price", Width = 110, Alignment = DesignTextAlignment.Center },
        new() { Header = "خصم %", FieldKey = "Discount", Width = 70, Alignment = DesignTextAlignment.Center },
        new() { Header = "الإجمالي", FieldKey = "LineTotal", Width = 120, Alignment = DesignTextAlignment.Center },
    ];

    private static DesignElement MakeCardLine(string fieldKey, string text, double x, double y, double width = 230)
    {
        var el = Create(DesignElementType.PlaceholderField, fieldKey, text, x, y);
        el.Width = width;
        el.FontSize = 12;
        el.Foreground = Ink;
        el.Background = "Transparent";
        el.BorderThickness = 0;
        return el;
    }

    private static DesignElement MakeTotal(string fieldKey, string text, double x, double y, double width = 245)
    {
        var el = Create(DesignElementType.TotalsField, fieldKey, text, x, y);
        el.Width = width;
        el.Height = 28;
        el.FontSize = 12;
        el.Padding = 4;
        return el;
    }

    private static string ResolveFieldTitle(string? fieldKey) => fieldKey switch
    {
        "CompanyName" => "اسم الشركة",
        "CompanyLogo" => "شعار الشركة",
        "InvoiceNumber" => "رقم الفاتورة",
        "InvoiceDate" => "تاريخ الفاتورة",
        "InvoiceType" => "نوع الفاتورة",
        "EmployeeName" => "اسم الموظف",
        "Currency" => "العملة",
        "Notes" => "ملاحظات الفاتورة",
        "CustomerName" => "اسم العميل",
        "CustomerPhone" => "هاتف العميل",
        "CustomerAddress" => "عنوان العميل",
        "Subtotal" => "المجموع الفرعي",
        "DiscountTotal" => "إجمالي الخصم",
        "Tax" => "الضريبة",
        "GrandTotal" => "المبلغ النهائي",
        "PaidAmount" => "المبلغ المدفوع",
        "RemainingAmount" => "المبلغ المتبقي",
        "ItemsTable" => "جدول البنود",
        _ => "حقل"
    };
}
