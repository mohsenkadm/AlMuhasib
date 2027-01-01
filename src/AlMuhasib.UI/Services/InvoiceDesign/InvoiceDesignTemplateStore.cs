using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using AlMuhasib.UI.Models.InvoiceDesign;

namespace AlMuhasib.UI.Services.InvoiceDesign;

public sealed class InvoiceDesignTemplateStore : IInvoiceDesignTemplateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object _sync = new();
    private readonly string _indexPath;
    private readonly string _thumbsFolder;
    private readonly InvoiceDesignThumbnailService _thumbnails = new();

    public string StorageFolder { get; }

    public InvoiceDesignTemplateStore()
    {
        StorageFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AlMuhasib",
            "InvoiceDesignTemplates");
        Directory.CreateDirectory(StorageFolder);
        _thumbsFolder = Path.Combine(StorageFolder, "thumbnails");
        Directory.CreateDirectory(_thumbsFolder);
        _indexPath = Path.Combine(StorageFolder, "index.json");
        EnsureSeed();
    }

    public IReadOnlyList<InvoiceDesignTemplateInfo> List()
    {
        lock (_sync)
        {
            return LoadIndex()
                .OrderByDescending(x => x.IsDefault)
                .ThenByDescending(x => x.ModifiedAt)
                .ToList();
        }
    }

    public InvoiceDesignTemplate? Load(string id)
    {
        lock (_sync)
        {
            return LoadUnlocked(id);
        }
    }

    public InvoiceDesignTemplate Save(InvoiceDesignTemplate template, byte[]? thumbnailPng = null)
    {
        ArgumentNullException.ThrowIfNull(template);

        if (string.IsNullOrWhiteSpace(template.Name))
            throw new InvalidOperationException("اسم القالب مطلوب.");

        if (!Validate(template, out var error))
            throw new InvalidOperationException(error);

        lock (_sync)
        {
            template.ModifiedAt = DateTime.UtcNow;
            if (template.CreatedAt == default)
                template.CreatedAt = DateTime.UtcNow;
            template.SchemaVersion = InvoiceDesignTemplate.CurrentSchemaVersion;

            thumbnailPng ??= SafeRenderThumbnail(template);
            if (thumbnailPng is { Length: > 0 })
            {
                var fileName = $"{Sanitize(template.Id)}.png";
                File.WriteAllBytes(Path.Combine(_thumbsFolder, fileName), thumbnailPng);
                template.ThumbnailFileName = fileName;
            }

            var json = JsonSerializer.Serialize(template, JsonOptions);
            File.WriteAllText(FilePath(template.Id), json);

            var index = LoadIndex();
            var existing = index.FirstOrDefault(x => x.Id == template.Id);
            var info = ToInfo(template);

            if (existing is null)
                index.Add(info);
            else
            {
                existing.Name = info.Name;
                existing.Description = info.Description;
                existing.IsDefault = info.IsDefault;
                existing.IsSystemDefault = info.IsSystemDefault;
                existing.ModifiedAt = info.ModifiedAt;
                existing.ElementCount = info.ElementCount;
                existing.PaperSize = info.PaperSize;
                existing.Orientation = info.Orientation;
                existing.ThumbnailFileName = info.ThumbnailFileName;
            }

            if (template.IsDefault)
            {
                foreach (var item in index.Where(x => x.Id != template.Id))
                    item.IsDefault = false;
            }

            SaveIndex(index);
            return template;
        }
    }

    public InvoiceDesignTemplate CreateNew(string name, string? description = null, bool fromStarter = true)
    {
        var template = fromStarter
            ? DesignElementFactory.CreateStarterTemplate(name)
            : new InvoiceDesignTemplate { Name = name };

        template.Id = Guid.NewGuid().ToString("N");
        template.Name = string.IsNullOrWhiteSpace(name) ? "قالب جديد" : name.Trim();
        template.Description = description ?? template.Description;
        template.IsSystemDefault = false;
        template.IsDefault = !List().Any();
        return Save(template);
    }

    public InvoiceDesignTemplate Duplicate(string id, string? newName = null)
    {
        var source = Load(id) ?? throw new InvalidOperationException("القالب غير موجود.");
        var copy = source.Clone(newName);
        return Save(copy);
    }

    public bool Rename(string id, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName))
            return false;

        var template = Load(id);
        if (template is null)
            return false;

        template.Name = newName.Trim();
        Save(template);
        return true;
    }

    public bool Delete(string id, out string? error)
    {
        lock (_sync)
        {
            var index = LoadIndex();
            var item = index.FirstOrDefault(x => x.Id == id);
            if (item is null)
            {
                error = "القالب غير موجود.";
                return false;
            }

            if (index.Count <= 1)
            {
                error = "لا يمكن حذف القالب الوحيد. أنشئ قالباً آخر قبل الحذف.";
                return false;
            }

            if (item.IsSystemDefault && index.Count(x => x.IsSystemDefault) <= 1 && item.IsDefault)
            {
                // Allow deleting system default only when other templates exist; promote another as default.
            }

            index.Remove(item);
            var path = FilePath(id);
            if (File.Exists(path))
                File.Delete(path);

            if (!string.IsNullOrWhiteSpace(item.ThumbnailFileName))
            {
                var thumb = Path.Combine(_thumbsFolder, item.ThumbnailFileName);
                if (File.Exists(thumb))
                    File.Delete(thumb);
            }

            if (item.IsDefault && index.Count > 0)
            {
                index[0].IsDefault = true;
                var def = LoadUnlocked(index[0].Id);
                if (def is not null)
                {
                    def.IsDefault = true;
                    File.WriteAllText(FilePath(def.Id), JsonSerializer.Serialize(def, JsonOptions));
                }
            }

            SaveIndex(index);
            error = null;
            return true;
        }
    }

    public bool SetDefault(string id)
    {
        var template = Load(id);
        if (template is null)
            return false;

        template.IsDefault = true;
        Save(template);
        return true;
    }

    public InvoiceDesignTemplate? GetDefault()
    {
        var def = List().FirstOrDefault(x => x.IsDefault) ?? List().FirstOrDefault();
        return def is null ? null : Load(def.Id);
    }

    public string? GetThumbnailPath(string? thumbnailFileName)
    {
        if (string.IsNullOrWhiteSpace(thumbnailFileName))
            return null;
        var path = Path.Combine(_thumbsFolder, thumbnailFileName);
        return File.Exists(path) ? path : null;
    }

    private void EnsureSeed()
    {
        lock (_sync)
        {
            var index = LoadIndex();
            if (index.Count > 0)
            {
                // Upgrade the seeded system default to the sales-card layout (schema v2)
                // only when the user has not customized it (CreatedAt ≈ ModifiedAt).
                var dirty = false;
                foreach (var info in index.ToList())
                {
                    var t = LoadUnlocked(info.Id);
                    if (t is null) continue;

                    var isSystem = t.IsSystemDefault ||
                                   string.Equals(t.Name, InvoiceDesignTemplate.DefaultTemplateName, StringComparison.Ordinal) ||
                                   string.Equals(t.Name, "القالب الافتراضي", StringComparison.Ordinal);
                    var untouched = Math.Abs((t.ModifiedAt - t.CreatedAt).TotalSeconds) < 3;
                    // Refresh the seeded default to the current sales-print layout.
                    if (isSystem && t.SchemaVersion < InvoiceDesignTemplate.CurrentSchemaVersion && untouched)
                    {
                        var upgraded = DesignElementFactory.CreateStarterTemplate(
                            InvoiceDesignTemplate.DefaultTemplateName,
                            InvoiceDesignBrandingMode.UsePrintSettings);
                        upgraded.Id = t.Id;
                        upgraded.IsDefault = t.IsDefault || info.IsDefault;
                        upgraded.IsSystemDefault = true;
                        upgraded.CreatedAt = t.CreatedAt;
                        SaveUnlocked(upgraded);
                        t = upgraded;
                        dirty = true;
                    }
                    else if (isSystem && t.SchemaVersion < InvoiceDesignTemplate.CurrentSchemaVersion)
                    {
                        t.SchemaVersion = InvoiceDesignTemplate.CurrentSchemaVersion;
                        SaveUnlocked(t);
                        dirty = true;
                    }

                    if (info.ElementCount == 0 ||
                        string.IsNullOrWhiteSpace(info.ThumbnailFileName) ||
                        dirty)
                    {
                        if (string.IsNullOrWhiteSpace(t.ThumbnailFileName))
                        {
                            var png = SafeRenderThumbnail(t);
                            if (png is { Length: > 0 })
                            {
                                var fileName = $"{Sanitize(t.Id)}.png";
                                File.WriteAllBytes(Path.Combine(_thumbsFolder, fileName), png);
                                t.ThumbnailFileName = fileName;
                                File.WriteAllText(FilePath(t.Id), JsonSerializer.Serialize(t, JsonOptions));
                            }
                        }

                        var refreshed = ToInfo(t);
                        info.Name = refreshed.Name;
                        info.Description = refreshed.Description;
                        info.PaperSize = refreshed.PaperSize;
                        info.Orientation = refreshed.Orientation;
                        info.ThumbnailFileName = refreshed.ThumbnailFileName;
                        info.ElementCount = refreshed.ElementCount;
                        info.IsSystemDefault = refreshed.IsSystemDefault;
                        info.ModifiedAt = refreshed.ModifiedAt;
                        dirty = true;
                    }
                }

                if (dirty)
                    SaveIndex(index);
                return;
            }

            var starter = DesignElementFactory.CreateStarterTemplate();
            starter.IsDefault = true;
            starter.IsSystemDefault = true;
            var thumb = SafeRenderThumbnail(starter);
            if (thumb is { Length: > 0 })
            {
                var fileName = $"{Sanitize(starter.Id)}.png";
                File.WriteAllBytes(Path.Combine(_thumbsFolder, fileName), thumb);
                starter.ThumbnailFileName = fileName;
            }

            File.WriteAllText(FilePath(starter.Id), JsonSerializer.Serialize(starter, JsonOptions));
            SaveIndex([ToInfo(starter)]);
        }
    }

    private byte[]? SafeRenderThumbnail(InvoiceDesignTemplate template)
    {
        try
        {
            // Must run on STA / UI thread when called from WPF; fall back silently.
            if (System.Windows.Application.Current?.Dispatcher is { } dispatcher &&
                !dispatcher.CheckAccess())
            {
                return dispatcher.Invoke(() => _thumbnails.RenderPng(template));
            }

            return _thumbnails.RenderPng(template);
        }
        catch
        {
            return null;
        }
    }

    private static InvoiceDesignTemplateInfo ToInfo(InvoiceDesignTemplate template) => new()
    {
        Id = template.Id,
        Name = template.Name.Trim(),
        Description = template.Description ?? string.Empty,
        IsDefault = template.IsDefault,
        IsSystemDefault = template.IsSystemDefault ||
                          string.Equals(template.Name, InvoiceDesignTemplate.DefaultTemplateName, StringComparison.Ordinal),
        ModifiedAt = template.ModifiedAt,
        ElementCount = template.Elements.Count,
        PaperSize = template.Page.PaperSize,
        Orientation = template.Page.Orientation,
        ThumbnailFileName = template.ThumbnailFileName
    };

    private List<InvoiceDesignTemplateInfo> LoadIndex()
    {
        if (!File.Exists(_indexPath))
            return [];

        try
        {
            var json = File.ReadAllText(_indexPath);
            return JsonSerializer.Deserialize<List<InvoiceDesignTemplateInfo>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private void SaveIndex(List<InvoiceDesignTemplateInfo> index) =>
        File.WriteAllText(_indexPath, JsonSerializer.Serialize(index, JsonOptions));

    private string FilePath(string id) => Path.Combine(StorageFolder, $"{Sanitize(id)}.json");

    private InvoiceDesignTemplate? LoadUnlocked(string id)
    {
        var path = FilePath(id);
        if (!File.Exists(path))
            return null;
        try
        {
            var template = JsonSerializer.Deserialize<InvoiceDesignTemplate>(File.ReadAllText(path), JsonOptions);
            if (template is null || !Validate(template, out _))
                return null;
            return template;
        }
        catch
        {
            return null;
        }
    }

    private void SaveUnlocked(InvoiceDesignTemplate template)
    {
        template.ModifiedAt = DateTime.UtcNow;
        template.SchemaVersion = InvoiceDesignTemplate.CurrentSchemaVersion;
        File.WriteAllText(FilePath(template.Id), JsonSerializer.Serialize(template, JsonOptions));
    }

    private static string Sanitize(string key) =>
        string.Concat(key.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    public static bool Validate(InvoiceDesignTemplate template, out string error)
    {
        if (template.Elements is null)
        {
            error = "قائمة العناصر غير صالحة.";
            return false;
        }

        if (template.Page is null)
        {
            error = "إعدادات الصفحة غير صالحة.";
            return false;
        }

        if (template.Page.GetWidth() < 100 || template.Page.GetHeight() < 100)
        {
            error = "أبعاد الصفحة غير صالحة.";
            return false;
        }

        foreach (var el in template.Elements)
        {
            if (string.IsNullOrWhiteSpace(el.Id))
            {
                error = "عنصر بدون معرف.";
                return false;
            }

            if (el.Width <= 0 || el.Height <= 0)
            {
                error = $"أبعاد العنصر '{el.Name}' غير صالحة.";
                return false;
            }

            if (el.Opacity is < 0 or > 1)
                el.Opacity = Math.Clamp(el.Opacity, 0, 1);
        }

        error = string.Empty;
        return true;
    }
}
