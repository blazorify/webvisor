using System;
using System.IO;
using Blazorify.Webvisor.Ingest;
using Blazorify.Webvisor.Options;
using Blazorify.Webvisor.Replay;
using Blazorify.Webvisor.Storage;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection {
	public static class AddBlazorifyWebvisorExtension {
		public static IServiceCollection AddBlazorifyWebvisor(this IServiceCollection services) {
			return services.AddBlazorifyWebvisor(_ => { });
		}

		public static IServiceCollection AddBlazorifyWebvisor(this IServiceCollection services, Action<BlazorifyWebvisorOptions> configure) {
			services.Configure(configure);
			services.AddDataProtection();

			services.TryAddSingleton(TimeProvider.System);
			services.TryAddSingleton<SessionTokens>();
			services.TryAddSingleton<ReplayService>();
			services.TryAddSingleton<IWebvisorStore>(provider => {
				var options = provider.GetRequiredService<IOptions<BlazorifyWebvisorOptions>>().Value;
				var environment = provider.GetRequiredService<IHostEnvironment>();

				return new FileWebvisorStore(Path.Combine(environment.ContentRootPath, options.StoragePath));
			});

			services.AddHostedService<RetentionService>();

			return services;
		}
	}
}
