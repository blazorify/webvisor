using Blazorify.Webvisor.Ingest;
using Blazorify.Webvisor.Options;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Microsoft.AspNetCore.Builder {
	public static class MapBlazorifyWebvisorExtension {
		/// <summary>
		/// Maps the recorder and player scripts and the endpoints the recorder sends events to. They are anonymous by design; chain rate limiting onto the returned group if needed.
		/// </summary>
		public static RouteGroupBuilder MapBlazorifyWebvisor(this IEndpointRouteBuilder endpoints) {
			var options = endpoints.ServiceProvider.GetRequiredService<IOptions<BlazorifyWebvisorOptions>>().Value;
			var group = endpoints.MapGroup(options.RoutePrefix);

			group.MapGet("/recorder.js", ScriptEndpoints.Recorder);
			group.MapGet("/player.js", ScriptEndpoints.Player);
			group.MapPost("/sessions", IngestEndpoints.CreateSessionAsync);
			group.MapPost("/sessions/{token}/events", IngestEndpoints.AppendEventsAsync);

			return group;
		}
	}
}
