using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using AlMuhasib.UI.Models.InvoiceDesign;
using AlMuhasib.UI.Services.InvoiceDesign;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AlMuhasib.UI.ViewModels.InvoiceDesign;

public partial class DesignElementViewModel : ObservableObject
{
    public DesignElement Model { get; }

    private bool _syncingColumns;

    public DesignElementViewModel(DesignElement model)
    {
        Model = model;
        Columns.CollectionChanged += OnColumnsChanged;
        SyncColumnsFromModel();
    }

    public string Id => Model.Id;
    public DesignElementType Type => Model.Type;

    [ObservableProperty] private bool _isSelected;

    public string Name
    {
        get => Model.Name;
        set { if (Model.Name != value) { Model.Name = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public double X
    {
        get => Model.X;
        set { if (Math.Abs(Model.X - value) > 0.01) { Model.X = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public double Y
    {
        get => Model.Y;
        set { if (Math.Abs(Model.Y - value) > 0.01) { Model.Y = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public double Width
    {
        get => Model.Width;
        set { if (Math.Abs(Model.Width - value) > 0.01) { Model.Width = Math.Max(4, value); OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public double Height
    {
        get => Model.Height;
        set { if (Math.Abs(Model.Height - value) > 0.01) { Model.Height = Math.Max(4, value); OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public double Rotation
    {
        get => Model.Rotation;
        set { if (Math.Abs(Model.Rotation - value) > 0.01) { Model.Rotation = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public double Opacity
    {
        get => Model.Opacity;
        set { if (Math.Abs(Model.Opacity - value) > 0.001) { Model.Opacity = Math.Clamp(value, 0, 1); OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public int ZIndex
    {
        get => Model.ZIndex;
        set { if (Model.ZIndex != value) { Model.ZIndex = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public bool IsLocked
    {
        get => Model.IsLocked;
        set { if (Model.IsLocked != value) { Model.IsLocked = value; OnPropertyChanged(); } }
    }

    public string Text
    {
        get => Model.Text;
        set { if (Model.Text != value) { Model.Text = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public string? FieldKey
    {
        get => Model.FieldKey;
        set { if (Model.FieldKey != value) { Model.FieldKey = value; OnPropertyChanged(); } }
    }

    public string FontFamily
    {
        get => Model.FontFamily;
        set { if (Model.FontFamily != value) { Model.FontFamily = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public double FontSize
    {
        get => Model.FontSize;
        set { if (Math.Abs(Model.FontSize - value) > 0.01) { Model.FontSize = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public bool IsBold
    {
        get => Model.IsBold;
        set { if (Model.IsBold != value) { Model.IsBold = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public bool IsItalic
    {
        get => Model.IsItalic;
        set { if (Model.IsItalic != value) { Model.IsItalic = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public string Foreground
    {
        get => Model.Foreground;
        set { if (Model.Foreground != value) { Model.Foreground = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public string Background
    {
        get => Model.Background;
        set { if (Model.Background != value) { Model.Background = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public string BorderColor
    {
        get => Model.BorderColor;
        set { if (Model.BorderColor != value) { Model.BorderColor = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public double BorderThickness
    {
        get => Model.BorderThickness;
        set { if (Math.Abs(Model.BorderThickness - value) > 0.01) { Model.BorderThickness = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public double CornerRadius
    {
        get => Model.CornerRadius;
        set { if (Math.Abs(Model.CornerRadius - value) > 0.01) { Model.CornerRadius = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public double Padding
    {
        get => Model.Padding;
        set { if (Math.Abs(Model.Padding - value) > 0.01) { Model.Padding = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public DesignTextAlignment TextAlignment
    {
        get => Model.TextAlignment;
        set { if (Model.TextAlignment != value) { Model.TextAlignment = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public DesignFlowDirection FlowDirection
    {
        get => Model.FlowDirection;
        set { if (Model.FlowDirection != value) { Model.FlowDirection = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public string? ImageData
    {
        get => Model.ImageData;
        set { if (Model.ImageData != value) { Model.ImageData = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public ImageStretchKind ImageStretch
    {
        get => Model.ImageStretch;
        set { if (Model.ImageStretch != value) { Model.ImageStretch = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public double StrokeThickness
    {
        get => Model.StrokeThickness;
        set { if (Math.Abs(Model.StrokeThickness - value) > 0.01) { Model.StrokeThickness = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public string StrokeColor
    {
        get => Model.StrokeColor;
        set { if (Model.StrokeColor != value) { Model.StrokeColor = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public string FillColor
    {
        get => Model.FillColor;
        set { if (Model.FillColor != value) { Model.FillColor = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public string HeaderBackground
    {
        get => Model.HeaderBackground;
        set { if (Model.HeaderBackground != value) { Model.HeaderBackground = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public string HeaderForeground
    {
        get => Model.HeaderForeground;
        set { if (Model.HeaderForeground != value) { Model.HeaderForeground = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public string AlternatingRowBackground
    {
        get => Model.AlternatingRowBackground;
        set { if (Model.AlternatingRowBackground != value) { Model.AlternatingRowBackground = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public string RowBackground
    {
        get => Model.RowBackground;
        set { if (Model.RowBackground != value) { Model.RowBackground = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public string TableBorderColor
    {
        get => Model.TableBorderColor;
        set { if (Model.TableBorderColor != value) { Model.TableBorderColor = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public double TableBorderThickness
    {
        get => Model.TableBorderThickness;
        set { if (Math.Abs(Model.TableBorderThickness - value) > 0.01) { Model.TableBorderThickness = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public double HeaderFontSize
    {
        get => Model.HeaderFontSize;
        set { if (Math.Abs(Model.HeaderFontSize - value) > 0.01) { Model.HeaderFontSize = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public double CellFontSize
    {
        get => Model.CellFontSize;
        set { if (Math.Abs(Model.CellFontSize - value) > 0.01) { Model.CellFontSize = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public int PreviewRowCount
    {
        get => Model.PreviewRowCount;
        set { if (Model.PreviewRowCount != value) { Model.PreviewRowCount = Math.Clamp(value, 1, 20); OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public bool ShowTableHeader
    {
        get => Model.ShowTableHeader;
        set { if (Model.ShowTableHeader != value) { Model.ShowTableHeader = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public string CellForeground
    {
        get => Model.CellForeground;
        set { if (Model.CellForeground != value) { Model.CellForeground = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public bool ShowVerticalGrid
    {
        get => Model.ShowVerticalGrid;
        set { if (Model.ShowVerticalGrid != value) { Model.ShowVerticalGrid = value; OnPropertyChanged(); NotifyGeometryChanged(); } }
    }

    public string TableStyleId
    {
        get => Model.TableStyleId;
        set { if (Model.TableStyleId != value) { Model.TableStyleId = value; OnPropertyChanged(); } }
    }

    public ObservableCollection<TableColumnDefinition> Columns { get; } = [];

    public bool IsTextLike => Type is DesignElementType.Text or DesignElementType.Heading
        or DesignElementType.Subheading or DesignElementType.MultilineText
        or DesignElementType.PlaceholderField or DesignElementType.TotalsField
        or DesignElementType.QrCode or DesignElementType.Barcode;

    public bool IsTable => Type == DesignElementType.ItemsTable;
    public bool IsImage => Type == DesignElementType.Image;
    public bool IsShape => Type is DesignElementType.Line or DesignElementType.Rectangle
        or DesignElementType.Ellipse or DesignElementType.Frame or DesignElementType.Separator;

    public string TypeDisplayName => Type switch
    {
        DesignElementType.Text => "نص",
        DesignElementType.Heading => "عنوان رئيسي",
        DesignElementType.Subheading => "عنوان فرعي",
        DesignElementType.MultilineText => "نص متعدد الأسطر",
        DesignElementType.PlaceholderField => "حقل بيانات",
        DesignElementType.ItemsTable => "جدول البنود",
        DesignElementType.TotalsField => "إجمالي",
        DesignElementType.Image => "صورة",
        DesignElementType.Line => "خط",
        DesignElementType.Rectangle => "مستطيل",
        DesignElementType.Ellipse => "دائرة",
        DesignElementType.Frame => "إطار",
        DesignElementType.Separator => "فاصل",
        DesignElementType.QrCode => "QR Code",
        DesignElementType.Barcode => "باركود",
        _ => "عنصر"
    };

    public event EventHandler? Changed;

    public void NotifyGeometryChanged() => Changed?.Invoke(this, EventArgs.Empty);

    public void SyncColumnsFromModel()
    {
        _syncingColumns = true;
        foreach (var col in Columns)
            col.PropertyChanged -= OnColumnPropertyChanged;
        Columns.Clear();
        foreach (var col in Model.Columns)
        {
            HookColumn(col);
            Columns.Add(col);
        }
        _syncingColumns = false;
    }

    public void SyncColumnsToModel()
    {
        Model.Columns = Columns.ToList();
        NotifyGeometryChanged();
    }

    private void OnColumnsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
        {
            foreach (TableColumnDefinition col in e.OldItems)
                col.PropertyChanged -= OnColumnPropertyChanged;
        }

        if (e.NewItems is not null)
        {
            foreach (TableColumnDefinition col in e.NewItems)
                HookColumn(col);
        }

        // Column add/remove/reorder is committed by the designer commands.
    }

    private void HookColumn(TableColumnDefinition col)
    {
        col.PropertyChanged -= OnColumnPropertyChanged;
        col.PropertyChanged += OnColumnPropertyChanged;
    }

    private void OnColumnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_syncingColumns)
            return;

        if (e.PropertyName == nameof(TableColumnDefinition.FieldKey) && sender is TableColumnDefinition column)
        {
            _syncingColumns = true;
            InvoiceTableFields.ApplyFieldDefaults(column);
            _syncingColumns = false;
        }

        SyncColumnsToModel();
    }

    public void RaiseAll()
    {
        OnPropertyChanged(string.Empty);
        NotifyGeometryChanged();
    }
}
