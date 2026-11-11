using System.Text;
using System.Text.Json;
using Blazorify.Webvisor.Core.Events;
using Blazorify.Webvisor.Core.Replay;
using Blazorify.Webvisor.Options;
using Blazorify.Webvisor.Replay;
using Blazorify.Webvisor.Storage;
using Xunit;

namespace Blazorify.Webvisor.Tests.Unit.Replay;

public class ReplayServiceTests : IDisposable {
	private readonly string root = Path.Combine(Path.GetTempPath(), "webvisor-tests", Guid.NewGuid().ToString("N"));

	public void Dispose() {
		if (Directory.Exists(this.root)) {
			Directory.Delete(this.root, true);
		}
	}

	private async Task<(ReplayService Service, Guid Id)> RecordAsync(params string[] batches) {
		var store = new FileWebvisorStore(this.root);
		var session = await store.CreateAsync(DateTimeOffset.UnixEpoch, null);

		foreach (var batch in batches) {
			await store.AppendAsync(session.Id, Encoding.UTF8.GetBytes(batch), _ => true);
		}

		var options = Microsoft.Extensions.Options.Options.Create(new BlazorifyWebvisorOptions { IdleSkipThreshold = TimeSpan.FromSeconds(10) });

		return (new ReplayService(store, options), session.Id);
	}

	[Fact]
	public async Task Load_JoinsBatchesInOrder() {
		var (service, id) = await RecordAsync(
			"""[[0, 1000, "https://shop.test/", 800, 600, [1, 1, "html", {}, []]], [2, 1500, 1, 1]]""",
			"""[[2, 30000, 2, 2]]""");

		var recording = await service.LoadAsync(id);

		Assert.NotNull(recording);
		Assert.Equal([EventKind.Snapshot, EventKind.MouseMove, EventKind.MouseMove], recording.Events.Select(e => e.Kind));
		Assert.Equal(3, JsonDocument.Parse(recording.EventsJson).RootElement.GetArrayLength());
		Assert.Equal([new IdleGap(1500, 30000)], recording.Timeline.Gaps);
	}

	[Fact]
	public async Task Load_OfUnknownSession_ReturnsNull() {
		var (service, _) = await RecordAsync();

		Assert.Null(await service.LoadAsync(Guid.NewGuid()));
	}

	[Fact]
	public async Task Load_SkipsBatchThatIsNotValidJson() {
		var (service, id) = await RecordAsync(
			"""[[2, 1000, 1, 1]]""",
			"""[[2, 2000""",
			"""[[2, 3000, 3, 3]]""");

		var recording = await service.LoadAsync(id);

		Assert.Equal([1000L, 3000L], recording!.Events.Select(e => e.Time));
	}
}
