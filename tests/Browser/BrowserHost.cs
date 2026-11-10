using Blazorify.Webvisor.Replay;
using Blazorify.Webvisor.Storage;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit;

namespace Blazorify.Webvisor.Tests.Browser;

/// <summary>
/// A real Kestrel server with Webvisor mapped, plain HTML test pages, and a headless Chrome to drive them.
/// </summary>
public sealed class BrowserHost : IAsyncLifetime {
	private readonly string root = Path.Combine(Path.GetTempPath(), "webvisor-tests", Guid.NewGuid().ToString("N"));
	private readonly Dictionary<string, string> pages = [];
	private WebApplication app = null!;
	private IPlaywright playwright = null!;

	public IBrowser Browser { get; private set; } = null!;

	public string Address { get; private set; } = "";

	public IWebvisorStore Store {
		get {
			return this.app.Services.GetRequiredService<IWebvisorStore>();
		}
	}

	internal ReplayService Replay {
		get {
			return this.app.Services.GetRequiredService<ReplayService>();
		}
	}

	public string Page(string body, string head = "") {
		var name = Guid.NewGuid().ToString("N");

		this.pages[name] = $"<!DOCTYPE html><html><head>{head}</head><body>{body}</body></html>";

		return $"{this.Address}/pages/{name}";
	}

	public async Task InitializeAsync() {
		var builder = WebApplication.CreateBuilder();

		builder.WebHost.UseUrls("http://127.0.0.1:0");
		builder.Services.AddBlazorifyWebvisor(options => options.StoragePath = this.root);

		this.app = builder.Build();
		this.app.MapBlazorifyWebvisor();
		this.app.MapGet("/pages/{name}", (string name) => this.pages.TryGetValue(name, out var html) ? Results.Content(html, "text/html") : Results.NotFound());

		await this.app.StartAsync();

		this.Address = this.app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();
		this.playwright = await Playwright.CreateAsync();
		this.Browser = await this.playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Channel = "chrome", Headless = true });
	}

	public async Task DisposeAsync() {
		await this.Browser.DisposeAsync();
		this.playwright.Dispose();
		await this.app.DisposeAsync();

		if (Directory.Exists(this.root)) {
			Directory.Delete(this.root, true);
		}
	}
}
