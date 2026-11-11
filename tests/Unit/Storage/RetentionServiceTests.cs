using Blazorify.Webvisor.Options;
using Blazorify.Webvisor.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Blazorify.Webvisor.Tests.Unit.Storage;

public class RetentionServiceTests : IDisposable {
	private readonly string root = Path.Combine(Path.GetTempPath(), "webvisor-tests", Guid.NewGuid().ToString("N"));

	public void Dispose() {
		if (Directory.Exists(this.root)) {
			Directory.Delete(this.root, true);
		}
	}

	[Fact]
	public async Task Start_DeletesSessionsInactiveLongerThanRetention() {
		var store = new FileWebvisorStore(this.root);
		var now = DateTimeOffset.UtcNow;
		var expired = await store.CreateAsync(now.AddDays(-16), null);
		var kept = await store.CreateAsync(now.AddDays(-14), null);
		var options = Microsoft.Extensions.Options.Options.Create(new BlazorifyWebvisorOptions { Retention = TimeSpan.FromDays(15) });
		using var service = new RetentionService(store, TimeProvider.System, options, NullLogger<RetentionService>.Instance);

		await service.StartAsync(CancellationToken.None);

		for (var attempt = 0; attempt < 50 && await store.GetAsync(expired.Id) is not null; attempt++) {
			await Task.Delay(20);
		}

		await service.StopAsync(CancellationToken.None);

		Assert.Null(await store.GetAsync(expired.Id));
		Assert.NotNull(await store.GetAsync(kept.Id));
	}
}
