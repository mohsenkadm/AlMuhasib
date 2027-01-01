using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Models.InvoiceDesign;
using AlMuhasib.UI.Services.InvoiceDesign;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace AlMuhasib.UI.ViewModels.InvoiceDesign;

public partial class InvoiceTemplateDesignerViewModel : ViewModelBase
{
    private readonly IInvoiceDesignTemplateStore _store;
    private readonly InvoiceDesignExportService _exportService;
    private readonly DesignHistoryStack _history = new();
    private IInvoiceDesignStudioService? _studio;
    private bool _suppressHistory;
    private bool _isDirty;
    private bool _skipAutoLoad;

    public InvoiceTemplateDesignerViewModel(
        IInvoiceDesignTemplateStore store,
        InvoiceDesignExportService exportService,
        ICurrentUserService currentUserService)
    {
        _store = store;
        _exportService = exportService;
        PageTitle = "مصمم قوالب فواتير المبيعات";
        LoadPermissions(currentUserService, "InvoiceTemplateDesigner");
        LibraryCategories = new ObservableCollection<ElementLibraryCategory>(ElementLibraryCatalog.Create());
        PaperSizeOptions = Enum.GetValues<PaperSizeKind>();
        OrientationOptions = Enum.GetValues<PageOrientationKind>();
        FontOptions = ["Cairo", "Segoe UI", "Tahoma", "Arial", "Times New Roman"];
        TableStylePresets = new ObservableCollection<TableStylePreset>(TableStyleCatalog.All);
    }

    /// <summary>Called when the designer is hosted inside the fullscreen studio window.</summary>
    public void AttachStudio(IInvoiceDesignStudioService studio)
    {
        _studio = studio;
        _skipAutoLoad = true;
        IsStudioHosted = true;
    }

    [ObservableProperty] private bool _isStudioHosted;

    public ObservableCollection<DesignElementViewModel> Elements { get; } = [];
    public ObservableCollection<DesignElementViewModel> SelectedElements { get; } = [];
    public ObservableCollection<ElementLibraryCategory> LibraryCategories { get; }
    public PaperSizeKind[] PaperSizeOptions { get; }
    public PageOrientationKind[] OrientationOptions { get; }
    public InvoiceDesignBrandingMode[] BrandingModeOptions { get; } =
        Enum.GetValues<InvoiceDesignBrandingMode>();
    public string[] FontOptions { get; }
    public ObservableCollection<TableStylePreset> TableStylePresets { get; }

    public override bool HasUnsavedChanges => _isDirty;
    public override bool SupportsSaveBeforeLeave => true;
    public override Task<bool> SavePendingChangesAsync() => Task.FromResult(SaveInternal());

    [ObservableProperty] private InvoiceDesignTemplate? _currentTemplate;
    [ObservableProperty] private string _templateName = "قالب جديد";
    [ObservableProperty] private string _saveStatus = "جاهز";
    [ObservableProperty] private double _zoom = 1.0;
    [ObservableProperty] private bool _showGrid = true;
    [ObservableProperty] private bool _snapEnabled = true;
    [ObservableProperty] private bool _showAlignmentGuides = true;
    [ObservableProperty] private DesignElementViewModel? _selectedElement;
    [ObservableProperty] private string _propertiesTab = "Position";
    [ObservableProperty] private bool _isLibraryVisible = true;
    [ObservableProperty] private bool _isPropertiesVisible = true;
    [ObservableProperty] private string _statusText = "اسحب عنصراً من المكتبة إلى الورقة";
    [ObservableProperty] private int _elementCount;
    [ObservableProperty] private bool _canUndo;
    [ObservableProperty] private bool _canRedo;
    [ObservableProperty] private PaperSizeKind _paperSize = PaperSizeKind.A4;
    [ObservableProperty] private PageOrientationKind _orientation = PageOrientationKind.Portrait;
    [ObservableProperty] private double _pageWidth = PaperMetrics.A4Width;
    [ObservableProperty] private double _pageHeight = PaperMetrics.A4Height;
    [ObservableProperty] private string _pageBackground = "#FFFFFF";
    [ObservableProperty] private double _marginLeft = 28;
    [ObservableProperty] private double _marginTop = 28;
    [ObservableProperty] private double _marginRight = 28;
    [ObservableProperty] private double _marginBottom = 28;
    [ObservableProperty] private bool _showPrintMargins = true;
    [ObservableProperty] private string _workspaceBackground = "#E8EEF5";
    [ObservableProperty] private InvoiceDesignBrandingMode _brandingMode = InvoiceDesignBrandingMode.UsePrintSettings;
    [ObservableProperty] private string _brandingModeHint =
        "الهيدر والفوتر يؤخذان من إعدادات الطباعة المثبتة.";
    [ObservableProperty] private FrameworkElement? _printVisual;

