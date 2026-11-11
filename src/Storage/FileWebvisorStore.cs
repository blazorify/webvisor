using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Blazorify.Webvisor.Storage {
	/// <summary>
	/// Keeps each session in its own folder: a session.json summary and one gzipped file per event batch.
	/// </summary>
	internal sealed class FileWebvisorStore : IWebvisorStore {
		private const String SessionFile = "session.json";
		private const String SegmentPattern = "*.json.gz";

		// One lock per stripe rather than per session, so the set of locks never grows with traffic.
		private readonly SemaphoreSlim[] locks = Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1)).ToArray();
		private readonly String root;

		public FileWebvisorStore(String root) {
			this.root = root;
		}

		public async Task<WebvisorSession> CreateAsync(DateTimeOffset started, String? userAgent, CancellationToken cancellationToken = default) {
			var session = new WebvisorSession {
				Id = Guid.CreateVersion7(started),
				Started = started,
				LastActivity = started,
				UserAgent = userAgent
			};

			Directory.CreateDirectory(this.Folder(session.Id));
			await this.SaveAsync(session, cancellationToken);

			return session;
		}

		public async Task<WebvisorSession?> GetAsync(Guid id, CancellationToken cancellationToken = default) {
			var path = Path.Combine(this.Folder(id), SessionFile);

			if (!File.Exists(path)) {
				return null;
			}

			await using var stream = File.OpenRead(path);

			return await JsonSerializer.DeserializeAsync<WebvisorSession>(stream, cancellationToken: cancellationToken);
		}

		public async Task<IReadOnlyList<WebvisorSession>> ListAsync(CancellationToken cancellationToken = default) {
			var sessions = new List<WebvisorSession>();

			if (!Directory.Exists(this.root)) {
				return sessions;
			}

			foreach (var folder in Directory.EnumerateDirectories(this.root)) {
				if (Guid.TryParseExact(Path.GetFileName(folder), "N", out var id) && await this.GetAsync(id, cancellationToken) is { } session) {
					sessions.Add(session);
				}
			}

			return sessions.OrderByDescending(session => session.Started).ToList();
		}

		public async Task<Boolean> AppendAsync(Guid id, ReadOnlyMemory<Byte> events, Func<WebvisorSession, Boolean> update, CancellationToken cancellationToken = default) {
			var gate = this.Lock(id);

			await gate.WaitAsync(cancellationToken);

			try {
				var session = await this.GetAsync(id, cancellationToken);

				if (session is null || !update(session)) {
					return false;
				}

				var folder = this.Folder(session.Id);
				var number = Directory.EnumerateFiles(folder, SegmentPattern).Count() + 1;

				await using (var file = File.Create(Path.Combine(folder, $"{number:D6}.json.gz")))
				await using (var gzip = new GZipStream(file, CompressionLevel.Optimal)) {
					await gzip.WriteAsync(events, cancellationToken);
				}

				session.Segments = number;
				await this.SaveAsync(session, cancellationToken);

				return true;
			} finally {
				gate.Release();
			}
		}

		public async Task<IReadOnlyList<Byte[]>> ReadSegmentsAsync(Guid id, CancellationToken cancellationToken = default) {
			var folder = this.Folder(id);
			var segments = new List<Byte[]>();

			if (!Directory.Exists(folder)) {
				return segments;
			}

			foreach (var path in Directory.EnumerateFiles(folder, SegmentPattern).Order(StringComparer.Ordinal)) {
				await using var file = File.OpenRead(path);
				await using var gzip = new GZipStream(file, CompressionMode.Decompress);
				using var buffer = new MemoryStream();

				await gzip.CopyToAsync(buffer, cancellationToken);
				segments.Add(buffer.ToArray());
			}

			return segments;
		}

		public async Task DeleteInactiveSinceAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default) {
			foreach (var session in await this.ListAsync(cancellationToken)) {
				if (session.LastActivity < cutoff) {
					Directory.Delete(this.Folder(session.Id), true);
				}
			}
		}

		private async Task SaveAsync(WebvisorSession session, CancellationToken cancellationToken) {
			var path = Path.Combine(this.Folder(session.Id), SessionFile);
			var temporary = path + ".tmp";

			// Written aside and moved over, so a crash mid-write never leaves a session without its summary.
			await using (var stream = File.Create(temporary)) {
				await JsonSerializer.SerializeAsync(stream, session, cancellationToken: cancellationToken);
			}

			File.Move(temporary, path, true);
		}

		private String Folder(Guid id) {
			return Path.Combine(this.root, id.ToString("N"));
		}

		private SemaphoreSlim Lock(Guid id) {
			return this.locks[(id.GetHashCode() & Int32.MaxValue) % this.locks.Length];
		}
	}
}
