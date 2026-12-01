using Blazorify.Webvisor.Components;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Blazorify.Webvisor.Tests.Components;

public class WebvisorRecorderTests : BunitContext {
	[Fact]
	public void Render_WritesScriptWithEndpointAndIdleTimeout() {
		this.Services.AddBlazorifyWebvisor(options => options.SessionIdleTimeout = TimeSpan.FromMinutes(5));

		var script = this.Render<WebvisorRecorder>().Find("script");

		Assert.Equal("/_blazorify/webvisor/recorder.js", script.GetAttribute("src"));
		Assert.Equal("/_blazorify/webvisor", script.GetAttribute("data-endpoint"));
		Assert.Equal("300000", script.GetAttribute("data-idle-timeout"));
	}

	/// <summary>
	/// Renders the recorder with consent not set, refused and given, and expects recording to start on its own only when given.
	/// </summary>
	/// <remarks>
	/// A site that only added the component recorded every visitor at once, before asking any of them.
	/// </remarks>
	[Theory]
	[InlineData(null, "false")]
	[InlineData(false, "false")]
	[InlineData(true, "true")]
	public void Render_StartsRecordingOnlyWithConsent(bool? consent, string autostart) {
		this.Services.AddBlazorifyWebvisor();

		var script = this.Render<WebvisorRecorder>(parameters => {
			if (consent is not null) {
				parameters.Add(recorder => recorder.Consent, consent.Value);
			}
		}).Find("script");

		Assert.Equal(autostart, script.GetAttribute("data-autostart"));
	}
}
