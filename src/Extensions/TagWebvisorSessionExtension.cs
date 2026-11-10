using System;
using System.Threading.Tasks;

namespace Microsoft.JSInterop {
	public static class TagWebvisorSessionExtension {
		/// <summary>
		/// Tags the visitor's current session, for example "checkout" or "order-placed", so the session list can filter on it.
		/// </summary>
		public static async Task TagWebvisorSessionAsync(this IJSRuntime js, String name) {
			try {
				await js.InvokeVoidAsync("BlazorifyWebvisor.tag", name);
			} catch (JSException) {
				// The recorder isn't on the page or the visitor isn't being recorded; there is nothing to tag.
			}
		}
	}
}
