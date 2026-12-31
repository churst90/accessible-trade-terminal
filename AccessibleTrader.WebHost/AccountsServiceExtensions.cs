using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using AccessibleTrader.Core.Services;
using AccessibleTrader.WebHost.Account;
using AccessibleTrader.WebHost.Services;

namespace AccessibleTrader.WebHost
{
    /// <summary>
    /// Wires hosted multi-user accounts: ASP.NET Core Identity (self-hosted email +
    /// password) plus per-user persistence routing. Call ONLY when accounts are enabled,
    /// AFTER <c>AddAccessibleTraderWebHostServices</c> — the registrations here override the
    /// single-user defaults. The local/demo modes (which never call this) and the MAUI head
    /// are unaffected. See docs/archive/HOSTED_AUTH_PERSISTENCE_DESIGN.md.
    /// </summary>
    public static class AccountsServiceExtensions
    {
        public static IServiceCollection AddHostedAccounts(
            this IServiceCollection services, string? dataRoot, IConfiguration? configuration = null)
        {
            // ── Per-user state routing (overrides the single-user defaults) ─────────
            // NOTE: these RemoveAll calls matter — adding a second registration changes
            // *resolution* but leaves the original descriptor in the collection, and
            // ValidateOnBuild validates every descriptor. So replace, don't just add.
            services.AddHttpContextAccessor();
            services.AddScoped<ICurrentUser, CurrentUser>();

            // Route AppDataDirectory per circuit-user; CacheDirectory stays shared.
            services.RemoveAll<IPlatformPathService>();
            services.AddScoped<IPlatformPathService>(sp =>
                new UserScopedPathService(sp.GetRequiredService<ICurrentUser>(), accountsEnabled: true, dataRoot));

            // FileCache used IPlatformPathService and was a Singleton — make it per-circuit
            // so it doesn't capture the now-Scoped path service. (Per-user cache for the
            // first cut; a shared symbol-keyed pool is the documented future optimisation.)
            services.RemoveAll<ICacheService>();
            services.AddScoped<ICacheService, FileCacheService>();

            // Secrets stay process-wide (shared DataProtection store, not per-user). Give the
            // Singleton a NON-scoped path so it doesn't capture the per-user path service. Pin it
            // under this instance's own data root when one is configured, so a hosted instance is
            // self-contained and can't collide with a co-located demo — both otherwise resolve to
            // the default ~/.local/share/AccessibleTrader and clobber each other's encrypted
            // market-data secret (last writer wins). Falls back to the OS default when no root set.
            var sharedSecretPaths = string.IsNullOrWhiteSpace(dataRoot)
                ? new WebHostPathService()
                : new WebHostPathService(dataRoot!);
            // Same reasoning for the instance's own (non-per-user) paths: they must NOT come
            // from the now per-user path service, and they must land under this instance's
            // data root rather than the OS default, so a hosted instance's host-level audit
            // log is self-contained and cannot collide with a co-located demo's.
            services.RemoveAll<InstancePaths>();
            services.AddSingleton(new InstancePaths(sharedSecretPaths));

            // The FRED feed is one per process (its key comes from the process-wide key service and
            // the figures are the same for every user), so its cache sits under the instance's own
            // paths too, not the per-user ones a Singleton cannot hold.
            services.RemoveAll<AccessibleTrader.Core.Services.MarketEvents.MarketEventFredFeed>();
            services.AddSingleton(sp => new AccessibleTrader.Core.Services.MarketEvents.MarketEventFredFeed(
                sp.GetRequiredService<IApiKeyService>(),
                sharedSecretPaths,
                sp.GetRequiredService<ILogger<AccessibleTrader.Core.Services.MarketEvents.MarketEventFredFeed>>()));

            // Kalshi needs no key, but its cache is process-wide in the same way, so it must also
            // sit under this instance's own data root rather than a per-user path.
            services.RemoveAll<AccessibleTrader.Core.Services.MarketEvents.MarketEventKalshiFeed>();
            services.AddSingleton(sp => new AccessibleTrader.Core.Services.MarketEvents.MarketEventKalshiFeed(
                sharedSecretPaths,
                sp.GetRequiredService<ILogger<AccessibleTrader.Core.Services.MarketEvents.MarketEventKalshiFeed>>(),
                sp.GetRequiredService<AccessibleTrader.Core.Services.MarketEvents.IMarketEventFigureFeed>()));

            services.RemoveAll<WebHostSecureStorageService>();
            services.AddSingleton<WebHostSecureStorageService>(sp =>
                new WebHostSecureStorageService(
                    sp.GetRequiredService<IDataProtectionProvider>(),
                    sharedSecretPaths,
                    sp.GetService<ILogger<WebHostSecureStorageService>>()));

            // ── Identity: self-hosted email + password, no email confirmation yet ───
            string authDbDir = string.IsNullOrWhiteSpace(dataRoot) ? new WebHostPathService().AppDataDirectory : dataRoot!;
            Directory.CreateDirectory(authDbDir);
            services.AddDbContext<AuthDbContext>(o =>
                o.UseSqlite($"Data Source={Path.Combine(authDbDir, "auth.db")}"));

            services.AddIdentityCore<AppUser>(o =>
                {
                    o.Password.RequiredLength = 10;
                    o.Password.RequireNonAlphanumeric = false;   // length over symbol-soup (a11y-friendly, equally strong)
                    o.User.RequireUniqueEmail = true;
                    o.SignIn.RequireConfirmedAccount = false;    // sign-in never waits for it; alerts while away do (AccountEmailConfirmation)
                    o.Lockout.MaxFailedAccessAttempts = 10;      // brute-force guard
                    o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15); // cool-off after the limit
                    o.Lockout.AllowedForNewUsers = true;         // enforce lockout for accounts created here
                })
                .AddEntityFrameworkStores<AuthDbContext>()
                .AddSignInManager()
                .AddDefaultTokenProviders();

