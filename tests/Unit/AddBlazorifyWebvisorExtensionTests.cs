using Blazorify.Webvisor.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Blazorify.Webvisor.Tests.Unit;

public class AddBlazorifyWebvisorExtensionTests {
	[Fact]
	public void AddBlazorifyWebvisor_WithoutConfigure_RegistersDefaultOptions() {
		var services = new ServiceCollection().AddBlazorifyWebvisor();

		var options = services.BuildServiceProvider().GetRequiredService<IOptions<BlazorifyWebvisorOptions>>().Value;

		Assert.Equal(TimeSpan.FromMinutes(30), options.SessionIdleTimeout);
		Assert.Equal(TimeSpan.FromSeconds(10), options.IdleSkipThreshold);
		Assert.Equal(TimeSpan.FromDays(15), options.Retention);
	}

	[Fact]
	public void AddBlazorifyWebvisor_WithConfigure_AppliesOptions() {
		var services = new ServiceCollection().AddBlazorifyWebvisor(options => {
			options.SessionIdleTimeout = TimeSpan.FromMinutes(5);
			options.MaxSessionDuration = TimeSpan.FromMinutes(20);
		});

		var options = services.BuildServiceProvider().GetRequiredService<IOptions<BlazorifyWebvisorOptions>>().Value;

		Assert.Equal(TimeSpan.FromMinutes(5), options.SessionIdleTimeout);
		Assert.Equal(TimeSpan.FromMinutes(20), options.MaxSessionDuration);
	}
}
