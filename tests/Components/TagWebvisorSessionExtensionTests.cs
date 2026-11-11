using Bunit;
using Microsoft.JSInterop;
using Xunit;

namespace Blazorify.Webvisor.Tests.Components;

public class TagWebvisorSessionExtensionTests : BunitContext {
	[Fact]
	public async Task TagWebvisorSession_CallsRecorderTag() {
		var call = this.JSInterop.SetupVoid("BlazorifyWebvisor.tag", "checkout");

		call.SetVoidResult();

		await this.JSInterop.JSRuntime.TagWebvisorSessionAsync("checkout");

		call.VerifyInvoke("BlazorifyWebvisor.tag");
	}

	[Fact]
	public async Task TagWebvisorSession_WithoutRecorderOnPage_DoesNotThrow() {
		this.JSInterop.SetupVoid("BlazorifyWebvisor.tag", "checkout").SetException(new JSException("BlazorifyWebvisor is not defined"));

		await this.JSInterop.JSRuntime.TagWebvisorSessionAsync("checkout");
	}
}
