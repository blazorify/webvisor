// Blazorify.Webvisor player. Draws a recorded page in a sandboxed iframe and plays its events on a clock.
//
// Seeking never happens here: the server rebuilds the page at the chosen moment and hands over a whole frame
// through load(). This script only moves forward from there, which keeps it free of undo logic.

const svgNamespace = "http://www.w3.org/2000/svg";
const tickInterval = 250;
const bubbleDuration = 2500;

function formatTime(milliseconds) {
	const seconds = Math.round(milliseconds / 1000);
	const minutes = Math.floor(seconds / 60);

	return `${minutes}:${String(seconds % 60).padStart(2, "0")}`;
}

class Player {
	constructor(stage, timeline, dotnet, events, gaps, start, end) {
		this.stage = stage;
		this.timeline = timeline;
		this.dotnet = dotnet;
		this.events = events;
		this.gaps = gaps;
		this.start = start;
		this.end = end;
		this.time = start;
		this.index = 0;
		this.speed = 1;
		this.skipIdle = true;
		this.playing = false;
		this.nodes = new Map();
		this.width = 0;
		this.height = 0;
		this.frameRequest = 0;
		this.lastFrame = 0;
		this.lastTick = 0;

		this.screen = document.createElement("div");
		this.screen.className = "webvisor-screen";

		this.iframe = document.createElement("iframe");
		// No allow-scripts: recorded pages are drawn, never run. allow-same-origin lets this script reach in.
		this.iframe.setAttribute("sandbox", "allow-same-origin");
		this.iframe.className = "webvisor-frame";

		// The overlay keeps admin clicks from following links inside the replay.
		this.overlay = document.createElement("div");
		this.overlay.className = "webvisor-overlay";

		this.cursor = document.createElement("div");
		this.cursor.className = "webvisor-cursor";
		this.overlay.appendChild(this.cursor);

		this.bubble = document.createElement("div");
		this.bubble.className = "webvisor-bubble";

		this.screen.append(this.iframe, this.overlay);
		this.stage.append(this.screen, this.bubble);

		this.onTimelineClick = event => {
			const box = this.timeline.getBoundingClientRect();
			const fraction = Math.min(1, Math.max(0, (event.clientX - box.left) / box.width));

			this.dotnet.invokeMethodAsync("SeekAsync", this.start + fraction * (this.end - this.start));
		};

		this.onResize = () => this.fit();

		this.timeline.addEventListener("click", this.onTimelineClick);
		window.addEventListener("resize", this.onResize);
	}

	get document() {
		return this.iframe.contentDocument;
	}

	// Building

	build(data, svg) {
		const document = this.document;

		if (data[1] === 3) {
			const text = document.createTextNode(data[2]);

			this.nodes.set(data[0], text);

			return text;
		}

		const tag = data[2];
		const isSvg = svg || tag === "svg";
		const element = isSvg ? document.createElementNS(svgNamespace, tag) : document.createElement(tag);

		for (const [name, value] of Object.entries(data[3])) {
			this.setAttribute(element, name, value);
		}

		for (const child of data[4]) {
			element.appendChild(this.build(child, isSvg && tag !== "foreignObject"));
		}

		this.forget(this.nodes.get(data[0]));
		this.nodes.set(data[0], element);

		return element;
	}

	setAttribute(element, name, value) {
		if (name.startsWith("on")) {
			return;
		}

		try {
			if (value === null) {
				element.removeAttribute(name);
			} else {
				element.setAttribute(name, value);
			}
		} catch {
			// Attribute names a browser accepted while recording may still be invalid for setAttribute.
		}

		if (name === "value" && "value" in element) {
			element.value = value ?? "";
		} else if (name === "checked" && "checked" in element) {
			element.checked = value !== null;
		}
	}

	forget(node) {
		if (!node) {
			return;
		}

		node.remove();
	}

	removeIds(node) {
		for (const [id, known] of this.nodes) {
			if (known === node || node.contains(known)) {
				this.nodes.delete(id);
			}
		}
	}

	loadRoot(root) {
		const document = this.document;

		this.nodes.clear();

		const element = this.build(root, false);

		document.replaceChild(element, document.documentElement);
	}

	resize(width, height) {
		// A page loaded in a hidden tab can report a zero viewport.
		width = width || 1280;
		height = height || 720;

		this.width = width;
		this.height = height;
		this.iframe.style.width = `${width}px`;
		this.iframe.style.height = `${height}px`;
		this.overlay.style.width = `${width}px`;
		this.overlay.style.height = `${height}px`;
		this.fit();
	}

	fit() {
		if (!this.width) {
			return;
		}

		const scale = Math.min(1, this.stage.clientWidth / this.width);

		this.screen.style.transform = `scale(${scale})`;
		this.screen.style.width = `${this.width}px`;
		this.stage.style.height = `${this.height * scale}px`;
	}

	scroll(id, x, y) {
		if (id === 0) {
			this.iframe.contentWindow.scrollTo(x, y);
			return;
		}

		const element = this.nodes.get(id);

		if (element) {
			element.scrollLeft = x;
			element.scrollTop = y;
		}
	}

	moveCursor(x, y) {
		this.cursor.style.transform = `translate(${x}px, ${y}px)`;
	}

