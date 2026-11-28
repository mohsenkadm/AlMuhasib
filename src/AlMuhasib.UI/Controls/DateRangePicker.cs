using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using AlMuhasib.UI.Services;
using MaterialDesignThemes.Wpf;

namespace AlMuhasib.UI.Controls;

/// <summary>
/// منتقي فترة تاريخية: حقل Material معبّأ + تقويم شهرين مع تظليل النطاق.
/// الألوان ديناميكية وتتبع ThemeService فوراً.
/// </summary>
public class DateRangePicker : UserControl
{
    public static readonly DependencyProperty DateFromProperty =
        DependencyProperty.Register(
            nameof(DateFrom),
            typeof(DateTime?),
            typeof(DateRangePicker),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnCommittedDatesChanged));

    public static readonly DependencyProperty DateToProperty =
        DependencyProperty.Register(
            nameof(DateTo),
            typeof(DateTime?),
            typeof(DateRangePicker),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnCommittedDatesChanged));

    private static readonly CultureInfo ArCulture = CultureInfo.GetCultureInfo("ar-IQ");
    private static readonly string[] DayHeaders = ["ن", "ث", "ر", "خ", "ج", "س", "ح"];

    private readonly Border _fieldBorder;
    private readonly Border _underline;
    private readonly TextBlock _hintText;
    private readonly TextBlock _fromText;
    private readonly TextBlock _toText;
    private readonly TextBlock _rangeDash;
    private readonly PackIcon _calendarIcon;
    private readonly Popup _popup;
    private readonly Border _popupCard;
    private readonly Border _popupSeparator;
    private readonly TextBlock _leftMonthTitle;
    private readonly TextBlock _rightMonthTitle;
    private readonly UniformGrid _leftGrid;
    private readonly UniformGrid _rightGrid;
    private readonly TextBlock _daysSummary;
    private readonly Button _doneButton;
    private readonly Button _cancelButton;
    private readonly PackIcon _prevIcon;
    private readonly PackIcon _nextIcon;
    private readonly List<PresetChip> _presetChips = [];
    private string? _activePresetKey;

    private DateTime? _draftFrom;
    private DateTime? _draftTo;
    private DateTime? _hoverDay;
    private DateTime _leftMonth;
    private bool _selectingEnd;
    private bool _suppressClose;
    private bool _popupOpen;
    private bool _built;

    public DateTime? DateFrom
    {
        get => (DateTime?)GetValue(DateFromProperty);
        set => SetValue(DateFromProperty, value);
    }

    public DateTime? DateTo
    {
        get => (DateTime?)GetValue(DateToProperty);
        set => SetValue(DateToProperty, value);
    }

    public DateRangePicker()
    {
        FlowDirection = FlowDirection.RightToLeft;
        Focusable = true;
        MinWidth = 240;
        Height = 56;
        VerticalContentAlignment = VerticalAlignment.Stretch;

        _hintText = new TextBlock
        {
            Text = "الفترة",
            FontSize = 11,
            Margin = new Thickness(0, 0, 0, 2)
        };
        _hintText.SetResourceReference(TextBlock.ForegroundProperty, "HintForegroundBrush");

        _fromText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center
        };
        _fromText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");

        _toText = new TextBlock
        {
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center
        };
        _toText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");

        _rangeDash = new TextBlock
        {
            Text = " — ",
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center
        };
        _rangeDash.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");

        var rangePanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        rangePanel.Children.Add(_fromText);
        rangePanel.Children.Add(_rangeDash);
        rangePanel.Children.Add(_toText);

        _calendarIcon = new PackIcon
        {
            Kind = PackIconKind.Calendar,
            Width = 18,
            Height = 18,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0)
        };
        _calendarIcon.SetResourceReference(PackIcon.ForegroundProperty, "HintForegroundBrush");

        var valueRow = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(_calendarIcon, Dock.Left);
        valueRow.Children.Add(_calendarIcon);
        valueRow.Children.Add(rangePanel);

        var fieldInner = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 6, 12, 8)
        };
        fieldInner.Children.Add(_hintText);
        fieldInner.Children.Add(valueRow);

        _underline = new Border
        {
            Height = 1,
            VerticalAlignment = VerticalAlignment.Bottom,
            SnapsToDevicePixels = true
        };
        _underline.SetResourceReference(Border.BackgroundProperty, "HintForegroundBrush");

        var fieldStack = new Grid();
        fieldStack.Children.Add(fieldInner);
        fieldStack.Children.Add(_underline);

        _fieldBorder = new Border
        {
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8, 8, 0, 0),
            Cursor = Cursors.Hand,
            Child = fieldStack,
            SnapsToDevicePixels = true,
            ClipToBounds = true
        };
        // نفس خلفية حقول Material المعبأة تقريباً
        _fieldBorder.SetResourceReference(Border.BackgroundProperty, "MutedIconBackgroundBrush");
        _fieldBorder.MouseLeftButtonUp += (_, _) => TogglePopup();

        _leftMonthTitle = MakeMonthTitle();
        _rightMonthTitle = MakeMonthTitle();
        _leftGrid = MakeDayGrid();
        _rightGrid = MakeDayGrid();

        _prevIcon = new PackIcon { Kind = PackIconKind.ChevronLeft, Width = 18, Height = 18 };
        _prevIcon.SetResourceReference(PackIcon.ForegroundProperty, "PrimaryHueMidBrush");
        _nextIcon = new PackIcon { Kind = PackIconKind.ChevronRight, Width = 18, Height = 18 };
        _nextIcon.SetResourceReference(PackIcon.ForegroundProperty, "PrimaryHueMidBrush");

        var prevBtn = MakeNavButton(_prevIcon, () => ShiftMonth(-1));
        var nextBtn = MakeNavButton(_nextIcon, () => ShiftMonth(1));

        var leftHeader = new Grid { Margin = new Thickness(0, 0, 0, 8), FlowDirection = FlowDirection.LeftToRight };
        leftHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        leftHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(prevBtn, 0);
        Grid.SetColumn(_leftMonthTitle, 1);
        leftHeader.Children.Add(prevBtn);
        leftHeader.Children.Add(_leftMonthTitle);

        var rightHeader = new Grid { Margin = new Thickness(0, 0, 0, 8), FlowDirection = FlowDirection.LeftToRight };
        rightHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rightHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_rightMonthTitle, 0);
        Grid.SetColumn(nextBtn, 1);
        rightHeader.Children.Add(_rightMonthTitle);
        rightHeader.Children.Add(nextBtn);

        var leftWeek = MakeWeekHeaderRow();
        var rightWeek = MakeWeekHeaderRow();

        var leftMonthPanel = new StackPanel { Margin = new Thickness(0, 0, 20, 0) };
        leftMonthPanel.Children.Add(leftHeader);
        leftMonthPanel.Children.Add(leftWeek);
        leftMonthPanel.Children.Add(_leftGrid);

        var rightMonthPanel = new StackPanel();
        rightMonthPanel.Children.Add(rightHeader);
        rightMonthPanel.Children.Add(rightWeek);
        rightMonthPanel.Children.Add(_rightGrid);

        var monthsRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            FlowDirection = FlowDirection.LeftToRight
        };
        monthsRow.Children.Add(leftMonthPanel);
        monthsRow.Children.Add(rightMonthPanel);

        _daysSummary = new TextBlock
        {
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            FontWeight = FontWeights.Medium
        };
        _daysSummary.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");

        _cancelButton = MakeFooterButton("إلغاء", isPrimary: false);
        _cancelButton.Click += (_, _) => CancelAndClose();
        _doneButton = MakeFooterButton("تم", isPrimary: true);
        _doneButton.Click += (_, _) => CommitAndClose();

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        actions.Children.Add(_doneButton);
        actions.Children.Add(_cancelButton);

        var footer = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        DockPanel.SetDock(actions, Dock.Left);
        footer.Children.Add(actions);
        footer.Children.Add(_daysSummary);

        var presetsPanel = BuildPresetsPanel();

        _popupSeparator = new Border { Height = 1, Margin = new Thickness(0, 12, 0, 0) };
        _popupSeparator.SetResourceReference(Border.BackgroundProperty, "SubtleBorderBrush");

        var popupBody = new StackPanel();
        popupBody.Children.Add(monthsRow);
        popupBody.Children.Add(_popupSeparator);
        popupBody.Children.Add(presetsPanel);
        popupBody.Children.Add(footer);

        _popupCard = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(18, 16, 18, 14),
            Child = popupBody,
            Effect = new DropShadowEffect
            {
                BlurRadius = 24,
                ShadowDepth = 6,
                Opacity = 0.22,
                Direction = 270,
                Color = Colors.Black
            }
        };
        _popupCard.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        _popupCard.SetResourceReference(Border.BorderBrushProperty, "SubtleBorderBrush");
        _popupCard.MouseDown += (_, e) => e.Handled = true;

        _popup = new Popup
        {
            Placement = PlacementMode.Bottom,
            PlacementTarget = _fieldBorder,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            VerticalOffset = 6,
            Child = _popupCard
        };
        _popup.Closed += (_, _) =>
        {
            _popupOpen = false;
            if (!_suppressClose)
                ResetDraftFromCommitted();
            _suppressClose = false;
            UpdateFieldChrome(open: false);
        };

        var root = new Grid();
        root.Children.Add(_fieldBorder);
        root.Children.Add(_popup);
        Content = root;

        _leftMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible && _popup.IsOpen)
                _popup.IsOpen = false;
        };
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ThemeService.ThemeChanged -= OnThemeChanged;
        ThemeService.ThemeChanged += OnThemeChanged;

        if (!_built)
        {
            _built = true;
            ResetDraftFromCommitted();
            RefreshFieldText();
            RebuildCalendars();
            UpdateSummary();
        }

        ApplyThemeSurface();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ThemeService.ThemeChanged -= OnThemeChanged;
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        // فوري على خيط الواجهة دون انتظار دورة لاحقة
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(ApplyThemeSurface);
            return;
        }

        ApplyThemeSurface();
    }

    private void ApplyThemeSurface()
    {
        UpdateFieldChrome(_popupOpen);
        RefreshAllDayVisuals();
        // إعادة ربط الأزرار لأن Background المحلي قد يتجاوز DynamicResource عند التحديث
        BindFooterButton(_doneButton, isPrimary: true);
        BindFooterButton(_cancelButton, isPrimary: false);
        RefreshPresetChipStyles();
    }

    private static void OnCommittedDatesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not DateRangePicker picker || picker._popup.IsOpen) return;
        picker.ResetDraftFromCommitted();
        picker.RefreshFieldText();
        picker.RebuildCalendars();
        picker.UpdateSummary();
    }

    private void TogglePopup()
    {
        if (_popup.IsOpen)
        {
            CancelAndClose();
            return;
        }

        ResetDraftFromCommitted();
        AlignLeftMonthToDraft();
        RebuildCalendars();
        UpdateSummary();
        RefreshPresetChipStyles();
        _popupOpen = true;
        UpdateFieldChrome(open: true);
        _popup.IsOpen = true;
        Focus();
    }

    private void CancelAndClose()
    {
        _suppressClose = true;
        _popup.IsOpen = false;
        _popupOpen = false;
        ResetDraftFromCommitted();
        RefreshFieldText();
        UpdateFieldChrome(open: false);
    }

    private void CommitAndClose()
    {
        if (_draftFrom is null || _draftTo is null) return;

        var from = _draftFrom.Value.Date;
        var to = _draftTo.Value.Date;
        if (to < from) (from, to) = (to, from);

        DateFrom = from;
        DateTo = to;
        RefreshFieldText();

        _suppressClose = true;
        _popup.IsOpen = false;
        _popupOpen = false;
        UpdateFieldChrome(open: false);
    }

    private void ResetDraftFromCommitted()
    {
        _draftFrom = DateFrom?.Date;
        _draftTo = DateTo?.Date;
        _hoverDay = null;
        _selectingEnd = false;
        AlignLeftMonthToDraft();
    }

    private void AlignLeftMonthToDraft()
    {
        var anchor = _draftFrom ?? _draftTo ?? DateTime.Today;
        _leftMonth = new DateTime(anchor.Year, anchor.Month, 1);
    }

    private void ShiftMonth(int delta)
    {
        _leftMonth = _leftMonth.AddMonths(delta);
        RebuildCalendars();
    }

    private void OnDayClicked(DateTime day)
    {
        day = day.Date;

        if (!_selectingEnd || _draftFrom is null)
        {
            _draftFrom = day;
            _draftTo = null;
            _hoverDay = null;
            _selectingEnd = true;
        }
        else if (day < _draftFrom.Value)
        {
            _draftFrom = day;
            _draftTo = null;
            _hoverDay = null;
            _selectingEnd = true;
        }
        else
        {
            _draftTo = day;
            _hoverDay = null;
            _selectingEnd = false;
        }

        _activePresetKey = null;
        RebuildCalendars();
        UpdateSummary();
        RefreshFieldText(draft: true);
        RefreshPresetChipStyles();
    }

    private WrapPanel BuildPresetsPanel()
    {
        var panel = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 12, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        AddPreset(panel, "today", "اليوم", () =>
        {
            var d = DateTime.Today;
            return (d, d);
        });
        AddPreset(panel, "yesterday", "أمس", () =>
        {
            var d = DateTime.Today.AddDays(-1);
            return (d, d);
        });
        AddPreset(panel, "last7", "آخر 7 أيام", () =>
        {
            var to = DateTime.Today;
            return (to.AddDays(-6), to);
        });
        AddPreset(panel, "last30", "آخر 30 يوماً", () =>
        {
            var to = DateTime.Today;
            return (to.AddDays(-29), to);
        });
        AddPreset(panel, "thisMonth", "هذا الشهر", () =>
        {
            var to = DateTime.Today;
            var from = new DateTime(to.Year, to.Month, 1);
            return (from, to);
        });
        AddPreset(panel, "lastMonth", "الشهر الماضي", () =>
        {
            var firstThis = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            var from = firstThis.AddMonths(-1);
            var to = firstThis.AddDays(-1);
            return (from, to);
        });
        AddPreset(panel, "thisQuarter", "هذا الربع", () =>
        {
            var today = DateTime.Today;
            var q = (today.Month - 1) / 3;
            var from = new DateTime(today.Year, q * 3 + 1, 1);
            return (from, today);
        });

        return panel;
    }

    private void AddPreset(WrapPanel panel, string key, string label, Func<(DateTime From, DateTime To)> rangeFactory)
    {
        var btn = new Button
        {
            Content = label,
            Height = 30,
            MinWidth = 72,
            Margin = new Thickness(0, 0, 8, 8),
            Padding = new Thickness(12, 0, 12, 0),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand,
            BorderThickness = new Thickness(1),
            Focusable = false,
            Template = CreateChipButtonTemplate(),
            Tag = key
        };
        btn.Click += (_, e) =>
        {
            e.Handled = true;
            var (from, to) = rangeFactory();
            ApplyPreset(key, from, to);
        };
        _presetChips.Add(new PresetChip(key, btn, rangeFactory));
        panel.Children.Add(btn);
        StylePresetChip(btn, isActive: false);
    }

    private void ApplyPreset(string key, DateTime from, DateTime to)
    {
        _draftFrom = from.Date;
        _draftTo = to.Date;
        _hoverDay = null;
        _selectingEnd = false;
        _activePresetKey = key;
        AlignLeftMonthToDraft();
        RebuildCalendars();
        UpdateSummary();
        RefreshFieldText(draft: true);
        RefreshPresetChipStyles();
    }

    private void RefreshPresetChipStyles()
    {
        // فعّل الشريحة إن طابقت المسودة الحالية حتى بعد اختيار يدوي مطابق
        string? matched = _activePresetKey;
        if (_draftFrom is not null && _draftTo is not null)
        {
            foreach (var chip in _presetChips)
            {
                var (from, to) = chip.RangeFactory();
                if (from.Date == _draftFrom.Value.Date && to.Date == _draftTo.Value.Date)
                {
                    matched = chip.Key;
                    break;
                }
            }
        }
        else
        {
            matched = null;
        }

        _activePresetKey = matched;
        foreach (var chip in _presetChips)
            StylePresetChip(chip.Button, isActive: chip.Key == matched);
    }

    private void StylePresetChip(Button btn, bool isActive)
    {
        if (isActive)
        {
            btn.SetResourceReference(BackgroundProperty, "PrimaryHueLightBrush");
            btn.SetResourceReference(ForegroundProperty, "PrimaryHueMidBrush");
            btn.SetResourceReference(BorderBrushProperty, "PrimaryHueMidBrush");
            btn.FontWeight = FontWeights.Bold;
        }
        else
        {
            btn.SetResourceReference(BackgroundProperty, "MutedIconBackgroundBrush");
            btn.SetResourceReference(ForegroundProperty, "TextPrimaryBrush");
            btn.SetResourceReference(BorderBrushProperty, "SubtleBorderBrush");
            btn.FontWeight = FontWeights.SemiBold;
        }
    }

    private void RebuildCalendars()
    {
        _leftMonthTitle.Text = FormatMonthTitle(_leftMonth);
        var rightMonth = _leftMonth.AddMonths(1);
        _rightMonthTitle.Text = FormatMonthTitle(rightMonth);

        FillMonthGrid(_leftGrid, _leftMonth);
        FillMonthGrid(_rightGrid, rightMonth);
        _doneButton.IsEnabled = _draftFrom is not null && _draftTo is not null;
    }

    private void FillMonthGrid(UniformGrid grid, DateTime month)
    {
        grid.Children.Clear();

        var first = new DateTime(month.Year, month.Month, 1);
        var startOffset = ((int)first.DayOfWeek + 6) % 7;
        var cursor = first.AddDays(-startOffset);

        for (var i = 0; i < 42; i++)
        {
            var day = cursor.AddDays(i);
            var inMonth = day.Month == month.Month;
            grid.Children.Add(CreateDayCell(day, inMonth));
        }
    }

    private FrameworkElement CreateDayCell(DateTime day, bool inMonth)
    {
        var label = new TextBlock
        {
            Text = day.Day.ToString(CultureInfo.InvariantCulture),
            FontSize = 12.5,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var circle = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(16),
            Child = label,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var band = new Border { Height = 32, Child = circle };

        var hit = new Border
        {
            Width = 36,
            Height = 36,
            Background = Brushes.Transparent,
            Cursor = inMonth ? Cursors.Hand : Cursors.Arrow,
            Child = band,
            Opacity = inMonth ? 1 : 0.45,
            Margin = new Thickness(0, 1, 0, 1),
            Tag = new DayCellState(day.Date, inMonth, label, circle, band)
        };

        ApplyDayVisual((DayCellState)hit.Tag);

        if (inMonth)
        {
            hit.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                OnDayClicked(day);
            };
            hit.MouseEnter += (_, _) =>
            {
                if (_selectingEnd && _draftFrom is not null && _draftTo is null)
                {
                    if (_hoverDay != day.Date)
                    {
                        _hoverDay = day.Date;
                        RefreshAllDayVisuals();
                        UpdateSummary();
                        RefreshFieldText(draft: true);
                    }
                    return;
                }

                var state = (DayCellState)hit.Tag;
                if (!IsEndpoint(state.Day))
                    state.Circle.Background = CreatePrimaryAlphaBrush(0x18);
            };
            hit.MouseLeave += (_, _) =>
            {
                if (_selectingEnd && _draftTo is null) return;
                ApplyDayVisual((DayCellState)hit.Tag);
            };
        }

        return hit;
    }

    private void RefreshAllDayVisuals()
    {
        RefreshGridVisuals(_leftGrid);
        RefreshGridVisuals(_rightGrid);
        _doneButton.IsEnabled = _draftFrom is not null && _draftTo is not null;
    }

    private void RefreshGridVisuals(UniformGrid grid)
    {
        foreach (var child in grid.Children)
        {
            if (child is Border { Tag: DayCellState state })
                ApplyDayVisual(state);
        }
    }

    private void ApplyDayVisual(DayCellState state)
    {
        var primary = ResolveBrush("PrimaryHueMidBrush", Color.FromRgb(0x15, 0x65, 0xC0));
        var textPrimary = ResolveBrush("TextPrimaryBrush", Color.FromRgb(0x21, 0x21, 0x21));
        var muted = ResolveBrush("HintForegroundBrush", Color.FromRgb(0x9E, 0x9E, 0x9E));
        var onPrimary = ResolveBrush("PrimaryHueMidForegroundBrush", Colors.White);

        var previewEnd = _draftTo ?? (_selectingEnd ? _hoverDay : null);
        var isStart = _draftFrom is not null && state.Day == _draftFrom.Value.Date;
        var isEnd = previewEnd is not null && state.Day == previewEnd.Value.Date;
        var inRange = IsInRange(state.Day);
        var hasFullRange = _draftFrom is not null && previewEnd is not null;

        state.Label.FontWeight = isStart || isEnd ? FontWeights.SemiBold : FontWeights.Normal;
        state.Label.Foreground = !state.InMonth ? muted : textPrimary;
        state.Circle.Background = Brushes.Transparent;
        state.Circle.BorderBrush = Brushes.Transparent;
        state.Circle.BorderThickness = new Thickness(0);
        state.Band.Background = Brushes.Transparent;
        state.Band.CornerRadius = new CornerRadius(0);

        if (isStart)
        {
            state.Circle.Background = primary;
            state.Label.Foreground = onPrimary;
        }
        else if (isEnd)
        {
            state.Circle.BorderBrush = primary;
            state.Circle.BorderThickness = new Thickness(2);
            state.Label.Foreground = primary;
        }

        if (inRange && hasFullRange)
        {
            state.Band.Background = CreatePrimaryAlphaBrush(0x30);
            if (isStart && !isEnd)
                state.Band.CornerRadius = new CornerRadius(16, 0, 0, 16);
            else if (isEnd && !isStart)
                state.Band.CornerRadius = new CornerRadius(0, 16, 16, 0);
            else if (isStart && isEnd)
                state.Band.CornerRadius = new CornerRadius(16);
        }
    }

    private bool IsEndpoint(DateTime day)
    {
        var previewEnd = _draftTo ?? (_selectingEnd ? _hoverDay : null);
        return (_draftFrom is not null && day == _draftFrom.Value.Date)
               || (previewEnd is not null && day == previewEnd.Value.Date);
    }

    private sealed record DayCellState(DateTime Day, bool InMonth, TextBlock Label, Border Circle, Border Band);

    private sealed record PresetChip(string Key, Button Button, Func<(DateTime From, DateTime To)> RangeFactory);

    private bool IsInRange(DateTime day)
    {
        if (_draftFrom is null) return false;
        var from = _draftFrom.Value.Date;
        var to = _draftTo?.Date ?? (_selectingEnd ? _hoverDay?.Date : null);
        if (to is null) return day.Date == from;
        var a = from <= to.Value ? from : to.Value;
        var b = from <= to.Value ? to.Value : from;
        return day.Date >= a && day.Date <= b;
    }

    private void UpdateSummary()
    {
        var from = _draftFrom;
        var to = _draftTo ?? (_selectingEnd ? _hoverDay : null);
        if (from is null || to is null)
        {
            _daysSummary.Text = _selectingEnd ? "اختر تاريخ النهاية" : "اختر الفترة";
            return;
        }

        var days = Math.Abs((to.Value.Date - from.Value.Date).Days) + 1;
        _daysSummary.Text = days == 1 ? "يوم واحد" : $"{days} أيام";
    }

    private void RefreshFieldText(bool draft = false)
    {
        var from = draft ? _draftFrom : DateFrom;
        var to = draft
            ? (_draftTo ?? (_selectingEnd ? _hoverDay : null) ?? _draftFrom)
            : DateTo;

        _fromText.Text = from is null ? "من تاريخ" : FormatDate(from.Value);
        _toText.Text = to is null ? "إلى تاريخ" : FormatDate(to.Value);
        _toText.Opacity = to is null ? 0.55 : 1;
    }

    private void UpdateFieldChrome(bool open)
    {
        _underline.Height = open ? 2 : 1;
        if (open)
        {
            _underline.SetResourceReference(Border.BackgroundProperty, "PrimaryHueMidBrush");
            _hintText.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryHueMidBrush");
            _calendarIcon.SetResourceReference(PackIcon.ForegroundProperty, "PrimaryHueMidBrush");
            _fieldBorder.SetResourceReference(Border.BackgroundProperty, "PrimaryHueLightBrush");
        }
        else
        {
            _underline.SetResourceReference(Border.BackgroundProperty, "HintForegroundBrush");
            _hintText.SetResourceReference(TextBlock.ForegroundProperty, "HintForegroundBrush");
            _calendarIcon.SetResourceReference(PackIcon.ForegroundProperty, "HintForegroundBrush");
            _fieldBorder.SetResourceReference(Border.BackgroundProperty, "MutedIconBackgroundBrush");
        }
    }

    private static string FormatDate(DateTime date)
        => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string FormatMonthTitle(DateTime month)
        => $"{month.Month:00} — {month.ToString("MMMM yyyy", ArCulture)}";

    private static TextBlock MakeMonthTitle()
    {
        var title = new TextBlock
        {
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        return title;
    }

    private static UniformGrid MakeDayGrid() => new()
    {
        Columns = 7,
        Rows = 6,
        Width = 252,
        FlowDirection = FlowDirection.LeftToRight
    };

    private StackPanel MakeWeekHeaderRow()
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = new Thickness(0, 0, 0, 4)
        };
        foreach (var d in DayHeaders)
        {
            var label = new TextBlock
            {
                Text = d,
                Width = 36,
                FontSize = 11,
                TextAlignment = TextAlignment.Center,
                FontWeight = FontWeights.Medium
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            row.Children.Add(label);
        }
        return row;
    }

    private static Button MakeNavButton(PackIcon icon, Action onClick)
    {
        var btn = new Button
        {
            Width = 32,
            Height = 32,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            Content = icon,
            Focusable = false
        };
        btn.Click += (_, e) =>
        {
            e.Handled = true;
            onClick();
        };
        return btn;
    }

    private static Button MakeFooterButton(string text, bool isPrimary)
    {
        var btn = new Button
        {
            Content = text,
            MinWidth = isPrimary ? 72 : 68,
            Height = 34,
            Margin = new Thickness(0, 0, 8, 0),
            Padding = new Thickness(16, 0, 16, 0),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand,
            BorderThickness = new Thickness(isPrimary ? 0 : 1),
            Template = CreatePillButtonTemplate()
        };
        BindFooterButton(btn, isPrimary);
        return btn;
    }

    private static void BindFooterButton(Button btn, bool isPrimary)
    {
        if (isPrimary)
        {
            btn.SetResourceReference(BackgroundProperty, "PrimaryHueMidBrush");
            btn.SetResourceReference(ForegroundProperty, "PrimaryHueMidForegroundBrush");
            btn.BorderBrush = Brushes.Transparent;
        }
        else
        {
            btn.SetResourceReference(BackgroundProperty, "CardBrush");
            btn.SetResourceReference(ForegroundProperty, "TextPrimaryBrush");
            btn.SetResourceReference(BorderBrushProperty, "SubtleBorderBrush");
        }
    }

    private static ControlTemplate CreatePillButtonTemplate()
        => CreateRoundedButtonTemplate(8);

    private static ControlTemplate CreateChipButtonTemplate()
        => CreateRoundedButtonTemplate(15);

    private static ControlTemplate CreateRoundedButtonTemplate(double radius)
    {
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.Name = "bd";
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(BorderThicknessProperty));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));
        border.SetValue(Border.SnapsToDevicePixelsProperty, true);

        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(content);
        template.VisualTree = border;
        return template;
    }

    private Brush CreatePrimaryAlphaBrush(byte alpha)
    {
        var primary = ResolveBrush("PrimaryHueMidBrush", Color.FromRgb(0x15, 0x65, 0xC0));
        var color = primary is SolidColorBrush scb ? scb.Color : Color.FromRgb(0x15, 0x65, 0xC0);
        var brush = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }

    private Brush ResolveBrush(string key, Color fallback)
    {
        if (TryFindResource(key) is Brush b) return b;
        if (Application.Current?.TryFindResource(key) is Brush app) return app;
        var brush = new SolidColorBrush(fallback);
        brush.Freeze();
        return brush;
    }
}
