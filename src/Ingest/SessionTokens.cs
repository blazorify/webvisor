using System;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Blazorify.Webvisor.Ingest {
	/// <summary>
	/// Turns session ids into tokens the browser can hold but not forge, so nobody can write into a session they didn't start.
	/// </summary>
	internal sealed class SessionTokens {
		private readonly IDataProtector protector;

		public SessionTokens(IDataProtectionProvider provider) {
			this.protector = provider.CreateProtector("Blazorify.Webvisor.Session");
		}

		public String Protect(Guid id) {
			return this.protector.Protect(id.ToString("N"));
		}

		public Boolean TryUnprotect(String token, out Guid id) {
			try {
				return Guid.TryParseExact(this.protector.Unprotect(token), "N", out id);
			} catch (CryptographicException) {
				id = Guid.Empty;
				return false;
			}
		}
	}
}
