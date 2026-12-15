using System.Text.Json;
using System.Text.Json.Serialization;
using AlMuhasib.UI.Models.InvoiceDesign;

namespace AlMuhasib.UI.Services.InvoiceDesign;

/// <summary>
/// Snapshot-based undo/redo for invoice design documents.
/// </summary>
public sealed class DesignHistoryStack
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly Stack<string> _undo = new();
    private readonly Stack<string> _redo = new();
    private string? _current;
    private const int MaxDepth = 80;

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        _current = null;
    }

    public void Initialize(InvoiceDesignTemplate template)
    {
        Clear();
        _current = Serialize(template);
    }

    public void Commit(InvoiceDesignTemplate template)
    {
        var snapshot = Serialize(template);
        if (snapshot == _current)
            return;

        if (_current is not null)
        {
            _undo.Push(_current);
            while (_undo.Count > MaxDepth)
            {
                var trimmed = _undo.Reverse().Skip(1).Reverse().ToArray();
                _undo.Clear();
                foreach (var s in trimmed)
                    _undo.Push(s);
            }
        }

        _current = snapshot;
        _redo.Clear();
    }

    public InvoiceDesignTemplate? Undo(InvoiceDesignTemplate current)
    {
        if (!CanUndo)
            return null;

        _redo.Push(Serialize(current));
        _current = _undo.Pop();
        return Deserialize(_current);
    }

    public InvoiceDesignTemplate? Redo(InvoiceDesignTemplate current)
    {
        if (!CanRedo)
            return null;

        _undo.Push(Serialize(current));
        _current = _redo.Pop();
        return Deserialize(_current);
    }

    private static string Serialize(InvoiceDesignTemplate template)
    {
        var clone = new InvoiceDesignTemplate
        {
            Id = template.Id,
            Name = template.Name,
            Description = template.Description,
            IsDefault = template.IsDefault,
            IsSystemDefault = template.IsSystemDefault,
            CreatedAt = template.CreatedAt,
            ModifiedAt = template.ModifiedAt,
            SchemaVersion = template.SchemaVersion,
            BrandingMode = template.BrandingMode,
            Page = template.Page.Clone(),
            Elements = template.Elements.Select(e => e.Clone(newId: false)).ToList(),
            ThumbnailFileName = template.ThumbnailFileName
        };
        return JsonSerializer.Serialize(clone, JsonOptions);
    }

    private static InvoiceDesignTemplate Deserialize(string json) =>
        JsonSerializer.Deserialize<InvoiceDesignTemplate>(json, JsonOptions)
        ?? throw new InvalidOperationException("تعذر استعادة حالة التصميم.");
}
