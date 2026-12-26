using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Infrastructure;
using AlMuhasib.Infrastructure.Data;
using AlMuhasib.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Qaid.Widgets.Config;
using Qaid.Widgets.Data;
using Qaid.Widgets.Models;
using Qaid.Widgets.Permissions;

namespace Qaid.Widgets.Runtime;

public sealed class WidgetRuntime : IAsyncDisposable
{
    private readonly ServiceProvider _services;

    private WidgetRuntime(ServiceProvider services, WidgetSessionInfo session, WidgetPermissionGate permissions)
    {
        _services = services;
        Session = session;
        Permissions = permissions;
        Data = services.GetRequiredService<WidgetDataService>();
    }

    public WidgetSessionInfo Session { get; }
    public WidgetPermissionGate Permissions { get; }
    public WidgetDataService Data { get; }
    public IServiceProvider Services => _services;

    public static async Task<WidgetRuntime> StartAsync(string baseDirectory, CancellationToken ct = default)
    {
        var store = new WidgetConfigStore();
        var session = store.LoadSession()
            ?? throw new InvalidOperationException("لا توجد جلسة مستخدم محفوظة. سجّل الدخول إلى قيد مرة واحدة لتفعيل الودجات.");

        var configuration = new ConfigurationBuilder()
            .SetBasePath(baseDirectory)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
            .Build();

        var profile = new WidgetSystemProfileService();
        if (profile.ActiveSystem != ApplicationSystemType.Accounting)
            throw new InvalidOperationException("ودجات سطح المكتب متاحة حالياً لنظام المحاسبة.");

        var network = new NetworkConnectionService();
        var connectionString = SystemConnectionStrings.Build(configuration, profile, network);

        if (LocalDbInstanceBootstrapper.UsesLocalDb(connectionString))
            LocalDbInstanceBootstrapper.EnsureRunning(connectionString);

        var currentUser = new WidgetCurrentUser
        {
            UserId = session.UserId,
            Username = session.Username,
            FullName = session.FullName,
            Role = Enum.TryParse<UserRole>(session.Role, out var role) ? role : UserRole.User
        };

        var branchContext = new BranchContext();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<ISystemProfileService>(profile);
        services.AddSingleton<ICurrentUserService>(currentUser);
        services.AddSingleton<IBranchContext>(branchContext);
        services.AddSingleton(branchContext);
        services.AddSingleton(currentUser);
        services.AddDbContextFactory<AppDbContext>(options => options.UseSqlServer(connectionString));
        services.AddSingleton<ReportService>();
        services.AddSingleton<IReportService>(sp => sp.GetRequiredService<ReportService>());
        services.AddSingleton<WidgetDataService>();

        var provider = services.BuildServiceProvider();

        await BindBranchAsync(provider, session, ct);
        var permissions = await LoadPermissionsAsync(provider, session, ct);
        return new WidgetRuntime(provider, session, permissions);
    }

    public async Task<bool> PingAsync(CancellationToken ct = default)
    {
        try
        {
            var factory = _services.GetRequiredService<IDbContextFactory<AppDbContext>>();
            await using var db = await factory.CreateDbContextAsync(ct);
            return await db.Database.CanConnectAsync(ct);
        }
        catch
        {
            return false;
        }
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    private static async Task BindBranchAsync(ServiceProvider services, WidgetSessionInfo session, CancellationToken ct)
    {
        var branchContext = services.GetRequiredService<IBranchContext>();
        var factory = services.GetRequiredService<IDbContextFactory<AppDbContext>>();
        await using var db = await factory.CreateDbContextAsync(ct);

        var allowed = session.AllowedBranchIds.Where(id => id > 0).Distinct().ToList();
        if (allowed.Count == 0)
        {
            allowed = await db.UserBranches.AsNoTracking()
                .Where(ub => ub.UserId == session.UserId)
                .Select(ub => ub.BranchId)
                .ToListAsync(ct);
        }

        if (allowed.Count == 0)
        {
            var main = await db.Branches.AsNoTracking().OrderBy(b => b.Id).FirstOrDefaultAsync(ct);
            if (main is not null)
                allowed.Add(main.Id);
        }

        branchContext.SetAllowedBranches(allowed, session.CanViewAllBranches, session.CanManageAllBranches);

        var branchId = session.BranchId ?? allowed.FirstOrDefault();
        if (branchId > 0)
        {
            var branch = await db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == branchId, ct);
            branchContext.SetCurrentBranch(
                branchId,
                session.BranchName ?? branch?.Name ?? "الفرع",
                session.BranchCode ?? branch?.Code ?? "MAIN");
        }
    }

    private static async Task<WidgetPermissionGate> LoadPermissionsAsync(ServiceProvider services, WidgetSessionInfo session, CancellationToken ct)
    {
        var factory = services.GetRequiredService<IDbContextFactory<AppDbContext>>();
        await using var db = await factory.CreateDbContextAsync(ct);
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == session.UserId, ct);
        var role = user?.Role ?? (Enum.TryParse<UserRole>(session.Role, out var parsed) ? parsed : UserRole.User);
        var perms = await db.Permissions.AsNoTracking()
            .Where(p => p.UserId == session.UserId)
            .ToListAsync(ct);
        return new WidgetPermissionGate(role, perms);
    }
}
