using System;
using System.Threading;
using System.Threading.Tasks;
using Blazorify.Webvisor.Options;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Blazorify.Webvisor.Storage {
	/// <summary>
	/// Deletes sessions that have been inactive for longer than the retention period, once at startup and then hourly.
	/// </summary>
	internal sealed class RetentionService : BackgroundService {
		private readonly IWebvisorStore store;
		private readonly TimeProvider time;
		private readonly IOptions<BlazorifyWebvisorOptions> options;
		private readonly ILogger<RetentionService> logger;

		public RetentionService(IWebvisorStore store, TimeProvider time, IOptions<BlazorifyWebvisorOptions> options, ILogger<RetentionService> logger) {
			this.store = store;
			this.time = time;
			this.options = options;
			this.logger = logger;
		}

		protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
			using var timer = new PeriodicTimer(TimeSpan.FromHours(1), this.time);

			do {
				try {
					await this.store.DeleteInactiveSinceAsync(this.time.GetUtcNow() - this.options.Value.Retention, stoppingToken);
				} catch (Exception exception) when (exception is not OperationCanceledException) {
					this.logger.LogError(exception, "Deleting expired Webvisor sessions failed.");
				}
			} while (await timer.WaitForNextTickAsync(stoppingToken));
		}
	}
}
