# Blazorify.Webvisor

Blazorify.Webvisor is a self-hosted session replay library for Blazor. It records how visitors move, scroll, click and type on your site, stores the recordings on your own server, and plays them back in your admin on a timeline.

Recordings never leave your server. There is no third-party service and no dependency beyond ASP.NET Core.

> **Status:** early preview. The public API is being designed and will change.

## Installation

Install the package via NuGet:

```bash
dotnet add package Blazorify.Webvisor
```

## Usage

### 1. Register the services
Add `Blazorify.Webvisor` services and endpoints in `Program.cs`:

```csharp
builder.Services.AddBlazorifyWebvisor(options => {
	options.StoragePath = "/data/webvisor";
	options.Retention = TimeSpan.FromDays(15);
	options.SessionIdleTimeout = TimeSpan.FromMinutes(30);
});

app.MapBlazorifyWebvisor();
```

### 2. Record visitors
Add the recorder at the end of `<body>` in `App.razor`:

```razor
<WebvisorRecorder Consent="@this.HasConsent" />
```

Nothing is recorded until your site says so. With `Consent` set, recording starts as the page loads. When the visitor agrees later on the same page, start it from JavaScript, and stop it when they change their mind:

```js
BlazorifyWebvisor.start();
BlazorifyWebvisor.stop();
```

What a visitor types is recorded as asterisks unless the element opts in:

```razor
<input name="email" />                  @* replayed as ***** *@
<input name="city" class="wv-record" />  @* replayed as typed *@
<div contenteditable="true">...</div>   @* replayed as *****, wv-record opts in *@
<div class="chat wv-mask">...</div>     @* text masked *@
<div class="wv-block">...</div>         @* replaced with an empty box *@
```

### 3. Watch sessions
Add the session list and the player to your admin pages:

```razor
<WebvisorSessionList Href="@(id => $"/admin/webvisor/{id}")" />

<WebvisorPlayer SessionId="@this.Id" />
```

Both come with a neutral look of their own. To use your site's buttons instead of the built-in controls, pass a `Controls` template; it gets the playback state and handlers:

```razor
<WebvisorPlayer SessionId="@this.Id">
	<Controls>
		<button class="btn btn-primary" @onclick="context.TogglePlayAsync">@(context.Playing ? "Pause" : "Play")</button>
		@foreach (var speed in context.Speeds) {
			<button class="btn btn-outline-secondary" @onclick="() => context.SetSpeedAsync(speed)">@(speed)×</button>
		}
	</Controls>
</WebvisorPlayer>
```

The `--webvisor-border`, `--webvisor-surface`, `--webvisor-muted`, `--webvisor-accent`, `--webvisor-danger`, `--webvisor-success` and `--webvisor-radius` CSS variables restyle the rest, and `WebvisorSessionList` takes a `Class` for the table.

---

## Documentation

More details coming soon.

## Prerequisites

- .NET 10 SDK

## Contributing

Contributions are welcome. Please open an issue to discuss a change before sending a pull request.

## License

This project is licensed under the [MIT License](LICENSE).
