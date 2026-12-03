using System.Reflection;
using System.Security.Claims;
using FluentAssertions;
using ITMartinMitEl.Application;
using ITMartinMitEl.Domain;
using ITMartinMitEl.Infrastructure;
using ITMartinMitEl.Server.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ITMartinMitEl.Tests;

/// <summary>The layering rules (DDD + Clean): who may know whom. A test, so a later change cannot quietly break them.</summary>
public class LayerTests
{
    private static readonly Assembly Domain = typeof(AccountRules).Assembly;
    private static readonly Assembly Application = typeof(AccountService).Assembly;
    private static readonly Assembly Server = typeof(TenantContext).Assembly;

    private static IEnumerable<string> Refs(Assembly a) => a.GetReferencedAssemblies().Select(r => r.Name!);

    [Test]
    public void Domain_knows_only_the_free_ElPriser_rules()
    {
        Refs(Domain).Where(n => n.StartsWith("ITMartin")).Should().BeEquivalentTo(["ITMartinElPriser.Domain"]);
        Refs(Domain).Should().NotContain(n => n.StartsWith("Microsoft.EntityFrameworkCore") || n.StartsWith("Microsoft.AspNetCore"));
    }

    [Test]
    public void Application_knows_only_the_Domain_and_the_free_apps_ports()
    {
        // ElPriser.Application = the free app's price ports (IPriceSource) - inward, like a shared kernel (2026-12-03).
        // Never any Infrastructure or Server.
        Refs(Application).Where(n => n.StartsWith("ITMartin")).Should().BeSubsetOf(["ITMartinMitEl.Domain", "ITMartinElPriser.Domain", "ITMartinElPriser.Application"]);
        Refs(Application).Should().NotContain(n => n.EndsWith(".Infrastructure") || n.EndsWith(".Server"));
        Refs(Application).Should().NotContain(n => n.StartsWith("Microsoft.EntityFrameworkCore") || n.StartsWith("Microsoft.AspNetCore"));
    }

    [Test]
    public void No_page_or_server_service_touches_the_database()
    {
        var offenders = Server.GetTypes()
            .SelectMany(t => t.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .Select(f => (Type: t, f.FieldType))
                .Concat(t.GetProperties(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Select(p => (Type: t, FieldType: p.PropertyType))))
            .Where(x => x.FieldType == typeof(MitElDbContext) || x.FieldType == typeof(IDbContextFactory<MitElDbContext>))
            .Select(x => x.Type.FullName)
            .Distinct()
            .ToList();
        offenders.Should().BeEmpty("pages and endpoints go through the Application (AccountService, AdvisorService, ...)");
    }

    [Test]
    public void Pages_use_the_ports_not_the_concrete_store_or_price_service()
    {
        var concrete = new[] { typeof(HouseholdStore), typeof(ITMartinElPriser.Infrastructure.ElectricityPriceService), typeof(ConsumptionSync) };
        var offenders = Server.GetTypes()
            .Where(t => t.Namespace?.EndsWith(".Pages") == true || t.Namespace?.EndsWith(".Components") == true)
            .SelectMany(t => t.GetProperties(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Select(p => (t, p.PropertyType)))
            .Where(x => concrete.Contains(x.PropertyType))
            .Select(x => $"{x.t.Name}: {x.PropertyType.Name}")
            .Distinct()
            .ToList();
        offenders.Should().BeEmpty("pages go through ICurrentHousehold, IPriceSource and IMeterSync (2026-12-03)");
    }
}

public class LoginThrottleTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc);

    [Test]
    public void Four_misses_are_allowed_the_fifth_blocks()
    {
        var misses = Enumerable.Range(1, 4).Select(i => Now.AddMinutes(-i)).ToList();
        LoginThrottle.IsBlocked(misses, Now).Should().BeFalse();
        misses.Add(Now);
        LoginThrottle.IsBlocked(misses, Now).Should().BeTrue();
    }

    [Test]
    public void Old_misses_do_not_count()
    {
        var misses = Enumerable.Range(0, 10).Select(i => Now.AddMinutes(-16 - i)).ToList();
        LoginThrottle.IsBlocked(misses, Now).Should().BeFalse();
    }

