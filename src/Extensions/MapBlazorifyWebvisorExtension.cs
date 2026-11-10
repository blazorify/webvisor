using System;
using Blazorify.Webvisor.Ingest;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Microsoft.AspNetCore.Builder {
	public static class MapBlazorifyWebvisorExtension {
		// Under the same system prefix as the other Blazorify libraries, so it can never collide with a page of the site.
		internal const String BasePath = "/_blazorify/webvisor";

		/// <summary>
		/// Maps the recorder and player scripts and the endpoints the recorder sends events to. They are anonymous by design; chain rate limiting onto the returned group if needed.
		/// </summary>
		public static RouteGroupBuilder MapBlazorifyWebvisor(this IEndpointRouteBuilder endpoints) {
			var group = endpoints.MapGroup(BasePath);

			group.MapGet("/recorder.js", ScriptEndpoints.Recorder);
			group.MapGet("/player.js", ScriptEndpoints.Player);
			group.MapPost("/sessions", IngestEndpoints.CreateSessionAsync);
			group.MapPost("/sessions/{token}/events", IngestEndpoints.AppendEventsAsync);

			return group;
		}
	}
}
