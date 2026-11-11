using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Grid.AddinManager.Core;
using Xunit;

namespace Grid.AddinManager.Tests
{
    public class ChangeTests
    {
        static AddinEntry Scan(TempTree t, string name) => ManifestScanner.Scan(t.Roots).Entries.Single(e => e.Name == name);

        [Fact]
        public void Plans_rename_off_rename_on_and_nothing_when_already_there()
        {
            using (var t = new TempTree())
            {
                string on = t.Manifest(t.UserAddins, @"2025\A.addin", "A");
                t.Manifest(t.UserAddins, @"2025\B.addin.disabled", "B");

                FileOp off = ChangePlanner.Plan(Scan(t, "A"), false);
                Assert.Equal(OpKind.Rename, off.Kind);
                Assert.Equal(on, off.Source);
                Assert.Equal(on + ".disabled", off.Target);
                Assert.Null(ChangePlanner.Plan(Scan(t, "A"), true));

                FileOp onOp = ChangePlanner.Plan(Scan(t, "B"), true);
                Assert.EndsWith(@"2025\B.addin", onOp.Target);
                Assert.Null(ChangePlanner.Plan(Scan(t, "B"), false));
            }
        }

        [Fact]
        public void Duplicate_resolves_by_deleting_the_other_copy()
        {
            using (var t = new TempTree())
            {
                string on = t.Manifest(t.AllUsersAddins, @"2025\D.addin", "D");
                File.Copy(on, on + ".disabled");
                AddinEntry d = Scan(t, "D");

                Assert.Equal(new FileOp(OpKind.Delete, on + ".disabled").ToString(), ChangePlanner.Plan(d, true).ToString());
                Assert.Equal(new FileOp(OpKind.Delete, on).ToString(), ChangePlanner.Plan(d, false).ToString());
            }
        }

        [Fact]
        public void Runner_renames_and_deletes_with_backup()
        {
            using (var t = new TempTree())
            {
                string a = t.Manifest(t.UserAddins, @"2025\A.addin", "A");
                string d = t.Manifest(t.UserAddins, @"2025\D.addin", "D");
                File.Copy(d, d + ".disabled");
                string backups = Path.Combine(t.Dir, "backup");
                var runner = new ChangeRunner(new FailingElevator(), new ChangeLog(Path.Combine(t.Dir, "log.txt")), backups);

                ApplyReport report = runner.Apply(new[]
                {
                    new StagedChange(Scan(t, "A"), false),
                    new StagedChange(Scan(t, "D"), false),
                });

                Assert.Equal(2, report.Done.Count);
                Assert.Empty(report.Skipped);
                Assert.False(File.Exists(a));
                Assert.True(File.Exists(a + ".disabled"));
                Assert.False(File.Exists(d));
                Assert.True(File.Exists(d + ".disabled"));
                Assert.Single(Directory.GetFiles(backups, "D.addin", SearchOption.AllDirectories));
                Assert.Equal(2, File.ReadAllLines(Path.Combine(t.Dir, "log.txt")).Length);
            }
        }

        [Fact]
        public void Rename_refuses_to_overwrite()
        {
            using (var t = new TempTree())
            {
                string a = t.Manifest(t.UserAddins, @"2025\A.addin", "A");
                AddinEntry entry = Scan(t, "A");
                File.WriteAllText(a + ".disabled", "someone else's file");

                OpResult r = FileOps.Execute(ChangePlanner.Plan(entry, false), Path.Combine(t.Dir, "b"));

                Assert.False(r.Success);
                Assert.Contains("already exists", r.Error);
                Assert.True(File.Exists(a));
            }
        }

        [Fact]
        public void Denied_operations_go_to_the_elevator_together()
        {
            using (var t = new TempTree())
            {
                t.Manifest(t.AllUsersAddins, @"2025\P1.addin", "P1");
                t.Manifest(t.AllUsersAddins, @"2025\P2.addin", "P2");
                t.Manifest(t.UserAddins, @"2025\U.addin", "U");
                var elevator = new RecordingElevator();
                // Everything under ProgramData is "denied" as the user, as on a real computer.
                var runner = new ChangeRunner(elevator, null, Path.Combine(t.Dir, "b"),
                    (op, dir) => op.Source.Contains("ProgramData") ? OpResult.Denied(op) : FileOps.Execute(op, dir));

                ApplyReport report = runner.Apply(new[] { "P1", "P2", "U" }.Select(n => new StagedChange(Scan(t, n), false)).ToList());

                Assert.Equal(1, elevator.Calls);
                Assert.Equal(2, elevator.Ops.Count);
                Assert.Equal(3, report.Done.Count);
            }
        }

