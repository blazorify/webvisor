using System;
using Blazorify.Webvisor.Options;

namespace Microsoft.Extensions.DependencyInjection {
	public static class AddBlazorifyWebvisorExtension {
		public static IServiceCollection AddBlazorifyWebvisor(this IServiceCollection services) {
			return services.AddBlazorifyWebvisor(_ => { });
		}

		public static IServiceCollection AddBlazorifyWebvisor(this IServiceCollection services, Action<BlazorifyWebvisorOptions> configure) {
			services.Configure(configure);

			return services;
		}
	}
}
