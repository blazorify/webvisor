using Blazorify.Webvisor.Components;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Blazorify.Webvisor.Tests.Components;

public class WebvisorRecorderTests : BunitContext {
	[Fact]
	public void Render_WritesScriptWithEndpointAndIdleTimeout() {
		this.Services.AddBlazorifyWebvisor(options => {
			options.RoutePrefix = "/_recordings";
			options.SessionIdleTimeout = TimeSpan.FromMinutes(5);
		});

		var script = this.Render<WebvisorRecorder>().Find("script");

		Assert.Equal("_content/Blazorify.Webvisor/webvisor.recorder.js", script.GetAttribute("src"));
		Assert.Equal("/_recordings", script.GetAttribute("data-endpoint"));
		Assert.Equal("300000", script.GetAttribute("data-idle-timeout"));
		Assert.Equal("true", script.GetAttribute("data-autostart"));
	}

	[Fact]
	public void Render_WithoutConsent_DoesNotStartRecording() {
		this.Services.AddBlazorifyWebvisor();

		var script = this.Render<WebvisorRecorder>(parameters => parameters.Add(recorder => recorder.Consent, false)).Find("script");

		Assert.Equal("false", script.GetAttribute("data-autostart"));
	}
}
