using System.Text;
using Blazorify.Webvisor.Components;
using Blazorify.Webvisor.Replay;
using Blazorify.Webvisor.Storage;
using Bunit;
using Microsoft.AspNetCore.Components;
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
		Assert.Equal("/checkout", player.FindAll(".webvisor-page .webvisor-url")[1].TextContent);
		Assert.Equal("https://shop.test/checkout", player.FindAll(".webvisor-page .webvisor-url")[1].GetAttribute("title"));
	}

	[Fact]
	public async Task Render_WithControls_ReplacesBuiltInControlsAndDrivesPlayer() {
		var id = await RecordAsync("""
			[
				[0, 0, "https://shop.test/", 800, 600, [1, 1, "html", {}, []]],
				[7, 30000, "https://shop.test/checkout"],
				[2, 90000, 3, 3]
			]
			""");

		RenderFragment<WebvisorPlayerContext> controls = context => builder => {
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "id", "fast");
			builder.AddAttribute(2, "onclick", EventCallback.Factory.Create(this, () => context.SetSpeedAsync(4)));
			builder.CloseElement();
			builder.OpenElement(3, "button");
			builder.AddAttribute(4, "id", "steady");
			builder.AddAttribute(5, "onclick", EventCallback.Factory.Create(this, () => context.SetSkipIdleAsync(false)));
			builder.CloseElement();
			builder.OpenElement(6, "output");
			builder.AddContent(7, $"{context.Speed}|{context.SkipIdle}|{context.Playing}|{TimeText.Format(context.Duration)}|{string.Join(",", context.Speeds)}|{string.Join(",", context.Pages.Select(page => $"{TimeText.Format(page.At)} {page.Url}"))}");
			builder.CloseElement();
		};

		var player = this.Render<WebvisorPlayer>(parameters => parameters
			.Add(component => component.SessionId, id)
			.Add(component => component.Controls, controls));

		player.WaitForAssertion(() => player.Find("output"));

		Assert.Empty(player.FindAll(".webvisor-controls"));
		Assert.Equal("1|True|False|1:30|1,2,4,8|0:00 https://shop.test/,0:30 https://shop.test/checkout", player.Find("output").TextContent);

		player.Find("#fast").Click();
		player.Find("#steady").Click();

		Assert.Equal("4|False", string.Join("|", player.Find("output").TextContent.Split('|').Take(2)));
	}

	[Fact]
	public async Task Render_WithoutControls_HasNoFrameworkClasses() {
		var id = await RecordAsync("""[[0, 0, "https://shop.test/", 800, 600, [1, 1, "html", {}, []]], [2, 1000, 1, 1]]""");

		var player = this.Render<WebvisorPlayer>(parameters => parameters.Add(component => component.SessionId, id));

		player.WaitForAssertion(() => player.Find(".webvisor-controls"));

		Assert.All(player.FindAll("[class]"), element => Assert.All(element.ClassList, name => Assert.StartsWith("webvisor-", name)));
	}

	[Fact]
	public void Render_OfUnknownSession_SaysItIsGone() {
		var player = this.Render<WebvisorPlayer>(parameters => parameters.Add(component => component.SessionId, Guid.NewGuid()));

		player.WaitForAssertion(() => Assert.Contains("This session no longer exists", player.Markup));
	}
}
