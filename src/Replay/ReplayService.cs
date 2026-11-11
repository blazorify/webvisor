using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Blazorify.Webvisor.Core.Events;
using Blazorify.Webvisor.Core.Replay;
using Blazorify.Webvisor.Options;
using Blazorify.Webvisor.Storage;
using Microsoft.Extensions.Options;

namespace Blazorify.Webvisor.Replay {
	internal sealed class ReplayService {
		private readonly IWebvisorStore store;
		private readonly IOptions<BlazorifyWebvisorOptions> options;

		public ReplayService(IWebvisorStore store, IOptions<BlazorifyWebvisorOptions> options) {
			this.store = store;
			this.options = options;
		}

		public async Task<SessionRecording?> LoadAsync(Guid id, CancellationToken cancellationToken = default) {
			var session = await this.store.GetAsync(id, cancellationToken);

			if (session is null) {
				return null;
			}

			var events = new List<SessionEvent>();

			foreach (var segment in await this.store.ReadSegmentsAsync(id, cancellationToken)) {
				try {
					using var document = JsonDocument.Parse(segment);

					foreach (var element in document.RootElement.EnumerateArray()) {
						events.Add(SessionEvent.Parse(element.Clone()));
					}
				} catch (Exception exception) when (exception is JsonException or FormatException or InvalidOperationException) {
					// A damaged batch loses its own events, not the rest of the session.
				}
			}

			// Batches can overtake each other on the network; the visitor's clock is the true order.
			var ordered = events.OrderBy(sessionEvent => sessionEvent.Time).ToList();
			var json = "[" + String.Join(",", ordered.Select(sessionEvent => sessionEvent.Data.GetRawText())) + "]";
			var timeline = SessionTimeline.Build(ordered, this.options.Value.IdleSkipThreshold);

			return new SessionRecording(session, ordered, json, timeline);
		}
	}
}