    [Test]
    public void The_page_says_how_long_to_wait()
    {
        var misses = Enumerable.Range(0, 5).Select(i => Now.AddMinutes(-i)).ToList();   // oldest 4 min ago
        LoginThrottle.MinutesLeft(misses, Now).Should().Be(11);
    }
}

/// <summary>Against a real SQLite file, like the app runs.</summary>
public abstract class DbTest
{
    protected string DbPath = "";
    protected ServiceProvider Services = null!;
    protected IDbContextFactory<MitElDbContext> Factory = null!;
    protected FakeClock Clock = null!;
    protected AccountService Accounts = null!;
    protected AdvisorService Advisors = null!;

    [SetUp]
    public void SetUpDb()
    {
        DbPath = Path.Combine(Path.GetTempPath(), $"mitel-tests-{Guid.NewGuid():N}.db");
        var services = new ServiceCollection();
        services.AddDbContextFactory<MitElDbContext>(o => o.UseSqlite($"Data Source={DbPath}"));
        Services = services.BuildServiceProvider();
        Factory = Services.GetRequiredService<IDbContextFactory<MitElDbContext>>();
        using (var db = Factory.CreateDbContext()) MitElSchema.Ensure(db);
        Clock = new FakeClock(new DateTimeOffset(2026, 12, 1, 20, 0, 0, TimeSpan.Zero));
        Accounts = new AccountService(new EfAccounts(Factory), new Pbkdf2Hasher(), Clock);
        Advisors = new AdvisorService(new EfAdvisorGrants(Factory), new EfAccounts(Factory), Clock);
    }

    [TearDown]
    public void TearDownDb()
    {
        Services.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(DbPath)) File.Delete(DbPath);
    }

    public sealed class FakeClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}

public class LoginLimitTests : DbTest
{
    [Test]
    public async Task Five_wrong_passwords_lock_the_mail_even_the_right_one_then_it_opens_again()
    {
        await Accounts.RegisterAsync("annette@example.dk", "elpriser2026", "Annette");
        for (var i = 0; i < 5; i++) (await Accounts.AuthenticateAsync("annette@example.dk", "forkert" + i)).Ok.Should().BeFalse();

        var locked = await Accounts.AuthenticateAsync("Annette@example.dk", "elpriser2026");
        locked.Ok.Should().BeFalse();
        locked.Error.Should().StartWith("For mange forkerte forsøg");
        Accounts.IsThrottled("annette@example.dk").Should().BeTrue();

        Clock.Now = Clock.Now.AddMinutes(16);
        (await Accounts.AuthenticateAsync("annette@example.dk", "elpriser2026")).Ok.Should().BeTrue();
    }

    [Test]
    public async Task A_right_password_clears_earlier_misses()
    {
        await Accounts.RegisterAsync("annette@example.dk", "elpriser2026", "Annette");
        for (var i = 0; i < 4; i++) await Accounts.AuthenticateAsync("annette@example.dk", "forkert");
        (await Accounts.AuthenticateAsync("annette@example.dk", "elpriser2026")).Ok.Should().BeTrue();
        for (var i = 0; i < 4; i++) await Accounts.AuthenticateAsync("annette@example.dk", "forkert");
        Accounts.IsThrottled("annette@example.dk").Should().BeFalse();
    }
}

public class GdprDeleteTests : DbTest
{
    [Test]
    public async Task Deleting_the_last_login_removes_household_grants_and_reset_tickets()
    {
        var user = (await Accounts.RegisterAsync("annette@example.dk", "elpriser2026", "Annette")).User!;
        await Advisors.CreateCodeAsync(user.HouseholdId!.Value);
        await new ResetAccounts(Factory).SaveTicketAsync("annette@example.dk", "hash", DateTime.UtcNow, DateTime.UtcNow.AddHours(1));

        (await Accounts.DeleteAccountAsync(user.Id)).Should().BeTrue();

        await using var db = Factory.CreateDbContext();
        db.Users.Should().BeEmpty();
        db.Households.Should().BeEmpty();
        db.AdvisorAccess.Should().BeEmpty();
        db.PasswordResets.Should().BeEmpty("a reset ticket is personal data too");
    }
}

