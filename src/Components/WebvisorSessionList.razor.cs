using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Blazorify.Webvisor.Storage;
using Microsoft.AspNetCore.Components;

namespace Blazorify.Webvisor.Components {
	/// <summary>
	/// Recorded sessions, newest first.
	/// </summary>
	public partial class WebvisorSessionList : ComponentBase {
		private IReadOnlyList<WebvisorSession>? sessions;
		private Int32 recorded;

		[Inject]
		private IWebvisorStore Store { get; set; } = null!;

		/// <summary>
		/// Link to the page that plays a session. Without it the list has no links.
		/// </summary>
		[Parameter]
		public Func<Guid, String>? Href { get; set; }

		/// <summary>
		/// Only sessions the site tagged with this name.
		/// </summary>
		[Parameter]
		public String? Tagged { get; set; }

		/// <summary>
		/// Only sessions never tagged with this name. With <see cref="Tagged"/> it finds, for example, checkouts that never became orders.
		/// </summary>
		[Parameter]
		public String? NotTagged { get; set; }

		/// <summary>
		/// Extra classes for the table, so it can take the site's own table styling.
		/// </summary>
		[Parameter]
		public String? Class { get; set; }

		protected override async Task OnParametersSetAsync() {
			var all = await this.Store.ListAsync();

			this.recorded = all.Count;

			this.sessions = all
				.Where(session => this.Tagged is null || session.Tags.Contains(this.Tagged))
				.Where(session => this.NotTagged is null || !session.Tags.Contains(this.NotTagged))
				.ToList();
		}
	}
}
