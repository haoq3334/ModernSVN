using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using ModernSvn.Core;

internal static class ScaleTests
{
    public static int Run(string svn, string admin, string fixture)
    {
        Directory.CreateDirectory(fixture);
        var repo = Path.Combine(fixture, "repo"); var wc = Path.Combine(fixture, "wc");
        Program.Run(admin, "create", repo);
        Program.Run(svn, "checkout", new Uri(repo).AbsoluteUri, wc);
        var files = Enumerable.Range(0, 10000).Select(i => Path.Combine(wc, "file-" + i.ToString("D5") + ".txt")).ToArray();
        foreach (var file in files) File.WriteAllText(file, "base\n");
        Program.Run(svn, "add", "--force", "--", wc + "@");
        Program.Run(svn, "commit", "-m", "isolated scale fixture", "--", wc + "@");
        foreach (var file in files) File.AppendAllText(file, "local\n");
        var client = new SvnClient(svn);
        var watch = Stopwatch.StartNew();
        var copy = client.ReadAsync(wc, CancellationToken.None).GetAwaiter().GetResult();
        if (copy.Entries.Count != 10000) throw new Exception("Scale read omitted entries");
        Console.WriteLine("SCALE: 10000 changed files status: " + watch.ElapsedMilliseconds + " ms");
        var selected = files.Take(128).ToArray(); watch.Restart();
        var plan = client.PrepareCommitAsync(wc, selected, CancellationToken.None).GetAwaiter().GetResult();
        if (plan.Targets.Count != 128) throw new Exception("Scale plan changed scope");
        Console.WriteLine("SCALE: 128 individually selected targets plan: " + watch.ElapsedMilliseconds + " ms");
        watch.Restart();
        client.CommitAsync(wc, selected, "isolated batch commit", CancellationToken.None, plan.Targets, plan.Fingerprint).GetAwaiter().GetResult();
        Console.WriteLine("SCALE: 128 targets revalidate and commit: " + watch.ElapsedMilliseconds + " ms");
        if (client.ReadAsync(wc, CancellationToken.None).Result.Entries.Count != 9872) throw new Exception("Scale commit affected unselected targets");
        var large = Path.Combine(wc, "large.bin");
        using (var stream = File.Create(large)) stream.SetLength(64L * 1024 * 1024);
        client.AddAsync(wc, new[] { large }, CancellationToken.None).GetAwaiter().GetResult();
        watch.Restart();
        var largePlan = client.PrepareCommitAsync(wc, new[] { large }, CancellationToken.None).GetAwaiter().GetResult();
        Console.WriteLine("SCALE: 64 MiB binary content validation: " + watch.ElapsedMilliseconds + " ms");
        using (var stream = new FileStream(large, FileMode.Open, FileAccess.Write)) { stream.Position = stream.Length - 1; stream.WriteByte(1); }
        bool rejected = false;
        try { client.CommitAsync(wc, new[] { large }, "stale binary", CancellationToken.None, largePlan.Targets, largePlan.Fingerprint).GetAwaiter().GetResult(); }
        catch (InvalidOperationException) { rejected = true; }
        if (!rejected) throw new Exception("Large binary change was accepted");
        Console.WriteLine("PASS: Scale status, selective commit and large binary guards; isolated fixture retained.");
        return 0;
    }
}
