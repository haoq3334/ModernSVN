using System;
using System.IO;
using System.Linq;
using System.Threading;
using ModernSvn.Core;

internal static class WorkflowTests
{
    private static int passed;
    private static void Check(bool ok, string label)
    { if (!ok) throw new Exception("FAIL: " + label); passed++; Console.WriteLine("PASS: " + label); }
    private static void Reject(Action action, string label)
    {
        bool rejected = false;
        try { action(); } catch (InvalidOperationException) { rejected = true; } catch (ArgumentException) { rejected = true; }
        Check(rejected, label);
    }
    public static int Run(string svn, string admin, string fixture)
    {
        var repo = Path.Combine(fixture, "workflow-repo");
        var wc = Path.Combine(fixture, "workflow 中文@wc"); var peer = Path.Combine(fixture, "workflow-peer");
        Program.Run(admin, "create", repo);
        var url = new Uri(repo).AbsoluteUri;
        Program.Run(svn, "checkout", url, wc);
        var a = Path.Combine(wc, "a.txt"); var b = Path.Combine(wc, "b.txt");
        File.WriteAllText(a, "base a\n"); File.WriteAllText(b, "base b\n");
        Program.Run(svn, "add", "--", a + "@", b + "@");
        Program.Run(svn, "commit", "-m", "seed", "--", wc + "@");
        Program.Run(svn, "checkout", url, peer);
        File.AppendAllText(Path.Combine(peer, "a.txt"), "remote\n");
        Program.Run(svn, "commit", "-m", "remote", "--", peer + "@");
        File.AppendAllText(b, "local\n");
        var recovery = Path.Combine(fixture, "recovery");
        var client = new SvnClient(svn, recovery);
        client.UpdateAsync(wc, CancellationToken.None).GetAwaiter().GetResult();
        Check(File.ReadAllText(a).Contains("remote"), "Update retrieves remote change");
        Check(File.ReadAllText(b).Contains("local"), "Update preserves unrelated local modification");
        Reject(() => client.UpdateAsync(fixture, CancellationToken.None).GetAwaiter().GetResult(), "Update rejects non-working-copy root");
        File.WriteAllText(a, "local conflict\n"); File.WriteAllText(Path.Combine(peer, "a.txt"), "remote conflict\n");
        Program.Run(svn, "commit", "-m", "conflicting remote", "--", peer + "@");
        try { client.UpdateAsync(wc, CancellationToken.None).GetAwaiter().GetResult(); } catch (InvalidOperationException) { }
        Check(client.ReadAsync(wc, CancellationToken.None).Result.Entries.Any(x => x.Item == "conflicted"), "Update postpones real text conflict without prompting");
        Reject(() => client.UpdateAsync(wc, CancellationToken.None).GetAwaiter().GetResult(), "Update blocks unresolved conflict");
        Program.Run(svn, "revert", "--depth", "infinity", "--", wc + "@");
        var addedDir = Path.Combine(wc, "new 中文@dir"); Directory.CreateDirectory(addedDir);
        var newFile = Path.Combine(addedDir, "new.txt"); File.WriteAllText(newFile, "new content");
        client.AddAsync(wc, new[] { addedDir }, CancellationToken.None).GetAwaiter().GetResult();
        Check(client.ReadAsync(wc, CancellationToken.None).Result.Entries.Count(x => x.Item == "added") == 2, "Add schedules Unicode directory and child recursively");
        Reject(() => client.AddAsync(wc, new[] { a }, CancellationToken.None).GetAwaiter().GetResult(), "Add rejects already-versioned target");
        Reject(() => client.DeleteAsync(wc, new[] { repo }, CancellationToken.None).GetAwaiter().GetResult(), "Delete rejects outside target");
        File.AppendAllText(b, "preserve this edit");
        client.DeleteAsync(wc, new[] { b }, CancellationToken.None).GetAwaiter().GetResult();
        Check(File.ReadAllText(b).Contains("preserve this edit"), "Delete keeps modified local file intact");
        Check(client.ReadAsync(wc, CancellationToken.None).Result.Entries.Any(x => x.Item == "deleted" && x.Path.EndsWith("b.txt")), "Delete schedules selected file only");
        Reject(() => client.DeleteAsync(wc, new[] { Path.Combine(wc, ".svn") }, CancellationToken.None).GetAwaiter().GetResult(), "Delete rejects SVN administrative directory");
        var nestedRepo = Path.Combine(wc, "nested-checkout");
        Program.Run(svn, "checkout", url, nestedRepo);
        Reject(() => client.AddAsync(wc, new[] { nestedRepo }, CancellationToken.None).GetAwaiter().GetResult(), "Add rejects nested working copy");
        var revertResult = client.RevertAsync(wc, new[] { b }, CancellationToken.None).GetAwaiter().GetResult();
        Check(!client.ReadAsync(wc, CancellationToken.None).Result.Entries.Any(x => x.Item == "deleted" && x.Path.EndsWith("b.txt")), "Revert restores scheduled file deletion");
        Check(Directory.GetFiles(recovery, "b.txt", SearchOption.AllDirectories).Any(p => File.ReadAllText(p).Contains("preserve this edit")), "Revert saves edited file bytes before restoring BASE");
        Check(revertResult.Contains(recovery), "Revert reports recovery path");
        File.AppendAllText(a, "change selected\n"); File.AppendAllText(b, "keep unselected\n");
        Program.Run(svn, "propset", "test:revert", "property value", "--", a + "@");
        client.RevertAsync(wc, new[] { a }, CancellationToken.None).GetAwaiter().GetResult();
        Check(!File.ReadAllText(a).Contains("change selected") && File.ReadAllText(b).Contains("keep unselected"), "Revert affects selected target only");
        Check(Directory.GetFiles(recovery, "changes.patch", SearchOption.AllDirectories).Any(p => File.ReadAllText(p).Contains("test:revert")), "Revert snapshot preserves property patch");
        client.RevertAsync(wc, new[] { addedDir }, CancellationToken.None).GetAwaiter().GetResult();
        Check(File.ReadAllText(newFile) == "new content", "Revert scheduled directory addition keeps local file");
        Reject(() => client.RevertAsync(wc, new[] { addedDir }, CancellationToken.None).GetAwaiter().GetResult(), "Revert refuses unversioned-only target");
        var badRecoveryClient = new SvnClient(svn, Path.Combine(wc, "unsafe-recovery"));
        Reject(() => badRecoveryClient.RevertAsync(wc, new[] { b }, CancellationToken.None).GetAwaiter().GetResult(), "Revert refuses backup directory inside working copy");
        Check(File.ReadAllText(b).Contains("keep unselected"), "Rejected Revert leaves modification intact");
        var diff = client.DiffAsync(wc, new[] { b }, CancellationToken.None).GetAwaiter().GetResult();
        Check(diff.Contains("+keep unselected"), "Diff shows local text change");
        Program.Run(svn, "propset", "test:diff", "value", "--", b + "@");
        Check(client.DiffAsync(wc, new[] { b }, CancellationToken.None).Result.Contains("test:diff"), "Diff includes property changes");
        Check(File.ReadAllText(b).Contains("keep unselected"), "Diff leaves source unchanged");
        var preview = Path.Combine(wc, "preview 中文@.txt"); File.WriteAllText(preview, "preview text");
        Check(client.DiffAsync(wc, new[] { preview }, CancellationToken.None).Result.Contains("preview text"), "Diff previews unversioned Unicode @ file");
        var binary = Path.Combine(wc, "binary.bin"); File.WriteAllBytes(binary, new byte[] { 0, 1, 2, 3 });
        Check(client.DiffAsync(wc, new[] { binary }, CancellationToken.None).Result.Contains("二进制"), "Diff identifies unversioned binary file");
        Reject(() => client.DiffAsync(wc, new[] { repo }, CancellationToken.None).GetAwaiter().GetResult(), "Diff rejects outside working copy");
        client.AddAsync(wc, new[] { addedDir }, CancellationToken.None).GetAwaiter().GetResult();
        var plan = client.PrepareCommitAsync(wc, new[] { newFile }, CancellationToken.None).Result;
        Check(plan.Targets.Contains(addedDir) && plan.Targets.Contains(newFile), "Commit plan includes required added parent directory");
        Reject(() => client.CommitAsync(wc, new[] { newFile }, "stale confirmation", CancellationToken.None, new[] { newFile }).GetAwaiter().GetResult(), "Commit refuses changed confirmed scope");
        client.CommitAsync(wc, new[] { newFile }, "directory child", CancellationToken.None, plan.Targets).GetAwaiter().GetResult();
        Check(!client.ReadAsync(wc, CancellationToken.None).Result.Entries.Any(x => x.Item == "added"), "Commit added file and required directory atomically");
        var copyFile = Path.Combine(wc, "copy@file.txt");
        Program.Run(svn, "copy", "--", newFile + "@", copyFile + "@");
        client.CommitAsync(wc, new[] { copyFile }, "copy history", CancellationToken.None).GetAwaiter().GetResult();
        Check(File.ReadAllText(copyFile) == "new content", "Commit copied file with history");
        var movedFile = Path.Combine(wc, "moved@file.txt");
        Program.Run(svn, "move", "--", copyFile + "@", movedFile);
        Reject(() => client.RevertAsync(wc, new[] { movedFile }, CancellationToken.None).GetAwaiter().GetResult(), "Revert requires explicit selection of both move endpoints");
        client.RevertAsync(wc, new[] { copyFile, movedFile }, CancellationToken.None).GetAwaiter().GetResult();
        Check(File.Exists(copyFile), "Revert both move endpoints restores source");
        if (File.Exists(movedFile)) File.Delete(movedFile);
        Program.Run(svn, "move", "--", copyFile + "@", movedFile);
        client.CommitAsync(wc, new[] { movedFile }, "move history", CancellationToken.None).GetAwaiter().GetResult();
        Check(!File.Exists(copyFile) && File.ReadAllText(movedFile) == "new content", "Commit automatically includes paired move source");
        var copiedDir = Path.Combine(wc, "copied-dir");
        Program.Run(svn, "copy", "--", addedDir + "@", copiedDir + "@");
        client.CommitAsync(wc, new[] { copiedDir }, "copy directory", CancellationToken.None).GetAwaiter().GetResult();
        Check(File.Exists(Path.Combine(copiedDir, "new.txt")), "Commit directory copy retains children");
        var movedDir = Path.Combine(wc, "moved-dir");
        Program.Run(svn, "move", "--", copiedDir + "@", movedDir);
        client.CommitAsync(wc, new[] { movedDir }, "move directory", CancellationToken.None).GetAwaiter().GetResult();
        Check(!Directory.Exists(copiedDir) && File.Exists(Path.Combine(movedDir, "new.txt")), "Commit directory move pairs source and destination");
        Program.Run(svn, "update", "--non-interactive", "--accept", "postpone", "--", peer + "@");
        File.WriteAllText(a, "local conflict again\n"); File.WriteAllText(Path.Combine(peer, "a.txt"), "other conflict again\n");
        Program.Run(svn, "commit", "-m", "conflict for resolve", "--", peer + "@");
        try { client.UpdateAsync(wc, CancellationToken.None).GetAwaiter().GetResult(); } catch (InvalidOperationException) { }
        Reject(() => client.ResolveAsync(wc, new[] { a }, CancellationToken.None).GetAwaiter().GetResult(), "Resolve refuses untouched conflict markers");
        File.WriteAllText(a, "manually merged result\n");
        client.ResolveAsync(wc, new[] { a }, CancellationToken.None).GetAwaiter().GetResult();
        Check(!client.ReadAsync(wc, CancellationToken.None).Result.Entries.Any(x => x.Item == "conflicted"), "Resolve clears real conflict after manual edit");
        Check(File.ReadAllText(a) == "manually merged result\n", "Resolve working preserves edited content");
        Reject(() => client.ResolveAsync(wc, new[] { b }, CancellationToken.None).GetAwaiter().GetResult(), "Resolve refuses non-conflicted target");
        var journal = OperationJournal.Record(wc, "test operation", "result preserved", true, Path.Combine(fixture, "logs"));
        Check(System.Xml.Linq.XDocument.Load(journal).Root.Element("result").Value == "result preserved", "Operation journal persists result metadata");
        var snapshot = client.ReadSnapshotAsync(wc, CancellationToken.None).Result;
        Check(snapshot.Glyph(b) == SvnGlyphKind.Changed && snapshot.Glyph(newFile) == SvnGlyphKind.Clean, "Verbose status snapshot distinguishes clean and changed files");
        Check(snapshot.Glyph(preview) == SvnGlyphKind.Unversioned, "Status snapshot identifies unversioned item");
        Check(snapshot.Glyph(Path.Combine(fixture, "outside.txt")) == SvnGlyphKind.None, "Status snapshot does not invent status outside cache");
        Check(snapshot.Glyph("C:\\invalid\0name") == SvnGlyphKind.None, "Status snapshot ignores invalid IDE canonical path");
        var confirmedBytes = File.ReadAllBytes(b);
        var confirmedTime = File.GetLastWriteTimeUtc(b);
        var beforeContentChange = client.PrepareCommitAsync(wc, new[] { b }, CancellationToken.None).Result;
        var changedBytes = (byte[])confirmedBytes.Clone(); changedBytes[0] ^= 1;
        File.WriteAllBytes(b, changedBytes); File.SetLastWriteTimeUtc(b, confirmedTime);
        Reject(() => client.CommitAsync(wc, new[] { b }, "stale bytes", CancellationToken.None, beforeContentChange.Targets, beforeContentChange.Fingerprint).GetAwaiter().GetResult(), "Commit refuses changed bytes with unchanged length timestamp and modified status");
        Check(File.ReadAllBytes(b).SequenceEqual(changedBytes), "Rejected stale commit preserves local bytes");
        File.WriteAllBytes(b, confirmedBytes);
        var beforePropertyChange = client.PrepareCommitAsync(wc, new[] { b }, CancellationToken.None).Result;
        Program.Run(svn, "propset", "test:diff", "another value", "--", b + "@");
        Reject(() => client.CommitAsync(wc, new[] { b }, "stale property", CancellationToken.None, beforePropertyChange.Targets, beforePropertyChange.Fingerprint).GetAwaiter().GetResult(), "Commit refuses changed property value while properties remain modified");
        Program.Run(svn, "propset", "test:directory", "first", "--", addedDir + "@");
        var beforeDirectoryProperty = client.PrepareCommitAsync(wc, new[] { addedDir }, CancellationToken.None).Result;
        Program.Run(svn, "propset", "test:directory", "second", "--", addedDir + "@");
        Reject(() => client.CommitAsync(wc, new[] { addedDir }, "stale directory property", CancellationToken.None, beforeDirectoryProperty.Targets, beforeDirectoryProperty.Fingerprint).GetAwaiter().GetResult(), "Commit guards directory property values");
        var stablePlan = client.PrepareCommitAsync(wc, new[] { addedDir }, CancellationToken.None).Result;
        client.CommitAsync(wc, new[] { addedDir }, "confirmed directory property", CancellationToken.None, stablePlan.Targets, stablePlan.Fingerprint).GetAwaiter().GetResult();
        Check(!client.ReadAsync(wc, CancellationToken.None).Result.Entries.Any(x => x.Path == addedDir), "Unchanged content fingerprint allows confirmed commit");
        var beforeStateChange = client.PrepareCommitAsync(wc, new[] { b }, CancellationToken.None).Result;
        Program.Run(svn, "propset", "test:scope-change", "new state", "--", b + "@");
        // props was already modified, so transition the selected file to scheduled deletion instead.
        client.DeleteAsync(wc, new[] { b }, CancellationToken.None).GetAwaiter().GetResult();
        Reject(() => client.CommitAsync(wc, new[] { b }, "changed state", CancellationToken.None, beforeStateChange.Targets, beforeStateChange.Fingerprint).GetAwaiter().GetResult(), "Commit refuses status change after confirmation even with same path");
        client.DeleteAsync(wc, new[] { movedDir }, CancellationToken.None).GetAwaiter().GetResult();
        Check(File.Exists(Path.Combine(movedDir, "new.txt")), "Directory Delete preserves local subtree");
        client.CommitAsync(wc, new[] { movedDir }, "delete directory", CancellationToken.None).GetAwaiter().GetResult();
        Check(client.ReadAsync(wc, CancellationToken.None).Result.Entries.Any(x => x.Item == "unversioned" && x.Path.Replace('/', '\\').TrimEnd('\\').EndsWith("moved-dir")), "Directory deletion commits while local subtree remains unversioned");
        return passed;
    }
}
