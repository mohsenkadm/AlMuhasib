using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using AlMuhasib.Core.Documents;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Services;
using AlMuhasib.UI.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace AlMuhasib.UI.ViewModels;

public partial class ArchiveCardItem : ObservableObject
{
    public ArchiveCardItem(ArchivedDocumentListItem item) => Item = item;

    public ArchivedDocumentListItem Item { get; }

    public string Title => Item.Title;
    public string CategoryLabel => Item.CategoryLabel;
    public string OwnerLabel => Item.OwnerLabel;
    public string FileName => Item.OriginalFileName;
    public string? Description => string.IsNullOrWhiteSpace(Item.Description) ? null : Item.Description;
    public bool ShowLegacy => Item.IsLegacy;
    public bool FileMissing => Item.FileMissing;
    public string Meta =>
        $"{Item.CreatedAt.ToLocalTime():yyyy/MM/dd HH:mm}  ·  {ArchiveImageHelper.FormatSize(Item.SizeBytes)}";

    [ObservableProperty]
    private ImageSource? _thumbnail;
}

public partial class PendingArchiveFile : ObservableObject
{
    public required string SourcePath { get; init; }
    public required string FileName { get; init; }
    public bool DeleteAfterUpload { get; init; }
    public string SizeLabel { get; init; } = string.Empty;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private double _progress;

    [ObservableProperty]
    private string _status = string.Empty;
}

public sealed class ArchiveFilterChoice
{
    public ArchiveFilterChoice(DocumentCategory? category, string label)
    {
        Category = category;
        Label = label;
    }

    public DocumentCategory? Category { get; }
    public string Label { get; }
}

public sealed class OwnerFilterChoice
{
    public required DocumentOwnerKind Kind { get; init; }
    public required string Label { get; init; }
}

public partial class DocumentArchiveViewModel : ViewModelBase
{
    private readonly IDocumentArchiveService _service;
    private readonly ICurrentUserService _user;
    private DocumentArchiveQuery _query = new() { IncludeLegacyCustomerAttachments = true };
    private bool _ready;
    private int _searchGeneration;
    private CancellationTokenSource? _uploadCts;
    private ArchiveCardItem? _editing;

    public DocumentArchiveViewModel(IDocumentArchiveService service, ICurrentUserService currentUser)
    {
        _service = service;
        _user = currentUser;
        PageTitle = "أرشيف المستندات";
        PendingFiles.CollectionChanged += (_, _) => OnPropertyChanged(nameof(CanConfirmUpload));
    }

    public ObservableCollection<ArchiveCardItem> Cards { get; } = [];
    public ObservableCollection<PendingArchiveFile> PendingFiles { get; } = [];
    public ObservableCollection<ArchiveLinkOption> LinkResults { get; } = [];

    public IReadOnlyList<ArchiveFilterChoice> CategoryFilters { get; } =
    [
        new(null, "كل التصنيفات"),
        .. DocumentCategoryLabels.All.Select(c => new ArchiveFilterChoice(c, DocumentCategoryLabels.Get(c)))
    ];

    public IReadOnlyList<ArchiveFilterChoice> UploadCategories { get; } =
        DocumentCategoryLabels.All.Select(c => new ArchiveFilterChoice(c, DocumentCategoryLabels.Get(c))).ToList();

    public IReadOnlyList<OwnerFilterChoice> OwnerFilters { get; } =
    [
        new() { Kind = DocumentOwnerKind.Any, Label = "كل الجهات" },
        new() { Kind = DocumentOwnerKind.Customer, Label = "ملفات الزبائن" },
        new() { Kind = DocumentOwnerKind.Supplier, Label = "ملفات الموردين" },
        new() { Kind = DocumentOwnerKind.Invoice, Label = "الفواتير" }
    ];

