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
                TableStyleCatalog.Apply(element, TableStyleCatalog.CurrentPrint);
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
    /// Default designed template that mirrors the current sales-invoice card print.
    /// </summary>
    public static InvoiceDesignTemplate CreateStarterTemplate(
        string name = InvoiceDesignTemplate.DefaultTemplateName,
        InvoiceDesignBrandingMode brandingMode = InvoiceDesignBrandingMode.UsePrintSettings)
    {
        const double margin = 36;
        var pageW = PaperMetrics.A4Width;
        var pageH = PaperMetrics.A4Height;
        var contentW = pageW - (margin * 2);
        var left = margin;
        var gap = 10.0;
        var cardW = (contentW - gap) / 2;

        var template = new InvoiceDesignTemplate
        {
            Name = string.IsNullOrWhiteSpace(name) ? InvoiceDesignTemplate.DefaultTemplateName : name.Trim(),
            Description = "مطابق لطباعة فاتورة المبيعات الحالية — يمكن تعديله بعد الإنشاء",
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

        var top = brandingMode == InvoiceDesignBrandingMode.UsePrintSettings
            ? PrintBrandingDesignBridge.EstimateHeaderHeight() + 6
            : 28.0;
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

        const double badgeW = 150;
        var badge = Create(DesignElementType.Frame, "InvoiceNumberBadge", null, left + contentW - badgeW, top);
        badge.Name = "شارة رقم الفاتورة";
        badge.Width = badgeW;
        badge.Height = 68;
        badge.CornerRadius = 14;
        badge.StrokeColor = Navy;
        badge.StrokeThickness = 2;
        badge.FillColor = "#FFFFFF";
        elements.Add(badge);

        var badgeCaption = Create(DesignElementType.Text, null, "رقم الفاتورة", left + contentW - badgeW + 8, top + 8);
        badgeCaption.Width = badgeW - 16;
        badgeCaption.FontSize = 11;
        badgeCaption.Foreground = NavyText;
        badgeCaption.TextAlignment = DesignTextAlignment.Center;
        badgeCaption.IsBold = true;
        elements.Add(badgeCaption);

        var badgeValue = Create(DesignElementType.PlaceholderField, "InvoiceNumber", "INV-2026-0042", left + contentW - badgeW + 8, top + 30);
        badgeValue.Width = badgeW - 16;
        badgeValue.Height = 28;
        badgeValue.FontSize = 16;
        badgeValue.Foreground = NavyText;
        badgeValue.TextAlignment = DesignTextAlignment.Center;
        badgeValue.Background = "Transparent";
        badgeValue.BorderThickness = 0;
        elements.Add(badgeValue);

        var titleW = contentW - (badgeW * 2) - 20;
        var titleX = left + badgeW + 10;
        var title = Create(DesignElementType.PlaceholderField, "InvoiceType", "فاتورة مبيعات", titleX, top + 2);
        title.Width = titleW;
        title.Height = 32;
        title.FontSize = 22;
        title.Foreground = NavyText;
        title.TextAlignment = DesignTextAlignment.Center;
        title.Background = "Transparent";
        title.BorderThickness = 0;
        elements.Add(title);

        var pillW = Math.Min(240, titleW);
        var pill = Create(DesignElementType.PlaceholderField, "InvoiceDate", DateTime.Today.ToString("yyyy/MM/dd"), titleX + (titleW - pillW) / 2, top + 38);
        pill.Width = pillW;
        pill.Height = 28;
        pill.FontSize = 12.5;
        pill.Foreground = NavyText;
        pill.Background = TotalFill;
        pill.BorderColor = Navy;
        pill.BorderThickness = 1.4;
        pill.CornerRadius = 16;
        pill.TextAlignment = DesignTextAlignment.Center;
        elements.Add(pill);

        var divider = Create(DesignElementType.Line, null, null, left, top + 80);
        divider.Width = contentW;
        divider.Height = 3;
        divider.StrokeColor = Navy;
        divider.StrokeThickness = 2.4;
        elements.Add(divider);

        var cardsY = top + 96;
        const double cardH = 158;
        var customerCard = Create(DesignElementType.Frame, null, null, left + cardW + gap, cardsY);
        customerCard.Name = "بطاقة العميل";
        customerCard.Width = cardW;
        customerCard.Height = cardH;
        customerCard.CornerRadius = 12;
        customerCard.StrokeColor = Navy;
        customerCard.StrokeThickness = 1.4;
        customerCard.FillColor = CardFill;
        elements.Add(customerCard);

        var custTitle = Create(DesignElementType.Subheading, null, "بيانات العميل", left + cardW + gap + 12, cardsY + 8);
        custTitle.Width = cardW - 24;
        custTitle.FontSize = 14;
        custTitle.TextAlignment = DesignTextAlignment.Center;
        elements.Add(custTitle);
        var custLine = Create(DesignElementType.Line, null, null, left + cardW + gap + 28, cardsY + 34);
        custLine.Width = cardW - 56;
        custLine.Height = 2;
        custLine.StrokeColor = Navy;
        custLine.StrokeThickness = 1.6;
        elements.Add(custLine);
        elements.Add(MakeCardLine("CustomerName", "الاسم: مؤسسة النور", left + cardW + gap + 14, cardsY + 46, cardW - 28));
        elements.Add(MakeCardLine("CustomerPhone", "الهاتف: 0770 000 0000", left + cardW + gap + 14, cardsY + 74, cardW - 28));
        elements.Add(MakeCardLine("CustomerAddress", "العنوان: بغداد - الكرادة", left + cardW + gap + 14, cardsY + 102, cardW - 28));

        var invoiceCard = Create(DesignElementType.Frame, null, null, left, cardsY);
        invoiceCard.Name = "بطاقة الفاتورة";
        invoiceCard.Width = cardW;
        invoiceCard.Height = cardH;
        invoiceCard.CornerRadius = 12;
        invoiceCard.StrokeColor = Navy;
        invoiceCard.StrokeThickness = 1.4;
        invoiceCard.FillColor = CardFill;
        elements.Add(invoiceCard);

        var invTitle = Create(DesignElementType.Subheading, null, "بيانات الفاتورة", left + 12, cardsY + 8);
        invTitle.Width = cardW - 24;
        invTitle.FontSize = 14;
        invTitle.TextAlignment = DesignTextAlignment.Center;
        elements.Add(invTitle);
        var invLine = Create(DesignElementType.Line, null, null, left + 28, cardsY + 34);
        invLine.Width = cardW - 56;
        invLine.Height = 2;
        invLine.StrokeColor = Navy;
        invLine.StrokeThickness = 1.6;
        elements.Add(invLine);
        elements.Add(MakeCardLine("InvoiceNumber", "رقم الفاتورة: INV-2026-0042", left + 14, cardsY + 46, cardW - 28));
        elements.Add(MakeCardLine("InvoiceDate", "التاريخ: 2026/05/06", left + 14, cardsY + 74, cardW - 28));
        elements.Add(MakeCardLine("PaymentMethod", "طريقة الدفع: نقدي", left + 14, cardsY + 102, cardW - 28));
        elements.Add(MakeCardLine("EmployeeName", "المندوب: أحمد المحاسبي", left + 14, cardsY + 122, cardW - 28));

        var itemsHeading = Create(DesignElementType.Subheading, null, "بنود الفاتورة", left, cardsY + cardH + 12);
        itemsHeading.Width = contentW;
        itemsHeading.FontSize = 15;
        itemsHeading.Foreground = NavyText;
        elements.Add(itemsHeading);

        var table = Create(DesignElementType.ItemsTable, "ItemsTable", null, left, cardsY + cardH + 40);
        table.Width = contentW;
        table.Height = 210;
        table.Columns = CreateDefaultColumns();
        TableStyleCatalog.Apply(table, TableStyleCatalog.CurrentPrint);
        elements.Add(table);

        var afterTable = table.Y + table.Height + 12;

        var noteBox = Create(DesignElementType.MultilineText, "Notes",
            "ملاحظة: شكراً لتعاملكم معنا — بيانات تجريبية للمعاينة فقط.", left, afterTable);
        noteBox.Name = "ملاحظة";
        noteBox.Width = contentW;
        noteBox.Height = 48;
        noteBox.Background = NoteFill;
        noteBox.BorderColor = NoteBorder;
        noteBox.BorderThickness = 1.3;
        noteBox.CornerRadius = 10;
        noteBox.Padding = 10;
        noteBox.FontSize = 12;
        noteBox.Foreground = Ink;
        elements.Add(noteBox);

        var totalsY = afterTable + 58;
        var extras = Create(DesignElementType.Frame, null, null, left, totalsY);
        extras.Name = "بطاقة المبالغ";
        extras.Width = contentW;
        extras.Height = 78;
        extras.CornerRadius = 12;
        extras.StrokeColor = Navy;
        extras.StrokeThickness = 1.3;
        extras.FillColor = "#FFFFFF";
        elements.Add(extras);
        elements.Add(MakeTotal("Subtotal", "المجموع الفرعي: 250,000 د.ع", left + 12, totalsY + 8, contentW - 24));
        elements.Add(MakeTotal("DiscountTotal", "الخصم: 10,000 د.ع", left + 12, totalsY + 32, contentW - 24));
        elements.Add(MakeTotal("Tax", "الضريبة: 12,000 د.ع", left + 12, totalsY + 54, contentW - 24));

        var pillsY = totalsY + 88;
        var pillGap = 10.0;
        var amountPillW = (contentW - pillGap) / 2;
        var grand = MakeTotal("GrandTotal", "الإجمالي المستحق: 252,000 د.ع", left + amountPillW + pillGap, pillsY, amountPillW);
        grand.Height = 42;
        grand.Background = TotalFill;
        grand.BorderColor = Navy;
        grand.BorderThickness = 1.3;
        grand.CornerRadius = 12;
        grand.FontSize = 14;
        grand.TextAlignment = DesignTextAlignment.Center;
        elements.Add(grand);
        var remain = MakeTotal("RemainingAmount", "المتبقي: 52,000 د.ع", left, pillsY, amountPillW);
        remain.Height = 42;
        remain.Foreground = Remain;
        remain.Background = "#FFFFFF";
        remain.BorderColor = "#8E2424";
        remain.BorderThickness = 1.6;
        remain.CornerRadius = 12;
        remain.FontSize = 14;
        remain.TextAlignment = DesignTextAlignment.Center;
        elements.Add(remain);

        var barcode = Create(DesignElementType.Barcode, "SalesBarcode", "INV-2026-0042", left, pillsY + 52);
        barcode.Name = "باركود الفاتورة";
        barcode.Width = Math.Min(contentW * 0.5, 260);
        barcode.Height = 46;
        elements.Add(barcode);

        var sigY = pillsY + 108;
        var sigW = (contentW - 12) / 2;
        elements.Add(MakeSignatureBox("توقيع المستلم", left + sigW + 12, sigY, sigW));
        elements.Add(MakeSignatureLabel("توقيع المستلم", left + sigW + 12, sigY + 10, sigW));
        elements.Add(MakeSignatureBox("توقيع البائع", left, sigY, sigW));
        elements.Add(MakeSignatureLabel("توقيع البائع", left, sigY + 10, sigW));

        var footerReserve = brandingMode == InvoiceDesignBrandingMode.UsePrintSettings
            ? PrintBrandingDesignBridge.EstimateFooterHeight() + 8
            : 24;
        var maxBottom = pageH - footerReserve;
        var overflow = (sigY + 96) - maxBottom;
        if (overflow > 0)
        {
            var shrink = Math.Min(overflow, Math.Max(0, table.Height - 140));
            table.Height -= shrink;
            foreach (var el in elements.Where(e => e.Y > table.Y + 1 && e != table))
                el.Y -= shrink;
        }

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
        el.Height = 22;
        el.FontSize = 12;
        el.Padding = 4;
        el.Foreground = Ink;
        return el;
    }

    private static DesignElement MakeSignatureBox(string name, double x, double y, double width)
    {
        var box = Create(DesignElementType.Frame, "SignatureBox", null, x, y);
        box.Name = name;
        box.Width = width;
        box.Height = 96;
        box.CornerRadius = 12;
        box.StrokeColor = Navy;
        box.StrokeThickness = 1.35;
        box.StrokeDashArray = "5,3.2";
        box.FillColor = "Transparent";
        return box;
    }

    private static DesignElement MakeSignatureLabel(string text, double x, double y, double width)
    {
        var label = Create(DesignElementType.Text, null, text, x, y);
        label.Width = width;
        label.FontSize = 13;
        label.Foreground = NavyText;
        label.TextAlignment = DesignTextAlignment.Center;
        label.IsBold = true;
        return label;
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
        "PaymentMethod" => "طريقة الدفع",
        "WarehouseName" => "المخزن",
        "SalesBarcode" => "باركود الفاتورة",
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
