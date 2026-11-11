using System;
using System.Collections.Generic;
using Blazorify.Webvisor.Core.Events;
using Blazorify.Webvisor.Core.Replay;
using Blazorify.Webvisor.Storage;

namespace Blazorify.Webvisor.Replay {
	/// <summary>
	/// A session loaded for playback: its summary, its events in order, and its timeline.
	/// </summary>
	internal sealed class SessionRecording {
		public SessionRecording(WebvisorSession session, IReadOnlyList<SessionEvent> events, String eventsJson, SessionTimeline timeline) {
			this.Session = session;
			this.Events = events;
			this.EventsJson = eventsJson;
			this.Timeline = timeline;
		}

		public WebvisorSession Session { get; }

		public IReadOnlyList<SessionEvent> Events { get; }

		/// <summary>
		/// All events as one JSON array, handed to the player script once.
		/// </summary>
		public String EventsJson { get; }

		public SessionTimeline Timeline { get; }

		public String FrameAt(Int64 time) {
			return ReplayFrame.At(this.Events, time);
		}
	}
}
