using System;
using Microsoft.AspNetCore.Components;

namespace Blazorify.Webvisor.Demo.Components.Pages {
	public partial class SessionPage : ComponentBase {
		[Parameter]
		public Guid Id { get; set; }
	}
}