    public override async Task InitializeAsync()
    {
        if (_skipAutoLoad || CurrentTemplate is not null)
            return;

        await Task.Run(() =>
        {
            var template = _store.GetDefault()
                           ?? _store.CreateNew(InvoiceDesignTemplate.DefaultTemplateName);
            Application.Current.Dispatcher.Invoke(() => LoadTemplate(template));
        });
    }

    [RelayCommand]
    private void BackToGallery()
    {
        if (_studio is null)
            return;
        if (!ConfirmDiscardIfDirty())
            return;
        MarkChangesHandled();
        _studio.ShowGallery();
    }

    public void LoadTemplate(InvoiceDesignTemplate template)
    {
        if (template.BrandingMode == InvoiceDesignBrandingMode.UsePrintSettings)
            PrintBrandingDesignBridge.ApplyBrandingBands(template);
        else
            PrintBrandingDesignBridge.StripBrandingBands(template);

        CurrentTemplate = template;
        TemplateName = template.Name;
        _suppressHistory = true;
        BrandingMode = template.BrandingMode;
        UpdateBrandingHint();
        _suppressHistory = false;
        ApplyPageFromTemplate(template.Page);

        foreach (var el in Elements)
            el.Changed -= OnElementChanged;
        Elements.Clear();
        SelectedElements.Clear();
        SelectedElement = null;

        foreach (var model in template.Elements.OrderBy(e => e.ZIndex))
            AttachElement(new DesignElementViewModel(model));

        ElementCount = Elements.Count;
        _history.Initialize(CaptureDocument());
        SetDirty(false);
        RefreshHistoryFlags();
        StatusText = $"تم فتح القالب: {template.Name}";
    }

    partial void OnBrandingModeChanged(InvoiceDesignBrandingMode value)
    {
        if (_suppressHistory || CurrentTemplate is null)
            return;

        UpdateBrandingHint();
        var doc = CaptureDocument();
        doc.BrandingMode = value;

        if (value == InvoiceDesignBrandingMode.UsePrintSettings)
        {
            // Remove free-form company header pieces the user may have added; inject settings bands.
            doc.Elements = doc.Elements
                .Where(e => e.FieldKey is not ("CompanyLogo" or "CompanyName") &&
                            !PrintBrandingDesignBridge.IsBrandingBand(e))
                .ToList();
            PrintBrandingDesignBridge.ApplyBrandingBands(doc);
        }
        else
        {
            PrintBrandingDesignBridge.StripBrandingBands(doc);
        }

        CurrentTemplate.BrandingMode = value;
        CurrentTemplate.Elements = doc.Elements;
        ReloadElementsFrom(CurrentTemplate);
        CommitHistory();
        SetDirty(true);
    }

    private void UpdateBrandingHint()
    {
        BrandingModeHint = BrandingMode == InvoiceDesignBrandingMode.UsePrintSettings
            ? "الهيدر والفوتر يؤخذان من إعدادات الطباعة (شعار/نص الشركة المثبت). يمكنك تعديل باقي الفاتورة بحرية."
            : "تخصيص يدوي: أضف الشعار والعناوين والتذييل من مكتبة العناصر كما تريد.";
    }

