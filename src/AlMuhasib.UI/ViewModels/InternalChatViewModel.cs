using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AlMuhasib.Core.Chat;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.Chat;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Models;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace AlMuhasib.UI.ViewModels;

public partial class InternalChatViewModel : ViewModelBase, IDisposable
{
    private readonly IInternalChatService _chat;
    private readonly IInternalChatRealtime _realtime;
    private readonly DispatcherTimer _typingTimer;
    private CancellationTokenSource? _loadCts;
    private DateTime _lastTypingSentUtc = DateTime.MinValue;
    private int _lastMarkedRead;
    private bool _hooked;
    private int _refreshQueued;
    private int _loadEpoch;
    private int _localMessageId;
    private bool _disposed;

    public InternalChatViewModel(IInternalChatService chat, IInternalChatRealtime realtime)
    {
        _chat = chat;
        _realtime = realtime;
        PageTitle = "المحادثات";
        Messages.CollectionChanged += (_, _) => OnPropertyChanged(nameof(ShowThreadEmpty));
        _typingTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _typingTimer.Tick += async (_, _) => await RefreshTypingAsync();
    }

    public ObservableCollection<ChatConversationItem> Conversations { get; } = [];
    public ObservableCollection<ChatMessageItem> Messages { get; } = [];
    public ObservableCollection<ChatUserItem> Users { get; } = [];

    public event EventHandler? ScrollToEndRequested;
    public event EventHandler? ThreadChanged;

    [ObservableProperty] private ChatConversationItem? _selectedConversation;
    [ObservableProperty] private string _conversationSearch = string.Empty;
    [ObservableProperty] private string _messageSearch = string.Empty;
    [ObservableProperty] private string _composerText = string.Empty;
    [ObservableProperty] private string _typingText = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _schemaWarning = string.Empty;
    [ObservableProperty] private bool _isPickerOpen;
    [ObservableProperty] private bool _isGroupMode;
    [ObservableProperty] private bool _isAddingMembers;
    [ObservableProperty] private string _groupTitle = string.Empty;
    [ObservableProperty] private string _userSearch = string.Empty;
    [ObservableProperty] private bool _isCompact;
    [ObservableProperty] private bool _isSending;

    public bool HasConversation => SelectedConversation is not null;
    public bool ShowThreadEmpty => HasConversation && Messages.Count == 0;
    public bool ShowConversationList => !IsCompact || SelectedConversation is null;
    public bool ShowThread => !IsCompact || SelectedConversation is not null || HasSchemaWarning;
    public bool HasTyping => !string.IsNullOrWhiteSpace(TypingText);
    public bool HasSchemaWarning => !string.IsNullOrWhiteSpace(SchemaWarning);
    public string HeaderStatus => BuildHeaderStatus();
    public IEnumerable<ChatUserItem> FilteredUsers =>
        string.IsNullOrWhiteSpace(UserSearch)
            ? Users
            : Users.Where(u =>
                u.FullName.Contains(UserSearch.Trim(), StringComparison.OrdinalIgnoreCase)
                || u.Username.Contains(UserSearch.Trim(), StringComparison.OrdinalIgnoreCase));

    partial void OnIsCompactChanged(bool value) => NotifyPanes();
    partial void OnTypingTextChanged(string value) => OnPropertyChanged(nameof(HasTyping));
    partial void OnSchemaWarningChanged(string value)
    {
        OnPropertyChanged(nameof(HasSchemaWarning));
        NotifyPanes();
    }
    partial void OnUserSearchChanged(string value) => OnPropertyChanged(nameof(FilteredUsers));
    partial void OnIsSendingChanged(bool value) => SendCommand.NotifyCanExecuteChanged();
    partial void OnComposerTextChanged(string value)
    {
        SendCommand.NotifyCanExecuteChanged();
        _ = NotifyTypingAsync();
    }

    partial void OnConversationSearchChanged(string value) => _ = ReloadConversationsAsync();
    partial void OnMessageSearchChanged(string value) => _ = LoadMessagesAsync(reset: true);

