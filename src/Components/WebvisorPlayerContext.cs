using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Blazorify.Webvisor.Components {
	/// <summary>
	/// What a <see cref="WebvisorPlayer.Controls"/> template gets: the playback state and the handlers that change it, so the site's own buttons can drive the player.
	/// </summary>
	public sealed class WebvisorPlayerContext {
		private readonly WebvisorPlayer player;

		internal WebvisorPlayerContext(WebvisorPlayer player) {
			this.player = player;
		}

		public Boolean Playing {
			get {
				return this.player.Playing;
			}
		}

		/// <summary>
		/// Time since the session started at the current playback position.
		/// </summary>
		public TimeSpan Elapsed {
			get {
				return this.player.Elapsed;
			}
		}

		public TimeSpan Duration {
			get {
				return this.player.Duration;
			}
		}

		public Int32 Speed {
			get {
				return this.player.Speed;
			}
		}

		public IReadOnlyList<Int32> Speeds {
			get {
				return WebvisorPlayer.Speeds;
			}
		}

		public Boolean SkipIdle {
			get {
				return this.player.SkipIdle;
			}
		}

		/// <summary>
		/// The pages the visitor opened, in order, each with when it was opened.
		/// </summary>
		public IReadOnlyList<WebvisorPlayerPage> Pages {
			get {
				return this.player.Pages;
			}
		}

		public Task TogglePlayAsync() {
			return this.player.TogglePlayAsync();
		}

		public Task SetSpeedAsync(Int32 speed) {
			return this.player.SetSpeedAsync(speed);
		}

		public Task SetSkipIdleAsync(Boolean skipIdle) {
			return this.player.SetSkipIdleAsync(skipIdle);
		}

		/// <summary>
		/// Jumps to a point measured from the start of the session.
		/// </summary>
		public Task SeekAsync(TimeSpan at) {
			return this.player.SeekToAsync(at);
		}
	}

	/// <summary>
	/// A page the visitor opened, <paramref name="At"/> after the session started.
	/// </summary>
	public readonly record struct WebvisorPlayerPage(TimeSpan At, String Url);
}
