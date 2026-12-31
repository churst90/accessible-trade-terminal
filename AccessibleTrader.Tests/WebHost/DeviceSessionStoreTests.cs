using AccessibleTrader.WebHost.Account;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.Tests.WebHost
{
    /// <summary>
    /// The refresh tokens of signed-in desktop apps. A stolen token is the way in, so the tests
    /// are about what stops it: the secret is never stored, a used token is replaced, a copy shown
    /// a second time signs the device out, and a device goes when the account does or its
    /// password changes.
    /// </summary>
    public sealed class DeviceSessionStoreTests : IDisposable
    {
        private const string Cody = "user-cody", Sam = "user-sam";
        private readonly string _dir = TestTemp.NewDir("att-devices-");
        private readonly ServiceProvider _services;
        private readonly Clock _clock = new();
        private readonly DeviceSessionStore _store;

        private sealed class Clock : TimeProvider
        {
            public DateTimeOffset Now { get; set; } = new(2027, 1, 5, 12, 0, 0, TimeSpan.Zero);
            public override DateTimeOffset GetUtcNow() => Now;
        }

        public DeviceSessionStoreTests()
        {
            string file = Path.Combine(_dir, "auth.db");
            _services = new ServiceCollection()
                .AddDbContext<AuthDbContext>(o => o.UseSqlite($"Data Source={file}"))
                .BuildServiceProvider();
            using (var scope = _services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
                AuthDbSchema.BringUpToDate(db);
                db.Users.Add(new AppUser { Id = Cody, UserName = "cody@example.com", Email = "cody@example.com", SecurityStamp = "stamp-1" });
                db.Users.Add(new AppUser { Id = Sam, UserName = "sam@example.com", Email = "sam@example.com", SecurityStamp = "stamp-2" });
                db.SaveChanges();
            }
            _store = new DeviceSessionStore(_services.GetRequiredService<IServiceScopeFactory>(), _clock);
        }

        public void Dispose()
        {
            _services.Dispose();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
        }

        private T Db<T>(Func<AuthDbContext, T> read)
        {
            using var scope = _services.CreateScope();
            return read(scope.ServiceProvider.GetRequiredService<AuthDbContext>());
        }

        private DeviceGrant SignIn(string user = Cody, string name = "CODY-PC") => _store.Create(user, name, "Windows")!;

        [Fact]
        public void Signing_in_gives_a_token_and_stores_only_its_hash()
        {
            var grant = SignIn();

            Assert.Equal(22, grant.SessionId.Length);
            Assert.Equal(66, grant.RefreshToken.Length);
            Assert.StartsWith(grant.SessionId + ".", grant.RefreshToken);
            var row = Db(db => db.DeviceSessions.AsNoTracking().Single());
            Assert.Equal(grant.SessionId, row.Id);
            Assert.Equal(Cody, row.UserId);
            Assert.Equal(64, row.RefreshHash.Length);
            Assert.DoesNotContain(grant.RefreshToken[23..], row.RefreshHash);
            Assert.DoesNotContain(grant.RefreshToken[23..], string.Join("|", row.DeviceName, row.Platform, row.SecurityStamp));
            Assert.Null(row.PreviousRefreshHash);
            Assert.Equal("stamp-1", row.SecurityStamp);
            // And nowhere in the file either: the secret is shown once.
            Assert.DoesNotContain(grant.RefreshToken[23..], Db(db => string.Join("|",
                db.Database.SqlQueryRaw<string>("SELECT RefreshHash AS Value FROM DeviceSessions").ToList())));
        }

        [Fact]
        public void Two_sign_ins_never_share_a_token()
        {
            var a = SignIn();
            var b = SignIn();

            Assert.NotEqual(a.SessionId, b.SessionId);
            Assert.NotEqual(a.RefreshToken, b.RefreshToken);
        }

        [Fact]
        public void Signing_in_an_unknown_account_gives_nothing()
        {
            Assert.Null(_store.Create("nobody", "PC", "Linux"));
            Assert.Equal(0, Db(db => db.DeviceSessions.Count()));
        }

        [Fact]
        public void Using_a_token_gives_a_new_one_and_the_old_one_stops_working()
        {
            var grant = SignIn();

            var first = _store.Rotate(grant.RefreshToken);

            Assert.Equal(DeviceRefreshOutcome.Refreshed, first.Outcome);
            Assert.Equal(Cody, first.UserId);
            Assert.Equal(grant.SessionId, first.SessionId);
            Assert.NotNull(first.RefreshToken);
            Assert.NotEqual(grant.RefreshToken, first.RefreshToken);
            // The new token is the one that works now.
            Assert.Equal(DeviceRefreshOutcome.Refreshed, _store.Rotate(first.RefreshToken).Outcome);
        }

        [Fact]
        public void The_old_token_is_not_accepted_after_a_rotation()
        {
            var grant = SignIn();
            _store.Rotate(grant.RefreshToken);

            Assert.NotEqual(DeviceRefreshOutcome.Refreshed, _store.Rotate(grant.RefreshToken).Outcome);
        }

        [Fact]
        public void A_rotation_is_kept_in_the_database()
        {
            // Not just held by the store: a second store over the same file sees it.
            var grant = SignIn();
            var next = _store.Rotate(grant.RefreshToken).RefreshToken!;
            var after = new DeviceSessionStore(_services.GetRequiredService<IServiceScopeFactory>(), _clock);

            Assert.Equal(DeviceRefreshOutcome.TokenReused, after.Rotate(grant.RefreshToken).Outcome);
            Assert.Equal(DeviceRefreshOutcome.Revoked, after.Rotate(next).Outcome);
        }

        [Fact]
        public void Showing_the_previous_token_again_signs_the_device_out()
        {
            var grant = SignIn();
            var next = _store.Rotate(grant.RefreshToken).RefreshToken!;

            var reuse = _store.Rotate(grant.RefreshToken);

            Assert.Equal(DeviceRefreshOutcome.TokenReused, reuse.Outcome);
            Assert.Null(reuse.RefreshToken);
            // The thief and the owner are both out: the newest token no longer works either.
            Assert.Equal(DeviceRefreshOutcome.Revoked, _store.Rotate(next).Outcome);
            Assert.Empty(_store.List(Cody));
            Assert.NotNull(Db(db => db.DeviceSessions.Single().RevokedUtc));
        }

        [Fact]
        public void A_token_two_rotations_old_is_just_invalid_and_signs_nobody_out()
        {
            var t1 = SignIn().RefreshToken;
            var t2 = _store.Rotate(t1).RefreshToken!;
            var t3 = _store.Rotate(t2).RefreshToken!;

            Assert.Equal(DeviceRefreshOutcome.Invalid, _store.Rotate(t1).Outcome);
            Assert.Equal(DeviceRefreshOutcome.Refreshed, _store.Rotate(t3).Outcome);
        }

        [Fact]
        public void The_wrong_secret_for_a_real_device_is_invalid_and_leaves_the_device_alone()
        {
            var grant = SignIn();
            string wrong = grant.SessionId + "." + new string('A', 43);

            Assert.Equal(DeviceRefreshOutcome.Invalid, _store.Rotate(wrong).Outcome);
            // Anyone can guess; a guess must not sign the owner out.
            Assert.Equal(DeviceRefreshOutcome.Refreshed, _store.Rotate(grant.RefreshToken).Outcome);
        }

        [Fact]
        public void The_right_secret_under_another_devices_id_is_invalid()
        {
            var a = SignIn(Cody, "A");
            var b = SignIn(Cody, "B");
            string crossed = b.SessionId + "." + a.RefreshToken[23..];

            Assert.Equal(DeviceRefreshOutcome.Invalid, _store.Rotate(crossed).Outcome);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("x")]
        [InlineData("abc.def")]
        [InlineData("AAAAAAAAAAAAAAAAAAAAAA.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]   // right shape, no such device
        [InlineData("AAAAAAAAAAAAAAAAAAAAAA!AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
        public void Anything_that_is_not_a_token_is_invalid(string? token)
        {
            Assert.Equal(DeviceRefreshOutcome.Invalid, _store.Rotate(token).Outcome);
        }

        [Fact]
        public void The_hash_is_compared_in_constant_time()
        {
            // Timing cannot be measured reliably in a unit test, so pin the way it is written: the
            // comparison goes through FixedTimeEquals and the hashes are never compared with == or Equals.
            string path = Path.Combine(RepoRoot(), "AccessibleTrader.WebHost", "Account", "DeviceSession.cs");
            Assert.True(File.Exists(path), path);
            string code = File.ReadAllText(path);

            Assert.Contains("CryptographicOperations.FixedTimeEquals(", code);
            Assert.DoesNotContain("RefreshHash ==", code);
            Assert.DoesNotContain("RefreshHash.Equals", code);
            Assert.DoesNotContain("presented ==", code);
            Assert.DoesNotContain("presented.Equals", code);
            Assert.DoesNotContain("string.Equals(presented", code);
        }

        private static string RepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "AccessibleTrader.slnx")))
                dir = dir.Parent;
            Assert.NotNull(dir);
            return dir!.FullName;
        }

        [Fact]
        public void A_device_unused_for_ninety_days_is_signed_out_but_ninety_exactly_is_fine()
        {
            var grant = SignIn();

            _clock.Now += TimeSpan.FromDays(90);
            var kept = _store.Rotate(grant.RefreshToken);
            Assert.Equal(DeviceRefreshOutcome.Refreshed, kept.Outcome);     // use resets the clock

            _clock.Now += TimeSpan.FromDays(90) + TimeSpan.FromSeconds(1);
            Assert.Equal(DeviceRefreshOutcome.Expired, _store.Rotate(kept.RefreshToken).Outcome);
            // Signed out for good, not just refused once.
            Assert.Equal(DeviceRefreshOutcome.Revoked, _store.Rotate(kept.RefreshToken).Outcome);
            Assert.NotNull(Db(db => db.DeviceSessions.Single().RevokedUtc));
        }

        [Fact]
        public void Using_a_device_keeps_it_alive_and_moves_its_last_used_time()
        {
            var grant = SignIn();
            _clock.Now += TimeSpan.FromDays(60);

            var t2 = _store.Rotate(grant.RefreshToken).RefreshToken!;
            _clock.Now += TimeSpan.FromDays(60);

            Assert.Equal(DeviceRefreshOutcome.Refreshed, _store.Rotate(t2).Outcome);
            Assert.Equal(_clock.Now, Db(db => db.DeviceSessions.Single().LastUsedUtc));
        }

        [Fact]
        public void A_device_is_refused_when_the_security_stamp_changed_since_the_grant()
        {
            var grant = SignIn();
            Db(db => db.Database.ExecuteSqlRaw("UPDATE AspNetUsers SET SecurityStamp = 'stamp-changed' WHERE Id = {0}", Cody));

            var r = _store.Rotate(grant.RefreshToken);

            Assert.Equal(DeviceRefreshOutcome.SecurityStampChanged, r.Outcome);
            Assert.Null(r.RefreshToken);
            Assert.Equal(DeviceRefreshOutcome.Revoked, _store.Rotate(grant.RefreshToken).Outcome);
        }

        [Fact]
        public void A_stamp_change_signs_out_only_that_accounts_devices()
        {
            var cody = SignIn(Cody);
            var sam = SignIn(Sam);
            Db(db => db.Database.ExecuteSqlRaw("UPDATE AspNetUsers SET SecurityStamp = 'changed' WHERE Id = {0}", Cody));

            Assert.Equal(DeviceRefreshOutcome.SecurityStampChanged, _store.Rotate(cody.RefreshToken).Outcome);
            Assert.Equal(DeviceRefreshOutcome.Refreshed, _store.Rotate(sam.RefreshToken).Outcome);
        }

        [Fact]
        public void A_locked_out_account_is_refused_without_signing_the_device_out()
        {
            var grant = SignIn();
            Db(db => db.Database.ExecuteSqlRaw(
                "UPDATE AspNetUsers SET LockoutEnabled = 1, LockoutEnd = {0} WHERE Id = {1}",
                _clock.Now.AddHours(1).ToString("O"), Cody));

            Assert.Equal(DeviceRefreshOutcome.LockedOut, _store.Rotate(grant.RefreshToken).Outcome);

            Db(db => db.Database.ExecuteSqlRaw("UPDATE AspNetUsers SET LockoutEnd = NULL WHERE Id = {0}", Cody));
            Assert.Equal(DeviceRefreshOutcome.Refreshed, _store.Rotate(grant.RefreshToken).Outcome);
        }

        [Fact]
        public void Revoking_one_device_leaves_the_others()
        {
            var pc = SignIn(Cody, "CODY-PC");
            var laptop = SignIn(Cody, "LAPTOP");

            Assert.True(_store.Revoke(Cody, pc.SessionId));

            Assert.Equal(DeviceRefreshOutcome.Revoked, _store.Rotate(pc.RefreshToken).Outcome);
            Assert.Equal(DeviceRefreshOutcome.Refreshed, _store.Rotate(laptop.RefreshToken).Outcome);
            Assert.Equal(["LAPTOP"], _store.List(Cody).Select(d => d.DeviceName));
        }

        [Fact]
        public void One_account_cannot_sign_out_anothers_device()
        {
            var cody = SignIn(Cody);

            Assert.False(_store.Revoke(Sam, cody.SessionId));
            Assert.False(_store.Revoke(Cody, "no-such-device"));
            Assert.Equal(DeviceRefreshOutcome.Refreshed, _store.Rotate(cody.RefreshToken).Outcome);
            // A device already signed out is not "revoked" a second time.
            Assert.True(_store.Revoke(Cody, cody.SessionId));
            Assert.False(_store.Revoke(Cody, cody.SessionId));
        }

        [Fact]
        public void Revoking_all_signs_out_every_device_of_that_account_only()
        {
            var a = SignIn(Cody, "A");
            var b = SignIn(Cody, "B");
            var sam = SignIn(Sam, "SAM-PC");

            Assert.Equal(2, _store.RevokeAll(Cody));

            Assert.Equal(DeviceRefreshOutcome.Revoked, _store.Rotate(a.RefreshToken).Outcome);
            Assert.Equal(DeviceRefreshOutcome.Revoked, _store.Rotate(b.RefreshToken).Outcome);
            Assert.Equal(DeviceRefreshOutcome.Refreshed, _store.Rotate(sam.RefreshToken).Outcome);
            Assert.Equal(0, _store.RevokeAll(Cody));
        }

        [Fact]
        public void The_list_shows_only_this_accounts_live_devices_newest_use_first()
        {
            var old = SignIn(Cody, "OLD");
            _clock.Now += TimeSpan.FromDays(1);
            var recent = SignIn(Cody, "RECENT");
            var gone = SignIn(Cody, "GONE");
            _store.Revoke(Cody, gone.SessionId);
            SignIn(Sam, "SAM-PC");
            _clock.Now += TimeSpan.FromDays(1);
            _store.Rotate(old.RefreshToken);                                 // OLD is now the freshest

            var list = _store.List(Cody);

            Assert.Equal(["OLD", "RECENT"], list.Select(d => d.DeviceName));
            Assert.Equal("Windows", list[0].Platform);
            Assert.Equal(recent.SessionId, list[1].Id);
        }

        [Fact]
        public void The_list_leaves_out_a_device_that_has_gone_stale()
        {
            SignIn(Cody, "STALE");
            _clock.Now += TimeSpan.FromDays(91);
            SignIn(Cody, "FRESH");

            Assert.Equal(["FRESH"], _store.List(Cody).Select(d => d.DeviceName));
        }

        [Fact]
        public void Device_names_are_cleaned_and_cut_like_display_names_are()
        {
            var a = _store.Create(Cody, "  CODY-PC\u0007\n  (work)  ", "Win  dows")!;
            var b = _store.Create(Cody, new string('x', 100), new string('p', 100))!;
            var c = _store.Create(Cody, "  \u0001 ", null)!;

            var rows = Db(db => db.DeviceSessions.AsNoTracking().ToDictionary(r => r.Id));
            Assert.Equal("CODY-PC (work)", rows[a.SessionId].DeviceName);
            Assert.Equal("Win dows", rows[a.SessionId].Platform);
            Assert.Equal(60, rows[b.SessionId].DeviceName.Length);
            Assert.Equal(30, rows[b.SessionId].Platform.Length);
            Assert.Equal("Unnamed device", rows[c.SessionId].DeviceName);
            Assert.Equal("Unknown", rows[c.SessionId].Platform);
        }

        [Fact]
        public void Deleting_the_account_deletes_its_devices()
        {
            SignIn(Cody, "A");
            SignIn(Cody, "B");
            SignIn(Sam, "SAM-PC");

            // Straight SQL, so it is the database's own cascade that is tested, not EF's.
            Db(db => db.Database.ExecuteSqlRaw("DELETE FROM AspNetUsers WHERE Id = {0}", Cody));

            Assert.Empty(_store.List(Cody));
            Assert.Equal(["SAM-PC"], Db(db => db.DeviceSessions.Select(d => d.DeviceName).ToList()));
        }

        [Fact]
        public void A_device_cannot_exist_without_its_account()
        {
            // The foreign key is enforced at all (SQLite leaves it off unless asked).
            Assert.ThrowsAny<Exception>(() => Db(db => db.Database.ExecuteSqlRaw(
                "INSERT INTO DeviceSessions (Id, UserId, DeviceName, Platform, CreatedUtc, LastUsedUtc, RefreshHash, SecurityStamp) "
                + "VALUES ('x', 'nobody', 'PC', 'Linux', '2027-01-01', '2027-01-01', 'h', 's')")));
        }
    }
}
