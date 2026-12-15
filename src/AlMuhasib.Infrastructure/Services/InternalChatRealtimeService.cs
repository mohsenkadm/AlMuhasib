using System.Diagnostics;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AlMuhasib.Infrastructure.Services;

/// <summary>
/// يوقظ الحاسبات عند تغيّر صف ChatSignals.
/// SqlDependency يُستخدم فقط إذا كان Service Broker مفعّلاً مسبقاً؛ وإلا تُقرأ المراجعة
/// (عدد واحد) كل 1.2 ثانية. لا يُفعَّل Broker تلقائياً حتى لا يُقفل قاعدة المحاسبة.
/// </summary>
public sealed class InternalChatRealtimeService : IInternalChatRealtime
{
    private readonly IInternalChatService _chat;
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly object _gate = new();
    private CancellationTokenSource? _cts;
    private CancellationTokenSource? _delayCts;
    private Task? _loop;
    private bool _dependencyStarted;
    private int _pushEnabled;
    private int _needsResubscribe;

    public InternalChatRealtimeService(IInternalChatService chat, IDbContextFactory<AppDbContext> factory)
    {
        _chat = chat;
        _factory = factory;
    }

    public event EventHandler<long>? RevisionChanged;
    public bool IsPushEnabled => Volatile.Read(ref _pushEnabled) == 1;

    public void Start()
    {
        lock (_gate)
        {
            if (_loop is { IsCompleted: false })
                return;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _loop = Task.Run(() => RunAsync(token), token);
        }
    }

    public void Stop()
    {
        CancellationTokenSource? cts;
        lock (_gate)
        {
            cts = _cts;
            _cts = null;
        }

        try { cts?.Cancel(); } catch { /* already disposed */ }
        Wake();
    }

    public void Dispose() => Stop();

    private async Task RunAsync(CancellationToken ct)
    {
        long last = -1;
        var nextHeartbeat = DateTime.UtcNow;
        var push = await TryArmPushAsync(ct);
        Volatile.Write(ref _pushEnabled, push ? 1 : 0);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (DateTime.UtcNow >= nextHeartbeat)
                {
                    await _chat.TouchPresenceAsync(ct);
                    nextHeartbeat = DateTime.UtcNow.AddSeconds(8);
                }

                var revision = await _chat.GetRevisionAsync(ct);
                if (revision != last)
                {
                    var previous = last;
                    last = revision;
                    if (previous >= 0)
                        RevisionChanged?.Invoke(this, revision);
                }

                if (Volatile.Read(ref _pushEnabled) == 0)
                    push = false;
                else if (Interlocked.Exchange(ref _needsResubscribe, 0) == 1)
                    push = await RefreshSubscriptionAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Chat] Realtime tick failed: {ex.Message}");
            }

            try
            {
                var delay = push ? TimeSpan.FromSeconds(12) : TimeSpan.FromMilliseconds(1200);
                using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                lock (_gate)
                    _delayCts = delayCts;
                try
                {
                    await Task.Delay(delay, delayCts.Token);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    // استيقاظ من إشعار SQL.
                }
                finally
                {
                    lock (_gate)
                    {
                        if (ReferenceEquals(_delayCts, delayCts))
                            _delayCts = null;
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task<bool> TryArmPushAsync(CancellationToken ct)
    {
        try
        {
            await using var db = await _factory.CreateDbContextAsync(ct);
            var connectionString = db.Database.GetConnectionString();
            if (string.IsNullOrWhiteSpace(connectionString))
                return false;
            if (!await IsBrokerEnabledAsync(connectionString, ct))
                return false;

            var builder = new SqlConnectionStringBuilder(connectionString)
            {
                MultipleActiveResultSets = false
            };
            if (!_dependencyStarted)
            {
                SqlDependency.Start(builder.ConnectionString);
                _dependencyStarted = true;
            }

            return await SubscribeAsync(builder.ConnectionString, ct);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Chat] Query notifications unavailable: {ex.Message}");
            return false;
        }
    }

    private async Task<bool> RefreshSubscriptionAsync(CancellationToken ct)
    {
        try
        {
            await using var db = await _factory.CreateDbContextAsync(ct);
            var connectionString = db.Database.GetConnectionString();
            if (string.IsNullOrWhiteSpace(connectionString))
                return false;
            var builder = new SqlConnectionStringBuilder(connectionString) { MultipleActiveResultSets = false };
            return await SubscribeAsync(builder.ConnectionString, ct);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Chat] Resubscribe failed: {ex.Message}");
            Volatile.Write(ref _pushEnabled, 0);
            return false;
        }
    }

    private async Task<bool> SubscribeAsync(string connectionString, CancellationToken ct)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        using var command = new SqlCommand("SELECT Revision FROM dbo.ChatSignals WHERE Id = 1", connection);
        var dependency = new SqlDependency(command);
        dependency.OnChange += OnChange;
        await using var reader = await command.ExecuteReaderAsync(ct);
        return true;
    }

    private void OnChange(object sender, SqlNotificationEventArgs e)
    {
        if (sender is SqlDependency dependency)
            dependency.OnChange -= OnChange;

        if (e.Type == SqlNotificationType.Subscribe)
        {
            Volatile.Write(ref _pushEnabled, 0);
            Debug.WriteLine($"[Chat] Query notification subscribe failed: {e.Info}");
            return;
        }

        Volatile.Write(ref _needsResubscribe, 1);
        Wake();
    }

    private void Wake()
    {
        CancellationTokenSource? delay;
        lock (_gate)
            delay = _delayCts;
        try { delay?.Cancel(); } catch { /* delay already finished */ }
    }

    private static async Task<bool> IsBrokerEnabledAsync(string connectionString, CancellationToken ct)
    {
        var builder = new SqlConnectionStringBuilder(connectionString) { MultipleActiveResultSets = false };
        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            "SELECT CAST(is_broker_enabled AS int) FROM sys.databases WHERE database_id = DB_ID()",
            connection);
        var value = await command.ExecuteScalarAsync(ct);
        return value is int flag && flag == 1;
    }
}