        [Fact]
        public void Declined_prompt_skips_only_the_admin_changes()
        {
            using (var t = new TempTree())
            {
                t.Manifest(t.AllUsersAddins, @"2025\P.addin", "P");
                t.Manifest(t.UserAddins, @"2025\U.addin", "U");
                var runner = new ChangeRunner(new DecliningElevator(), null, Path.Combine(t.Dir, "b"),
                    (op, dir) => op.Source.Contains("ProgramData") ? OpResult.Denied(op) : FileOps.Execute(op, dir));

                ApplyReport report = runner.Apply(new[] { "P", "U" }.Select(n => new StagedChange(Scan(t, n), false)).ToList());

                Assert.True(report.AdminDeclined);
                Assert.Equal(new[] { "U (2025)" }, report.Done);
                Assert.Single(report.Skipped);
                Assert.Contains("declined", report.Summary);
            }
        }

        [Fact]
        public void Ops_file_round_trip()
        {
            using (var t = new TempTree())
            {
                string path = OpsFile.NewPath(t.Dir);
                var ops = new List<FileOp>
                {
                    new FileOp(OpKind.Rename, @"C:\ProgramData\Autodesk\Revit\Addins\2025\Ação.addin", @"C:\ProgramData\Autodesk\Revit\Addins\2025\Ação.addin.disabled"),
                    new FileOp(OpKind.Delete, @"C:\ProgramData\Autodesk\Revit\Addins\2025\X.addin"),
                };
                OpsFile.Write(path, ops);

                List<FileOp> back = OpsFile.Read(path);
                Assert.Equal(ops.Select(o => o.ToString()), back.Select(o => o.ToString()));
                Assert.True(OpsFile.IsValidOpsPath(path));

                OpsFile.WriteResults(OpsFile.ResultPathFor(path), new[] { OpResult.Ok(back[0]), OpResult.Fail(back[1], "No\taccess\r\n") });
                OpResult[] results = OpsFile.ReadResults(OpsFile.ResultPathFor(path), back);
                Assert.True(results[0].Success);
                Assert.False(results[1].Success);
                Assert.Equal("No access  ", results[1].Error);
            }
        }

        [Fact]
        public void Ops_path_must_look_like_ours()
        {
            using (var t = new TempTree())
            {
                string other = t.Write("notes.txt", "# Grid.AddinManager operations v1");
                Assert.False(OpsFile.IsValidOpsPath(other));
                Assert.False(OpsFile.IsValidOpsPath(OpsFile.NewPath(t.Dir))); // does not exist
            }
        }

        [Fact]
        public void Elevated_apply_runs_allowed_lines_and_refuses_the_rest()
        {
            using (var t = new TempTree())
            {
                string a = t.Manifest(t.AllUsersAddins, @"2025\A.addin", "A");
                string outside = t.Write(@"Windows\evil.addin", "x");
                string ops = OpsFile.NewPath(t.Dir);
                OpsFile.Write(ops, new[]
                {
                    new FileOp(OpKind.Rename, a, a + ".disabled"),
                    new FileOp(OpKind.Delete, outside),
                });

                int code = ElevatedApply.Run(ops, new PathGuard(t.Roots), Path.Combine(t.Dir, "b"));

                Assert.Equal(0, code);
                OpResult[] results = OpsFile.ReadResults(OpsFile.ResultPathFor(ops), OpsFile.Read(ops));
                Assert.True(results[0].Success);
                Assert.False(results[1].Success);
                Assert.StartsWith("Refused", results[1].Error);
                Assert.True(File.Exists(outside));
                Assert.True(File.Exists(a + ".disabled"));
            }
        }

        sealed class FailingElevator : IElevator
        {
            public IReadOnlyList<OpResult> Run(IReadOnlyList<FileOp> ops) => throw new InvalidOperationException("not expected");
        }

        sealed class DecliningElevator : IElevator
        {
            public IReadOnlyList<OpResult> Run(IReadOnlyList<FileOp> ops) => throw new ElevationDeclinedException();
        }

        sealed class RecordingElevator : IElevator
        {
            public int Calls;
            public List<FileOp> Ops = new List<FileOp>();

            public IReadOnlyList<OpResult> Run(IReadOnlyList<FileOp> ops)
            {
                Calls++;
                Ops.AddRange(ops);
                return ops.Select(o => FileOps.Execute(o, Path.GetTempPath())).ToList();
            }
        }
    }
}
