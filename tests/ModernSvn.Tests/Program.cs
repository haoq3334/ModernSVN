using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using ModernSvn.Core;

internal static class Program
{
    private static int passed;
    private static void Check(bool condition, string name)
    { if (!condition) throw new Exception("FAIL: " + name); Console.WriteLine("PASS: " + name); passed++; }
    private static void Reject(Action action, string name)
    {
        bool rejected = false;
        try { action(); } catch (ArgumentException) { rejected = true; } catch (InvalidOperationException) { rejected = true; }
        Check(rejected, name);
    }
    internal static string Run(string exe, params string[] arguments)
    {
        using (var p = Process.Start(new ProcessStartInfo(exe, string.Join(" ", arguments.Select(SvnClient.QuoteArgument)))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true }))
        {
            var output = p.StandardOutput.ReadToEndAsync(); var error = p.StandardError.ReadToEndAsync();
            p.WaitForExit();
            if (p.ExitCode != 0) throw new Exception(error.GetAwaiter().GetResult());
            return output.GetAwaiter().GetResult();
        }
    }
    public static int Main(string[] args)
    {
        try
        {
            string svn = args.Length > 0 ? args[0] : "svn.exe";
            string admin = args.Length > 1 ? args[1] : "svnadmin.exe";
            string fixture = args.Length > 2 ? args[2] : Path.Combine(Path.GetTempPath(), "ModernSVN-tests-" + Guid.NewGuid().ToString("N"));
            fixture = Path.GetFullPath(fixture.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(fixture);
            Console.WriteLine("Fixture retained: " + fixture);
            if (args.Length > 3 && args[3] == "--scale") return ScaleTests.Run(svn, admin, fixture);
            var repo = Path.Combine(fixture, "repo"); var wc = Path.Combine(fixture, "工作 副本@demo");
            Run(admin, "create", repo);
            Run(svn, "checkout", new Uri(repo).AbsoluteUri, wc);
            var tracked = Path.Combine(wc, "修改 & test.txt");
            File.WriteAllText(tracked, "initial");
            var deleted = Path.Combine(wc, "deleted.txt"); File.WriteAllText(deleted, "delete");
            var versionedDir = Path.Combine(wc, "tracked-dir"); Directory.CreateDirectory(versionedDir);
            File.WriteAllText(Path.Combine(versionedDir, "child.txt"), "nested seed");
            Run(svn, "add", "--", tracked + "@", deleted + "@", versionedDir + "@"); Run(svn, "commit", "-m", "initial", "--", wc + "@");
            var client = new SvnClient(svn);
            Check(client.ReadAsync(wc, CancellationToken.None).Result.Entries.Count == 0, "clean working copy");
            Check(Uri.UnescapeDataString(client.ReadAsync(wc, CancellationToken.None).Result.Url.TrimEnd('/')) == Uri.UnescapeDataString(new Uri(repo).AbsoluteUri.TrimEnd('/')), "Working copy exposes checkout root URL");
            Check(client.ReadAsync(versionedDir, CancellationToken.None).Result.Url == client.ReadAsync(wc, CancellationToken.None).Result.Url && client.ReadAsync(tracked, CancellationToken.None).Result.Url == client.ReadAsync(wc, CancellationToken.None).Result.Url, "Tracked directory and file input expose checkout root URL, not child URL");
            var partialWc = Path.Combine(fixture, "partial-checkout");
            var partialUrl = new Uri(repo).AbsoluteUri.TrimEnd('/') + "/tracked-dir";
            Run(svn, "checkout", partialUrl, partialWc);
            Check(Uri.UnescapeDataString(client.ReadAsync(partialWc, CancellationToken.None).Result.Url.TrimEnd('/')) == Uri.UnescapeDataString(partialUrl), "Subdirectory checkout exposes its own URL instead of repository root");
            File.AppendAllText(tracked, "modified"); File.Delete(deleted);
            File.WriteAllText(Path.Combine(wc, "new.txt"), "new");
            Run(svn, "propset", "test:property", "value", "--", tracked + "@");
            var nested = Path.Combine(wc, "nested"); Directory.CreateDirectory(nested);
            var copy = client.ReadAsync(nested, CancellationToken.None).GetAwaiter().GetResult();
            Check(string.Equals(copy.Root, wc, StringComparison.OrdinalIgnoreCase), "nested path resolves root with Unicode spaces and @");
            Check(copy.Url == client.ReadAsync(wc, CancellationToken.None).Result.Url, "Unversioned nested input retains checkout root URL");
            Check(copy.Entries.Any(x => x.Path.EndsWith("修改 & test.txt") && x.Item == "modified" && x.Properties == "modified"), "text and property modification");
            Check(copy.Entries.Any(x => x.Item == "missing"), "missing tracked file");
            Check(copy.Entries.Any(x => x.Item == "unversioned"), "unversioned items");
            File.WriteAllText(Path.Combine(wc, "added.txt"), "added");
            Run(svn, "add", "--", Path.Combine(wc, "added.txt") + "@");
            Check(client.ReadAsync(wc, CancellationToken.None).Result.Entries.Any(x => x.Item == "added"), "scheduled addition");
            try { client.ReadAsync(fixture, CancellationToken.None).GetAwaiter().GetResult(); throw new Exception("accepted non-WC"); }
            catch (InvalidOperationException) { Check(true, "non-working-copy error"); }
            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                try { client.ReadAsync(wc, cts.Token).GetAwaiter().GetResult(); throw new Exception("ignored cancellation"); }
                catch (OperationCanceledException) { Check(true, "cancellation"); }
            }
            try { new SvnClient(Path.Combine(fixture, "absent.exe")).ReadAsync(wc, CancellationToken.None).GetAwaiter().GetResult(); throw new Exception("accepted missing executable"); }
            catch (InvalidOperationException) { Check(true, "missing SVN diagnostic"); }
            var conflict = SvnClient.ParseStatus("<status><target path='x'><entry path='a&amp;b'><wc-status item='conflicted' props='conflicted' tree-conflicted='true' copied='true' switched='true'/></entry></target></status>").Single();
            Check(conflict.TreeConflicted && conflict.Copied && conflict.Switched && conflict.Path == "a&b", "conflict flags and XML escaping fixture");
            try { SvnClient.ParseStatus("<!DOCTYPE status [<!ENTITY x SYSTEM 'file:///C:/Windows/win.ini'>]><status>&x;</status>"); throw new Exception("DTD accepted"); }
            catch (System.Xml.XmlException) { Check(true, "DTD rejected"); }
            string commitMessage = "选择性提交：中文、引号 \" 与换行\n第二行 @ &";
            var commitOutput = client.CommitAsync(wc, new[] { tracked }, commitMessage, CancellationToken.None).GetAwaiter().GetResult();
            Check(!string.IsNullOrWhiteSpace(commitOutput), "commit returns SVN output");
            var afterCommit = client.ReadAsync(wc, CancellationToken.None).GetAwaiter().GetResult();
            Check(!afterCommit.Entries.Any(x => x.Path.EndsWith("修改 & test.txt")), "selected text and property changes committed");
            Check(afterCommit.Entries.Any(x => x.Item == "added") && afterCommit.Entries.Any(x => x.Item == "missing"), "unselected changes retained");
            var log = System.Xml.Linq.XDocument.Parse(Run(svn, "log", "--xml", "-l", "1", new Uri(repo).AbsoluteUri));
            Check(log.Descendants("msg").Single().Value == commitMessage, "UTF-8 multiline commit message round trip");
            Reject(() => client.CommitAsync(wc, new string[0], "empty", CancellationToken.None).GetAwaiter().GetResult(), "empty selection rejected");
            Reject(() => client.CommitAsync(wc, new[] { tracked }, " ", CancellationToken.None).GetAwaiter().GetResult(), "blank message rejected");
            Reject(() => client.CommitAsync(wc, new[] { Path.Combine(fixture, "outside.txt") }, "outside", CancellationToken.None).GetAwaiter().GetResult(), "outside working copy rejected");
            Reject(() => client.CommitAsync(wc, new[] { Path.Combine(wc, "new.txt") }, "unversioned", CancellationToken.None).GetAwaiter().GetResult(), "unversioned target rejected");
            Reject(() => client.CommitAsync(wc, new[] { deleted }, "missing", CancellationToken.None).GetAwaiter().GetResult(), "missing target rejected");
            Reject(() => client.CommitAsync(wc, new[] { tracked }, "stale", CancellationToken.None).GetAwaiter().GetResult(), "already clean target rejected by fresh status");
            client.CommitAsync(wc, new[] { Path.Combine(wc, "added.txt") }, "scheduled add", CancellationToken.None).GetAwaiter().GetResult();
            Check(!client.ReadAsync(wc, CancellationToken.None).Result.Entries.Any(x => x.Item == "added"), "scheduled file addition committed");
            Run(svn, "delete", "--", Path.Combine(wc, "added.txt") + "@");
            client.CommitAsync(wc, new[] { Path.Combine(wc, "added.txt") }, "scheduled deletion", CancellationToken.None).GetAwaiter().GetResult();
            Check(!client.ReadAsync(wc, CancellationToken.None).Result.Entries.Any(x => x.Item == "deleted"), "scheduled file deletion committed");
            Run(svn, "add", "--", nested + "@");
            Check(client.PrepareCommitAsync(wc, new[] { nested }, CancellationToken.None).Result.Targets.Any(p => p.EndsWith("nested")), "directory addition is planned explicitly");
            Run(svn, "move", "--", tracked + "@", Path.Combine(wc, "moved.txt"));
            Check(client.PrepareCommitAsync(wc, new[] { Path.Combine(wc, "moved.txt") }, CancellationToken.None).Result.Targets.Count == 2, "move plan includes both endpoints");
            Run(svn, "revert", "--depth", "infinity", "--", wc + "@");
            // A rejected repository hook must preserve pending edits and expose uncertainty.
            File.AppendAllText(tracked, "hook failure");
            File.WriteAllText(Path.Combine(repo, "hooks", "pre-commit.bat"), "@echo off\r\necho ModernSVN test rejection 1>&2\r\nexit /b 1\r\n");
            string failure = null;
            try { client.CommitAsync(wc, new[] { tracked }, "must fail", CancellationToken.None).GetAwaiter().GetResult(); }
            catch (InvalidOperationException ex) { failure = ex.Message; }
            Check(failure != null && failure.Contains("可能已经接受") && failure.Contains("ModernSVN test rejection"), "hook rejection exposes error and uncertain result guidance");
            Check(client.ReadAsync(wc, CancellationToken.None).Result.Entries.Any(x => x.Item == "modified"), "failed commit leaves pending edit");
            File.Delete(Path.Combine(repo, "hooks", "pre-commit.bat"));
            using (var cancelledCommit = new CancellationTokenSource())
            {
                cancelledCommit.Cancel(); bool cancelled = false;
                try { client.CommitAsync(wc, new[] { tracked }, "cancelled", cancelledCommit.Token).GetAwaiter().GetResult(); }
                catch (OperationCanceledException) { cancelled = true; }
                Check(cancelled, "commit cancelled before mutation");
            }
            var secondWc = Path.Combine(fixture, "second-wc");
            Run(svn, "checkout", new Uri(repo).AbsoluteUri, secondWc);
            var secondFile = Path.Combine(secondWc, "修改 & test.txt");
            File.AppendAllText(secondFile, "remote conflicting edit");
            Run(svn, "commit", "-m", "remote edit", "--", secondFile + "@");
            Run(svn, "update", "--non-interactive", "--accept", "postpone", "--", wc + "@");
            Check(client.ReadAsync(wc, CancellationToken.None).Result.Entries.Any(x => x.Item == "conflicted"), "real two-working-copy text conflict created");
            Reject(() => client.CommitAsync(wc, new[] { tracked }, "conflict", CancellationToken.None).GetAwaiter().GetResult(), "real conflicted target rejected before commit");
            passed += WorkflowTests.Run(svn, admin, fixture);
            passed += AuthenticationTests.Run(svn, admin, fixture);
            Console.WriteLine(passed + " checks passed."); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
