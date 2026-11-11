using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Blazorify.Webvisor.Core.Replay;
using Blazorify.Webvisor.Replay;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blazorify.Webvisor.Components {
	/// <summary>
	/// Plays a recorded session on a timeline. Needs an interactive render mode.
	/// </summary>
	public partial class WebvisorPlayer : ComponentBase, IAsyncDisposable {
		internal static readonly Int32[] Speeds = [1, 2, 4, 8];

		private SessionRecording? recording;
		private Boolean missing;
		private Boolean playing;
		private Boolean skipIdle = true;
		private Int32 speed = 1;
		private IReadOnlyList<WebvisorPlayerPage> pages = [];
		private WebvisorPlayerContext? context;
		private Double current;
		private ElementReference stage;
		private ElementReference timeline;
		private IJSObjectReference? module;
		private IJSObjectReference? player;
		private DotNetObjectReference<WebvisorPlayer>? reference;

		[Inject]
		private ReplayService Replay { get; set; } = null!;

		[Inject]
		private IJSRuntime JS { get; set; } = null!;

		[Parameter]
		public Guid SessionId { get; set; }

		/// <summary>
		/// The site's own playback controls, replacing the built-in ones. The timeline stays.
		/// </summary>
		[Parameter]
		public RenderFragment<WebvisorPlayerContext>? Controls { get; set; }

		internal Boolean Playing {
			get {
				return this.playing;
			}
		}

		internal Int32 Speed {
			get {
				return this.speed;
			}
		}

		internal Boolean SkipIdle {
			get {
				return this.skipIdle;
			}
		}

		internal IReadOnlyList<WebvisorPlayerPage> Pages {
			get {
				return this.pages;
			}
		}

		private WebvisorPlayerContext Context {
			get {
				return this.context ??= new WebvisorPlayerContext(this);
			}
		}

		internal TimeSpan Elapsed {
			get {
				return TimeSpan.FromMilliseconds(this.current - this.recording!.Timeline.Start);
			}
		}

		internal TimeSpan Duration {
			get {
				return TimeSpan.FromMilliseconds(this.recording!.Timeline.End - this.recording.Timeline.Start);
			}
		}

		protected override async Task OnParametersSetAsync() {
			this.recording = await this.Replay.LoadAsync(this.SessionId);
			this.missing = this.recording is null;
			this.current = this.recording?.Timeline.Start ?? 0;
			this.pages = this.recording is null ? [] : this.recording.Timeline.Pages.Select(page => new WebvisorPlayerPage(TimeSpan.FromMilliseconds(page.Time - this.recording.Timeline.Start), page.Url)).ToList();
		}

		protected override async Task OnAfterRenderAsync(Boolean firstRender) {
			if (this.recording is null || this.module is not null) {
				return;
			}

			var timeline = this.recording.Timeline;
			var gaps = timeline.Gaps.Select(gap => new[] { gap.Start, gap.End }).ToArray();

			this.reference = DotNetObjectReference.Create(this);
			this.module = await this.JS.InvokeAsync<IJSObjectReference>("import", $"{MapBlazorifyWebvisorExtension.BasePath}/player.js");

			if (this.module is null) {
				return;
			}

			this.player = await this.module.InvokeAsync<IJSObjectReference>("create", this.stage, this.timeline, this.reference, this.recording.EventsJson, gaps, timeline.Start, timeline.End);

			await this.SeekAsync(timeline.Start);
		}

		[JSInvokable]
		public async Task SeekAsync(Double time) {
			if (this.recording is null || this.player is null) {
				return;
			}

			this.current = time;
			await this.player.InvokeVoidAsync("load", this.recording.FrameAt((Int64)time), time);
		}

		[JSInvokable]
		public Task OnTickAsync(Double time, Boolean playing) {
			this.current = time;
			this.playing = playing;

			return this.InvokeAsync(this.StateHasChanged);
		}

		internal Task SeekToAsync(TimeSpan at) {
			return this.SeekAsync(this.recording is null ? 0 : this.recording.Timeline.Start + at.TotalMilliseconds);
		}

		// Called from the site's own controls too, whose events re-render the site's component rather than this one.
		internal async Task TogglePlayAsync() {
			if (this.player is null) {
				return;
			}

			this.playing = !this.playing;
			await this.player.InvokeVoidAsync(this.playing ? "play" : "pause");
			this.StateHasChanged();
		}

		internal async Task SetSpeedAsync(Int32 speed) {
			this.speed = speed;

			if (this.player is not null) {
				await this.player.InvokeVoidAsync("setSpeed", speed);
			}

			this.StateHasChanged();
		}

		internal async Task SetSkipIdleAsync(Boolean skipIdle) {
			this.skipIdle = skipIdle;

			if (this.player is not null) {
				await this.player.InvokeVoidAsync("setSkipIdle", skipIdle);
			}

			this.StateHasChanged();
		}

		private Task ChangeSpeedAsync(ChangeEventArgs args) {
			return Int32.TryParse(args.Value?.ToString(), out var speed) ? this.SetSpeedAsync(speed) : Task.CompletedTask;
		}

		private Task ToggleSkipIdleAsync(ChangeEventArgs args) {
			return this.SetSkipIdleAsync(args.Value is true);
		}

		private static String PathOf(String url) {
			return Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.PathAndQuery : url;
		}

		private String Percent(Int64 time) {
			var span = this.recording!.Timeline.End - this.recording.Timeline.Start;

			return Format(span == 0 ? 0 : (time - this.recording.Timeline.Start) * 100.0 / span);
		}

		private String Width(Int64 start, Int64 end) {
			var span = this.recording!.Timeline.End - this.recording.Timeline.Start;

			return Format(span == 0 ? 0 : (end - start) * 100.0 / span);
		}

		// Interpolated into CSS, where a culture's decimal comma would break the rule.
		private static String Format(Double value) {
			return Math.Round(value, 3).ToString("0.###", CultureInfo.InvariantCulture);
		}

		private static String MarkerClass(MarkerKind kind) {
			return kind switch {
				MarkerKind.RageClick => "rage-click",
				_ => kind.ToString().ToLowerInvariant()
			};
		}

		private String MarkerTitle(TimelineMarker marker) {
			var at = TimeText.Format(TimeSpan.FromMilliseconds(marker.Time - this.recording!.Timeline.Start));
			var name = marker.Kind switch {
				MarkerKind.Click => "Click",
				MarkerKind.RageClick => "Rage click",
				MarkerKind.Navigation => "Page",
				MarkerKind.Tag => "Tag",
				_ => "Error"
			};

			return marker.Label is null ? $"{at} {name}" : $"{at} {name}: {marker.Label}";
		}

		public async ValueTask DisposeAsync() {
			try {
				if (this.player is not null) {
					await this.player.InvokeVoidAsync("dispose");
					await this.player.DisposeAsync();
				}

				if (this.module is not null) {
					await this.module.DisposeAsync();
				}
			} catch (JSDisconnectedException) {
			}

			this.reference?.Dispose();
		}
	}
}