    public IReadOnlyList<OwnerFilterChoice> LinkKinds { get; } =
    [
        new() { Kind = DocumentOwnerKind.Customer, Label = "زبون" },
        new() { Kind = DocumentOwnerKind.Supplier, Label = "مورد" },
        new() { Kind = DocumentOwnerKind.Invoice, Label = "فاتورة" }
    ];

    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private ArchiveFilterChoice? _selectedCategoryFilter;
    [ObservableProperty] private OwnerFilterChoice? _selectedOwnerFilter;
    [ObservableProperty] private string _countText = string.Empty;
    [ObservableProperty] private string _resultNote = string.Empty;
    [ObservableProperty] private bool _showEmpty;
    [ObservableProperty] private string _scopeTitle = string.Empty;
    [ObservableProperty] private string _scopeHint = string.Empty;
    [ObservableProperty] private bool _lockOwner;
    [ObservableProperty] private bool _canManageStorage;
    [ObservableProperty] private string? _storageWarning;
    [ObservableProperty] private bool _storageConfigured;
    [ObservableProperty] private bool _isUploadOpen;
    [ObservableProperty] private bool _isUploading;
    [ObservableProperty] private bool _isDragOver;
    [ObservableProperty] private string _uploadDescription = string.Empty;
    [ObservableProperty] private string _uploadStatus = string.Empty;
    [ObservableProperty] private double _uploadProgress;
    [ObservableProperty] private ArchiveFilterChoice? _selectedUploadCategory;
    [ObservableProperty] private OwnerFilterChoice? _selectedLinkKind;
    [ObservableProperty] private string _linkSearchText = string.Empty;
    [ObservableProperty] private ArchiveLinkOption? _selectedLink;
    [ObservableProperty] private bool _isSettingsOpen;
    [ObservableProperty] private string _storageRootText = string.Empty;
    [ObservableProperty] private string _maxFileSizeText = "25";
    [ObservableProperty] private bool _isEditOpen;
    [ObservableProperty] private string _editTitle = string.Empty;
    [ObservableProperty] private string _editDescription = string.Empty;
    [ObservableProperty] private ArchiveFilterChoice? _selectedEditCategory;

    public bool ShowScope => !string.IsNullOrWhiteSpace(ScopeTitle);
    public bool ShowLinkPicker => !LockOwner;
    public bool CanConfirmUpload => !IsUploading && PendingFiles.Count > 0 && (LockOwner || SelectedLink is not null);

    public override bool CanRefresh => true;
    public override Task RefreshAsync() => Search();

    public void Configure(DocumentArchiveQuery query, string? scopeTitle)
    {
        _query = query;
        ScopeTitle = scopeTitle ?? string.Empty;
        LockOwner = query.CustomerId.HasValue || query.SupplierId.HasValue || query.InvoiceId.HasValue;
        PageTitle = string.IsNullOrWhiteSpace(scopeTitle) ? "أرشيف المستندات" : scopeTitle;
        ScopeHint = query.CustomerId.HasValue
            ? "كل مستندات هذا الزبون، بما فيها مرفقات فواتيره، في مكان واحد."
            : query.SupplierId.HasValue
                ? "كل مستندات هذا المورد، بما فيها مرفقات فواتيره، في مكان واحد."
                : query.InvoiceId.HasValue
                    ? "مرفقات هذه الفاتورة. تظهر أيضاً داخل ملف الزبون أو المورد المرتبط بها."
                    : string.Empty;
        OnPropertyChanged(nameof(ShowScope));
        OnPropertyChanged(nameof(ShowLinkPicker));
        OnPropertyChanged(nameof(CanConfirmUpload));
    }

