using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Axuno.Web;
using MailMergeLib;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Session;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using TournamentCalendar.Data.Ef;

namespace TournamentCalendar.Tests;

/// <summary>
/// Base for tests which record the behavior of a workflow from HTTP request to database row.
/// Captchas are solved, mails are written to a temporary directory, and requests to external services never leave the machine.
/// </summary>
public abstract class WorkflowTestBase
{
    protected const string CaptchaText = "42";
    protected readonly string RunId = Guid.NewGuid().ToString("N")[..8];
    protected readonly BlockingProxy Proxy = new();
    private IWebProxy _originalProxy = null!;
    protected string MailDirectory = null!;
    protected WebApplicationFactory<Program> Factory = null!;
    protected HttpClient Client = null!;

    [OneTimeSetUp]
    public void GlobalSetup()
    {
        _originalProxy = HttpClient.DefaultProxy;
        HttpClient.DefaultProxy = Proxy;

        MailDirectory = Path.Combine(Path.GetTempPath(), $"tc-mail-{RunId}");
        Directory.CreateDirectory(MailDirectory);

        Factory = new TournamentAppFactory(Environments.Development).WithWebHostBuilder(builder => builder
            .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                // Password is 'password'
                ["Authentication:0:UserName"] = "admin",
                ["Authentication:0:Email"] = "admin@tourney.net",
                ["Authentication:0:PasswordHash"] = "W6ph5Mm5Pz8GgiULbPgzG37mj9g=",
                ["Authentication:0:Roles:0"] = "Editor"
            }))
            .ConfigureTestServices(services =>
            {
                services.AddAntiforgery(t =>
                {
                    t.Cookie.Name = AntiForgeryTokenExtractor.AntiForgeryCookieName;
                    t.FormFieldName = AntiForgeryTokenExtractor.AntiForgeryFieldName;
                });
                services.AddSingleton<ISessionStore, SolvedCaptchaSessionStore>();
                services.PostConfigure<MailMergeServiceConfig>(config =>
                {
                    foreach (var smtpClient in config.Settings.SenderConfig.SmtpClientConfig)
                    {
                        smtpClient.MessageOutput = MessageOutput.Directory;
                        smtpClient.MailOutputDirectory = MailDirectory;
                    }
                });
            }));
    }

    [OneTimeTearDown]
    public void GlobalTeardown()
    {
        HttpClient.DefaultProxy = _originalProxy;
        Proxy.Dispose();
        Factory.Dispose();
        Directory.Delete(MailDirectory, true);
    }

    [SetUp]
    public void SetUp()
    {
        Client = Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Proxy.RequestedHosts.Clear();
        foreach (var file in Directory.GetFiles(MailDirectory)) File.Delete(file);
    }

    [TearDown]
    public void DisposeClient() => Client.Dispose();

    /// <summary>
    /// Creates a context with the connection configured for the application. The caller disposes it.
    /// </summary>
    protected AppDbContext NewDb() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlServer(Factory.Services.GetRequiredService<IConfiguration>().GetConnectionString("TournamentsMsSql"))
        .Options);

    protected static async Task<string> Html(HttpResponseMessage response)
    {
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), html);
        return html;
    }

    protected static string InputTag(string html, string name) => Regex.Match(html, $"<input[^>]*name=\"{name}\"[^>]*>").Value;

    protected static string InputValue(string html, string name) => Regex.Match(InputTag(html, name), "value=\"([^\"]*)\"").Groups[1].Value;

    protected static string[] ValidationErrors(string html)
    {
        return Regex.Matches(html, "<span[^>]*field-validation-error[^>]*>([^<]+)<").Select(m => m.Groups[1].Value).ToArray();
    }

    protected string SingleMail()
    {
        var files = Directory.GetFiles(MailDirectory);
        Assert.That(files, Has.Length.EqualTo(1));
        var message = MimeKit.MimeMessage.Load(files[0]);
        return message.To + Environment.NewLine + message.TextBody;
    }

    /// <summary>
    /// Local proxy server which records the requested hosts and rejects every request.
    /// Note: <see cref="GetProxy"/> must not throw, because <see cref="HttpClient"/> would then connect directly.
    /// </summary>
    protected sealed class BlockingProxy : IWebProxy, IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly Uri _address;

        public BlockingProxy()
        {
            _listener.Start();
            _address = new Uri($"http://127.0.0.1:{((IPEndPoint) _listener.LocalEndpoint).Port}");
            _ = RejectRequests();
        }

        public ConcurrentQueue<string> RequestedHosts { get; } = [];
        public ICredentials? Credentials { get; set; }
        public Uri GetProxy(Uri destination) => _address;
        public bool IsBypassed(Uri host) => false;
        public void Dispose() => _listener.Dispose();

        private async Task RejectRequests()
        {
            try
            {
                while (true)
                {
                    using var client = await _listener.AcceptTcpClientAsync();
                    using var reader = new StreamReader(client.GetStream());
                    // First line is e.g. "CONNECT maps.googleapis.com:443 HTTP/1.1"
                    var requestLine = await reader.ReadLineAsync() ?? string.Empty;
                    while (!string.IsNullOrEmpty(await reader.ReadLineAsync())) { }
                    RequestedHosts.Enqueue(requestLine.Split(' ', ':')[1]);
                    await client.GetStream().WriteAsync("HTTP/1.1 502 Blocked by test\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray());
                }
            }
            catch (Exception e) when (e is ObjectDisposedException or SocketException)
            {
                // The listener was stopped
            }
        }
    }

    /// <summary>
    /// Creates sessions where the captcha was already displayed to the user.
    /// </summary>
    private sealed class SolvedCaptchaSessionStore : ISessionStore
    {
        public ISession Create(string sessionKey, TimeSpan idleTimeout, TimeSpan ioTimeout, Func<bool> tryEstablishSession, bool isNewSessionKey)
        {
            var session = new InMemorySession();
            session.SetString(CaptchaSvgGenerator.CaptchaSessionKeyName, CaptchaText);
            return session;
        }
    }

    private sealed class InMemorySession : ISession
    {
        private readonly Dictionary<string, byte[]> _values = [];

        public bool IsAvailable => true;
        public string Id => "test";
        public IEnumerable<string> Keys => _values.Keys;
        public void Clear() => _values.Clear();
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Remove(string key) => _values.Remove(key);
        public void Set(string key, byte[] value) => _values[key] = value;
        public bool TryGetValue(string key, out byte[] value) => _values.TryGetValue(key, out value!);
    }
}
