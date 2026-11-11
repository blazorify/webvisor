using System;
using System.Collections.Generic;
using Blazorify.Webvisor.Core.Events;

namespace Blazorify.Webvisor.Core.Replay {
	internal readonly record struct IdleGap(Int64 Start, Int64 End);

	internal readonly record struct TimelineMarker(Int64 Time, MarkerKind Kind, String? Label);

	internal readonly record struct TimelinePage(Int64 Time, String Url);

	internal enum MarkerKind {
		Click,
		RageClick,
		Navigation,
		Tag,
		Error
	}

	/// <summary>
	/// What the player's timeline shows for a session: its span, the idle stretches to skip, and the moments worth marking.
	/// </summary>
	internal sealed class SessionTimeline {
		private const Int32 RageClickCount = 3;
		private const Int64 RageClickWindow = 1000;
		private const Double RageClickRadius = 30;

		private SessionTimeline(Int64 start, Int64 end, IReadOnlyList<IdleGap> gaps, IReadOnlyList<TimelineMarker> markers, IReadOnlyList<TimelinePage> pages) {
			this.Start = start;
			this.End = end;
			this.Gaps = gaps;
			this.Markers = markers;
			this.Pages = pages;
		}

		public Int64 Start { get; }

		public Int64 End { get; }

		public IReadOnlyList<IdleGap> Gaps { get; }

		public IReadOnlyList<TimelineMarker> Markers { get; }

		public IReadOnlyList<TimelinePage> Pages { get; }

		public static SessionTimeline Build(IReadOnlyList<SessionEvent> events, TimeSpan idleThreshold) {
			if (events.Count == 0) {
				return new SessionTimeline(0, 0, [], [], []);
			}

			var gaps = new List<IdleGap>();
			var markers = new List<TimelineMarker>();
			var pages = new List<TimelinePage>();
			var burstClicks = new HashSet<Int32>();
			var threshold = (Int64)idleThreshold.TotalMilliseconds;
			Int64? lastActivity = null;

			for (var i = 0; i < events.Count; i++) {
				var sessionEvent = events[i];
				var data = sessionEvent.Data;

				if (sessionEvent.IsActivity) {
					if (lastActivity is { } last && sessionEvent.Time - last > threshold) {
						gaps.Add(new IdleGap(last, sessionEvent.Time));
					}

					lastActivity = sessionEvent.Time;
				}

				switch (sessionEvent.Kind) {
					case EventKind.Snapshot:
					case EventKind.Navigation:
						var url = data[2].GetString() ?? "";

						// A navigation is followed by a snapshot of the same page; only the first of the two opens a page.
						if (pages.Count == 0 || pages[^1].Url != url) {
							pages.Add(new TimelinePage(sessionEvent.Time, url));
						}

						if (sessionEvent.Kind == EventKind.Navigation) {
							markers.Add(new TimelineMarker(sessionEvent.Time, MarkerKind.Navigation, url));
						}

						break;

					case EventKind.Click:
						if (burstClicks.Contains(i)) {
							break;
						}

						var burst = FindBurst(events, i);

						if (burst.Count >= RageClickCount) {
							markers.Add(new TimelineMarker(sessionEvent.Time, MarkerKind.RageClick, null));
							burstClicks.UnionWith(burst);
						} else {
							markers.Add(new TimelineMarker(sessionEvent.Time, MarkerKind.Click, null));
						}

						break;

					case EventKind.Tag:
						markers.Add(new TimelineMarker(sessionEvent.Time, MarkerKind.Tag, data[2].GetString()));
						break;

					case EventKind.Error:
						markers.Add(new TimelineMarker(sessionEvent.Time, MarkerKind.Error, data[2].GetString()));
						break;
				}
			}

			return new SessionTimeline(events[0].Time, events[^1].Time, gaps, markers, pages);
		}

		/// <summary>
		/// Finds the clicks that land near the click at <paramref name="index"/> within the rage-click window.
		/// </summary>
		private static List<Int32> FindBurst(IReadOnlyList<SessionEvent> events, Int32 index) {
			var first = events[index];
			var x = first.Data[2].GetDouble();
			var y = first.Data[3].GetDouble();
			var burst = new List<Int32>();

			for (var i = index; i < events.Count && events[i].Time - first.Time <= RageClickWindow; i++) {
				if (events[i].Kind != EventKind.Click) {
					continue;
				}

				var dx = events[i].Data[2].GetDouble() - x;
				var dy = events[i].Data[3].GetDouble() - y;

				if ((dx * dx) + (dy * dy) <= RageClickRadius * RageClickRadius) {
					burst.Add(i);
				}
			}

			return burst;
		}
	}
}