            services.AddAuthentication(IdentityConstants.ApplicationScheme)
                .AddIdentityCookies();

            // Send unauthenticated visitors to the accessible login page.
            services.Configure<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme, o =>
            {
                o.LoginPath = "/account/login";
                o.LogoutPath = "/account/logout";
                o.AccessDeniedPath = "/account/login";
                // Public site is HTTPS-only behind nginx (UseForwardedHeaders makes the
                // request scheme HTTPS): mark the auth cookie Secure + HttpOnly + SameSite=Lax
                // (Lax still flows on the top-level GET back from the login form POST).
                o.Cookie.SecurePolicy = Microsoft.AspNetCore.Http.CookieSecurePolicy.Always;
                o.Cookie.HttpOnly = true;
                o.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Lax;
                // Neutral cookie name (drops the default ".AspNetCore.Identity.Application"
                // fingerprint). The __Host- prefix pins the cookie to this exact host over
                // HTTPS and requires Secure + Path=/ + no Domain — Secure is already set
                // above, so lock Path to "/" and leave Domain unset to satisfy the prefix.
                o.Cookie.Name = "__Host-att.auth";
                o.Cookie.Path = "/";
                o.SlidingExpiration = true;
                o.ExpireTimeSpan = TimeSpan.FromDays(14);
            });

            // Single sign-on with the central codyhurst.com account system. Inert unless
            // Sso:TerminalSecret is set: with no secret nothing below is registered, the cookie
            // keeps the settings above and every account page behaves as before.
            var sso = configuration == null ? new SsoOptions() : SsoOptions.From(configuration);
            if (sso.Enabled)
            {
                services.AddSingleton(sso);
                services.AddSingleton(sp => new SsoTokenValidator(sso, sp.GetService<TimeProvider>() ?? TimeProvider.System));
                // An absolute session, not a sliding one: a ban on the central side takes effect
                // within hours, and the visitor is then sent through single sign-on again unasked.
                services.PostConfigure<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme, o =>
                {
                    o.SlidingExpiration = false;
                    o.ExpireTimeSpan = SsoOptions.SessionLifetime;
                    // A user the central site just deleted is signed out on the next request.
                    var stamp = o.Events.OnValidatePrincipal;
                    o.Events.OnValidatePrincipal = async c =>
                    {
                        if (AccountDeletion.WasDeleted(c.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value))
                        {
                            c.RejectPrincipal();
                            await c.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                            return;
                        }
                        await stamp(c);
                    };
                });
            }

            services.AddAuthorization();
            services.AddCascadingAuthenticationState();

            // Re-check a LIVE CIRCUIT's principal, not just the request that booted it.
            //
            // Blazor's default ServerAuthenticationStateProvider captures the principal once
            // and never looks again, so password reset, 2FA enrollment, lockout and sign-out
            // did not evict an already-open session — a stolen session survived the victim's
            // own remediation until the tab closed or the process restarted. This is the stock
            // .NET Identity-on-Blazor arrangement, which this app had simply never registered.
            services.AddScoped<Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider,
                               IdentityRevalidatingAuthenticationStateProvider>();

            // ...and make the HTTP side's window match. Without this the cookie's stamp is
            // revalidated on the framework default, which is looser than the circuit's.
            services.Configure<Microsoft.AspNetCore.Identity.SecurityStampValidatorOptions>(o =>
                o.ValidationInterval = TimeSpan.FromMinutes(5));

            // Razor Pages host the accessible login/register/logout forms — server-rendered
            // (built-in antiforgery), independent of the Blazor render-mode pipeline.
            services.AddRazorPages().AddMvcOptions(o =>
            {
                if (sso.Enabled) o.Filters.Add<SsoPageRedirectFilter>();
            });

            // Outbound account mail (Brevo SMTP) and the per-address reset-email throttle.
            // Accounts-only, like everything in this method: desktop and --demo must not
            // resolve mail services they will never use.
            services.AddSingleton<IAccountEmailSender, SmtpAccountEmailSender>();
            services.AddSingleton<PasswordResetEmailThrottle>();
            services.AddSingleton<AccountEmailConfirmation>();
            services.AddSingleton<AwayAlertMailer>();
            services.AddSingleton<AlertStopLinks>();
            services.AddScoped<AccessibleTrader.Core.Services.Alerts.IAlertsWhileAway, HostedAlertsWhileAway>();

            // Desktop sign-in: the signing key (a file under the data root, protected by the DataProtection
            // ring), the device sessions in auth.db, and the short-lived in-memory sign-in state.
            services.AddSingleton(sp => new DeviceSigningKeys(
                authDbDir, sp.GetRequiredService<IDataProtectionProvider>(), sp.GetRequiredService<ILogger<DeviceSigningKeys>>()));
            services.AddSingleton(sp => new DeviceSessionStore(
                sp.GetRequiredService<IServiceScopeFactory>(), sp.GetService<TimeProvider>() ?? TimeProvider.System));
            // Notices for the relay (devices revoked, account deleted), delivered once a relay is configured.
            services.AddHostedService<RelayOutboxService>();
            services.AddSingleton(sp => new DeviceAuthorizations(sp.GetService<TimeProvider>() ?? TimeProvider.System));
            services.AddSingleton(sp => new DeviceLimiters(sp.GetService<TimeProvider>() ?? TimeProvider.System));

            return services;
        }
    }
}
