using System.Text;
using Blazorify.Webvisor.Components;
using Blazorify.Webvisor.Storage;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Blazorify.Webvisor.Tests.Components;

public class WebvisorSessionListTests : BunitContext {
	private readonly string root = Path.Combine(Path.GetTempPath(), "webvisor-tests", Guid.NewGuid().ToString("N"));
	private readonly FileWebvisorStore store;

	public WebvisorSessionListTests() {
		this.store = new FileWebvisorStore(this.root);
		this.Services.AddBlazorifyWebvisor();
		this.Services.AddSingleton<IWebvisorStore>(this.store);
	}

	protected override void Dispose(bool disposing) {
		if (Directory.Exists(this.root)) {
			Directory.Delete(this.root, true);
		}

		base.Dispose(disposing);
	}

	private async Task<Guid> RecordAsync(int minutesAgo, params string[] tags) {
		var started = DateTimeOffset.UtcNow.AddMinutes(-minutesAgo);
		var session = await this.store.CreateAsync(started, null);

		await this.store.AppendAsync(session.Id, Encoding.UTF8.GetBytes("[]"), current => {
			current.LastActivity = started.AddSeconds(400);
			current.Pages.Add("https://shop.test/");
			current.Pages.Add("https://shop.test/checkout");
			current.Tags.AddRange(tags);
			current.Clicks = 7;
			return true;
		});

		return session.Id;
	}

	[Fact]
	public async Task Render_ListsSessionsWithLinks() {
		var id = await RecordAsync(5, "checkout");

		var list = this.Render<WebvisorSessionList>(parameters => parameters.Add(component => component.Href, session => $"/admin/webvisor/{session}"));

		list.WaitForAssertion(() => Assert.Single(list.FindAll("tbody tr")));

		var row = list.Find("tbody tr");

		Assert.Equal($"/admin/webvisor/{id}", row.QuerySelector("a")!.GetAttribute("href"));
		Assert.Contains("6:40", row.TextContent);
		Assert.Equal("/", row.QuerySelector(".webvisor-url")!.TextContent);
		Assert.Equal("https://shop.test/", row.QuerySelector(".webvisor-url")!.GetAttribute("title"));
		Assert.Contains("checkout", row.TextContent);
	}

	[Fact]
	public async Task Render_ShowsTagsAsPillsAndTakesTableClass() {
		await RecordAsync(5, "checkout", "order-placed");

		var list = this.Render<WebvisorSessionList>(parameters => parameters.Add(component => component.Class, "table table-sm"));

		list.WaitForAssertion(() => list.Find("tbody tr"));

		Assert.Equal("webvisor-sessions table table-sm", list.Find("table").ClassName);
		Assert.Equal(["checkout", "order-placed"], list.FindAll("tbody tr .webvisor-tag").Select(tag => tag.TextContent));
	}

	[Fact]
	public async Task Render_WithTagFilters_ShowsOnlyAbandonedCheckouts() {
		var abandoned = await RecordAsync(10, "checkout");
		await RecordAsync(5, "checkout", "order-placed");
		await RecordAsync(1);

		var list = this.Render<WebvisorSessionList>(parameters => parameters
			.Add(component => component.Href, session => $"/{session}")
			.Add(component => component.Tagged, "checkout")
			.Add(component => component.NotTagged, "order-placed"));

		list.WaitForAssertion(() => Assert.Single(list.FindAll("tbody tr")));

		Assert.Equal($"/{abandoned}", list.Find("tbody tr a").GetAttribute("href"));
	}

	[Fact]
	public async Task Render_WhenFilterHidesEverySession_SaysNoneMatch() {
		await RecordAsync(1, "checkout", "order-placed");

		var list = this.Render<WebvisorSessionList>(parameters => parameters
			.Add(component => component.Tagged, "checkout")
			.Add(component => component.NotTagged, "order-placed"));

		list.WaitForAssertion(() => Assert.Contains("No sessions match", list.Markup));
		Assert.DoesNotContain("No sessions recorded yet", list.Markup);
	}

	[Fact]
	public void Render_WithoutSessions_SaysSo() {
		var list = this.Render<WebvisorSessionList>();

		list.WaitForAssertion(() => Assert.Contains("No sessions recorded yet", list.Markup));
	}
}
