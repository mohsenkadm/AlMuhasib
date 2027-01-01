using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AlMuhasib.UI.Models.InvoiceDesign;

public sealed class TableColumnDefinition : INotifyPropertyChanged
{
    private string _id = Guid.NewGuid().ToString("N");
    private string _header = string.Empty;
    private string _fieldKey = string.Empty;
    private double _width = 80;
    private DesignTextAlignment _alignment = DesignTextAlignment.Center;
    private bool _isVisible = true;

    public string Id
    {
        get => _id;
        set => SetField(ref _id, value);
    }

    public string Header
    {
        get => _header;
        set => SetField(ref _header, value ?? string.Empty);
    }

    public string FieldKey
    {
        get => _fieldKey;
        set => SetField(ref _fieldKey, value ?? string.Empty);
    }

    public double Width
    {
        get => _width;
        set => SetField(ref _width, value);
    }

    public DesignTextAlignment Alignment
    {
        get => _alignment;
        set => SetField(ref _alignment, value);
    }

    public bool IsVisible
    {
        get => _isVisible;
        set => SetField(ref _isVisible, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public TableColumnDefinition Clone() => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        Header = Header,
        FieldKey = FieldKey,
        Width = Width,
        Alignment = Alignment,
        IsVisible = IsVisible
    };

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