    private void ReloadElementsFrom(InvoiceDesignTemplate template)
    {
        foreach (var el in Elements)
            el.Changed -= OnElementChanged;
        Elements.Clear();
        ClearSelection();
        foreach (var model in template.Elements.OrderBy(e => e.ZIndex))
            AttachElement(new DesignElementViewModel(model));
        ElementCount = Elements.Count;
    }

    private void ApplyPageFromTemplate(PageSettings page)
    {
        _suppressHistory = true;
        PaperSize = page.PaperSize;
        Orientation = page.Orientation;
        PageWidth = page.GetWidth();
        PageHeight = page.GetHeight();
        PageBackground = page.PageBackground;
        WorkspaceBackground = page.WorkspaceBackground;
        MarginLeft = page.MarginLeft;
        MarginTop = page.MarginTop;
        MarginRight = page.MarginRight;
        MarginBottom = page.MarginBottom;
        ShowGrid = page.ShowGrid;
        SnapEnabled = page.SnapToGrid;
        ShowAlignmentGuides = page.ShowAlignmentGuides;
        ShowPrintMargins = page.ShowPrintMargins;
        _suppressHistory = false;
    }

    private DesignElementViewModel AttachElement(DesignElementViewModel vm)
    {
        vm.Changed += OnElementChanged;
        Elements.Add(vm);
        return vm;
    }

    private void OnElementChanged(object? sender, EventArgs e)
    {
        if (_suppressHistory) return;
        CommitHistory();
        SetDirty(true);
        ElementCount = Elements.Count;
    }

    private InvoiceDesignTemplate CaptureDocument()
    {
        var template = CurrentTemplate ?? new InvoiceDesignTemplate();
        template.Name = TemplateName;
        template.BrandingMode = BrandingMode;
        template.Page = BuildPageSettings();
        template.Elements = Elements.Select(e => e.Model.Clone(newId: false)).ToList();
        for (var i = 0; i < template.Elements.Count; i++)
            template.Elements[i].ZIndex = i;
        return template;
    }

    private PageSettings BuildPageSettings() => new()
    {
        PaperSize = PaperSize,
        Orientation = Orientation,
        CustomWidth = PageWidth,
        CustomHeight = PageHeight,
        PageBackground = PageBackground,
        WorkspaceBackground = WorkspaceBackground,
        MarginLeft = MarginLeft,
        MarginTop = MarginTop,
        MarginRight = MarginRight,
        MarginBottom = MarginBottom,
        ShowGrid = ShowGrid,
        SnapToGrid = SnapEnabled,
        ShowAlignmentGuides = ShowAlignmentGuides,
        ShowPrintMargins = ShowPrintMargins,
        GridSize = 10
    };

    private void CommitHistory()
    {
        if (_suppressHistory || CurrentTemplate is null) return;
        _history.Commit(CaptureDocument());
        RefreshHistoryFlags();
    }

    private void RefreshHistoryFlags()
    {
        CanUndo = _history.CanUndo;
        CanRedo = _history.CanRedo;
    }

    private void SetDirty(bool dirty)
    {
        _isDirty = dirty;
        OnPropertyChanged(nameof(HasUnsavedChanges));
        SaveStatus = dirty ? "تعديلات غير محفوظة" : "تم الحفظ";
    }

    public void MarkChangesHandled() => SetDirty(false);

    private bool DiscardChanges()
    {
        SetDirty(false);
        return true;
    }

    public bool ConfirmDiscardIfDirty()
    {
        if (!_isDirty) return true;
        var result = BeautifulMessageDialog.ShowSaveDiscardCancel(
            "يوجد تعديلات غير محفوظة على القالب. ماذا تريد أن تفعل؟",
            "تعديلات غير محفوظة");
        return result switch
        {
            UnsavedChangesDialogResult.Save => SaveInternal(),
            UnsavedChangesDialogResult.Discard => DiscardChanges(),
            _ => false
        };
    }

