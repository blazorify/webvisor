using System.Text;
using Blazorify.Webvisor.Storage;
using Xunit;

namespace Blazorify.Webvisor.Tests.Unit.Storage;

public class FileWebvisorStoreTests : IDisposable {
	private readonly string root = Path.Combine(Path.GetTempPath(), "webvisor-tests", Guid.NewGuid().ToString("N"));

	public void Dispose() {
		if (Directory.Exists(this.root)) {
			Directory.Delete(this.root, true);
		}
	}

	private static byte[] Utf8(string json) {
		return Encoding.UTF8.GetBytes(json);
	}

	[Fact]
	public async Task Create_ThenGet_ReturnsSameSession() {
		var store = new FileWebvisorStore(this.root);
		var started = new DateTimeOffset(2026, 11, 10, 12, 0, 0, TimeSpan.Zero);

		var session = await store.CreateAsync(started, "Firefox");
		var loaded = await store.GetAsync(session.Id);

		Assert.NotNull(loaded);
		Assert.Equal(started, loaded.Started);
		Assert.Equal(started, loaded.LastActivity);
		Assert.Equal("Firefox", loaded.UserAgent);
	}

	[Fact]
	public async Task Get_OfUnknownSession_ReturnsNull() {
		var store = new FileWebvisorStore(this.root);

		Assert.Null(await store.GetAsync(Guid.NewGuid()));
	}

	[Fact]
	public async Task Append_KeepsSegmentsInOrderAndSavesSession() {
		var store = new FileWebvisorStore(this.root);
		var session = await store.CreateAsync(DateTimeOffset.UnixEpoch, null);

		await store.AppendAsync(session.Id, Utf8("""[[2, 1, 1, 1]]"""), current => {
			current.Pages.Add("https://shop.test/");
			return true;
		});
		await store.AppendAsync(session.Id, Utf8("""[[2, 2, 2, 2], [2, 3, 3, 3]]"""), _ => true);

		var segments = await store.ReadSegmentsAsync(session.Id);
		var loaded = await store.GetAsync(session.Id);

		Assert.Equal(["""[[2, 1, 1, 1]]""", """[[2, 2, 2, 2], [2, 3, 3, 3]]"""], segments.Select(Encoding.UTF8.GetString));
		Assert.Equal(["https://shop.test/"], loaded!.Pages);
		Assert.Equal(2, loaded.Segments);
	}

	[Fact]
	public async Task Append_WhenRefused_StoresNothing() {
		var store = new FileWebvisorStore(this.root);
		var session = await store.CreateAsync(DateTimeOffset.UnixEpoch, null);

		var appended = await store.AppendAsync(session.Id, Utf8("""[[2, 1, 1, 1]]"""), _ => false);

		Assert.False(appended);
		Assert.Empty(await store.ReadSegmentsAsync(session.Id));
	}

	[Fact]
	public async Task Append_ToUnknownSession_StoresNothing() {
		var store = new FileWebvisorStore(this.root);

		Assert.False(await store.AppendAsync(Guid.NewGuid(), Utf8("""[[2, 1, 1, 1]]"""), _ => true));
	}

	[Fact]
	public async Task List_ReturnsNewestFirst() {
		var store = new FileWebvisorStore(this.root);
		var older = await store.CreateAsync(DateTimeOffset.UnixEpoch, null);
		var newer = await store.CreateAsync(DateTimeOffset.UnixEpoch.AddHours(1), null);

		var sessions = await store.ListAsync();

		Assert.Equal([newer.Id, older.Id], sessions.Select(session => session.Id));
	}

	[Fact]
	public async Task DeleteInactiveSince_RemovesOnlyOldSessions() {
		var store = new FileWebvisorStore(this.root);
		var old = await store.CreateAsync(DateTimeOffset.UnixEpoch, null);
		var recent = await store.CreateAsync(DateTimeOffset.UnixEpoch.AddDays(20), null);

		await store.DeleteInactiveSinceAsync(DateTimeOffset.UnixEpoch.AddDays(10));

		Assert.Null(await store.GetAsync(old.Id));
		Assert.NotNull(await store.GetAsync(recent.Id));
	}
}
