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
        var client = new SvnClient(svn);
        client.UpdateAsync(wc, CancellationToken.None).GetAwaiter().GetResult();
        Check(File.ReadAllText(a).Contains("remote"), "Update retrieves remote change");
        Check(File.ReadAllText(b).Contains("local"), "Update preserves unrelated local modification");
        Reject(() => client.UpdateAsync(fixture, CancellationToken.None).GetAwaiter().GetResult(), "Update rejects non-working-copy root");
        File.WriteAllText(a, "local conflict\n"); File.WriteAllText(Path.Combine(peer, "a.txt"), "remote conflict\n");
        Program.Run(svn, "commit", "-m", "conflicting remote", "--", peer + "@");
        try { client.UpdateAsync(wc, CancellationToken.None).GetAwaiter().GetResult(); } catch (InvalidOperationException) { }
        Check(client.ReadAsync(wc, CancellationToken.None).Result.Entries.Any(x => x.Item == "conflicted"), "Update postpones real text conflict without prompting");
        Reject(() => client.UpdateAsync(wc, CancellationToken.None).GetAwaiter().GetResult(), "Update blocks unresolved conflict");
        return passed;
    }
}
