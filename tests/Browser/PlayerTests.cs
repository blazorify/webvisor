using Blazorify.Webvisor.Core.Events;
using Blazorify.Webvisor.Core.Replay;
using Microsoft.Playwright;
using Xunit;

namespace Blazorify.Webvisor.Tests.Browser;

public class PlayerTests : IClassFixture<BrowserHost> {
	// Stands in for the Blazor component and its styles: records every call the player makes back to .NET.
	private const string Harness = """
		<div id="stage" style="position: relative; overflow: hidden; width: 800px"></div>
		<div id="timeline" style="width: 800px; height: 10px"></div>
		<script type="module">
			import { create } from "/_blazorify/webvisor/player.js";

			window.calls = [];

			const dotnet = {
				invokeMethodAsync: (name, ...args) => {
					window.calls.push([name, ...args]);
					return Promise.resolve();
				}
			};

			window.open = async (events, gaps, start, end) => {
				window.player = await create(document.getElementById("stage"), document.getElementById("timeline"), dotnet, events, gaps, start, end);
			};

			window.ready = true;
		</script>
		""";

	private const string Snapshot = """[0, 0, "https://shop.test/", 800, 600, [1, 1, "html", {}, [[2, 1, "head", {}, []], [3, 1, "body", {}, [[4, 1, "h1", {"id": "title"}, [[5, 3, "Shop"]]], [6, 1, "input", {"id": "email", "value": "***"}, []]]]]]]""";

	private readonly BrowserHost host;

	public PlayerTests(BrowserHost host) {
		this.host = host;
	}

	private async Task<IPage> OpenAsync(string[] events, long[][] gaps) {
		var page = await this.host.Browser.NewPageAsync();
		var parsed = events.Select(SessionEvent.Parse).ToList();
		var eventsJson = "[" + string.Join(",", events) + "]";
		var start = parsed[0].Time;
		var end = parsed[^1].Time;

		await page.GotoAsync(this.host.Page(Harness));
		await page.WaitForFunctionAsync("() => window.ready === true");
		await page.EvaluateAsync("args => window.open(args[0], args[1], args[2], args[3])", new object[] { eventsJson, gaps, start, end });
		await page.EvaluateAsync("args => window.player.load(args[0], args[1])", new object[] { ReplayFrame.At(parsed, start), start });

		return page;
	}

	private static Task<string> FrameTextAsync(IPage page, string selector) {
		return page.EvaluateAsync<string>($"() => document.querySelector('.webvisor-frame').contentDocument.querySelector('{selector}')?.textContent ?? ''");
	}

	[Fact]
	public async Task Load_DrawsPageInSandboxWithoutScripts() {
		var page = await OpenAsync([Snapshot], []);

		Assert.Equal("allow-same-origin", await page.GetAttributeAsync(".webvisor-frame", "sandbox"));
		Assert.Equal("Shop", await FrameTextAsync(page, "#title"));
		Assert.Equal("***", await page.EvaluateAsync<string>("() => document.querySelector('.webvisor-frame').contentDocument.querySelector('#email').value"));
	}

	[Fact]
	public async Task Play_AppliesEventsInOrder() {
		var page = await OpenAsync([
			Snapshot,
			"""[1, 100, [], [[3, null, [7, 1, "p", {"id": "added"}, [[8, 3, "Added"]]]]], [[4, "class", "big"]], [[5, "Cart"]]]""",
			"""[6, 150, 6, "*****"]""",
			"""[1, 200, [4], [], [], []]""",
			"""[2, 300, 10, 10]"""
		], []);

		await page.EvaluateAsync("() => window.player.play()");
		await page.WaitForFunctionAsync("() => window.calls.some(call => call[0] === 'OnTickAsync' && call[2] === false && call[1] >= 300)");

		Assert.Equal("Added", await FrameTextAsync(page, "#added"));
		Assert.Equal("", await FrameTextAsync(page, "#title"));
		Assert.Equal("*****", await page.EvaluateAsync<string>("() => document.querySelector('.webvisor-frame').contentDocument.querySelector('#email').value"));
	}

	[Fact]
	public async Task Play_SkipsIdleGapAndSaysHowLong() {
		var page = await OpenAsync([Snapshot, """[2, 100, 1, 1]""", """[2, 400100, 2, 2]""", """[2, 400200, 3, 3]"""], [[100, 400100]]);

		await page.EvaluateAsync("() => window.player.play()");
		await page.WaitForFunctionAsync("() => document.querySelector('.webvisor-bubble').textContent !== ''");

		Assert.Equal("Skipped 6:40, visitor inactive", await page.TextContentAsync(".webvisor-bubble"));
		await page.WaitForFunctionAsync("() => window.calls.some(call => call[0] === 'OnTickAsync' && call[1] >= 400200)");
	}

	[Fact]
	public async Task Play_WithSkippingOff_StaysInIdleGap() {
		var page = await OpenAsync([Snapshot, """[2, 100, 1, 1]""", """[2, 400100, 2, 2]"""], [[100, 400100]]);

		await page.EvaluateAsync("() => { window.player.setSkipIdle(false); window.player.play(); }");
		await page.WaitForTimeoutAsync(500);

		Assert.Equal("", await page.TextContentAsync(".webvisor-bubble"));
		Assert.True(await page.EvaluateAsync<bool>("() => window.calls.filter(call => call[0] === 'OnTickAsync').every(call => call[1] < 5000)"));
	}

	[Fact]
	public async Task TimelineClick_AsksDotnetToSeek() {
		var page = await OpenAsync([Snapshot, """[2, 1000, 1, 1]"""], []);

		await page.ClickAsync("#timeline", new PageClickOptions { Position = new Position { X = 200, Y = 5 } });

		var seek = await page.EvaluateAsync<double>("() => window.calls.find(call => call[0] === 'SeekAsync')[1]");

		Assert.InRange(seek, 240, 260);
	}
}