    public override async Task InitializeAsync()
    {
        SelectedCategoryFilter ??= CategoryFilters[0];
        SelectedOwnerFilter ??= OwnerFilters[0];
        SelectedUploadCategory ??= UploadCategories.Last();
        SelectedLinkKind ??= LinkKinds[0];
        LoadArchivePermissions();
        try
        {
            await ReloadSettingsAsync();
            await Search();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally
        {
            _ready = true;
        }
    }

    partial void OnSelectedCategoryFilterChanged(ArchiveFilterChoice? value)
    {
        if (_ready)
            _ = Search();
    }

    partial void OnSelectedOwnerFilterChanged(OwnerFilterChoice? value)
    {
        if (_ready && !LockOwner)
            _ = Search();
    }

    partial void OnIsUploadingChanged(bool value) => OnPropertyChanged(nameof(CanConfirmUpload));
    partial void OnSelectedLinkChanged(ArchiveLinkOption? value) => OnPropertyChanged(nameof(CanConfirmUpload));
    partial void OnLockOwnerChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowLinkPicker));
        OnPropertyChanged(nameof(CanConfirmUpload));
    }

    partial void OnScopeTitleChanged(string value) => OnPropertyChanged(nameof(ShowScope));

    [RelayCommand]
    private async Task Search()
    {
        var generation = ++_searchGeneration;
        try
        {
            IsBusy = true;
            ShowEmpty = false;
            var result = await _service.SearchAsync(BuildQuery());
            if (generation != _searchGeneration)
                return;

            Cards.Clear();
            foreach (var item in result.Items)
            {
                var card = new ArchiveCardItem(item)
                {
                    Thumbnail = ArchiveImageHelper.LoadThumbnail(item.ThumbnailPath)
                };
                Cards.Add(card);
            }

            CountText = $"{Cards.Count} مستند";
            ResultNote = result.Truncated ? "يُعرض أحدث المستندات. ضيّق البحث للوصول إلى البقية." : string.Empty;
            ShowEmpty = Cards.Count == 0;
        }
        catch (Exception ex)
        {
            if (generation != _searchGeneration)
                return;
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally
        {
            if (generation == _searchGeneration)
                IsBusy = false;
        }
    }

    [RelayCommand]
    private void OpenUpload()
    {
        if (!CanAdd)
        {
            BeautifulMessageDialog.ShowWarning("ليست لديك صلاحية إضافة مرفقات.");
            return;
        }

        if (!StorageConfigured)
        {
            BeautifulMessageDialog.ShowWarning("حدد مجلد الأرشيف المشترك قبل رفع الملفات.");
            if (CanManageStorage)
                IsSettingsOpen = true;
            return;
        }

        IsEditOpen = false;
        IsSettingsOpen = false;
        IsUploadOpen = true;
    }

    [RelayCommand]
    private void CloseUpload()
    {
        if (IsUploading)
            return;
        IsUploadOpen = false;
        IsDragOver = false;
    }

    [RelayCommand]
    private void RemovePending(PendingArchiveFile? file)
    {
        if (file is null || IsUploading)
            return;
        PendingFiles.Remove(file);
    }

    [RelayCommand]
    private void PickFiles()
    {
        var dialog = new OpenFileDialog
        {
            Title = "اختر المستندات",
            Filter = "مستندات وصور|*.pdf;*.jpg;*.jpeg;*.png;*.webp;*.bmp;*.tif;*.tiff;*.gif",
            Multiselect = true
        };
        if (dialog.ShowDialog() == true)
        {
            OpenUpload();
            if (IsUploadOpen)
                AddPendingFiles(dialog.FileNames, deleteAfter: false);
        }
    }

    [RelayCommand]
    private void CaptureCamera()
    {
        OpenUpload();
        if (!IsUploadOpen)
            return;
        var path = CameraCaptureWindow.TryCapture(Application.Current.MainWindow);
        if (!string.IsNullOrWhiteSpace(path))
            AddPendingFiles([path], deleteAfter: true);
    }

    [RelayCommand]
    private void Scan()
    {
        OpenUpload();
        if (!IsUploadOpen)
            return;
        var path = Path.Combine(Path.GetTempPath(), $"almuhasib-scan-{Guid.NewGuid():N}.jpg");
        var result = WiaScannerHelper.AcquireJpegToFile(path);
        if (result.Cancelled)
            return;
        if (!result.Success || string.IsNullOrWhiteSpace(result.FilePath))
        {
            BeautifulMessageDialog.ShowWarning(result.ErrorMessage ?? "تعذر المسح الضوئي");
            return;
        }

        AddPendingFiles([result.FilePath], deleteAfter: true);
    }

    [RelayCommand]
    private void PasteClipboard()
    {
        OpenUpload();
        if (!IsUploadOpen)
            return;
        try
        {
            var path = ArchiveImageHelper.TrySaveClipboardImage();
            if (path is null)
            {
                BeautifulMessageDialog.ShowWarning("الحافظة لا تحتوي صورة. انسخ صورة الهوية أو المستند ثم الصقها.");
                return;
            }

            AddPendingFiles([path], deleteAfter: true);
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task SearchLinks()
    {
        if (LockOwner)
            return;
        try
        {
            var kind = SelectedLinkKind?.Kind ?? DocumentOwnerKind.Customer;
            var items = await _service.SearchLinkTargetsAsync(kind, LinkSearchText, _query.OwnerScreen);
            LinkResults.Clear();
            foreach (var item in items)
                LinkResults.Add(item);
            if (LinkResults.Count == 0)
                BeautifulMessageDialog.ShowWarning("لا يوجد سجل مطابق. ابحث باسم زبون أو مورد أو رقم فاتورة موجود.");
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task ConfirmUpload()
    {
        if (!CanConfirmUpload)
        {
            BeautifulMessageDialog.ShowWarning(LockOwner
                ? "أضف ملفاً واحداً على الأقل."
                : "اختر الزبون أو المورد أو الفاتورة، ثم أضف الملفات.");
            return;
        }

        _uploadCts = new CancellationTokenSource();
        IsUploading = true;
        var ok = 0;
        var failed = 0;
        try
        {
            var files = PendingFiles.ToList();
            for (var i = 0; i < files.Count; i++)
            {
                var pending = files[i];
                UploadStatus = $"جارٍ رفع {i + 1} من {files.Count}";
                pending.Status = "جارٍ الرفع";
                try
                {
                    await UploadOneAsync(pending, _uploadCts.Token);
                    pending.Status = "تم";
                    pending.Progress = 100;
                    ok++;
                    if (pending.DeleteAfterUpload)
                        TryDeleteTemp(pending.SourcePath);
                }
                catch (OperationCanceledException)
                {
                    pending.Status = "أُلغي";
                    throw;
                }
                catch (Exception ex)
                {
                    failed++;
                    pending.Status = ex.Message;
                }

                UploadProgress = (i + 1) * 100d / files.Count;
            }
        }
        catch (OperationCanceledException)
        {
            BeautifulMessageDialog.ShowWarning("تم إلغاء الرفع.");
        }
        finally
        {
            IsUploading = false;
            _uploadCts.Dispose();
            _uploadCts = null;
        }

        if (ok > 0)
        {
            foreach (var done in PendingFiles.Where(f => f.Status == "تم").ToList())
                PendingFiles.Remove(done);
            if (failed == 0)
                IsUploadOpen = false;
            await Search();
            BeautifulMessageDialog.ShowSuccess(failed == 0
                ? $"تم حفظ {ok} مستند في الأرشيف المشترك."
                : $"تم حفظ {ok} مستند، وتعذر رفع {failed}.");
        }
        else if (failed > 0)
        {
            BeautifulMessageDialog.ShowError("تعذر رفع الملفات. راجع رسالة كل ملف.");
        }
    }

    [RelayCommand]
    private void CancelUpload() => _uploadCts?.Cancel();

    [RelayCommand]
    private void OpenSettings()
    {
        if (!CanManageStorage)
        {
            BeautifulMessageDialog.ShowWarning("تحديد مجلد الأرشيف متاح لمن يملك صلاحية تعديل الأرشيف.");
            return;
        }

        IsUploadOpen = false;
        IsEditOpen = false;
        IsSettingsOpen = true;
    }

    [RelayCommand]
    private void CloseSettings() => IsSettingsOpen = false;

    [RelayCommand]
    private void BrowseStorage()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "مجلد الأرشيف المشترك",
            Multiselect = false
        };
        if (Directory.Exists(StorageRootText))
            dialog.InitialDirectory = StorageRootText;

        var owner = Application.Current?.Windows.OfType<DocumentArchiveWindow>().FirstOrDefault(w => w.IsVisible)
                    ?? Application.Current?.MainWindow;

        bool? picked;
        try
        {
            picked = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError("تعذر فتح اختيار المجلد.\n" + ex.Message);
            return;
        }

        if (picked == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
            StorageRootText = dialog.FolderName;
    }

    [RelayCommand]
    private async Task SaveSettings()
    {
        if (!int.TryParse(MaxFileSizeText, out var maxMb))
            maxMb = DocumentArchiveFilePolicy.DefaultMaxMb;

        try
        {
            IsBusy = true;
            var settings = await _service.SaveSettingsAsync(StorageRootText, maxMb);
            ApplySettings(settings);
            IsSettingsOpen = false;
            var message = settings.IsNetworkPath
                ? "تم حفظ مجلد الأرشيف. ستستخدمه كل الحاسبات المرتبطة بقاعدة البيانات."
                : "تم حفظ المجلد.\n" + settings.Warning;
            BeautifulMessageDialog.ShowSuccess(message ?? "تم حفظ إعدادات الأرشيف.");
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Preview(ArchiveCardItem? card)
    {
        if (!TryGetReadableFile(card, out var path))
            return;
        DocumentPreviewWindow.Show(Application.Current.MainWindow, path, card!.Item.IsPdf, card.Item.Title, autoPrint: false);
    }

    [RelayCommand]
    private void PrintDocument(ArchiveCardItem? card)
    {
        if (!CanPrint)
        {
            BeautifulMessageDialog.ShowWarning("ليست لديك صلاحية الطباعة.");
            return;
        }

        if (!TryGetReadableFile(card, out var path))
            return;
        DocumentPreviewWindow.Show(Application.Current.MainWindow, path, card!.Item.IsPdf, card.Item.Title, autoPrint: true);
    }

    [RelayCommand]
    private void Download(ArchiveCardItem? card)
    {
        if (!CanExport)
        {
            BeautifulMessageDialog.ShowWarning("ليست لديك صلاحية تنزيل المستندات.");
            return;
        }

        if (!TryGetReadableFile(card, out var path))
            return;

        var dialog = new SaveFileDialog
        {
            FileName = card!.Item.OriginalFileName,
            Filter = "كل الملفات|*.*"
        };
        if (dialog.ShowDialog() != true)
            return;

        try
        {
            File.Copy(path, dialog.FileName, overwrite: true);
            BeautifulMessageDialog.ShowSuccess("تم تنزيل المستند.");
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task Replace(ArchiveCardItem? card)
    {
        if (card is null)
            return;
        if (!CanEdit)
        {
            BeautifulMessageDialog.ShowWarning("ليست لديك صلاحية استبدال المستندات.");
            return;
        }

        if (card.Item.IsLegacy)
        {
            BeautifulMessageDialog.ShowWarning("المرفق القديم المحلي يُستبدل برفع نسخة جديدة إلى الأرشيف المشترك.");
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "استبدال المستند",
            Filter = "مستندات وصور|*.pdf;*.jpg;*.jpeg;*.png;*.webp;*.bmp;*.tif;*.tiff;*.gif"
        };
        if (dialog.ShowDialog() != true)
            return;

        try
        {
            IsBusy = true;
            await using var stream = File.OpenRead(dialog.FileName);
            var progress = new Progress<double>(_ => { });
            await _service.ReplaceAsync(
                card.Item.Id,
                stream,
                stream.Length,
                Path.GetFileName(dialog.FileName),
                ArchiveImageHelper.CreateJpegThumbnail(dialog.FileName),
                progress,
                _query.OwnerScreen);
            await Search();
            BeautifulMessageDialog.ShowSuccess("تم استبدال المستند. تبقى النسخة السابقة في سجل العمليات دون ظهورها في البطاقات.");
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void BeginEdit(ArchiveCardItem? card)
    {
        if (card is null)
            return;
        if (!CanEdit)
        {
            BeautifulMessageDialog.ShowWarning("ليست لديك صلاحية تعديل بيانات المستند.");
            return;
        }

        if (card.Item.IsLegacy)
        {
            BeautifulMessageDialog.ShowWarning("المرفق القديم المحلي للعرض فقط. ارفع نسخة جديدة إلى الأرشيف إذا أردت عنواناً وتصنيفاً.");
            return;
        }

        _editing = card;
        EditTitle = card.Item.Title;
        EditDescription = card.Item.Description ?? string.Empty;
        SelectedEditCategory = UploadCategories.FirstOrDefault(c => c.Category == card.Item.Category) ?? UploadCategories.Last();
        IsUploadOpen = false;
        IsSettingsOpen = false;
        IsEditOpen = true;
    }

    [RelayCommand]
    private void CloseEdit() => IsEditOpen = false;

    [RelayCommand]
    private async Task SaveEdit()
    {
        if (_editing is null)
            return;
        try
        {
            IsBusy = true;
            await _service.UpdateMetadataAsync(
                _editing.Item.Id,
                EditTitle,
                EditDescription,
                SelectedEditCategory?.Category ?? DocumentCategory.Other,
                _query.OwnerScreen);
            IsEditOpen = false;
            await Search();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task Delete(ArchiveCardItem? card)
    {
        if (card is null)
            return;
        if (!CanDelete)
        {
            BeautifulMessageDialog.ShowWarning("ليست لديك صلاحية حذف المستندات.");
            return;
        }

        if (!BeautifulMessageDialog.ShowConfirm("هل تريد حذف هذا المستند من الأرشيف؟", "حذف مستند"))
            return;

        try
        {
            IsBusy = true;
            await _service.DeleteAsync(card.Item.Id, card.Item.IsLegacy, _query.OwnerScreen);
            await Search();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void SetDragOver(bool value) => IsDragOver = value;

    public void ReceiveDroppedFiles(string[]? files)
    {
        IsDragOver = false;
        if (files is null || files.Length == 0)
            return;
        OpenUpload();
        if (IsUploadOpen)
            AddPendingFiles(files, deleteAfter: false);
    }

    private async Task UploadOneAsync(PendingArchiveFile pending, CancellationToken cancellationToken)
    {
        var (customerId, supplierId, invoiceId) = ResolveTarget();
        await using var stream = new FileStream(pending.SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        var progress = new Progress<double>(value => pending.Progress = value);
        await _service.AddAsync(new AddArchivedDocumentRequest
        {
            CustomerId = customerId,
            SupplierId = supplierId,
            InvoiceId = invoiceId,
            Title = pending.Title,
            Description = UploadDescription,
            Category = SelectedUploadCategory?.Category ?? DocumentCategory.Other,
            OriginalFileName = pending.FileName,
            ThumbnailJpeg = ArchiveImageHelper.CreateJpegThumbnail(pending.SourcePath),
            OwnerScreen = _query.OwnerScreen
        }, stream, stream.Length, progress, cancellationToken);
    }

    private (int? CustomerId, int? SupplierId, int? InvoiceId) ResolveTarget()
    {
        if (LockOwner)
            return (_query.CustomerId, _query.SupplierId, _query.InvoiceId);

        var link = SelectedLink ?? throw new InvalidOperationException("اختر السجل الذي سيُربط به المستند.");
        if (link.InvoiceId is int)
            return (null, null, link.InvoiceId);
        return (link.CustomerId, link.SupplierId, null);
    }

    private void AddPendingFiles(IEnumerable<string> paths, bool deleteAfter)
    {
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                continue;
            try
            {
                var name = DocumentArchiveFilePolicy.SanitizeFileName(path);
                DocumentArchiveFilePolicy.RequireAllowedExtension(name);
                if (PendingFiles.Any(f => string.Equals(f.SourcePath, path, StringComparison.OrdinalIgnoreCase)))
                    continue;
                var length = new FileInfo(path).Length;
                PendingFiles.Add(new PendingArchiveFile
                {
                    SourcePath = path,
                    FileName = name,
                    DeleteAfterUpload = deleteAfter,
                    Title = Path.GetFileNameWithoutExtension(name),
                    SizeLabel = ArchiveImageHelper.FormatSize(length)
                });
            }
            catch (Exception ex)
            {
                BeautifulMessageDialog.ShowWarning($"{Path.GetFileName(path)}: {ex.Message}");
            }
        }
    }

    private DocumentArchiveQuery BuildQuery() => new()
    {
        SearchText = SearchText,
        Category = SelectedCategoryFilter?.Category,
        OwnerKind = LockOwner ? DocumentOwnerKind.Any : SelectedOwnerFilter?.Kind ?? DocumentOwnerKind.Any,
        CustomerId = _query.CustomerId,
        SupplierId = _query.SupplierId,
        InvoiceId = _query.InvoiceId,
        OwnerScreen = _query.OwnerScreen,
        IncludeLegacyCustomerAttachments = _query.IncludeLegacyCustomerAttachments || _query.CustomerId.HasValue
    };

    private async Task ReloadSettingsAsync()
    {
        var settings = await _service.GetSettingsAsync(_query.OwnerScreen);
        ApplySettings(settings);
    }

    private void ApplySettings(DocumentArchiveSettingsDto settings)
    {
        StorageConfigured = settings.IsConfigured;
        StorageWarning = settings.Warning;
        StorageRootText = settings.StorageRoot;
        MaxFileSizeText = settings.MaxFileSizeMb.ToString();
    }

    private void LoadArchivePermissions()
    {
        LoadPermissions(_user, DocumentArchiveScreens.ScreenName);
        var owner = _query.OwnerScreen;
        if (!_user.IsAdmin && !string.IsNullOrWhiteSpace(owner))
        {
            var viewOnly = _user.IsViewOnly(owner);
            CanAdd = CanAdd || ((_user.CanAdd(owner) || _user.CanEdit(owner)) && !viewOnly);
            CanEdit = CanEdit || (_user.CanEdit(owner) && !viewOnly);
            CanDelete = CanDelete || (_user.CanDelete(owner) && !viewOnly);
            CanPrint = CanPrint || _user.CanPrint(owner);
            CanExport = CanExport || _user.CanExport(owner);
        }

        CanManageStorage = _user.IsAdmin
            || (_user.CanEdit(DocumentArchiveScreens.ScreenName) && !_user.IsViewOnly(DocumentArchiveScreens.ScreenName));
    }

    private static bool TryGetReadableFile(ArchiveCardItem? card, out string path)
    {
        path = card?.Item.FullPath ?? string.Empty;
        if (card is null)
            return false;
        if (card.Item.FileMissing || string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            BeautifulMessageDialog.ShowWarning(card.Item.IsLegacy
                ? "هذا مرفق قديم محفوظ على الجهاز الذي أُضيف منه، والملف غير موجود على هذه الحاسبة."
                : "الملف غير موجود في مجلد الأرشيف المشترك.");
            return false;
        }

        return true;
    }

    private static void TryDeleteTemp(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // ملف مؤقت للتصوير أو المسح.
        }
    }
}
