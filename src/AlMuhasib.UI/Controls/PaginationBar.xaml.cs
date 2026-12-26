using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using AlMuhasib.UI.Services;

namespace AlMuhasib.UI.Controls;

public partial class PaginationBar
{
    public static readonly DependencyProperty ShowFirstLastButtonsProperty =
        DependencyProperty.Register(
            nameof(ShowFirstLastButtons),
            typeof(bool),
            typeof(PaginationBar),
            new PropertyMetadata(true));

    public static readonly DependencyProperty PaginationTextProperty =
        DependencyProperty.Register(nameof(PaginationText), typeof(string), typeof(PaginationBar));

    public static readonly DependencyProperty TotalCountProperty =
        DependencyProperty.Register(nameof(TotalCount), typeof(int), typeof(PaginationBar));

    public static readonly DependencyProperty TotalRecordsProperty =
        DependencyProperty.Register(nameof(TotalRecords), typeof(int), typeof(PaginationBar));

    public static readonly DependencyProperty CurrentPageProperty =
        DependencyProperty.Register(nameof(CurrentPage), typeof(int), typeof(PaginationBar), new PropertyMetadata(1));

    public static readonly DependencyProperty TotalPagesProperty =
        DependencyProperty.Register(nameof(TotalPages), typeof(int), typeof(PaginationBar), new PropertyMetadata(1));

    public static readonly DependencyProperty PageSizeProperty =
        DependencyProperty.Register(nameof(PageSize), typeof(int), typeof(PaginationBar), new PropertyMetadata(20));

    public static readonly DependencyProperty FirstPageCommandProperty =
        DependencyProperty.Register(nameof(FirstPageCommand), typeof(ICommand), typeof(PaginationBar));

    public static readonly DependencyProperty PreviousPageCommandProperty =
        DependencyProperty.Register(nameof(PreviousPageCommand), typeof(ICommand), typeof(PaginationBar));

    public static readonly DependencyProperty NextPageCommandProperty =
        DependencyProperty.Register(nameof(NextPageCommand), typeof(ICommand), typeof(PaginationBar));

    public static readonly DependencyProperty LastPageCommandProperty =
        DependencyProperty.Register(nameof(LastPageCommand), typeof(ICommand), typeof(PaginationBar));

    public static readonly DependencyProperty GoToPageCommandProperty =
        DependencyProperty.Register(nameof(GoToPageCommand), typeof(ICommand), typeof(PaginationBar));

    public bool ShowFirstLastButtons
    {
        get => (bool)GetValue(ShowFirstLastButtonsProperty);
        set => SetValue(ShowFirstLastButtonsProperty, value);
    }

    public string? PaginationText
    {
        get => (string?)GetValue(PaginationTextProperty);
        set => SetValue(PaginationTextProperty, value);
    }

    public int TotalCount
    {
        get => (int)GetValue(TotalCountProperty);
        set => SetValue(TotalCountProperty, value);
    }

    public int TotalRecords
    {
        get => (int)GetValue(TotalRecordsProperty);
        set => SetValue(TotalRecordsProperty, value);
    }

    public int CurrentPage
    {
        get => (int)GetValue(CurrentPageProperty);
        set => SetValue(CurrentPageProperty, value);
    }

    public int TotalPages
    {
        get => (int)GetValue(TotalPagesProperty);
        set => SetValue(TotalPagesProperty, value);
    }

    public int PageSize
    {
        get => (int)GetValue(PageSizeProperty);
        set => SetValue(PageSizeProperty, value);
    }

    public ICommand? FirstPageCommand
    {
        get => (ICommand?)GetValue(FirstPageCommandProperty);
        set => SetValue(FirstPageCommandProperty, value);
    }

    public ICommand? PreviousPageCommand
    {
        get => (ICommand?)GetValue(PreviousPageCommandProperty);
        set => SetValue(PreviousPageCommandProperty, value);
    }

    public ICommand? NextPageCommand
    {
        get => (ICommand?)GetValue(NextPageCommandProperty);
        set => SetValue(NextPageCommandProperty, value);
    }

    public ICommand? LastPageCommand
    {
        get => (ICommand?)GetValue(LastPageCommandProperty);
        set => SetValue(LastPageCommandProperty, value);
    }

    public ICommand? GoToPageCommand
    {
        get => (ICommand?)GetValue(GoToPageCommandProperty);
        set => SetValue(GoToPageCommandProperty, value);
    }

    public ObservableCollection<PaginationPageSlot> PageSlots { get; } = [];

    public PaginationBar()
    {
        InitializeComponent();
        BindFromDataContext(PaginationTextProperty, nameof(PaginationText));
        BindFromDataContext(TotalCountProperty, nameof(TotalCount));
        BindFromDataContext(TotalRecordsProperty, nameof(TotalRecords));
        BindFromDataContext(CurrentPageProperty, nameof(CurrentPage));
        BindFromDataContext(TotalPagesProperty, nameof(TotalPages));
        BindFromDataContext(PageSizeProperty, nameof(PageSize));
        BindFromDataContext(FirstPageCommandProperty, nameof(FirstPageCommand));
        BindFromDataContext(PreviousPageCommandProperty, nameof(PreviousPageCommand));
        BindFromDataContext(NextPageCommandProperty, nameof(NextPageCommand));
        BindFromDataContext(LastPageCommandProperty, nameof(LastPageCommand));
        BindFromDataContext(GoToPageCommandProperty, nameof(GoToPageCommand));
        RefreshPageSlots();
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == CurrentPageProperty || e.Property == TotalPagesProperty)
            RefreshPageSlots();
    }

    private void OnPageNumberClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: not null } element)
            return;

        int page;
        try
        {
            page = Convert.ToInt32(element.Tag);
        }
        catch (Exception)
        {
            return;
        }

        var total = Math.Max(1, TotalPages);
        page = Math.Clamp(page, 1, total);
        if (page == CurrentPage)
            return;

        if (GoToPageCommand is { } command && command.CanExecute(page))
            command.Execute(page);
    }

    private void RefreshPageSlots()
    {
        var slots = PaginationHelper.BuildVisiblePages(CurrentPage, TotalPages);
        PageSlots.Clear();
        foreach (var page in slots)
        {
            PageSlots.Add(new PaginationPageSlot
            {
                Page = page,
                IsEllipsis = page is null,
                IsCurrent = page == CurrentPage
            });
        }
    }

    private void BindFromDataContext(DependencyProperty property, string path) =>
        SetBinding(property, new Binding(path));
}
