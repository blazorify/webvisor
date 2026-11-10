using System;
using Blazorify.Webvisor.Demo.Components;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Blazorify.Webvisor.Demo {
	public class Program {
		public static void Main(System.String[] args) {
			var builder = WebApplication.CreateBuilder(args);

			builder.Services.AddRazorComponents()
				.AddInteractiveServerComponents();

			builder.Services.AddBlazorifyWebvisor(options => {
				options.StoragePath = "webvisor";
				options.SessionIdleTimeout = TimeSpan.FromMinutes(5);
			});

			var app = builder.Build();

			if (!app.Environment.IsDevelopment()) {
				app.UseExceptionHandler("/Error", createScopeForErrors: true);
				app.UseHsts();
			}

			app.UseHttpsRedirection();

			app.UseAntiforgery();

			app.MapStaticAssets();
			app.MapBlazorifyWebvisor();
			app.MapRazorComponents<App>()
				.AddInteractiveServerRenderMode();

			app.Run();
		}
	}
}
