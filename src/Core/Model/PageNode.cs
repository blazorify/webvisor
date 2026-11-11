using System;
using System.Collections.Generic;

namespace Blazorify.Webvisor.Core.Model {
	/// <summary>
	/// An element or text node of a recorded page, identified by the id the recorder gave it.
	/// </summary>
	internal sealed class PageNode {
		public PageNode(Int32 id, String? tag, String? text) {
			this.Id = id;
			this.Tag = tag;
			this.Text = text;
		}

		public Int32 Id { get; }

		/// <summary>
		/// Element name, or null for a text node.
		/// </summary>
		public String? Tag { get; }

		public String? Text { get; set; }

		public Dictionary<String, String> Attributes { get; } = [];

		public List<PageNode> Children { get; } = [];

		public PageNode? Parent { get; set; }

		public Boolean IsText {
			get {
				return this.Tag is null;
			}
		}
	}
}
