using System;

namespace Blazorify.Webvisor.Options {
	public class BlazorifyWebvisorOptions {
		/// <summary>
		/// Folder where recordings are stored. A relative path is resolved against the content root.
		/// </summary>
		public String StoragePath { get; set; } = "webvisor";

		/// <summary>
		/// Path prefix of the endpoints the recorder sends events to.
		/// </summary>
		public String RoutePrefix { get; set; } = "/_webvisor";

		/// <summary>
		/// How long a visitor may stay idle before the next activity starts a new session.
		/// </summary>
		public TimeSpan SessionIdleTimeout { get; set; } = TimeSpan.FromMinutes(30);

		/// <summary>
		/// Longest a single session may run before a new one is started.
		/// </summary>
		public TimeSpan MaxSessionDuration { get; set; } = TimeSpan.FromHours(2);

		/// <summary>
		/// Shortest pause without visitor activity that the player skips.
		/// </summary>
		public TimeSpan IdleSkipThreshold { get; set; } = TimeSpan.FromSeconds(10);

		/// <summary>
		/// How long recordings are kept before they are deleted.
		/// </summary>
		public TimeSpan Retention { get; set; } = TimeSpan.FromDays(15);

		/// <summary>
		/// Share of new visitors that are recorded, from 0 to 1.
		/// </summary>
		public Double SampleRate { get; set; } = 1;

		/// <summary>
		/// Largest batch of events, in bytes as sent by the browser, that the endpoint accepts.
		/// </summary>
		public Int32 MaxBatchSize { get; set; } = 1024 * 1024;
	}
}
