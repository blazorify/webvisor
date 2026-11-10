using System.Text.Json;
using Blazorify.Webvisor.Core.Events;
using Blazorify.Webvisor.Core.Replay;
using Xunit;

namespace Blazorify.Webvisor.Tests.Unit.Core;

public class ReplayTests {
	private static List<SessionEvent> Events(params string[] events) {
		return events.Select(SessionEvent.Parse).ToList();
	}

	private const string Snapshot = """[0, 1000, "https://shop.test/", 1280, 720, [1, 1, "html", {}, [[2, 1, "body", {}, [[3, 1, "input", {}, []]]]]]]""";

	[Fact]
	public void FrameAt_AppliesOnlyEventsUpToTime() {
		var events = Events(
			Snapshot,
			"""[6, 2000, 3, "**"]""",
			"""[2, 2500, 10, 20]""",
			"""[4, 2600, 0, 0, 150]""",
			"""[6, 3000, 3, "****"]""");

		using var frame = JsonDocument.Parse(ReplayFrame.At(events, 2800));
		var root = frame.RootElement;

		Assert.Equal("https://shop.test/", root.GetProperty("url").GetString());
		Assert.Equal(1280, root.GetProperty("width").GetDouble());
		Assert.Equal("**", root.GetProperty("root")[4][0][4][0][3].GetProperty("value").GetString());
		Assert.Equal("[10,20]", root.GetProperty("mouse").GetRawText());
		Assert.Equal("[[0,0,150]]", root.GetProperty("scrolls").GetRawText());
	}

	[Fact]
	public void FrameAt_WritesNodesInRecordedFormat() {
		var events = Events("""[0, 1000, "https://shop.test/", 1280, 720, [1, 1, "html", {"lang": "en"}, [[2, 3, "Hi"]]]]""");

		using var frame = JsonDocument.Parse(ReplayFrame.At(events, 1000));

		Assert.Equal("""[1,1,"html",{"lang":"en"},[[2,3,"Hi"]]]""", frame.RootElement.GetProperty("root").GetRawText());
		Assert.Equal(JsonValueKind.Null, frame.RootElement.GetProperty("mouse").ValueKind);
	}

	[Fact]
	public void Timeline_FindsIdleGapsLongerThanThreshold() {
		var events = Events(
			Snapshot,
			"""[2, 2000, 1, 1]""",
			"""[1, 9000, [], [], [], []]""",
			"""[2, 402000, 2, 2]""",
			"""[3, 405000, 2, 2, 3]""",
			"""[2, 412000, 3, 3]""");

		var timeline = SessionTimeline.Build(events, TimeSpan.FromSeconds(10));

		Assert.Equal(1000, timeline.Start);
		Assert.Equal(412000, timeline.End);
		Assert.Equal([new IdleGap(2000, 402000)], timeline.Gaps);
	}

	[Fact]
	public void Timeline_MarksClicksNavigationsTagsAndErrors() {
		var events = Events(
			Snapshot,
			"""[3, 2000, 5, 5, 3]""",
			"""[7, 3000, "https://shop.test/checkout"]""",
			"""[8, 4000, "checkout"]""",
			"""[9, 5000, "TypeError: x is undefined"]""");

		var timeline = SessionTimeline.Build(events, TimeSpan.FromSeconds(10));

		Assert.Equal(
			[
				new TimelineMarker(2000, MarkerKind.Click, null),
				new TimelineMarker(3000, MarkerKind.Navigation, "https://shop.test/checkout"),
				new TimelineMarker(4000, MarkerKind.Tag, "checkout"),
				new TimelineMarker(5000, MarkerKind.Error, "TypeError: x is undefined")
			],
			timeline.Markers);
	}

	[Fact]
	public void Timeline_TurnsThreeQuickClicksOnOneSpotIntoRageClick() {
		var events = Events(
			Snapshot,
			"""[3, 2000, 100, 100, 3]""",
			"""[3, 2300, 105, 98, 3]""",
			"""[3, 2600, 102, 103, 3]""",
			"""[3, 9000, 400, 400, 3]""");

		var timeline = SessionTimeline.Build(events, TimeSpan.FromSeconds(10));

		Assert.Equal(
			[
				new TimelineMarker(2000, MarkerKind.RageClick, null),
				new TimelineMarker(9000, MarkerKind.Click, null)
			],
			timeline.Markers);
	}

	[Fact]
	public void Timeline_ListsVisitedPages() {
		var events = Events(
			Snapshot,
			"""[7, 3000, "https://shop.test/checkout"]""",
			"""[0, 3001, "https://shop.test/checkout", 1280, 720, [1, 1, "html", {}, []]]""",
			"""[7, 9000, "https://shop.test/thanks"]""");

		var timeline = SessionTimeline.Build(events, TimeSpan.FromSeconds(10));

		Assert.Equal(
			[
				new TimelinePage(1000, "https://shop.test/"),
				new TimelinePage(3000, "https://shop.test/checkout"),
				new TimelinePage(9000, "https://shop.test/thanks")
			],
			timeline.Pages);
	}
}
