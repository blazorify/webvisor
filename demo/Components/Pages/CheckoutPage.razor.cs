using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blazorify.Webvisor.Demo.Components.Pages {
	public partial class CheckoutPage : ComponentBase {
		private String? name;
		private Boolean placed;

		[Inject]
		private IJSRuntime JS { get; set; } = null!;

		protected override async Task OnAfterRenderAsync(Boolean firstRender) {
			if (firstRender) {
				await this.JS.TagWebvisorSessionAsync("checkout");
			}
		}

		private async Task PlaceOrderAsync() {
			this.placed = true;
			await this.JS.TagWebvisorSessionAsync("order-placed");
		}
	}
}
