using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Blazorify.Webvisor.Core.Replay;
using Blazorify.Webvisor.Options;
using Blazorify.Webvisor.Replay;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Options;
using Microsoft.JSInterop;

namespace Blazorify.Webvisor.Components {
	/// <summary>
	/// Plays a recorded session on a timeline. Needs an interactive render mode.
	/// </summary>
	public partial class WebvisorPlayer : ComponentBase, IAsyncDisposable {
		private static readonly Int32[] Speeds = [1, 2, 4, 8];

		private SessionRecording? recording;
		private Boolean missing;
		private Boolean playing;
		private Boolean skipIdle = true;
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

		[Inject]
		private IOptions<BlazorifyWebvisorOptions> Options { get; set; } = null!;

		[Parameter]
		public Guid SessionId { get; set; }

		private TimeSpan Elapsed {
			get {
				return TimeSpan.FromMilliseconds(this.current - this.recording!.Timeline.Start);
			}
		}

		private TimeSpan Duration {
			get {
				return TimeSpan.FromMilliseconds(this.recording!.Timeline.End - this.recording.Timeline.Start);
			}
		}

		protected override async Task OnParametersSetAsync() {
			this.recording = await this.Replay.LoadAsync(this.SessionId);
			this.missing = this.recording is null;
			this.current = this.recording?.Timeline.Start ?? 0;
		}

		protected override async Task OnAfterRenderAsync(Boolean firstRender) {
			if (this.recording is null || this.module is not null) {
				return;
			}

			var timeline = this.recording.Timeline;
			var gaps = timeline.Gaps.Select(gap => new[] { gap.Start, gap.End }).ToArray();

			this.reference = DotNetObjectReference.Create(this);
			this.module = await this.JS.InvokeAsync<IJSObjectReference>("import", $"{this.Options.Value.RoutePrefix}/player.js");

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

		private async Task TogglePlayAsync() {
			if (this.player is null) {
				return;
			}

			this.playing = !this.playing;
			await this.player.InvokeVoidAsync(this.playing ? "play" : "pause");
		}

		private async Task ChangeSpeedAsync(ChangeEventArgs args) {
			if (this.player is not null && Int32.TryParse(args.Value?.ToString(), out var speed)) {
				await this.player.InvokeVoidAsync("setSpeed", speed);
			}
		}

		private async Task ToggleSkipIdleAsync(ChangeEventArgs args) {
			this.skipIdle = args.Value is true;

			if (this.player is not null) {
				await this.player.InvokeVoidAsync("setSkipIdle", this.skipIdle);
			}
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
