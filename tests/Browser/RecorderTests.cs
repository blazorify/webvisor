using System.Text.Json;
using Blazorify.Webvisor.Core.Events;
using Blazorify.Webvisor.Replay;
using Microsoft.Playwright;
using Xunit;

namespace Blazorify.Webvisor.Tests.Browser;

public class RecorderTests : IClassFixture<BrowserHost> {
	private const string Recorder = """<script src="/_blazorify/webvisor/recorder.js" data-endpoint="/_blazorify/webvisor" data-idle-timeout="1800000"></script>""";
	private const string StoppedRecorder = """<script src="/_blazorify/webvisor/recorder.js" data-endpoint="/_blazorify/webvisor" data-idle-timeout="1800000" data-autostart="false"></script>""";
	private const string ImpatientRecorder = """<script src="/_blazorify/webvisor/recorder.js" data-endpoint="/_blazorify/webvisor" data-idle-timeout="100" data-autostart="false"></script>""";

	private readonly BrowserHost host;

	public RecorderTests(BrowserHost host) {
		this.host = host;
	}

	/// <summary>
	/// Opens the page in a fresh browser, lets the test act on it, stops the recorder so the last batch is sent,
	/// and returns the session recorded for that page.
	/// </summary>
	private async Task<SessionRecording> RecordAsync(string body, Func<IPage, Task> act, string recorder = Recorder) {
		var url = this.host.Page(body + recorder);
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

	/// <summary>
	/// Sets a tag before recording starts and another one after, and expects only the second in the recording.
	/// </summary>
	/// <remarks>
	/// A checkout page tags itself as it loads, before the visitor has answered the cookie banner. What they did
	/// before agreeing was kept in the page and sent once they agreed.
	/// </remarks>
	[Fact]
	public async Task Tag_BeforeRecordingStarts_IsNotSent() {
		var recording = await RecordAsync("<p>Shop</p>", page => page.EvaluateAsync("""
			async () => {
				BlazorifyWebvisor.tag("before-consent");
				await BlazorifyWebvisor.start();
				BlazorifyWebvisor.tag("after-consent");
			}
			"""), StoppedRecorder);

		Assert.Equal(["after-consent"], recording.Events.Where(e => e.Kind == EventKind.Tag).Select(e => e.Data[2].GetString()));
	}

	/// <summary>
	/// Sets a tag while the server is still creating the session, and expects it in the recording.
	/// </summary>
	/// <remarks>
	/// A Blazor page tags itself on its first render, often sooner than the session exists. Recording has
	/// been allowed by then, so the tag must not be lost with the ones set before that.
	/// </remarks>
	[Fact]
	public async Task Tag_WhileRecordingStarts_IsSent() {
		var recording = await RecordAsync("<p>Shop</p>", page => page.EvaluateAsync("""
			async () => {
				const starting = BlazorifyWebvisor.start();

				BlazorifyWebvisor.tag("checkout");
				await starting;
			}
			"""), StoppedRecorder);

		Assert.Contains(recording.Events, e => e.Kind == EventKind.Tag && e.Data[2].GetString() == "checkout");
	}

	/// <summary>
	/// Stops the recorder while the server is still creating the session, acts on the page, and expects none of it recorded.
	/// </summary>
	/// <remarks>
	/// A visitor accepts and immediately declines in a cookie banner. The start finished after the stop and turned
	/// recording back on, and a second stop did nothing.
	/// </remarks>
	[Fact]
	public async Task Stop_WhileRecordingStarts_LeavesRecordingOff() {
		var recording = await RecordAsync("""<p id="status">Public</p>""", page => page.EvaluateAsync("""
			async () => {
				const wait = time => new Promise(resolve => setTimeout(resolve, time));
				const status = document.getElementById("status").firstChild;
				const starting = BlazorifyWebvisor.start();

				BlazorifyWebvisor.tag("declined");
				BlazorifyWebvisor.stop();
				await starting;

				status.textContent = "Declined visitor";
				await wait(50);

				// More than a full batch, so a recorder that is still on sends it.
				for (let click = 0; click < 600; click++) {
					document.body.click();
				}

				await wait(300);
				status.textContent = "Public";
				await wait(50);

				await BlazorifyWebvisor.start();
				status.textContent = "Accepted visitor";
				await wait(50);

				// Sends everything above in one batch.
				BlazorifyWebvisor.tag("accepted");
			}
			"""), StoppedRecorder);

		Assert.Equal(["accepted"], recording.Events.Where(e => e.Kind == EventKind.Tag).Select(e => e.Data[2].GetString()));
		Assert.DoesNotContain(recording.Events, e => e.Kind == EventKind.Click);
		Assert.DoesNotContain("Declined visitor", recording.EventsJson);

		// A stopped start that went on regardless would watch the page alongside this one.
		Assert.Single(recording.Events, e => e.Kind == EventKind.Mutation);
	}

	/// <summary>
	/// Stops the recorder while it is replacing an expired session, and expects nothing of the page from after the stop.
	/// </summary>
	/// <remarks>
	/// A visitor comes back after a long pause and declines at once. The new session's snapshot was taken after the
	/// stop, and sent when they later accepted.
	/// </remarks>
	[Fact]
	public async Task Stop_WhileSessionIsReplaced_LeavesRecordingOff() {
		var recording = await RecordAsync("""<p id="status">Public</p>""", async page => {
			await page.EvaluateAsync("() => BlazorifyWebvisor.start()");
			await page.RouteAsync("**/_blazorify/webvisor/sessions", async route => {
				await Task.Delay(300);
				await route.ContinueAsync();
			});
			await page.EvaluateAsync("""
				async () => {
					const wait = time => new Promise(resolve => setTimeout(resolve, time));
					const status = document.getElementById("status").firstChild;

					await wait(200);
					document.body.click();
					BlazorifyWebvisor.stop();

					status.textContent = "Declined visitor";
					await wait(600);
					status.textContent = "Public";
					await wait(50);

					await BlazorifyWebvisor.start();
					BlazorifyWebvisor.tag("accepted");
				}
				""");
		}, ImpatientRecorder);

		Assert.Contains(recording.Events, e => e.Kind == EventKind.Tag && e.Data[2].GetString() == "accepted");
		Assert.DoesNotContain("Declined visitor", recording.EventsJson);
	}

	/// <summary>
	/// Types into editable elements, over several lines, and expects asterisks unless the site opted the element in.
	/// </summary>
	/// <remarks>
	/// Rich text editors and chat boxes are editable elements rather than inputs, so what a visitor typed into
	/// them was sent as ordinary page text.
	/// </remarks>
	[Fact]
	public async Task EditableText_IsMaskedUnlessOptedIn() {
		var recording = await RecordAsync("""
			<div id="chat" contenteditable="true">Draft</div>
			<div id="plain" contenteditable="plaintext-only"></div>
			<div id="note" contenteditable="true" class="wv-record"></div>
			<div id="both" class="wv-mask"><div contenteditable="true" class="wv-record" id="inner"></div></div>
			<p id="page">Shown to everyone</p>
			""", async page => {
				await page.ClickAsync("#chat");
				await page.Keyboard.PressAsync("End");
				await page.Keyboard.TypeAsync(" my secret");
				await page.Keyboard.PressAsync("Enter");
				await page.Keyboard.TypeAsync("second line");
				await page.Locator("#plain").FillAsync("plain secret");
				await page.Locator("#note").FillAsync("Public note");
				await page.Locator("#inner").FillAsync("masked anyway");
				await page.WaitForTimeoutAsync(50);
			});

		Assert.Contains("***** ** ******", Text(Element(recording, "id", "chat")));
		Assert.Equal("***** ******", Text(Element(recording, "id", "plain")));
		Assert.Equal("Public note", Text(Element(recording, "id", "note")));
		Assert.Equal("****** ******", Text(Element(recording, "id", "inner")));
		Assert.Equal("Shown to everyone", Text(Element(recording, "id", "page")));
		Assert.DoesNotContain("Draft", recording.EventsJson);
		Assert.DoesNotContain("secret", recording.EventsJson);
		Assert.DoesNotContain("second", recording.EventsJson);
	}

	/// <summary>
	/// Opens a page with textareas that already hold text and changes one of them, and expects asterisks unless opted in.
	/// </summary>
	/// <remarks>
	/// A form shown again after a validation error, or an edit page, carries what the visitor wrote earlier as the
	/// textarea's own text. Only its value was masked.
	/// </remarks>
	[Fact]
	public async Task TextareaText_IsMaskedUnlessOptedIn() {
		var recording = await RecordAsync("""
			<textarea id="message">Earlier words</textarea>
			<textarea id="note" class="wv-record">Public words</textarea>
			""", page => page.EvaluateAsync("""
				async () => {
					document.getElementById("message").firstChild.data = "Changed words";
					await new Promise(resolve => setTimeout(resolve, 50));
				}
				"""));

		Assert.Equal(new string('*', "Changed words".Length), Text(Element(recording, "id", "message")));
		Assert.Equal("Public words", Text(Element(recording, "id", "note")));
		Assert.DoesNotContain("Earlier", recording.EventsJson);
		Assert.DoesNotContain("Changed", recording.EventsJson);
	}
}
