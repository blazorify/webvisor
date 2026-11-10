using System;
using Microsoft.AspNetCore.Components;

namespace Blazorify.Webvisor.Demo.Components.Pages {
	public partial class ShopPage : ComponentBase {
		private sealed record Product(String Name, String Description, String Price);

		private static readonly Product[] Products = [
			new("Desk lamp", "A warm, dimmable lamp for late evenings.", "€49"),
			new("Notebook", "Dotted pages, lies flat, fits a coat pocket.", "€12"),
			new("Travel mug", "Keeps coffee hot for six hours.", "€24")
		];
	}
}
