using System;
using System.Globalization;
using Blazorify.Webvisor.Options;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.Options;

namespace Blazorify.Webvisor.Components {
	/// <summary>
	/// Adds the recorder script to the page. Place it once, at the end of body in App.razor, so it survives navigation.
	/// </summary>
	/// <remarks>
	/// Written as a plain C# component because Razor refuses script tags inside components. The script only
	/// runs when the page is loaded, so it must not sit inside an interactive area that renders later.
	/// </remarks>
	public class WebvisorRecorder : ComponentBase {
		[Inject]
		private IOptions<BlazorifyWebvisorOptions> Options { get; set; } = null!;

		/// <summary>
		/// Whether recording starts on its own. Leave it false until the visitor agrees, then call
		/// BlazorifyWebvisor.start() from JavaScript.
		/// </summary>
		[Parameter]
		public Boolean Consent { get; set; } = true;

		protected override void BuildRenderTree(RenderTreeBuilder builder) {
			var options = this.Options.Value;

			builder.OpenElement(0, "script");
			builder.AddAttribute(1, "src", $"{MapBlazorifyWebvisorExtension.BasePath}/recorder.js");
			builder.AddAttribute(2, "data-endpoint", MapBlazorifyWebvisorExtension.BasePath);
			builder.AddAttribute(3, "data-idle-timeout", options.SessionIdleTimeout.TotalMilliseconds.ToString(CultureInfo.InvariantCulture));
			builder.AddAttribute(4, "data-autostart", this.Consent ? "true" : "false");
			builder.CloseElement();
		}
	}
}
