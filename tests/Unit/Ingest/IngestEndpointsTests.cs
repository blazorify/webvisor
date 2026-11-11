using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Blazorify.Webvisor.Options;
using Blazorify.Webvisor.Storage;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Blazorify.Webvisor.Tests.Unit.Ingest;

public class IngestEndpointsTests : IAsyncLifetime {
	private readonly string root = Path.Combine(Path.GetTempPath(), "webvisor-tests", Guid.NewGuid().ToString("N"));
	private readonly ManualTimeProvider clock = new(new DateTimeOffset(2026, 11, 10, 12, 0, 0, TimeSpan.Zero));
	private WebApplication app = null!;
	private HttpClient client = null!;

	private sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider {
		public DateTimeOffset Now { get; set; } = now;

		public override DateTimeOffset GetUtcNow() {
			return this.Now;
		}
	}

	private sealed record SessionResponse(string Token);

	public Task InitializeAsync() {
		return this.StartAsync(_ => { });
	}

	public async Task DisposeAsync() {
		await this.app.DisposeAsync();

		if (Directory.Exists(this.root)) {
			Directory.Delete(this.root, true);
		}
	}

	private async Task StartAsync(Action<BlazorifyWebvisorOptions> configure) {
		if (this.app is not null) {
			await this.app.DisposeAsync();
		}

		var builder = WebApplication.CreateBuilder();

		builder.WebHost.UseTestServer();
		builder.Services.AddBlazorifyWebvisor(options => {
			options.StoragePath = this.root;
			options.MaxBatchSize = 1024;
			configure(options);
		});
		builder.Services.AddSingleton<TimeProvider>(this.clock);

		this.app = builder.Build();
		this.app.MapBlazorifyWebvisor();

		await this.app.StartAsync();

		this.client = this.app.GetTestClient();
	}

	private async Task<string> CreateSessionAsync() {
		var response = await this.client.PostAsync("/_blazorify/webvisor/sessions", null);
		var session = await response.Content.ReadFromJsonAsync<SessionResponse>();

		return session!.Token;
	}

	private Task<HttpResponseMessage> SendAsync(string token, string json) {
		return this.client.PostAsync($"/_blazorify/webvisor/sessions/{token}/events", new StringContent(json, Encoding.UTF8, "application/json"));
	}

	private async Task<WebvisorSession> OnlySessionAsync() {
		var store = this.app.Services.GetRequiredService<IWebvisorStore>();

		return Assert.Single(await store.ListAsync());
	}

	[Fact]
	public async Task CreateSession_ReturnsTokenAndStoresSession() {
		var request = new HttpRequestMessage(HttpMethod.Post, "/_blazorify/webvisor/sessions");

		request.Headers.UserAgent.ParseAdd("Firefox/140");

		var response = await this.client.SendAsync(request);
		var session = await response.Content.ReadFromJsonAsync<SessionResponse>();

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.False(string.IsNullOrEmpty(session!.Token));
		Assert.Equal("Firefox/140", (await this.OnlySessionAsync()).UserAgent);
	}

	[Fact]
	public async Task CreateSession_WhenNotSampled_RecordsNothing() {
		await this.StartAsync(options => options.SampleRate = 0);

		var response = await this.client.PostAsync("/_blazorify/webvisor/sessions", null);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
	}

	[Fact]
	public async Task Events_AreStoredAndSummarized() {
		var token = await this.CreateSessionAsync();

		this.clock.Now = this.clock.Now.AddSeconds(5);

		var response = await this.SendAsync(token, """
			[
				[0, 1000, "https://shop.test/", 1280, 720, [1, 1, "html", {}, []]],
				[3, 2000, 5, 5, 1],
				[7, 3000, "https://shop.test/checkout"],
				[8, 3500, "checkout"],
				[9, 3600, "TypeError"]
			]
			""");

		var session = await this.OnlySessionAsync();
		var store = this.app.Services.GetRequiredService<IWebvisorStore>();

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Single(await store.ReadSegmentsAsync(session.Id));
		Assert.Equal(this.clock.Now, session.LastActivity);
		Assert.Equal(["https://shop.test/", "https://shop.test/checkout"], session.Pages);
		Assert.Equal(["checkout"], session.Tags);
		Assert.Equal(1, session.Clicks);
		Assert.Equal(1, session.Errors);
	}

	[Fact]
	public async Task Events_SentGzipped_AreAccepted() {
		var token = await this.CreateSessionAsync();
		using var compressed = new MemoryStream();

		using (var gzip = new GZipStream(compressed, CompressionLevel.Fastest)) {
			gzip.Write(Encoding.UTF8.GetBytes("""[[2, 1000, 1, 1]]"""));
		}

		var response = await this.client.PostAsync($"/_blazorify/webvisor/sessions/{token}/events", new ByteArrayContent(compressed.ToArray()));

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
	}

	[Fact]
	public async Task Events_WithForgedToken_AreRejectedAsGone() {
		var response = await this.SendAsync("not-a-token", """[[2, 1000, 1, 1]]""");

		Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
	}

	[Fact]
	public async Task Events_AfterIdleTimeout_AreRejectedAsGone() {
		await this.StartAsync(options => options.SessionIdleTimeout = TimeSpan.FromMinutes(5));

		var token = await this.CreateSessionAsync();

		this.clock.Now = this.clock.Now.AddMinutes(6);

		var response = await this.SendAsync(token, """[[2, 1000, 1, 1]]""");

		Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
	}

	[Fact]
	public async Task Events_AfterMaxDuration_AreRejectedAsGone() {
		await this.StartAsync(options => options.MaxSessionDuration = TimeSpan.FromMinutes(10));

		var token = await this.CreateSessionAsync();

		for (var minute = 0; minute < 3; minute++) {
			this.clock.Now = this.clock.Now.AddMinutes(4);
			await this.SendAsync(token, """[[2, 1000, 1, 1]]""");
		}

		var response = await this.SendAsync(token, """[[2, 1000, 1, 1]]""");

		Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
	}

	[Fact]
	public async Task Events_ThatAreNotEvents_AreRejected() {
		var token = await this.CreateSessionAsync();

		var response = await this.SendAsync(token, """[{"kind": 1}]""");

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	public async Task Events_OverBatchSize_AreRejected() {
		var token = await this.CreateSessionAsync();
		var moves = string.Join(",", Enumerable.Repeat("[2, 1000, 1, 1]", 200));

		var response = await this.SendAsync(token, $"[{moves}]");

		Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
	}

	[Theory]
	[InlineData("/_blazorify/webvisor/recorder.js", "BlazorifyWebvisor")]
	[InlineData("/_blazorify/webvisor/player.js", "export async function create")]
	public async Task Scripts_AreServedFromTheLibrary(string path, string expected) {
		var response = await this.client.GetAsync(path);
		var script = await response.Content.ReadAsStringAsync();

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("text/javascript", response.Content.Headers.ContentType!.MediaType);
		Assert.Contains(expected, script);
		Assert.NotNull(response.Headers.ETag);
	}

	[Fact]
	public async Task Scripts_WithMatchingETag_AreNotSentAgain() {
		var first = await this.client.GetAsync("/_blazorify/webvisor/recorder.js");
		var request = new HttpRequestMessage(HttpMethod.Get, "/_blazorify/webvisor/recorder.js");

		request.Headers.IfNoneMatch.Add(first.Headers.ETag!);

		var second = await this.client.SendAsync(request);

		Assert.Equal(HttpStatusCode.NotModified, second.StatusCode);
	}
}
