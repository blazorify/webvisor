using System;
using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace Blazorify.Webvisor.Ingest {
	/// <summary>
	/// Serves the recorder and player scripts embedded in the library, so nothing is copied into the consuming app.
	/// </summary>
	internal static class ScriptEndpoints {
		private static readonly ConcurrentDictionary<String, (Byte[] Content, EntityTagHeaderValue Tag)> Scripts = new();

		public static IResult Recorder() {
			return Serve("recorder.js");
		}

		public static IResult Player() {
			return Serve("player.js");
		}

		private static IResult Serve(String name) {
			var (content, tag) = Scripts.GetOrAdd(name, Load);

			return Results.Bytes(content, "text/javascript", entityTag: tag);
		}

		private static (Byte[] Content, EntityTagHeaderValue Tag) Load(String name) {
			using var stream = typeof(ScriptEndpoints).Assembly.GetManifestResourceStream($"Blazorify.Webvisor.Resources.Scripts.{name}")
				?? throw new InvalidOperationException($"The embedded script {name} is missing.");
			using var buffer = new MemoryStream();

			stream.CopyTo(buffer);

			var content = buffer.ToArray();
			var hash = Convert.ToHexString(SHA256.HashData(content), 0, 8);

			return (content, new EntityTagHeaderValue($"\"{hash}\""));
		}
	}
}