/// <summary>
/// Tenant isolation: a request only ever reaches the household its login cookie names - an owner their own, an advisor
/// only a customer with a live grant. The cookie that picks the customer can be forged, so the grant is what counts.
/// </summary>
public class TenantIsolationTests : DbTest
{
    private TenantContext Tenant(UserAccount user, Guid? pickedHousehold = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Role, user.Role),
        };
        if (user.HouseholdId is { } h) claims.Add(new Claim("household", h.ToString()));
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) };
        if (pickedHousehold is { } p) http.Request.Headers.Cookie = $"{TenantContext.HouseholdCookie}={p}";
        return new TenantContext(new HttpContextAccessor { HttpContext = http }, Advisors);
    }

    [Test]
    public async Task An_owner_sees_their_own_home_and_a_forged_cookie_changes_nothing()
    {
        var annette = (await Accounts.RegisterAsync("annette@example.dk", "elpriser2026", "Annette")).User!;
        var bent = (await Accounts.RegisterAsync("bent@example.dk", "elpriser2026", "Bent")).User!;

        Tenant(annette, pickedHousehold: bent.HouseholdId).CurrentHouseholdId().Should().Be(annette.HouseholdId);
    }

    [Test]
    public async Task An_advisor_reaches_a_customer_only_with_a_live_grant()
    {
        var annette = (await Accounts.RegisterAsync("annette@example.dk", "elpriser2026", "Annette")).User!;
        var bent = (await Accounts.RegisterAsync("bent@example.dk", "elpriser2026", "Bent")).User!;
        var martin = (await Accounts.RegisterAdvisorAsync("martin@example.dk", "raadgiver123", "Martin")).User!;

        Tenant(martin, annette.HouseholdId).CurrentHouseholdId().Should().BeNull("no code redeemed yet");

        var code = await Advisors.CreateCodeAsync(annette.HouseholdId!.Value);
        await Advisors.RedeemAsync(code, martin.Id);
        Tenant(martin, annette.HouseholdId).CurrentHouseholdId().Should().Be(annette.HouseholdId);
        Tenant(martin, bent.HouseholdId).CurrentHouseholdId().Should().BeNull("Bent never gave a code");
        Tenant(martin).CurrentHouseholdId().Should().BeNull("no customer picked");

        var grant = (await Advisors.GrantsForHouseholdAsync(annette.HouseholdId.Value)).Single();
        await Advisors.RevokeAsync(annette.HouseholdId.Value, grant.Id);
        (await Tenant(martin, annette.HouseholdId).CurrentHouseholdIdAsync()).Should().BeNull("revoked = gone on the next request");
    }

    [Test]
    public async Task Two_households_never_share_data_in_the_registry()
    {
        var annette = (await Accounts.RegisterAsync("annette@example.dk", "elpriser2026", "Annette")).User!;
        var bent = (await Accounts.RegisterAsync("bent@example.dk", "elpriser2026", "Bent")).User!;
        var registry = new HouseholdRegistry(Factory);

        registry.Update(annette.HouseholdId!.Value, d => d.AdvisorNotes = "kun Annette");
        registry.Data(bent.HouseholdId!.Value).AdvisorNotes.Should().BeEmpty();
        new HouseholdRegistry(Factory).Data(annette.HouseholdId.Value).AdvisorNotes.Should().Be("kun Annette", "saved, not only cached");
    }
}

public class HealthTests
{
    private static readonly DateTime Start = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    [Test]
    public void A_fresh_start_is_healthy_and_a_silent_sync_loop_is_not()
    {
        HealthChecks.SyncItem(null, Start, Start.AddHours(1)).Ok.Should().BeTrue();
        HealthChecks.SyncItem(Start.AddHours(6), Start, Start.AddHours(12)).Ok.Should().BeTrue();
        HealthChecks.SyncItem(Start.AddHours(6), Start, Start.AddHours(20)).Ok.Should().BeFalse();
        HealthChecks.SyncItem(null, Start, Start.AddHours(14)).Ok.Should().BeFalse("never ran since start");
    }
}
