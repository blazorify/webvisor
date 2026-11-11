using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Blazorify.Webvisor.Storage {
	/// <summary>
	/// Where sessions and their events are kept. Events arrive in batches, each a JSON array of recorded events.
	/// </summary>
	public interface IWebvisorStore {
		Task<WebvisorSession> CreateAsync(DateTimeOffset started, String? userAgent, CancellationToken cancellationToken = default);

		Task<WebvisorSession?> GetAsync(Guid id, CancellationToken cancellationToken = default);

		Task<IReadOnlyList<WebvisorSession>> ListAsync(CancellationToken cancellationToken = default);

		/// <summary>
		/// Stores one batch of events. <paramref name="update"/> brings the session's summary up to date, or returns
		/// false to refuse the batch; both happen under the session's lock so concurrent batches can't lose updates.
		/// </summary>
		/// <returns>False when the session doesn't exist or the batch was refused.</returns>
		Task<Boolean> AppendAsync(Guid id, ReadOnlyMemory<Byte> events, Func<WebvisorSession, Boolean> update, CancellationToken cancellationToken = default);

		/// <summary>
		/// Returns the session's event batches in the order they were appended.
		/// </summary>
		Task<IReadOnlyList<Byte[]>> ReadSegmentsAsync(Guid id, CancellationToken cancellationToken = default);

		Task DeleteInactiveSinceAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default);
	}
}