    partial void OnSelectedConversationChanged(ChatConversationItem? value)
    {
        _lastMarkedRead = 0;
        foreach (var conversation in Conversations)
            conversation.IsActive = ReferenceEquals(conversation, value);
        NotifyPanes();
        OnPropertyChanged(nameof(ShowThreadEmpty));
        OnPropertyChanged(nameof(HeaderStatus));
        SendCommand.NotifyCanExecuteChanged();
        ThreadChanged?.Invoke(this, EventArgs.Empty);
        _ = LoadMessagesAsync(reset: true);
    }

    public override async Task InitializeAsync()
    {
        if (!_hooked)
        {
            _realtime.RevisionChanged += OnRevision;
            _hooked = true;
            _typingTimer.Start();
        }

        try
        {
            IsBusy = true;
            if (!await _chat.IsSchemaReadyAsync())
            {
                SchemaWarning = "جداول المحادثات غير جاهزة بعد. افتح النظام مرة من الحاسبة الرئيسية ليتم تحديث قاعدة البيانات، ثم أعد فتح الشاشة.";
                return;
            }

            SchemaWarning = string.Empty;
            await ReloadConversationsAsync();
            if (InternalChatNavigation.PendingConversationId is int pending)
            {
                InternalChatNavigation.PendingConversationId = null;
                await FocusConversationAsync(pending);
            }
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task FocusConversationAsync(int conversationId)
    {
        var item = Conversations.FirstOrDefault(c => c.Id == conversationId);
        if (item is null)
        {
            await ReloadConversationsAsync();
            item = Conversations.FirstOrDefault(c => c.Id == conversationId);
        }

        if (item is null)
            return;

        if (ReferenceEquals(SelectedConversation, item))
            await LoadMessagesAsync(reset: true);
        else
            SelectedConversation = item;
    }

    [RelayCommand]
    private void SelectConversation(ChatConversationItem? item)
    {
        if (item is null)
            return;
        SelectedConversation = item;
    }

    [RelayCommand]
    private void BackToList() => SelectedConversation = null;

    public override bool CanRefresh => true;

    public override async Task RefreshAsync()
    {
        try
        {
            await ReloadConversationsAsync();
            await LoadMessagesAsync(reset: false);
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
        }
    }

    [RelayCommand]
    private async Task OpenPickerAsync()
    {
        IsGroupMode = false;
        IsAddingMembers = false;
        GroupTitle = string.Empty;
        await LoadUsersAsync(excludeExisting: false);
        IsPickerOpen = true;
    }

    [RelayCommand]
    private async Task OpenGroupPickerAsync()
    {
        IsGroupMode = true;
        IsAddingMembers = false;
        GroupTitle = string.Empty;
        await LoadUsersAsync(excludeExisting: false);
        IsPickerOpen = true;
    }

    [RelayCommand]
    private async Task OpenAddMembersAsync()
    {
        if (SelectedConversation is not { IsGroup: true })
            return;
        IsGroupMode = true;
        IsAddingMembers = true;
        GroupTitle = SelectedConversation.Title;
        await LoadUsersAsync(excludeExisting: true);
        IsPickerOpen = true;
    }

    [RelayCommand]
    private void ClosePicker() => IsPickerOpen = false;

    [RelayCommand]
    private async Task StartDirectAsync(ChatUserItem? user)
    {
        if (user is null)
            return;
        try
        {
            IsBusy = true;
            var dto = await _chat.OpenDirectAsync(user.Id);
            IsPickerOpen = false;
            await ReloadConversationsAsync();
            await FocusConversationAsync(dto.Id);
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
    private async Task CreateGroupAsync()
    {
        var ids = Users.Where(u => u.IsSelected).Select(u => u.Id).ToList();
        try
        {
            IsBusy = true;
            if (IsAddingMembers && SelectedConversation is not null)
            {
                await _chat.AddMembersAsync(SelectedConversation.Id, ids);
                IsPickerOpen = false;
                await ReloadConversationsAsync();
                await LoadMessagesAsync(reset: true);
                return;
            }

            var dto = await _chat.CreateGroupAsync(GroupTitle, ids);
            IsPickerOpen = false;
            await ReloadConversationsAsync();
            await FocusConversationAsync(dto.Id);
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

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        if (SelectedConversation is null)
            return;
        var text = ComposerText.Trim();
        if (text.Length == 0)
            return;
        var conversationId = SelectedConversation.Id;
        var isGroup = SelectedConversation.IsGroup;
        ComposerText = string.Empty;
        var pending = ShowPendingMessage(text);
        InvalidateLoads();
        try
        {
            IsSending = true;
            var dto = await _chat.SendTextAsync(conversationId, text, Guid.NewGuid().ToString("N"));
            await _chat.SetTypingAsync(null);
            CommitSent(pending, dto, isGroup);
            TouchPreview(text);
            await ReloadConversationsAsync();
        }
        catch (Exception ex)
        {
            Messages.Remove(pending);
            if (string.IsNullOrWhiteSpace(ComposerText))
                ComposerText = text;
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally
        {
            IsSending = false;
        }
    }

    private bool CanSend() =>
        SelectedConversation is not null && !IsSending && !string.IsNullOrWhiteSpace(ComposerText);

    [RelayCommand]
    private async Task AttachAsync()
    {
        if (SelectedConversation is null)
            return;

        var dialog = new OpenFileDialog
        {
            Title = "إرفاق ملف",
            Filter = "الملفات المدعومة|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp;*.pdf;*.txt;*.csv;*.xlsx;*.xls;*.docx;*.doc;*.zip;*.rar|كل الملفات|*.*"
        };
        if (dialog.ShowDialog() != true)
            return;

        try
        {
            var info = new FileInfo(dialog.FileName);
            if (info.Length > InternalChatPolicy.MaxAttachmentBytes)
            {
                BeautifulMessageDialog.ShowWarning("الحد الأقصى للمرفق 20 ميغابايت.");
                return;
            }

            IsSending = true;
            var bytes = await File.ReadAllBytesAsync(dialog.FileName);
            var conversationId = SelectedConversation.Id;
            var isGroup = SelectedConversation.IsGroup;
            var caption = string.IsNullOrWhiteSpace(ComposerText) ? null : ComposerText.Trim();
            InvalidateLoads();
            var dto = await _chat.SendFileAsync(
                conversationId,
                info.Name,
                bytes,
                caption,
                Guid.NewGuid().ToString("N"));
            ComposerText = string.Empty;
            AppendMessage(dto, isGroup);
            TouchPreview(string.IsNullOrWhiteSpace(caption) ? info.Name : caption);
            await ReloadConversationsAsync();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally
        {
            IsSending = false;
        }
    }

    [RelayCommand]
    private async Task OpenAttachmentAsync(ChatMessageItem? message)
    {
        if (message?.AttachmentId is not int id)
            return;
        try
        {
            var (name, content, _) = await _chat.GetAttachmentAsync(id);
            var path = WriteTemp(name, content);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task SaveAttachmentAsync(ChatMessageItem? message)
    {
        if (message?.AttachmentId is not int id)
            return;
        try
        {
            var (name, content, _) = await _chat.GetAttachmentAsync(id);
            var dialog = new SaveFileDialog
            {
                FileName = name,
                Title = "حفظ المرفق"
            };
            if (dialog.ShowDialog() != true)
                return;
            await File.WriteAllBytesAsync(dialog.FileName, content);
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task TogglePinAsync()
    {
        if (SelectedConversation is null)
            return;
        try
        {
            await _chat.SetPinnedAsync(SelectedConversation.Id, !SelectedConversation.IsPinned);
            await ReloadConversationsAsync();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task LeaveGroupAsync()
    {
        if (SelectedConversation is not { IsGroup: true } conversation)
            return;
        if (!BeautifulMessageDialog.ShowConfirm("مغادرة هذه المجموعة؟", "المحادثات"))
            return;
        try
        {
            await _chat.LeaveGroupAsync(conversation.Id);
            SelectedConversation = null;
            Messages.Clear();
            await ReloadConversationsAsync();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    private async Task ReloadConversationsAsync()
    {
        var selectedId = SelectedConversation?.Id;
        var dtos = await _chat.GetConversationsAsync(ConversationSearch);
        var incoming = dtos.Select(ChatConversationItem.From).ToList();
        for (var i = Conversations.Count - 1; i >= 0; i--)
        {
            if (incoming.All(x => x.Id != Conversations[i].Id))
                Conversations.RemoveAt(i);
        }

        foreach (var item in incoming)
        {
            var existing = Conversations.FirstOrDefault(c => c.Id == item.Id);
            if (existing is null)
                Conversations.Add(item);
            else
                existing.CopyFrom(dtos.First(d => d.Id == item.Id));
        }

        var order = Conversations
            .OrderByDescending(c => c.IsPinned)
            .ThenByDescending(c => c.LastMessageAtUtc)
            .ToList();
        for (var i = 0; i < order.Count; i++)
        {
            var index = Conversations.IndexOf(order[i]);
            if (index != i)
                Conversations.Move(index, i);
        }

        if (selectedId is int id && Conversations.All(c => c.Id != id))
            SelectedConversation = null;
        OnPropertyChanged(nameof(HeaderStatus));
    }

    private void InvalidateLoads()
    {
        _loadEpoch++;
        _loadCts?.Cancel();
    }

    private async Task LoadMessagesAsync(bool reset)
    {
        var selected = SelectedConversation;
        if (selected is null)
        {
            Messages.Clear();
            return;
        }

        var epoch = reset ? ++_loadEpoch : _loadEpoch;
        _loadCts?.Cancel();
        _loadCts = new CancellationTokenSource();
        var token = _loadCts.Token;
        try
        {
            var dtos = await _chat.GetMessagesAsync(selected.Id, MessageSearch, token);
            if (token.IsCancellationRequested || epoch != _loadEpoch || SelectedConversation?.Id != selected.Id)
                return;

            var pending = Messages.Where(m => m.Id < 0).ToList();
            if (reset)
                Messages.Clear();

            var known = Messages.Select(m => m.Id).ToHashSet();
            var added = false;
            foreach (var dto in dtos)
            {
                var existing = Messages.FirstOrDefault(m => m.Id == dto.Id);
                if (existing is null)
                {
                    var item = ChatMessageItem.From(dto, selected.IsGroup);
                    item.ShouldAnimate = !reset && known.Count > 0;
                    Messages.Add(item);
                    added = true;
                    if (item.ShowImage)
                        _ = LoadImageAsync(item);
                }
                else
                {
                    existing.Apply(dto, selected.IsGroup);
                }
            }

            if (reset)
            {
                foreach (var item in pending.Where(p => Messages.All(m => m.Id != p.Id)))
                    Messages.Add(item);
            }

            OrderMessages();

            if (string.IsNullOrWhiteSpace(MessageSearch) && dtos.Count > 0)
            {
                var last = dtos[^1].Id;
                if (last > _lastMarkedRead)
                {
                    _lastMarkedRead = last;
                    await _chat.MarkReadAsync(selected.Id, last, token);
                    if (!token.IsCancellationRequested && epoch == _loadEpoch)
                        selected.UnreadCount = 0;
                }
            }

            if (reset || added)
                ScrollToEndRequested?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
        }
    }

    private ChatMessageItem ShowPendingMessage(string text)
    {
        var item = new ChatMessageItem
        {
            Id = --_localMessageId,
            Body = text,
            IsMine = true,
            TimeText = DateTime.Now.ToString("HH:mm"),
            Delivery = ChatDeliveryState.Sent,
            ShouldAnimate = true
        };
        Messages.Add(item);
        TouchPreview(text);
        ScrollToEndRequested?.Invoke(this, EventArgs.Empty);
        return item;
    }

    private void CommitSent(ChatMessageItem pending, ChatMessageDto dto, bool isGroup)
    {
        Messages.Remove(pending);
        AppendMessage(dto, isGroup, animate: false);
    }

    private void AppendMessage(ChatMessageDto dto, bool isGroup, bool animate = true)
    {
        var existing = Messages.FirstOrDefault(m => m.Id == dto.Id);
        if (existing is not null)
        {
            existing.Apply(dto, isGroup);
            return;
        }

        var item = ChatMessageItem.From(dto, isGroup);
        item.ShouldAnimate = animate;
        Messages.Add(item);
        OrderMessages();
        if (item.ShowImage)
            _ = LoadImageAsync(item);
        _lastMarkedRead = Math.Max(_lastMarkedRead, dto.Id);
        ScrollToEndRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OrderMessages()
    {
        var ordered = Messages
            .OrderBy(m => m.Id < 0)
            .ThenBy(m => m.Id < 0 ? -m.Id : m.Id)
            .ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            var index = Messages.IndexOf(ordered[i]);
            if (index != i)
                Messages.Move(index, i);
        }
    }

    private void TouchPreview(string text)
    {
        if (SelectedConversation is null)
            return;
        SelectedConversation.LastPreview = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        SelectedConversation.LastMessageAtUtc = DateTime.UtcNow;
        SelectedConversation.TimeText = ChatTimeText.Format(DateTime.UtcNow);
    }

    private async Task LoadImageAsync(ChatMessageItem item)
    {
        if (item.AttachmentId is not int id)
            return;
        try
        {
            var (_, content, isImage) = await _chat.GetAttachmentAsync(id);
            if (!isImage || content.Length == 0)
                return;
            var image = BitmapFrom(content);
            await Application.Current.Dispatcher.InvokeAsync(() => item.Image = image);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Chat] Image load failed: {ex.Message}");
        }
    }

    private async Task LoadUsersAsync(bool excludeExisting)
    {
        var users = await _chat.GetUsersAsync();
        var excluded = excludeExisting && SelectedConversation is not null
            ? SelectedConversation.MemberUserIds.ToHashSet()
            : [];
        Users.Clear();
        foreach (var user in users.Where(u => !excluded.Contains(u.Id)))
            Users.Add(ChatUserItem.From(user));
        OnPropertyChanged(nameof(FilteredUsers));
    }

    private async Task RefreshTypingAsync()
    {
        if (SelectedConversation is null)
        {
            TypingText = string.Empty;
            return;
        }

        try
        {
            var names = await _chat.GetTypingNamesAsync(SelectedConversation.Id);
            TypingText = names.Count switch
            {
                0 => string.Empty,
                1 => $"{names[0]} يكتب الآن…",
                _ => "يكتبون الآن…"
            };
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Chat] Typing refresh failed: {ex.Message}");
        }
    }

    private async Task NotifyTypingAsync()
    {
        if (SelectedConversation is null)
            return;
        if (string.IsNullOrWhiteSpace(ComposerText))
        {
            await _chat.SetTypingAsync(null);
            return;
        }

        if (DateTime.UtcNow - _lastTypingSentUtc < TimeSpan.FromSeconds(2))
            return;
        _lastTypingSentUtc = DateTime.UtcNow;
        try
        {
            await _chat.SetTypingAsync(SelectedConversation.Id);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Chat] Typing notify failed: {ex.Message}");
        }
    }

    private void OnRevision(object? sender, long revision)
    {
        if (_disposed)
            return;
        if (Interlocked.Exchange(ref _refreshQueued, 1) == 1)
            return;

        Application.Current?.Dispatcher.BeginInvoke(async () =>
        {
            try
            {
                await Task.Delay(180);
                if (_disposed || !string.IsNullOrWhiteSpace(SchemaWarning))
                    return;
                await ReloadConversationsAsync();
                await LoadMessagesAsync(reset: false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Chat] Refresh failed: {ex.Message}");
            }
            finally
            {
                Interlocked.Exchange(ref _refreshQueued, 0);
            }
        });
    }

    private string BuildHeaderStatus()
    {
        if (SelectedConversation is null)
            return string.Empty;
        if (SelectedConversation.IsGroup)
            return $"{SelectedConversation.MemberCount} أعضاء";
        if (SelectedConversation.IsOnline)
            return "متصل";
        if (SelectedConversation.LastSeenAtUtc is DateTime seen)
            return "آخر ظهور " + ChatTimeText.Format(seen);
        return "غير متصل";
    }

    private void NotifyPanes()
    {
        OnPropertyChanged(nameof(HasConversation));
        OnPropertyChanged(nameof(ShowConversationList));
        OnPropertyChanged(nameof(ShowThread));
        OnPropertyChanged(nameof(ShowThreadEmpty));
    }

    private static BitmapImage BitmapFrom(byte[] content)
    {
        var image = new BitmapImage();
        using var stream = new MemoryStream(content);
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.DecodePixelWidth = 720;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static string WriteTemp(string fileName, byte[] content)
    {
        var safe = InternalChatPolicy.SanitizeFileName(fileName);
        var dir = Path.Combine(Path.GetTempPath(), "AlMuhasibChat");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, Guid.NewGuid().ToString("N") + Path.GetExtension(safe));
        File.WriteAllBytes(path, content);
        return path;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _typingTimer.Stop();
        _loadCts?.Cancel();
        if (_hooked)
            _realtime.RevisionChanged -= OnRevision;
        if (SelectedConversation is not null)
            _ = _chat.SetTypingAsync(null);
    }
}
