using Blazorify.Webvisor.Core.Events;
using Blazorify.Webvisor.Core.Model;
using Xunit;

namespace Blazorify.Webvisor.Tests.Unit.Core;

public class PageDocumentTests {
	private const string Snapshot = """
		[0, 1000, "https://shop.test/cart", 1280, 720,
			[1, 1, "html", {}, [
				[2, 1, "body", {"class": "page"}, [
					[3, 3, "Cart"],
					[4, 1, "div", {}, [[5, 3, "Total"]]],
					[6, 1, "input", {"type": "text"}, []]
				]]
			]]
		]
		""";

	private static PageDocument Load(params string[] events) {
		var document = new PageDocument();

		document.Apply(SessionEvent.Parse(Snapshot));

		foreach (var json in events) {
			document.Apply(SessionEvent.Parse(json));
		}

		return document;
	}

	private static int[] ChildIds(PageDocument document, int id) {
		return document.Find(id)!.Children.Select(child => child.Id).ToArray();
	}

	[Fact]
	public void Snapshot_LoadsTreeAndPage() {
		var document = Load();

		Assert.Equal("https://shop.test/cart", document.Url);
		Assert.Equal(1280, document.Width);
		Assert.Equal(720, document.Height);
		Assert.Equal("Total", document.Find(5)!.Text);
		Assert.Equal("page", document.Find(2)!.Attributes["class"]);
		Assert.Equal([3, 4, 6], ChildIds(document, 2));
	}

	[Fact]
	public void Mutation_AddsNodeBeforeNextSibling() {
		var document = Load("""[1, 1100, [], [[2, 4, [7, 1, "p", {}, [[8, 3, "Hello"]]]]], [], []]""");

		Assert.Equal([3, 7, 4, 6], ChildIds(document, 2));
		Assert.Equal("Hello", document.Find(8)!.Text);
	}

	[Fact]
	public void Mutation_AddWithoutNextSibling_Appends() {
		var document = Load("""[1, 1100, [], [[2, null, [7, 1, "p", {}, []]]], [], []]""");

		Assert.Equal([3, 4, 6, 7], ChildIds(document, 2));
	}

	[Fact]
	public void Mutation_AddOfKnownNode_MovesItInsteadOfDuplicating() {
		var document = Load("""[1, 1100, [], [[4, null, [6, 1, "input", {"type": "text"}, []]]], [], []]""");

		Assert.Equal([3, 4], ChildIds(document, 2));
		Assert.Equal([5, 6], ChildIds(document, 4));
		Assert.Equal(4, document.Find(6)!.Parent!.Id);
	}

	[Fact]
	public void Mutation_RemovesNodeWithDescendants() {
		var document = Load("""[1, 1100, [4], [], [], []]""");

		Assert.Equal([3, 6], ChildIds(document, 2));
		Assert.Null(document.Find(4));
		Assert.Null(document.Find(5));
	}

	[Fact]
	public void Mutation_WithUnknownIds_IsIgnored() {
		var document = Load("""[1, 1100, [99], [[98, null, [7, 1, "p", {}, []]]], [[97, "class", "x"]], [[96, "text"]]]""");

		Assert.Equal([3, 4, 6], ChildIds(document, 2));
		Assert.Null(document.Find(7));
	}

	[Fact]
	public void Mutation_SetsAndRemovesAttributes() {
		var document = Load("""[1, 1100, [], [], [[4, "class", "open"], [2, "class", null]], []]""");

		Assert.Equal("open", document.Find(4)!.Attributes["class"]);
		Assert.False(document.Find(2)!.Attributes.ContainsKey("class"));
	}

	[Fact]
	public void Mutation_ChangesText() {
		var document = Load("""[1, 1100, [], [], [], [[5, "Total: 40"]]]""");

		Assert.Equal("Total: 40", document.Find(5)!.Text);
	}

	[Fact]
	public void Input_SetsValue() {
		var document = Load("""[6, 1100, 6, "*****"]""");

		Assert.Equal("*****", document.Find(6)!.Attributes["value"]);
	}

	[Fact]
	public void Input_OfCheckbox_SetsAndClearsChecked() {
		var checkedDocument = Load("""[6, 1100, 6, true]""");
		var uncheckedDocument = Load("""[6, 1100, 6, true]""", """[6, 1200, 6, false]""");

		Assert.True(checkedDocument.Find(6)!.Attributes.ContainsKey("checked"));
		Assert.False(uncheckedDocument.Find(6)!.Attributes.ContainsKey("checked"));
	}

	[Fact]
	public void PointerScrollAndViewport_AreTracked() {
		var document = Load("""[2, 1100, 40, 50]""", """[4, 1200, 0, 0, 300]""", """[4, 1300, 4, 0, 20]""", """[5, 1400, 800, 600]""");

		Assert.Equal((40, 50), document.Mouse);
		Assert.Equal((0, 300), document.Scrolls[0]);
		Assert.Equal((0, 20), document.Scrolls[4]);
		Assert.Equal(800, document.Width);
		Assert.Equal(600, document.Height);
	}

	[Fact]
	public void SecondSnapshot_ReplacesDocumentAndResetsScroll() {
		var document = Load(
			"""[4, 1100, 0, 0, 300]""",
			"""[0, 2000, "https://shop.test/checkout", 1280, 720, [10, 1, "html", {}, []]]""");

		Assert.Equal("https://shop.test/checkout", document.Url);
		Assert.Null(document.Find(2));
		Assert.Equal(10, document.Root!.Id);
		Assert.Empty(document.Scrolls);
	}

	[Fact]
	public void Event_WithoutKindAndTime_IsRejected() {
		Assert.Throws<FormatException>(() => SessionEvent.Parse("""["click"]"""));
		Assert.Throws<FormatException>(() => SessionEvent.Parse("""{"kind": 1}"""));
		Assert.Throws<FormatException>(() => SessionEvent.Parse("""[42, 1000]"""));
		Assert.Throws<FormatException>(() => SessionEvent.Parse("""[3, 1000, 5]"""));
	}
}
