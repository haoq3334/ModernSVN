using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using ModernSvn.Core;

internal static class AuthenticationTests
{
    private static int passed;
    private static void Check(bool condition, string name)
    { if (!condition) throw new Exception("FAIL: " + name); passed++; Console.WriteLine("PASS: " + name); }
    public static int Run(string svn, string admin, string fixture)
    {
        var settingsFile = Path.Combine(fixture, "settings.xml");
        new ClientSettings { Executable = svn, RecoveryDirectory = Path.Combine(fixture, "recovery"), AutoRefresh = false, RefreshSeconds = 7 }.Save(settingsFile);
        var loaded = ClientSettings.Load(settingsFile);
        Check(loaded.Executable == svn && !loaded.AutoRefresh && loaded.RefreshSeconds == 7, "Non-secret client settings round trip");
        Check(!File.ReadAllText(settingsFile).Contains("password"), "Settings contain no password field");
        bool rejected = false;
        try { new SvnAuthentication("user", "line\npassword"); } catch (ArgumentException) { rejected = true; }
        Check(rejected, "Session password rejects newline injection");
        var serverExe = Path.Combine(Path.GetDirectoryName(admin), "svnserve.exe");
        if (!File.Exists(serverExe)) throw new FileNotFoundException("Authenticated integration test requires svnserve.exe", serverExe);
        var repo = Path.Combine(fixture, "auth-repo"); Program.Run(admin, "create", repo);
        File.WriteAllText(Path.Combine(repo, "conf", "svnserve.conf"), "[general]\nanon-access = none\nauth-access = write\npassword-db = passwd\nrealm = ModernSVN-isolated-test\n");
        const string testPassword = "ModernSvn_测试密码_123!";
        File.WriteAllText(Path.Combine(repo, "conf", "passwd"), "[users]\ntester = " + testPassword + "\n");
        var portProbe = new TcpListener(IPAddress.Loopback, 0); portProbe.Start();
        int port = ((IPEndPoint)portProbe.LocalEndpoint).Port; portProbe.Stop();
        var previousInputEncoding = Console.InputEncoding;
        using (var server = Process.Start(new ProcessStartInfo(serverExe, "--daemon --foreground --listen-host 127.0.0.1 --listen-port " + port + " --root " + SvnClient.QuoteArgument(fixture)) { UseShellExecute = false, CreateNoWindow = true }))
        {
            try
            {
                bool ready = false;
                for (int i = 0; i < 30; i++)
                {
                    try { using (var probe = new TcpClient()) probe.Connect(IPAddress.Loopback, port); ready = true; break; }
                    catch (SocketException) { Thread.Sleep(100); }
                }
                if (!ready) throw new Exception("Local svnserve did not become ready");
                var wc = Path.Combine(fixture, "auth-wc");
                // Only fixture provisioning uses its invented credential as an argument.
                // Production authentication is exercised below through the client stdin pipe.
                Program.Run(svn, "checkout", "--non-interactive", "--username", "tester", "--password", testPassword,
                    "--no-auth-cache", "svn://127.0.0.1:" + port + "/auth-repo", wc);
                // Reproduce Framework Process's BOM-prone host encoding in this test process only.
                Console.InputEncoding = new System.Text.UTF8Encoding(true);
                Check(Console.InputEncoding.GetPreamble().Length > 0, "Authentication tested under BOM-prone UTF-8 host input encoding");
                var authenticated = new SvnClient(svn, Path.Combine(fixture, "recovery"), new SvnAuthentication("tester", testPassword));
                authenticated.UpdateAsync(wc, CancellationToken.None).GetAwaiter().GetResult();
                Check(true, "Real svnserve authentication succeeds using password stdin");
                var badAuth = new SvnClient(svn, null, new SvnAuthentication("tester", "wrong-test-password"));
                string failure = null;
                try { badAuth.UpdateAsync(wc, CancellationToken.None).GetAwaiter().GetResult(); } catch (InvalidOperationException ex) { failure = ex.Message; }
                Check(failure != null && !failure.Contains("wrong-test-password"), "Authentication failure is reported without password leakage");
                var file = Path.Combine(wc, "authenticated.txt"); File.WriteAllText(file, "authenticated content");
                authenticated.AddAsync(wc, new[] { file }, CancellationToken.None).GetAwaiter().GetResult();
                authenticated.CommitAsync(wc, new[] { file }, "authenticated commit", CancellationToken.None).GetAwaiter().GetResult();
                Check(!authenticated.ReadAsync(wc, CancellationToken.None).Result.Entries.Any(x => x.Item == "added"), "Authenticated remote commit succeeds");
                server.Kill(); server.WaitForExit();
                var stalledServer = new TcpListener(IPAddress.Loopback, port); stalledServer.Start();
                try
                {
                    var accept = stalledServer.AcceptTcpClientAsync();
                    using (var cancellation = new CancellationTokenSource(1000))
                    {
                        string cancelled = null;
                        try { authenticated.UpdateAsync(wc, cancellation.Token).GetAwaiter().GetResult(); }
                        catch (InvalidOperationException ex) { cancelled = ex.Message; }
                        catch (OperationCanceledException) { cancelled = "preflight cancelled"; }
                        Check(cancelled != null, "Running remote operation cancellation terminates client");
                        if (accept.IsCompleted && !accept.IsFaulted) accept.Result.Dispose();
                    }
                }
                finally { stalledServer.Stop(); }
            }
            finally { Console.InputEncoding = previousInputEncoding; if (!server.HasExited) { server.Kill(); server.WaitForExit(); } }
        }
        return passed;
    }
}
