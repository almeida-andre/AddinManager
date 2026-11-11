using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Grid.AddinManager.Core;
using Xunit;

namespace Grid.AddinManager.Tests
{
    public class GuardTests
    {
        [Fact]
        public void Allows_turning_a_year_folder_manifest_on_and_off()
        {
            using (var t = new TempTree())
            {
                string a = t.Manifest(t.AllUsersAddins, @"2025\A.addin", "A");
                var guard = new PathGuard(t.Roots);

                Assert.Null(guard.Check(new FileOp(OpKind.Rename, a, a + ".disabled")));
                Assert.Null(guard.Check(new FileOp(OpKind.Rename, a + ".disabled", a)));
                Assert.Null(guard.Check(new FileOp(OpKind.Delete, a)));
            }
        }

        [Fact]
        public void Allows_bundle_modules()
        {
            using (var t = new TempTree())
            {
                string m = t.Manifest(t.AllUsersBundles, @"X.bundle\Contents\2025\X.addin", "X");
                Assert.Null(new PathGuard(t.Roots).Check(new FileOp(OpKind.Rename, m, m + ".disabled")));
            }
        }

        [Fact]
        public void Refuses_anything_else()
        {
            using (var t = new TempTree())
            {
                string a = t.Manifest(t.AllUsersAddins, @"2025\A.addin", "A");
                string sub = t.Manifest(t.AllUsersAddins, @"2025\Sub\S.addin", "S");
                string notBundle = t.Manifest(t.AllUsersBundles, @"Loose\Contents\L.addin", "L");
                string dll = Path.Combine(Path.GetDirectoryName(a), "A.dll");
                var guard = new PathGuard(t.Roots);

                Assert.NotNull(guard.Check(new FileOp(OpKind.Rename, a, Path.Combine(Path.GetDirectoryName(a), "B.addin"))));
                Assert.NotNull(guard.Check(new FileOp(OpKind.Delete, dll)));
                Assert.NotNull(guard.Check(new FileOp(OpKind.Delete, sub)));
                Assert.NotNull(guard.Check(new FileOp(OpKind.Delete, notBundle)));
                Assert.NotNull(guard.Check(new FileOp(OpKind.Delete, @"C:\Windows\System32\x.addin")));
                Assert.NotNull(guard.Check(new FileOp(OpKind.Delete, Path.GetDirectoryName(a) + @"\..\2025\A.addin")));
                Assert.NotNull(guard.Check(new FileOp(OpKind.Delete, "")));
            }
        }
    }

    public class ProfileTests
    {
        [Fact]
        public void Capture_save_load_and_compare()
        {
            using (var t = new TempTree())
            {
                t.Manifest(t.UserAddins, @"2025\A.addin", "A");
                t.Manifest(t.UserAddins, @"2025\B.addin.disabled", "B");
                t.Manifest(t.UserAddins, @"2025\C.addin", "C");
                List<AddinEntry> entries = ManifestScanner.Scan(t.Roots).Entries;

                // Saved with A off (a pending change), B off, C on.
                Profile p = ProfileLogic.Capture(" Light ", entries.Select(e => new KeyValuePair<AddinEntry, bool>(e, e.Name == "C")),
                    new DateTime(2026, 11, 11, 10, 15, 0));
                Assert.Equal("Light", p.Name);
                Assert.Equal("2026-11-11 10:15", p.Saved);

                var store = new ProfileStore(Path.Combine(t.Dir, @"roaming\profiles.json"));
                store.Save(new[] { p });
                Profile back = store.Load().Single();
                Assert.Equal(3, back.Items.Count);
                Assert.Equal(1, back.OnCount);

                // C is uninstalled since: the profile turns A off and leaves the rest.
                File.Delete(Path.Combine(t.UserAddins.Path, @"2025\C.addin"));
                ProfileDiff diff = ProfileLogic.Compare(back, ManifestScanner.Scan(t.Roots).Entries);
                Assert.Equal(2, diff.Matched);
                Assert.Equal(1, diff.NotInstalled);
                StagedChange change = Assert.Single(diff.Changes);
                Assert.Equal("A", change.Entry.Name);
                Assert.False(change.TurnOn);
            }
        }

        [Fact]
        public void Profile_resolves_duplicates()
        {
            using (var t = new TempTree())
            {
                string d = t.Manifest(t.AllUsersAddins, @"2025\D.addin", "D");
                List<AddinEntry> before = ManifestScanner.Scan(t.Roots).Entries;
                Profile p = ProfileLogic.Capture("All on", before.Select(e => new KeyValuePair<AddinEntry, bool>(e, true)), DateTime.Now);
                File.Copy(d, d + ".disabled");

                ProfileDiff diff = ProfileLogic.Compare(p, ManifestScanner.Scan(t.Roots).Entries);

                Assert.True(Assert.Single(diff.Changes).TurnOn);
            }
        }

        [Fact]
        public void Missing_profile_file_is_empty()
        {
            using (var t = new TempTree())
                Assert.Empty(new ProfileStore(Path.Combine(t.Dir, "none.json")).Load());
        }

        [Theory]
        [InlineData("", true)]
        [InlineData("dir", true)]
        [InlineData("DIROOTS one", true)]
        [InlineData("diroots 2026", false)]
        public void Text_filter(string query, bool expected)
        {
            Assert.Equal(expected, TextFilter.Matches(query, "DiRoots One", "DiRoots", "2025"));
        }
    }
}
