using System.Text.Json;
using Blazorify.Webvisor.Core.Events;
using Blazorify.Webvisor.Replay;
using Microsoft.Playwright;
using Xunit;

namespace Blazorify.Webvisor.Tests.Browser;

public class RecorderTests : IClassFixture<BrowserHost> {
	private const string Recorder = """<script src="/_blazorify/webvisor/recorder.js" data-endpoint="/_blazorify/webvisor" data-idle-timeout="1800000"></script>""";

	private readonly BrowserHost host;

	public RecorderTests(BrowserHost host) {
		this.host = host;
	}

	/// <summary>
	/// Opens the page in a fresh browser, lets the test act on it, stops the recorder so the last batch is sent,
	/// and returns the session recorded for that page.
	/// </summary>
	private async Task<SessionRecording> RecordAsync(string body, Func<IPage, Task> act) {
		var url = this.host.Page(body + Recorder);
		await using var context = await this.host.Browser.NewContextAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = 1024, Height = 768 } });
		var page = await context.NewPageAsync();

		await page.GotoAsync(url);
		await page.WaitForFunctionAsync("() => window.BlazorifyWebvisor !== undefined");
		await page.WaitForTimeoutAsync(200);
		await act(page);
		await page.EvaluateAsync("() => BlazorifyWebvisor.stop()");

		for (var attempt = 0; attempt < 50; attempt++) {
			foreach (var session in await this.host.Store.ListAsync()) {
				if (session.Pages.Contains(url) && session.Segments > 0 && await this.host.Replay.LoadAsync(session.Id) is { } recording && recording.Events.Any(e => e.Kind != EventKind.Snapshot)) {
					return recording;
				}
			}

			await Task.Delay(100);
		}

		throw new TimeoutException("No recording arrived for the page.");
	}

	private static JsonElement Frame(SessionRecording recording) {
		return JsonDocument.Parse(recording.FrameAt(recording.Timeline.End)).RootElement;
	}

	private static IEnumerable<JsonElement> Nodes(JsonElement node) {
		yield return node;

		if (node[1].GetInt32() == 1) {
			foreach (var child in node[4].EnumerateArray()) {
				foreach (var descendant in Nodes(child)) {
					yield return descendant;
				}
			}
		}
	}

	private static JsonElement Element(SessionRecording recording, string attribute, string value) {
		return Nodes(Frame(recording).GetProperty("root")).First(node => node[1].GetInt32() == 1 && node[3].TryGetProperty(attribute, out var found) && found.GetString() == value);
	}

	private static string Text(JsonElement element) {
		return string.Concat(Nodes(element).Where(node => node[1].GetInt32() == 3).Select(node => node[2].GetString()));
	}

	[Fact]
	public async Task Inputs_AreMaskedUnlessOptedIn() {
		var recording = await RecordAsync("""
			<input name="email" />
			<input name="city" class="wv-record" />
			<div class="wv-record"><input name="zip" /></div>
			<input name="password" type="password" />
			<input name="card" autocomplete="cc-number" />
			<input name="secret" type="password" class="wv-record" />
			""", async page => {
				await page.FillAsync("[name=email]", "ana@example.test");
				await page.FillAsync("[name=city]", "Chisinau");
				await page.FillAsync("[name=zip]", "2001");
				await page.FillAsync("[name=password]", "demo-pass");
				await page.FillAsync("[name=card]", "4242424242424242");
				await page.FillAsync("[name=secret]", "demo-pass");
			});

		var values = recording.Events.Where(e => e.Kind == EventKind.Input).Select(e => e.Data[3].GetString()).ToList();

		Assert.Equal("****************", Element(recording, "name", "email")[3].GetProperty("value").GetString());
		Assert.Equal("Chisinau", Element(recording, "name", "city")[3].GetProperty("value").GetString());
		Assert.Equal("2001", Element(recording, "name", "zip")[3].GetProperty("value").GetString());
		Assert.Equal("", Element(recording, "name", "password")[3].GetProperty("value").GetString());
		Assert.Equal("", Element(recording, "name", "card")[3].GetProperty("value").GetString());
		Assert.Equal("", Element(recording, "name", "secret")[3].GetProperty("value").GetString());
		Assert.DoesNotContain(values, value => value!.Contains("ana@") || value.Contains("demo-pass") || value.Contains("4242"));
	}

	[Fact]
	public async Task Checkbox_IsRecordedOnce() {
		var recording = await RecordAsync("""<input id="gift" type="checkbox" />""", page => page.CheckAsync("#gift"));

		var inputs = recording.Events.Where(e => e.Kind == EventKind.Input).ToList();

		Assert.Single(inputs);
		Assert.True(inputs[0].Data[3].GetBoolean());
		Assert.True(Element(recording, "id", "gift")[3].TryGetProperty("checked", out _));
	}

	// Frameworks such as Blazor set the checked and value properties and may rewrite or drop the attributes
	// afterwards. The browser keeps showing what the visitor did, so the recording must too.
	[Fact]
	public async Task FieldState_FollowsWhatTheVisitorSees_NotTheAttributes() {
		var recording = await RecordAsync("""
			<label><input id="gift" type="checkbox" checked /> Gift wrap</label>
			<label><input id="news" type="checkbox" /> Newsletter</label>
			<input id="city" class="wv-record" value="Old" />
			""", async page => {
				await page.ClickAsync("text=Newsletter");
				await page.ClickAsync("text=Gift wrap");
				await page.FillAsync("#city", "Chisinau");
				await page.EvaluateAsync("""
					async () => {
						document.getElementById("news").setAttribute("checked", "");
						document.getElementById("news").removeAttribute("checked");
						document.getElementById("gift").setAttribute("checked", "");
						document.getElementById("city").setAttribute("value", "Old");
						await new Promise(resolve => setTimeout(resolve, 50));
					}
					""");
			});

		Assert.True(Element(recording, "id", "news")[3].TryGetProperty("checked", out _));
		Assert.False(Element(recording, "id", "gift")[3].TryGetProperty("checked", out _));
		Assert.Equal("Chisinau", Element(recording, "id", "city")[3].GetProperty("value").GetString());
	}

	[Fact]
	public async Task MaskedAndBlockedContent_NeverLeavesTheBrowser() {
		var recording = await RecordAsync("""
			<p id="note" class="wv-mask">Leave at the door</p>
			<div id="chat" class="wv-block" style="width: 200px; height: 50px">Private chat</div>
			""", page => page.Mouse.MoveAsync(10, 10));

		var json = recording.EventsJson;

		Assert.Equal("***** ** *** ****", Text(Element(recording, "id", "note")));
		Assert.Empty(Element(recording, "data-wv-block", "")[4].EnumerateArray());
		Assert.DoesNotContain("Leave at the door", json);
		Assert.DoesNotContain("Private chat", json);
	}

	[Fact]
	public async Task Mutations_RebuildTheSamePageOnTheServer() {
		var recording = await RecordAsync("""
			<ul id="list"><li id="first">First</li><li id="last">Last</li></ul>
			<p id="status">Waiting</p>
			""", page => page.EvaluateAsync("""
				async () => {
					const list = document.getElementById("list");
					const middle = document.createElement("li");

					middle.id = "middle";
					middle.textContent = "Middle";
					list.insertBefore(middle, document.getElementById("last"));
					document.getElementById("status").firstChild.textContent = "Done";
					document.getElementById("status").className = "ready";
					await new Promise(resolve => setTimeout(resolve, 50));

					list.appendChild(document.getElementById("first"));
					await new Promise(resolve => setTimeout(resolve, 50));
				}
				"""));

		var list = Element(recording, "id", "list");

		Assert.Equal(["middle", "last", "first"], list[4].EnumerateArray().Select(item => item[3].GetProperty("id").GetString()));
		Assert.Equal("Done", Text(Element(recording, "id", "status")));
		Assert.Equal("ready", Element(recording, "id", "status")[3].GetProperty("class").GetString());
	}

	[Fact]
	public async Task ClicksScrollAndNavigation_AreRecorded() {
		var recording = await RecordAsync("""
			<button id="buy" style="margin-top: 100px">Buy now</button>
			<div style="height: 3000px"></div>
			""", async page => {
				await page.ClickAsync("#buy");
				await page.Mouse.WheelAsync(0, 600);
				await page.WaitForTimeoutAsync(300);
				await page.EvaluateAsync("() => history.pushState({}, '', '/checkout')");
				await page.EvaluateAsync("() => BlazorifyWebvisor.tag('checkout')");
			});

		var buy = Element(recording, "id", "buy")[0].GetInt32();

		Assert.Contains(recording.Events, e => e.Kind == EventKind.Click && e.Data[4].GetInt32() == buy);
		Assert.Contains(recording.Events, e => e.Kind == EventKind.Scroll && e.Data[2].GetInt32() == 0 && e.Data[4].GetDouble() > 0);
		Assert.Contains(recording.Events, e => e.Kind == EventKind.Navigation && e.Data[2].GetString() == $"{this.host.Address}/checkout");
		Assert.Contains(recording.Events, e => e.Kind == EventKind.Tag && e.Data[2].GetString() == "checkout");
	}

	[Fact]
	public async Task ScriptsAndEventHandlers_AreNotRecorded() {
		var recording = await RecordAsync("""
			<button id="go" onclick="alert('x')">Go</button>
			<script>window.secret = "token-123";</script>
			""", page => page.Mouse.MoveAsync(5, 5));

		Assert.False(Element(recording, "id", "go")[3].TryGetProperty("onclick", out _));
		Assert.DoesNotContain("token-123", recording.EventsJson);
	}
}