    partial void OnPaperSizeChanged(PaperSizeKind value) => RefreshPageSizeFromEnums();
    partial void OnOrientationChanged(PageOrientationKind value) => RefreshPageSizeFromEnums();

    private void RefreshPageSizeFromEnums()
    {
        if (_suppressHistory) return;
        var page = BuildPageSettings();
        PageWidth = page.GetWidth();
        PageHeight = page.GetHeight();
        CommitHistory();
        SetDirty(true);
    }

    partial void OnShowGridChanged(bool value)
    {
        if (_suppressHistory) return;
        CommitHistory();
        SetDirty(true);
    }

    [RelayCommand]
    private void NewTemplate()
    {
        if (!ConfirmDiscardIfDirty()) return;
        var name = AskText("اسم القالب الجديد", "قالب فاتورة جديد");
        if (name is null) return;
        var template = _store.CreateNew(name);
        LoadTemplate(template);
            BeautifulMessageDialog.ShowSuccess("تم إنشاء قالب مطابق لطباعة فاتورة المبيعات الحالية. يمكنك تعديل التصميم بعد ذلك.");
    }

    [RelayCommand]
    private void Save() => SaveInternal();

    private bool SaveInternal()
    {
        try
        {
            if (CurrentTemplate is null)
                return false;

            var doc = CaptureDocument();
            doc.Id = CurrentTemplate.Id;
            doc.IsDefault = CurrentTemplate.IsDefault;
            doc.IsSystemDefault = CurrentTemplate.IsSystemDefault;
            doc.CreatedAt = CurrentTemplate.CreatedAt;
            doc.Description = CurrentTemplate.Description;
            doc.ThumbnailFileName = CurrentTemplate.ThumbnailFileName;
            doc.BrandingMode = BrandingMode;
            CurrentTemplate = _store.Save(doc);
            TemplateName = CurrentTemplate.Name;
            SetDirty(false);
            BeautifulMessageDialog.ShowSuccess("تم حفظ القالب بنجاح.");
            return true;
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذر حفظ القالب:\n{ex.Message}");
            return false;
        }
    }

    [RelayCommand]
    private void SaveAs()
    {
        var name = AskText("حفظ باسم", $"{TemplateName} - نسخة");
        if (name is null) return;

        try
        {
            var doc = CaptureDocument();
            doc.Id = Guid.NewGuid().ToString("N");
            doc.Name = name;
            doc.IsDefault = false;
            doc.IsSystemDefault = false;
            doc.ThumbnailFileName = null;
            doc.CreatedAt = DateTime.UtcNow;
            CurrentTemplate = _store.Save(doc);
            TemplateName = CurrentTemplate.Name;
            SetDirty(false);
            BeautifulMessageDialog.ShowSuccess("تم حفظ نسخة جديدة من القالب.");
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذر الحفظ باسم:\n{ex.Message}");
        }
    }

    [RelayCommand]
    private void OpenTemplateManager()
    {
        if (!ConfirmDiscardIfDirty()) return;

        // Inside the studio: return to the card gallery instead of the old dialog.
        if (_studio is not null)
        {
            MarkChangesHandled();
            _studio.ShowGallery();
            return;
        }

        var manager = new Views.InvoiceDesign.TemplateManagerWindow(_store);
        manager.Owner = Application.Current.MainWindow;
        if (manager.ShowDialog() == true && manager.SelectedTemplateId is not null)
        {
            var template = _store.Load(manager.SelectedTemplateId);
            if (template is null)
            {
                BeautifulMessageDialog.ShowError("تعذر تحميل القالب المحدد.");
                return;
            }
            LoadTemplate(template);
        }
        else if (CurrentTemplate is not null)
        {
            // Refresh in case rename/delete happened
            var refreshed = _store.Load(CurrentTemplate.Id);
            if (refreshed is not null)
                LoadTemplate(refreshed);
            else
            {
                var fallback = _store.GetDefault()
                               ?? _store.CreateNew(InvoiceDesignTemplate.DefaultTemplateName);
                LoadTemplate(fallback);
            }
        }
    }

