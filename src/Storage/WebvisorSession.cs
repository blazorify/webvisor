using System;
using System.Collections.Generic;

namespace Blazorify.Webvisor.Storage {
	/// <summary>
	/// What is known about a recorded session without reading its events.
	/// </summary>
	public class WebvisorSession {
		public Guid Id { get; set; }

		/// <summary>
		/// Server time the session was created.
		/// </summary>
		public DateTimeOffset Started { get; set; }

		/// <summary>
		/// Server time the last batch of events arrived.
		/// </summary>
		public DateTimeOffset LastActivity { get; set; }

		public String? UserAgent { get; set; }

		/// <summary>
		/// Addresses of the pages visited, in order.
		/// </summary>
		public List<String> Pages { get; set; } = [];

		/// <summary>
		/// Names the site tagged the session with, such as "checkout".
		/// </summary>
		public List<String> Tags { get; set; } = [];

		public Int32 Clicks { get; set; }

		public Int32 Errors { get; set; }

		/// <summary>
		/// Number of event batches stored for the session.
		/// </summary>
		public Int32 Segments { get; set; }

		public TimeSpan Duration {
			get {
				return this.LastActivity - this.Started;
			}
		}
	}
}