	ripple(x, y) {
		const ripple = document.createElement("div");

		ripple.className = "webvisor-ripple";
		ripple.style.left = `${x}px`;
		ripple.style.top = `${y}px`;
		this.overlay.appendChild(ripple);
		setTimeout(() => ripple.remove(), 600);
	}

	// Events

	apply(event) {
		switch (event[0]) {
			case 0:
				this.resize(event[3], event[4]);
				this.loadRoot(event[5]);
				break;

			case 1:
				this.mutate(event);
				break;

			case 2:
				this.moveCursor(event[2], event[3]);
				break;

			case 3:
				this.moveCursor(event[2], event[3]);
				this.ripple(event[2], event[3]);
				break;

			case 4:
				this.scroll(event[2], event[3], event[4]);
				break;

			case 5:
				this.resize(event[2], event[3]);
				break;

			case 6: {
				const element = this.nodes.get(event[2]);

				if (element && typeof event[3] === "boolean") {
					this.setAttribute(element, "checked", event[3] ? "" : null);
				} else if (element) {
					this.setAttribute(element, "value", event[3]);
				}

				break;
			}
		}
	}

	mutate(event) {
		for (const id of event[2]) {
			const node = this.nodes.get(id);

			if (node) {
				node.remove();
				this.removeIds(node);
			}
		}

		for (const [parentId, nextId, data] of event[3]) {
			const parent = this.nodes.get(parentId);

			if (!parent) {
				continue;
			}

			const node = this.build(data, parent.namespaceURI === svgNamespace && parent.localName !== "foreignObject");
			const next = nextId === null ? null : this.nodes.get(nextId);

			parent.insertBefore(node, next && next.parentNode === parent ? next : null);
		}

		for (const [id, name, value] of event[4]) {
			const element = this.nodes.get(id);

			if (element) {
				this.setAttribute(element, name, value);
			}
		}

		for (const [id, text] of event[5]) {
			const node = this.nodes.get(id);

			if (node) {
				node.textContent = text;
			}
		}
	}

	// Clock

	load(frameJson, time) {
		const frame = JSON.parse(frameJson);

		this.time = time;
		this.index = this.events.findIndex(event => event[1] > time);

		if (this.index < 0) {
			this.index = this.events.length;
		}

		if (frame.root) {
			this.resize(frame.width, frame.height);
			this.loadRoot(frame.root);
		}

		// Scroll offsets only apply once the page has been laid out.
		requestAnimationFrame(() => {
			for (const [id, x, y] of frame.scrolls) {
				this.scroll(id, x, y);
			}
		});

		if (frame.mouse) {
			this.moveCursor(frame.mouse[0], frame.mouse[1]);
		}

		this.report(true);
	}

	gapAt(time) {
		return this.gaps.find(gap => time > gap[0] && time < gap[1]);
	}

	showBubble(text) {
		this.bubble.textContent = text;
		this.bubble.classList.add("webvisor-bubble-visible");
		clearTimeout(this.bubbleTimer);
		this.bubbleTimer = setTimeout(() => this.bubble.classList.remove("webvisor-bubble-visible"), bubbleDuration);
	}

	step(now) {
		if (!this.playing) {
			return;
		}

		this.time += (now - this.lastFrame) * this.speed;
		this.lastFrame = now;

		const gap = this.skipIdle ? this.gapAt(this.time) : null;

		if (gap) {
			this.showBubble(`Skipped ${formatTime(gap[1] - this.time)}, visitor inactive`);
			this.time = gap[1];
		}

		while (this.index < this.events.length && this.events[this.index][1] <= this.time) {
			this.apply(this.events[this.index++]);
		}

		if (this.time >= this.end) {
			this.time = this.end;
			this.playing = false;
		}

		this.report(false);

		if (this.playing) {
			this.frameRequest = requestAnimationFrame(next => this.step(next));
		}
	}

	report(force) {
		const now = performance.now();

		if (force || !this.playing || now - this.lastTick >= tickInterval) {
			this.lastTick = now;
			this.dotnet.invokeMethodAsync("OnTickAsync", this.time, this.playing);
		}
	}

	async play() {
		if (this.playing) {
			return;
		}

		if (this.time >= this.end) {
			await this.dotnet.invokeMethodAsync("SeekAsync", this.start);
		}

		this.playing = true;
		this.lastFrame = performance.now();
		this.frameRequest = requestAnimationFrame(next => this.step(next));
	}

	pause() {
		this.playing = false;
		cancelAnimationFrame(this.frameRequest);
		this.report(true);
	}

	setSpeed(speed) {
		this.speed = speed;
	}

	setSkipIdle(skipIdle) {
		this.skipIdle = skipIdle;
	}

	dispose() {
		this.pause();
		this.timeline.removeEventListener("click", this.onTimelineClick);
		window.removeEventListener("resize", this.onResize);
		this.stage.replaceChildren();
	}
}

export async function create(stage, timeline, dotnet, eventsJson, gaps, start, end) {
	const player = new Player(stage, timeline, dotnet, JSON.parse(eventsJson), gaps, start, end);

	// The iframe needs a document of its own, in standards mode, before anything can be drawn into it.
	await new Promise(resolve => {
		player.iframe.addEventListener("load", resolve, { once: true });
		player.iframe.srcdoc = "<!DOCTYPE html><html><head></head><body></body></html>";
	});

	return player;
}