    [RelayCommand]
    private void Undo()
    {
        if (CurrentTemplate is null) return;
        var restored = _history.Undo(CaptureDocument());
        if (restored is null) return;
        ApplyRestored(restored);
    }

    [RelayCommand]
    private void Redo()
    {
        if (CurrentTemplate is null) return;
        var restored = _history.Redo(CaptureDocument());
        if (restored is null) return;
        ApplyRestored(restored);
    }

    private void ApplyRestored(InvoiceDesignTemplate restored)
    {
        _suppressHistory = true;
        TemplateName = restored.Name;
        ApplyPageFromTemplate(restored.Page);
        foreach (var el in Elements)
            el.Changed -= OnElementChanged;
        Elements.Clear();
        foreach (var model in restored.Elements.OrderBy(e => e.ZIndex))
            AttachElement(new DesignElementViewModel(model));
        ClearSelection();
        ElementCount = Elements.Count;
        _suppressHistory = false;
        RefreshHistoryFlags();
        SetDirty(true);
    }

    [RelayCommand]
    private void ZoomIn() => Zoom = Math.Min(2.5, Math.Round(Zoom + 0.1, 2));

    [RelayCommand]
    private void ZoomOut() => Zoom = Math.Max(0.4, Math.Round(Zoom - 0.1, 2));

    [RelayCommand]
    private void ZoomReset() => Zoom = 1.0;

    [RelayCommand]
    private void ToggleGrid() => ShowGrid = !ShowGrid;

    [RelayCommand]
    private void ToggleSnap() => SnapEnabled = !SnapEnabled;

    [RelayCommand]
    private void SelectElement(DesignElementViewModel? element)
    {
        ClearSelection();
        if (element is null) return;
        element.IsSelected = true;
        SelectedElements.Add(element);
        SelectedElement = element;
        StatusText = $"{element.TypeDisplayName} — X:{element.X:0} Y:{element.Y:0} W:{element.Width:0} H:{element.Height:0}";
    }

    [RelayCommand]
    private void ClearSelection()
    {
        foreach (var el in SelectedElements)
            el.IsSelected = false;
        SelectedElements.Clear();
        SelectedElement = null;
        StatusText = "اسحب عنصراً من المكتبة إلى الورقة";
    }

    public void SelectMany(IEnumerable<DesignElementViewModel> elements)
    {
        ClearSelection();
        foreach (var el in elements)
        {
            el.IsSelected = true;
            SelectedElements.Add(el);
        }
        SelectedElement = SelectedElements.LastOrDefault();
    }

    public DesignElementViewModel AddElementFromLibrary(ElementLibraryItem item, double x, double y)
    {
        var model = DesignElementFactory.Create(item.ElementType, item.FieldKey, item.DefaultText, x, y);
        model.ZIndex = Elements.Count;
        var vm = AttachElement(new DesignElementViewModel(model));
        ElementCount = Elements.Count;
        CommitHistory();
        SetDirty(true);
        SelectElement(vm);
        return vm;
    }

    public void NotifyElementsMoved()
    {
        CommitHistory();
        SetDirty(true);
        if (SelectedElement is not null)
            StatusText = $"{SelectedElement.TypeDisplayName} — X:{SelectedElement.X:0} Y:{SelectedElement.Y:0} W:{SelectedElement.Width:0} H:{SelectedElement.Height:0}";
    }

    [RelayCommand]
    private void DeleteSelected()
    {
        if (SelectedElements.Count == 0) return;
        foreach (var el in SelectedElements.ToList())
        {
            el.Changed -= OnElementChanged;
            Elements.Remove(el);
        }
        ClearSelection();
        ElementCount = Elements.Count;
        CommitHistory();
        SetDirty(true);
    }

