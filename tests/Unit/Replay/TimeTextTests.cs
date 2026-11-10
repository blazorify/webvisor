using Blazorify.Webvisor.Replay;
using Xunit;

namespace Blazorify.Webvisor.Tests.Unit.Replay;

public class TimeTextTests {
	[Theory]
	[InlineData(0, "0:00")]
	[InlineData(9_400, "0:09")]
	[InlineData(400_000, "6:40")]
	[InlineData(3_723_000, "1:02:03")]
	public void Format_WritesMinutesAndSeconds(long milliseconds, string expected) {
		Assert.Equal(expected, TimeText.Format(TimeSpan.FromMilliseconds(milliseconds)));
	}
}
