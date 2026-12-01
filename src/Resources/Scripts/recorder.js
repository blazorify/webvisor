// Blazorify.Webvisor recorder. Captures the page and what the visitor does on it, and sends it to the
// site's own server in small batches. The event format is described in EventKind.cs.
//
// Privacy: what a visitor types, in a field or in an editable element, is sent as asterisks of the same length
// unless that element (or an ancestor) has wv-record. Passwords, hidden fields and card fields are never sent.
// wv-mask masks text, wv-block replaces an element with an empty box, wv-ignore drops its input events. Raw
// keystrokes are never recorded.

(() => {
	const script = document.currentScript;
	const endpoint = script.dataset.endpoint;
	const idleTimeout = Number(script.dataset.idleTimeout);
	const storageKey = "blazorify-webvisor";

	const flushInterval = 5000;
	const flushSize = 500;
	const moveInterval = 50;
	const scrollInterval = 100;

	const ids = new WeakMap();
	let nextId = 1;
	let queue = [];
	let token = null;
	let started = false;
	let run = 0;
	let restarting = null;
	let observer = null;
	let lastActivity = 0;
	let lastMove = 0;
	let lastUrl = location.href;
	const scrollTimers = new Map();
	const lastValues = new WeakMap();

	// Serialization

	const skippedTags = new Set(["SCRIPT", "NOSCRIPT", "TEMPLATE"]);

	function idOf(node) {
		let id = ids.get(node);

		if (id === undefined) {
			id = nextId++;
			ids.set(node, id);
		}

		return id;
	}

	function isRecorded(node) {
		return node.nodeType === Node.TEXT_NODE || (node.nodeType === Node.ELEMENT_NODE && !skippedTags.has(node.tagName));
	}

	function isNeverRecorded(element) {
		const type = (element.getAttribute("type") || "").toLowerCase();
		const autocomplete = (element.getAttribute("autocomplete") || "").toLowerCase();

		return type === "password" || type === "hidden" || autocomplete.startsWith("cc-");
	}

	function maskValue(element, value) {
		if (isNeverRecorded(element)) {
			return "";
		}

		return element.closest(".wv-record") ? value : "*".repeat(value.length);
	}

	function maskText(node, text) {
		const parent = node.parentElement;

		if (parent?.tagName === "TEXTAREA" && !parent.closest(".wv-mask")) {
			return maskValue(parent, text);
		}

		const isTyped = parent?.isContentEditable && !parent.closest(".wv-record");

		return isTyped || parent?.closest(".wv-mask") ? text.replace(/\S/g, "*") : text;
	}

	function attributeValue(element, name, value) {
		if (name === "value" && (element.tagName === "INPUT" || element.tagName === "TEXTAREA")) {
			return maskValue(element, value);
		}

		// Addresses are made absolute so the replay loads the same files from the admin page.
		if ((name === "src" || name === "href") && value && !value.startsWith("#") && !value.startsWith("javascript:")) {
			try {
				return new URL(value, document.baseURI).href;
			} catch {
				return value;
			}
		}

		return value;
	}

	// A field's checked and value attributes only hold its starting state. What the visitor sees is in the
	// properties, which frameworks set without touching (or while rewriting) the attributes.
	function currentAttribute(element, name) {
		if (name === "checked" && element.tagName === "INPUT" && (element.type === "checkbox" || element.type === "radio")) {
			return element.checked ? "" : null;
		}

		if (name === "value" && (element.tagName === "INPUT" || element.tagName === "TEXTAREA")) {
			return maskValue(element, element.value);
		}

		const value = element.getAttribute(name);

		return value === null ? null : attributeValue(element, name, value);
	}

	function serializeAttributes(element) {
		const attributes = {};

		for (const attribute of element.attributes) {
			if (!attribute.name.startsWith("on")) {
				attributes[attribute.name] = attributeValue(element, attribute.name, attribute.value);
			}
		}

		if (element.tagName === "INPUT" && (element.type === "checkbox" || element.type === "radio")) {
			if (element.checked) {
				attributes.checked = "";
			} else {
				delete attributes.checked;
			}
		} else if (element.tagName === "INPUT" || element.tagName === "TEXTAREA") {
			attributes.value = maskValue(element, element.value);
		}

		return attributes;
	}

	function serialize(node) {
		const id = idOf(node);

		if (node.nodeType === Node.TEXT_NODE) {
			return [id, 3, maskText(node, node.textContent)];
		}

		const tag = node.tagName.toLowerCase();

		if (node.classList.contains("wv-block")) {
			const box = node.getBoundingClientRect();

			return [id, 1, tag, { "data-wv-block": "", style: `width:${box.width}px;height:${box.height}px` }, []];
		}

		const children = [];

		for (const child of node.childNodes) {
			if (isRecorded(child)) {
				children.push(serialize(child));
			}
		}

		return [id, 1, tag, serializeAttributes(node), children];
	}

	// Sending

	// Timers, tags and requests that outlive a stop still end up here, so this is where nothing gets past it.
	function push(event) {
		if (!started) {
			return;
		}

		queue.push(event);

		if (queue.length >= flushSize) {
			flush();
		}
	}

	function remember() {
		try {
			sessionStorage.setItem(storageKey, JSON.stringify({ token: token, last: lastActivity }));
		} catch {
		}
	}

	function resume() {
		try {
			const saved = JSON.parse(sessionStorage.getItem(storageKey));

			if (saved && Date.now() - saved.last < idleTimeout) {
				return saved;
			}
		} catch {
		}

		return null;
	}

	async function createSession() {
		const response = await fetch(`${endpoint}/sessions`, { method: "POST" });

		if (response.status !== 200) {
			return null;
		}

		return (await response.json()).token;
	}

	async function compress(json) {
		if (typeof CompressionStream === "undefined") {
			return json;
		}

		const stream = new Blob([json]).stream().pipeThrough(new CompressionStream("gzip"));

		return await new Response(stream).blob();
	}

	async function flush() {
		if (!token || queue.length === 0 || restarting) {
			return;
		}

		const batch = queue;
		const url = `${endpoint}/sessions/${encodeURIComponent(token)}/events`;

		queue = [];
		remember();

		try {
			const response = await fetch(url, { method: "POST", body: await compress(JSON.stringify(batch)) });

			if (response.status === 410) {
				restart();
			}
		} catch {
		}
	}

	// The page may be gone before compression finishes, so the last batch goes out as plain JSON.
	function flushOnLeave() {
		if (!token || queue.length === 0) {
			return;
		}

		const url = `${endpoint}/sessions/${encodeURIComponent(token)}/events`;

		navigator.sendBeacon(url, new Blob([JSON.stringify(queue)], { type: "application/json" }));
		queue = [];
		remember();
	}

	// Sessions

	function snapshot() {
		push([0, Date.now(), location.href, innerWidth, innerHeight, serialize(document.documentElement)]);

		if (scrollX || scrollY) {
			push([4, Date.now(), 0, scrollX, scrollY]);
		}
	}

	async function restart() {
		if (restarting) {
			return restarting;
		}

		restarting = (async () => {
			queue = [];
			token = await createSession();
			lastActivity = Date.now();
			remember();
		})();

		await restarting;
		restarting = null;

		if (token) {
			snapshot();
		} else {
			stop();
		}
	}

	// Called before every visitor action: after a long pause the next action belongs to a new session.
	function activity() {
		const now = Date.now();

		if (now - lastActivity > idleTimeout) {
			lastActivity = now;
			restart();
			return;
		}

		lastActivity = now;
	}

	// Mutations

	function hasAddedAncestor(node, added) {
		for (let parent = node.parentNode; parent; parent = parent.parentNode) {
			if (added.has(parent)) {
				return true;
			}
		}

		return false;
	}

	function nextKnownSibling(node) {
		for (let sibling = node.nextSibling; sibling; sibling = sibling.nextSibling) {
			if (ids.has(sibling)) {
				return ids.get(sibling);
			}
		}

		return null;
	}

	function isInside(node, roots) {
		return roots.some(root => root === node || root.contains(node));
	}

	function onMutations(records) {
		const added = new Set();
		const removed = new Set();
		const attributes = new Map();
		const texts = new Map();

		for (const record of records) {
			if (record.type === "childList") {
				for (const node of record.removedNodes) {
					removed.add(node);
				}

				for (const node of record.addedNodes) {
					added.add(node);
				}
			} else if (record.type === "attributes") {
				attributes.set(record.target, (attributes.get(record.target) || new Set()).add(record.attributeName));
			} else if (record.type === "characterData") {
				texts.set(record.target, true);
			}
		}

		// A node removed and added again in the same batch was moved; it is sent as an add with its old id.
		const removes = [];

		for (const node of removed) {
			if (ids.has(node) && !document.contains(node)) {
				removes.push(ids.get(node));
			}
		}

		// Only the topmost new nodes are sent, each with its whole subtree. They are sent last to first so
		// that every node's next sibling already has an id by the time the node itself is sent.
		const roots = [...added]
			.filter(node => isRecorded(node) && document.contains(node) && ids.has(node.parentNode) && !node.parentNode.closest?.(".wv-block") && !hasAddedAncestor(node, added))
			.sort((a, b) => a.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING ? 1 : -1);

		const adds = roots.map(node => [ids.get(node.parentNode), nextKnownSibling(node), serialize(node)]);

		const attributeChanges = [];

		for (const [element, names] of attributes) {
			if (!ids.has(element) || !document.contains(element) || isInside(element, roots)) {
				continue;
			}

			for (const name of names) {
				if (!name.startsWith("on")) {
					attributeChanges.push([ids.get(element), name, currentAttribute(element, name)]);
				}
			}
		}

		const textChanges = [];

		for (const node of texts.keys()) {
			if (ids.has(node) && document.contains(node) && !isInside(node, roots)) {
				textChanges.push([ids.get(node), maskText(node, node.textContent)]);
			}
		}

		if (removes.length || adds.length || attributeChanges.length || textChanges.length) {
			push([1, Date.now(), removes, adds, attributeChanges, textChanges]);
		}
	}

	// Visitor actions

	function onMouseMove(event) {
		const now = Date.now();

		if (now - lastMove < moveInterval) {
			return;
		}

		lastMove = now;
		activity();

		const point = event.touches ? event.touches[0] : event;

		if (point) {
			push([2, now, point.clientX, point.clientY]);
		}
	}

	function onClick(event) {
		activity();
		push([3, Date.now(), event.clientX, event.clientY, ids.get(event.target) ?? null]);
	}

	function sendScroll(target) {
		scrollTimers.delete(target);

		if (target === document) {
			push([4, Date.now(), 0, scrollX, scrollY]);
		} else if (ids.has(target)) {
			push([4, Date.now(), ids.get(target), target.scrollLeft, target.scrollTop]);
		}
	}

	function onScroll(event) {
		activity();

		if (!scrollTimers.has(event.target)) {
			scrollTimers.set(event.target, setTimeout(() => sendScroll(event.target), scrollInterval));
		}
	}

	function onResize() {
		activity();
		push([5, Date.now(), innerWidth, innerHeight]);
	}

	function onInput(event) {
		const element = event.target;

		if (!ids.has(element) || element.closest(".wv-ignore")) {
			return;
		}

		const isToggle = element.type === "checkbox" || element.type === "radio";
		const value = isToggle ? element.checked : maskValue(element, element.value ?? "");

		// Most fields fire both input and change for the same edit.
		if (lastValues.get(element) === value) {
			return;
		}

		lastValues.set(element, value);
		activity();
		push([6, Date.now(), ids.get(element), value]);
	}

	function onNavigation() {
		if (!started || location.href === lastUrl) {
			return;
		}

		lastUrl = location.href;
		activity();
		push([7, Date.now(), location.href]);
	}

	function onError(event) {
		push([9, Date.now(), String(event.message || event.reason || "Error")]);
	}

	function onHidden() {
		if (document.visibilityState === "hidden") {
			flushOnLeave();
		}
	}

	function patchHistory(name) {
		const original = history[name];

		history[name] = function () {
			const result = original.apply(this, arguments);

			onNavigation();

			return result;
		};
	}

	// Lifecycle

	const listeners = [
		[document, "mousemove", onMouseMove],
		[document, "touchmove", onMouseMove],
		[document, "click", onClick],
		[document, "scroll", onScroll],
		[document, "input", onInput],
		[document, "change", onInput],
		[document, "visibilitychange", onHidden],
		[window, "resize", onResize],
		[window, "popstate", onNavigation],
		[window, "error", onError],
		[window, "unhandledrejection", onError],
		[window, "pagehide", flushOnLeave]
	];

	let flushTimer = null;

	async function start() {
		if (started) {
			return;
		}

		started = true;

		const current = ++run;
		const saved = resume();
		const created = saved ? saved.token : await createSession();

		// Stopped while the server was creating the session.
		if (current !== run) {
			return;
		}

		token = created;
		lastActivity = Date.now();

		if (!token) {
			started = false;
			queue = [];
			return;
		}

		remember();
		snapshot();

		observer = new MutationObserver(onMutations);
		observer.observe(document, { childList: true, attributes: true, characterData: true, subtree: true });

		for (const [target, type, listener] of listeners) {
			target.addEventListener(type, listener, { capture: true, passive: true });
		}

		flushTimer = setInterval(flush, flushInterval);
	}

	function stop() {
		if (!started) {
			return;
		}

		flushOnLeave();
		observer?.disconnect();

		for (const [target, type, listener] of listeners) {
			target.removeEventListener(type, listener, { capture: true });
		}

		clearInterval(flushTimer);
		started = false;
		run++;
		queue = [];
		token = null;
	}

	function tag(name) {
		push([8, Date.now(), String(name)]);
		flush();
	}

	patchHistory("pushState");
	patchHistory("replaceState");

	window.BlazorifyWebvisor = { start: start, stop: stop, tag: tag };

	if (script.dataset.autostart !== "false") {
		start();
	}
})();
