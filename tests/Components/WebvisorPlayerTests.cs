using System.Text;
using Blazorify.Webvisor.Components;
using Blazorify.Webvisor.Storage;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Blazorify.Webvisor.Tests.Components;

public class WebvisorPlayerTests : BunitContext {
	private readonly string root = Path.Combine(Path.GetTempPath(), "webvisor-tests", Guid.NewGuid().ToString("N"));
	private readonly FileWebvisorStore store;

	public WebvisorPlayerTests() {
		this.store = new FileWebvisorStore(this.root);
		this.Services.AddBlazorifyWebvisor();
		this.Services.AddSingleton<IWebvisorStore>(this.store);
		this.JSInterop.Mode = JSRuntimeMode.Loose;
	}

	protected override void Dispose(bool disposing) {
		if (Directory.Exists(this.root)) {
			Directory.Delete(this.root, true);
		}

		base.Dispose(disposing);
	}

	private async Task<Guid> RecordAsync(string events) {
		var session = await this.store.CreateAsync(DateTimeOffset.UtcNow, null);

		await this.store.AppendAsync(session.Id, Encoding.UTF8.GetBytes(events), _ => true);

		return session.Id;
	}

	[Fact]
	public async Task Render_GreysOutIdleGapsOnTimeline() {
		var id = await RecordAsync("""
			[
				[0, 0, "https://shop.test/", 800, 600, [1, 1, "html", {}, []]],
				[2, 10000, 1, 1],
				[2, 50000, 2, 2],
				[2, 55000, 3, 3],
				[2, 60000, 3, 3],
				[3, 100000, 3, 3, 1]
			]
			""");

		var player = this.Render<WebvisorPlayer>(parameters => parameters.Add(component => component.SessionId, id));

		player.WaitForAssertion(() => Assert.Equal(2, player.FindAll(".webvisor-gap").Count));

		var gap = player.FindAll(".webvisor-gap")[0];

		Assert.Contains("left:10%", gap.GetAttribute("style"));
		Assert.Contains("width:40%", gap.GetAttribute("style"));
		Assert.Contains("0:40", gap.GetAttribute("title"));
	}

	[Fact]
	public async Task Render_MarksClicksAndListsPages() {
		var id = await RecordAsync("""
			[
				[0, 0, "https://shop.test/", 800, 600, [1, 1, "html", {}, []]],
				[3, 25000, 5, 5, 1],
				[7, 50000, "https://shop.test/checkout"],
				[2, 100000, 3, 3]
			]
			""");

		var player = this.Render<WebvisorPlayer>(parameters => parameters.Add(component => component.SessionId, id));

		player.WaitForAssertion(() => Assert.Equal(2, player.FindAll(".webvisor-page").Count));

		Assert.Contains("left:25%", player.Find(".webvisor-marker-click").GetAttribute("style"));
		Assert.Contains("https://shop.test/checkout", player.FindAll(".webvisor-page")[1].TextContent);
	}

	[Fact]
	public void Render_OfUnknownSession_SaysItIsGone() {
		var player = this.Render<WebvisorPlayer>(parameters => parameters.Add(component => component.SessionId, Guid.NewGuid()));

		player.WaitForAssertion(() => Assert.Contains("This session no longer exists", player.Markup));
	}
}