    [RelayCommand]
    private void DuplicateSelected()
    {
        if (SelectedElement is null) return;
        var copy = SelectedElement.Model.Clone();
        copy.X += 16;
        copy.Y += 16;
        copy.ZIndex = Elements.Count;
        var vm = AttachElement(new DesignElementViewModel(copy));
        ElementCount = Elements.Count;
        CommitHistory();
        SetDirty(true);
        SelectElement(vm);
    }

    [RelayCommand]
    private void BringToFront()
    {
        if (SelectedElement is null) return;
        var max = Elements.Count == 0 ? 0 : Elements.Max(e => e.ZIndex);
        SelectedElement.ZIndex = max + 1;
        ReorderByZ();
        CommitHistory();
        SetDirty(true);
    }

    [RelayCommand]
    private void SendToBack()
    {
        if (SelectedElement is null) return;
        var min = Elements.Count == 0 ? 0 : Elements.Min(e => e.ZIndex);
        SelectedElement.ZIndex = min - 1;
        ReorderByZ();
        CommitHistory();
        SetDirty(true);
    }

    private void ReorderByZ()
    {
        var ordered = Elements.OrderBy(e => e.ZIndex).ToList();
        Elements.Clear();
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].ZIndex = i;
            Elements.Add(ordered[i]);
        }
    }

    public void SelectPrintSettingsBranding()
    {
        if (BrandingMode != InvoiceDesignBrandingMode.UsePrintSettings)
            BrandingMode = InvoiceDesignBrandingMode.UsePrintSettings;
    }

    public void SelectCustomBranding()
    {
        if (BrandingMode != InvoiceDesignBrandingMode.Custom)
            BrandingMode = InvoiceDesignBrandingMode.Custom;
    }

    [RelayCommand]
    private void AlignLeft()
    {
        if (TryAlignSingle(e => e.X = MarginLeft))
            return;
        AlignSelected(e => e.X = SelectedElements.Min(x => x.X));
    }

    [RelayCommand]
    private void AlignRight()
    {
        if (TryAlignSingle(e => e.X = PageWidth - MarginRight - e.Width))
            return;
        var right = SelectedElements.Max(x => x.X + x.Width);
        AlignSelected(e => e.X = right - e.Width);
    }

    [RelayCommand]
    private void AlignCenter()
    {
        if (TryAlignSingle(e => e.X = (PageWidth - e.Width) / 2))
            return;
        var center = SelectedElements.Average(x => x.X + x.Width / 2);
        AlignSelected(e => e.X = center - e.Width / 2);
    }

    private bool TryAlignSingle(Action<DesignElementViewModel> action)
    {
        if (SelectedElements.Count != 1 || SelectedElement is null || SelectedElement.IsLocked)
            return SelectedElements.Count < 2;

        action(SelectedElement);
        CommitHistory();
        SetDirty(true);
        return true;
    }

    [RelayCommand]
    private void AlignTop() => AlignSelected(e => e.Y = SelectedElements.Min(x => x.Y));

    [RelayCommand]
    private void AlignBottom()
    {
        var bottom = SelectedElements.Max(x => x.Y + x.Height);
        AlignSelected(e => e.Y = bottom - e.Height);
    }

    private void AlignSelected(Action<DesignElementViewModel> action)
    {
        if (SelectedElements.Count < 2) return;
        foreach (var el in SelectedElements.Where(e => !e.IsLocked))
            action(el);
        CommitHistory();
        SetDirty(true);
    }

    [RelayCommand]
    private void ImportImage()
    {
        if (SelectedElement is null || !SelectedElement.IsImage) return;
        var dlg = new OpenFileDialog
        {
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All|*.*",
            Title = "اختيار صورة"
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            var bytes = File.ReadAllBytes(dlg.FileName);
            var b64 = Convert.ToBase64String(bytes);
            var ext = Path.GetExtension(dlg.FileName).Trim('.').ToLowerInvariant();
            SelectedElement.ImageData = $"data:image/{ext};base64,{b64}";
            CommitHistory();
            SetDirty(true);
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذر استيراد الصورة:\n{ex.Message}");
        }
    }

    [RelayCommand]
    private void AddTableColumn()
    {
        if (SelectedElement is null || !SelectedElement.IsTable) return;
        var field = InvoiceTableFields.NextUnused(SelectedElement.Columns);
        var col = InvoiceTableFields.CreateColumn(field);
        SelectedElement.Columns.Add(col);
        SelectedElement.SyncColumnsToModel();
        CommitHistory();
        SetDirty(true);
        StatusText = $"تمت إضافة العمود وربطه بـ {field.Label}";
    }

    [RelayCommand]
    private void RemoveTableColumn(TableColumnDefinition? column)
    {
        if (SelectedElement is null || !SelectedElement.IsTable || column is null) return;
        if (SelectedElement.Columns.Count <= 1)
        {
            BeautifulMessageDialog.ShowWarning("يجب الإبقاء على عمود واحد على الأقل.");
            return;
        }
        SelectedElement.Columns.Remove(column);
        SelectedElement.SyncColumnsToModel();
        CommitHistory();
        SetDirty(true);
    }

    [RelayCommand]
    private void MoveColumnUp(TableColumnDefinition? column)
    {
        if (SelectedElement is null || column is null) return;
        var idx = SelectedElement.Columns.IndexOf(column);
        if (idx <= 0) return;
        SelectedElement.Columns.Move(idx, idx - 1);
        SelectedElement.SyncColumnsToModel();
        CommitHistory();
        SetDirty(true);
    }

    [RelayCommand]
    private void ApplyTableStyle(TableStylePreset? style)
    {
        if (SelectedElement is null || !SelectedElement.IsTable || style is null)
            return;

        TableStyleCatalog.Apply(SelectedElement.Model, style);
        SelectedElement.RaiseAll();
        CommitHistory();
        SetDirty(true);
        StatusText = $"تم تطبيق شكل الجدول: {style.Name}";
    }

    [RelayCommand]
    private void MoveColumnDown(TableColumnDefinition? column)
    {
        if (SelectedElement is null || column is null) return;
        var idx = SelectedElement.Columns.IndexOf(column);
        if (idx < 0 || idx >= SelectedElement.Columns.Count - 1) return;
        SelectedElement.Columns.Move(idx, idx + 1);
        SelectedElement.SyncColumnsToModel();
        CommitHistory();
        SetDirty(true);
    }

    [RelayCommand]
    private void Preview()
    {
        var doc = CaptureDocument();
        var preview = new Views.InvoiceDesign.DesignPreviewWindow(doc, _exportService)
        {
            Owner = Application.Current.MainWindow
        };
        preview.ShowDialog();
    }

    [RelayCommand]
    private void ExportPdf()
    {
        var dlg = new SaveFileDialog
        {
            Filter = "PDF|*.pdf",
            FileName = $"{TemplateName}.pdf",
            Title = "تصدير PDF تجريبي"
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            _exportService.SavePdf(CaptureDocument(), dlg.FileName, useDummyData: true);
            BeautifulMessageDialog.ShowSuccess("تم تصدير ملف PDF التجريبي.");
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذر تصدير PDF:\n{ex.Message}");
        }
    }

    [RelayCommand]
    private void TestPrint()
    {
        if (PrintVisual is null)
        {
            BeautifulMessageDialog.ShowWarning("تعذر تجهيز ورقة الطباعة التجريبية.");
            return;
        }

        try
        {
            if (!_exportService.TryPrint(PrintVisual, $"معاينة - {TemplateName}"))
                return;
            BeautifulMessageDialog.ShowSuccess("تم إرسال الطباعة التجريبية.");
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذر الطباعة التجريبية:\n{ex.Message}");
        }
    }

    private static string? AskText(string title, string initial)
    {
        var dialog = new Views.InvoiceDesign.SimpleInputDialog(title, initial)
        {
            Owner = Application.Current.MainWindow
        };
        return dialog.ShowDialog() == true ? dialog.ResultText : null;
    }
}
