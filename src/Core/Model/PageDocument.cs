using System;
using System.Collections.Generic;
using System.Text.Json;
using Blazorify.Webvisor.Core.Events;

namespace Blazorify.Webvisor.Core.Model {
	/// <summary>
	/// The recorded page as it stood at some moment, rebuilt by applying events in order.
	/// </summary>
	/// <remarks>
	/// Events that reference ids the document doesn't know are ignored rather than thrown on. A recording is
	/// written by a browser we don't control, and one bad batch must not make the rest of a session unplayable.
	/// </remarks>
	internal sealed class PageDocument {
		private readonly Dictionary<Int32, PageNode> nodes = [];
		private readonly Dictionary<Int32, (Double X, Double Y)> scrolls = [];

		public String? Url { get; private set; }

		public Double Width { get; private set; }

		public Double Height { get; private set; }

		public PageNode? Root { get; private set; }

		public (Double X, Double Y)? Mouse { get; private set; }

		/// <summary>
		/// Scroll offsets by node id, where 0 is the page itself.
		/// </summary>
		public IReadOnlyDictionary<Int32, (Double X, Double Y)> Scrolls {
			get {
				return this.scrolls;
			}
		}

		public PageNode? Find(Int32 id) {
			return this.nodes.GetValueOrDefault(id);
		}

		public void Apply(SessionEvent sessionEvent) {
			var data = sessionEvent.Data;

			switch (sessionEvent.Kind) {
				case EventKind.Snapshot:
					this.nodes.Clear();
					this.scrolls.Clear();
					this.Url = data[2].GetString();
					this.Width = data[3].GetDouble();
					this.Height = data[4].GetDouble();
					this.Root = this.Build(data[5]);
					break;

				case EventKind.Mutation:
					this.ApplyMutation(data);
					break;

				case EventKind.MouseMove:
				case EventKind.Click:
					this.Mouse = (data[2].GetDouble(), data[3].GetDouble());
					break;

				case EventKind.Scroll:
					this.scrolls[data[2].GetInt32()] = (data[3].GetDouble(), data[4].GetDouble());
					break;

				case EventKind.Viewport:
					this.Width = data[2].GetDouble();
					this.Height = data[3].GetDouble();
					break;

				case EventKind.Input:
					this.ApplyInput(data[2].GetInt32(), data[3]);
					break;

				case EventKind.Navigation:
					this.Url = data[2].GetString();
					break;
			}
		}

		private void ApplyMutation(JsonElement data) {
			foreach (var removed in data[2].EnumerateArray()) {
				if (this.nodes.TryGetValue(removed.GetInt32(), out var node)) {
					this.Detach(node);
					this.Forget(node);
				}
			}

			foreach (var added in data[3].EnumerateArray()) {
				if (!this.nodes.TryGetValue(added[0].GetInt32(), out var parent)) {
					continue;
				}

				var next = added[1].ValueKind == JsonValueKind.Null ? null : this.Find(added[1].GetInt32());
				var node = this.Build(added[2]);

				this.Insert(parent, node, next);
			}

			foreach (var attribute in data[4].EnumerateArray()) {
				if (!this.nodes.TryGetValue(attribute[0].GetInt32(), out var node)) {
					continue;
				}

				var name = attribute[1].GetString()!;

				if (attribute[2].ValueKind == JsonValueKind.Null) {
					node.Attributes.Remove(name);
				} else {
					node.Attributes[name] = attribute[2].GetString()!;
				}
			}

			foreach (var text in data[5].EnumerateArray()) {
				if (this.nodes.TryGetValue(text[0].GetInt32(), out var node)) {
					node.Text = text[1].GetString();
				}
			}
		}

		private void ApplyInput(Int32 id, JsonElement value) {
			if (!this.nodes.TryGetValue(id, out var node)) {
				return;
			}

			switch (value.ValueKind) {
				case JsonValueKind.True:
					node.Attributes["checked"] = "";
					break;

				case JsonValueKind.False:
					node.Attributes.Remove("checked");
					break;

				default:
					node.Attributes["value"] = value.GetString() ?? "";
					break;
			}
		}

		/// <summary>
		/// Turns a serialized node into a subtree. A node whose id is already known is the same node moved,
		/// so it is taken out of its old place instead of being duplicated.
		/// </summary>
		private PageNode Build(JsonElement data) {
			var id = data[0].GetInt32();

			if (this.nodes.TryGetValue(id, out var existing)) {
				this.Detach(existing);
				this.Forget(existing);
			}

			var isText = data[1].GetInt32() == 3;
			var node = isText ? new PageNode(id, null, data[2].GetString()) : new PageNode(id, data[2].GetString(), null);

			this.nodes[id] = node;

			if (isText) {
				return node;
			}

			foreach (var attribute in data[3].EnumerateObject()) {
				node.Attributes[attribute.Name] = attribute.Value.GetString() ?? "";
			}

			foreach (var child in data[4].EnumerateArray()) {
				this.Insert(node, this.Build(child), null);
			}

			return node;
		}

		private void Insert(PageNode parent, PageNode node, PageNode? next) {
			var index = next is null ? -1 : parent.Children.IndexOf(next);

			if (index < 0) {
				parent.Children.Add(node);
			} else {
				parent.Children.Insert(index, node);
			}

			node.Parent = parent;
		}

		private void Detach(PageNode node) {
			node.Parent?.Children.Remove(node);
			node.Parent = null;
		}

		private void Forget(PageNode node) {
			this.nodes.Remove(node.Id);
			this.scrolls.Remove(node.Id);

			foreach (var child in node.Children) {
				this.Forget(child);
			}
		}
	}
}
