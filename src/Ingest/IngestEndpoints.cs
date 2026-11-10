using System;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Blazorify.Webvisor.Core.Events;
using Blazorify.Webvisor.Options;
using Blazorify.Webvisor.Storage;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Blazorify.Webvisor.Ingest {
	/// <summary>
	/// The two endpoints the recorder talks to: one starts a session, the other receives its events.
	/// </summary>
	internal static class IngestEndpoints {
		// Compressed recordings shrink about tenfold; anything that inflates far beyond that is not a recording.
		private const Int32 MaxInflation = 20;

		public static async Task<IResult> CreateSessionAsync(HttpContext context, IWebvisorStore store, SessionTokens tokens, TimeProvider time, IOptions<BlazorifyWebvisorOptions> options) {
			if (Random.Shared.NextDouble() >= options.Value.SampleRate) {
				return Results.NoContent();
			}

			var userAgent = context.Request.Headers.UserAgent.ToString();
			var session = await store.CreateAsync(time.GetUtcNow(), userAgent.Length == 0 ? null : userAgent, context.RequestAborted);

			return Results.Json(new { token = tokens.Protect(session.Id) });
		}

		public static async Task<IResult> AppendEventsAsync(String token, HttpContext context, IWebvisorStore store, SessionTokens tokens, TimeProvider time, IOptions<BlazorifyWebvisorOptions> options) {
			// Gone tells the recorder to start a new session rather than retry this one.
			if (!tokens.TryUnprotect(token, out var id)) {
				return Results.StatusCode(StatusCodes.Status410Gone);
			}

			var limit = options.Value.MaxBatchSize;
			var body = await ReadAsync(context.Request.Body, limit, context.RequestAborted);

			if (body is null) {
				return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
			}

			// sendBeacon on page close can't wait for compression, so the last batch of a page arrives as plain JSON.
			if (body.Length > 2 && body[0] == 0x1f && body[1] == 0x8b) {
				using var gzip = new GZipStream(new MemoryStream(body), CompressionMode.Decompress);

				body = await ReadAsync(gzip, limit * MaxInflation, context.RequestAborted);

				if (body is null) {
					return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
				}
			}

			SessionEvent[] events;

			try {
				events = Parse(body);
			} catch (Exception exception) when (exception is JsonException or FormatException) {
				return Results.BadRequest();
			}

			var now = time.GetUtcNow();
			var appended = await store.AppendAsync(id, body, session => Summarize(session, events, now, options.Value), context.RequestAborted);

			return appended ? Results.NoContent() : Results.StatusCode(StatusCodes.Status410Gone);
		}

		private static Boolean Summarize(WebvisorSession session, SessionEvent[] events, DateTimeOffset now, BlazorifyWebvisorOptions options) {
			if (now - session.LastActivity > options.SessionIdleTimeout || now - session.Started > options.MaxSessionDuration) {
				return false;
			}

			session.LastActivity = now;

			foreach (var sessionEvent in events) {
				switch (sessionEvent.Kind) {
					case EventKind.Snapshot:
					case EventKind.Navigation:
						var url = sessionEvent.Data[2].GetString() ?? "";

						if (session.Pages.Count == 0 || session.Pages[^1] != url) {
							session.Pages.Add(url);
						}

						break;

					case EventKind.Click:
						session.Clicks++;
						break;

					case EventKind.Tag:
						var tag = sessionEvent.Data[2].GetString() ?? "";

						if (!session.Tags.Contains(tag)) {
							session.Tags.Add(tag);
						}

						break;

					case EventKind.Error:
						session.Errors++;
						break;
				}
			}

			return true;
		}

		private static SessionEvent[] Parse(Byte[] body) {
			using var document = JsonDocument.Parse(body);
			var root = document.RootElement;

			if (root.ValueKind != JsonValueKind.Array) {
				throw new FormatException("A batch must be an array of events.");
			}

			var events = new SessionEvent[root.GetArrayLength()];
			var index = 0;

			foreach (var element in root.EnumerateArray()) {
				events[index++] = SessionEvent.Parse(element.Clone());
			}

			return events;
		}

		/// <summary>
		/// Reads the whole stream, or returns null as soon as it grows past <paramref name="limit"/> bytes.
		/// </summary>
		private static async Task<Byte[]?> ReadAsync(Stream stream, Int32 limit, CancellationToken cancellationToken) {
			using var buffer = new MemoryStream();
			var chunk = new Byte[16 * 1024];
			Int32 read;

			while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0) {
				if (buffer.Length + read > limit) {
					return null;
				}

				buffer.Write(chunk, 0, read);
			}

			return buffer.ToArray();
		}
	}
}
