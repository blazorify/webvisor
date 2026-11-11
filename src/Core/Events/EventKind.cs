namespace Blazorify.Webvisor.Core.Events {
	/// <summary>
	/// The first element of every recorded event array. The numbers are stored on disk and must never change.
	/// </summary>
	internal enum EventKind {
		/// <summary>[0, time, url, width, height, root node]</summary>
		Snapshot = 0,

		/// <summary>[1, time, [removed ids], [[parent id, next sibling id or null, node]], [[id, name, value or null]], [[id, text]]]</summary>
		Mutation = 1,

		/// <summary>[2, time, x, y]</summary>
		MouseMove = 2,

		/// <summary>[3, time, x, y, target id or null]</summary>
		Click = 3,

		/// <summary>[4, time, target id (0 for the page), x, y]</summary>
		Scroll = 4,

		/// <summary>[5, time, width, height]</summary>
		Viewport = 5,

		/// <summary>[6, time, target id, value or checked]</summary>
		Input = 6,

		/// <summary>[7, time, url]</summary>
		Navigation = 7,

		/// <summary>[8, time, name]</summary>
		Tag = 8,

		/// <summary>[9, time, message]</summary>
		Error = 9
	}
}
