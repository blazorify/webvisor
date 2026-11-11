using System;

namespace Blazorify.Webvisor.Replay {
	internal static class UrlText {
		/// <summary>
		/// The path and query of a page address; the host is the same on every page of a site and only takes up room.
		/// </summary>
		public static String Path(String url) {
			return Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.PathAndQuery : url;
		}
	}
}
