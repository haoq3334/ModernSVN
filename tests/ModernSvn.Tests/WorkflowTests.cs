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
        return passed;
    }
}
