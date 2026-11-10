using Blazorify.Webvisor.Options;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Blazorify.Webvisor.Tests.Components;

public class BunitSetupTests : BunitContext {
	[Fact]
	public void AddBlazorifyWebvisor_InBunitContext_ResolvesOptions() {
		this.Services.AddBlazorifyWebvisor();

		var options = this.Services.GetRequiredService<IOptions<BlazorifyWebvisorOptions>>().Value;

		Assert.Equal(1, options.SampleRate);
	}
}
