using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Blazorify.Webvisor.Core.Events;
using Blazorify.Webvisor.Core.Model;

namespace Blazorify.Webvisor.Core.Replay {
	/// <summary>
	/// The whole page as it stood at one moment, as JSON the player loads in one go.
	/// </summary>
	/// <remarks>
	/// Seeking always loads a frame rebuilt from the start of the recording. Undoing or fast-forwarding
	/// changes on a live DOM is what leaves duplicated or missing nodes behind after a few seeks.
	/// </remarks>
	internal static class ReplayFrame {
		public static String At(IReadOnlyList<SessionEvent> events, Int64 time) {
			var document = new PageDocument();

			foreach (var sessionEvent in events) {
				if (sessionEvent.Time > time) {
					break;
				}

				document.Apply(sessionEvent);
			}

			return Write(document);
		}

		public static String Write(PageDocument document) {
			using var stream = new MemoryStream();
			using (var writer = new Utf8JsonWriter(stream)) {
				writer.WriteStartObject();
				writer.WriteString("url", document.Url);
				writer.WriteNumber("width", document.Width);
				writer.WriteNumber("height", document.Height);

				writer.WritePropertyName("root");

				if (document.Root is null) {
					writer.WriteNullValue();
				} else {
					WriteNode(writer, document.Root);
				}

				writer.WriteStartArray("scrolls");

				foreach (var (id, offset) in document.Scrolls) {
					writer.WriteStartArray();
					writer.WriteNumberValue(id);
					writer.WriteNumberValue(offset.X);
					writer.WriteNumberValue(offset.Y);
					writer.WriteEndArray();
				}

				writer.WriteEndArray();

				writer.WritePropertyName("mouse");

				if (document.Mouse is { } mouse) {
					writer.WriteStartArray();
					writer.WriteNumberValue(mouse.X);
					writer.WriteNumberValue(mouse.Y);
					writer.WriteEndArray();
				} else {
					writer.WriteNullValue();
				}

				writer.WriteEndObject();
			}

			return Encoding.UTF8.GetString(stream.ToArray());
		}

		private static void WriteNode(Utf8JsonWriter writer, PageNode node) {
			writer.WriteStartArray();
			writer.WriteNumberValue(node.Id);

			if (node.IsText) {
				writer.WriteNumberValue(3);
				writer.WriteStringValue(node.Text);
				writer.WriteEndArray();
				return;
			}

			writer.WriteNumberValue(1);
			writer.WriteStringValue(node.Tag);

			writer.WriteStartObject();

			foreach (var (name, value) in node.Attributes) {
				writer.WriteString(name, value);
			}

			writer.WriteEndObject();

			writer.WriteStartArray();

			foreach (var child in node.Children) {
				WriteNode(writer, child);
			}

			writer.WriteEndArray();
			writer.WriteEndArray();
		}
	}
}
