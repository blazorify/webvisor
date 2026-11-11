using System;
using System.Globalization;

namespace Blazorify.Webvisor.Replay {
	internal static class TimeText {
		public static String Format(TimeSpan time) {
			if (time.TotalHours >= 1) {
				return time.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture);
			}

			return time.ToString(@"m\:ss", CultureInfo.InvariantCulture);
		}
	}
}
