using System;
using System.Text.Json;

namespace Blazorify.Webvisor.Core.Events {
	/// <summary>
	/// One recorded event: its kind, the visitor's clock in Unix milliseconds, and the raw array it came from.
	/// </summary>
	internal readonly record struct SessionEvent(EventKind Kind, Int64 Time, JsonElement Data) {
		// Indexed by kind; see EventKind for what each element holds.
		private static readonly Int32[] Lengths = [6, 6, 4, 5, 5, 4, 4, 3, 3, 3];

		public static SessionEvent Parse(String json) {
			using var document = JsonDocument.Parse(json);

			return Parse(document.RootElement.Clone());
		}

		public static SessionEvent Parse(JsonElement data) {
			if (data.ValueKind != JsonValueKind.Array
				|| data.GetArrayLength() < 2
				|| !data[0].TryGetInt32(out var kind)
				|| !Enum.IsDefined((EventKind)kind)
				|| !data[1].TryGetInt64(out var time)) {
				throw new FormatException("An event must be an array that starts with a known kind and a time.");
			}

			if (data.GetArrayLength() < Lengths[kind]) {
				throw new FormatException($"A {(EventKind)kind} event needs {Lengths[kind]} elements.");
			}

			return new SessionEvent((EventKind)kind, time, data);
		}

		/// <summary>
		/// Mouse, scroll, input and navigation. Mutations are not activity: the page may change while the visitor sits still.
		/// </summary>
		public Boolean IsActivity {
			get {
				return this.Kind is EventKind.MouseMove or EventKind.Click or EventKind.Scroll or EventKind.Viewport or EventKind.Input or EventKind.Navigation;
			}
		}
	}
}
