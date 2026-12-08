"use strict";

const $ = id => document.getElementById(id);
const REGISTERS = [["IAR", "iar"], ["ACC", "acc"], ["EXT", "ext"], ["XR1", "xr1"], ["XR2", "xr2"], ["XR3", "xr3"]];
const FLAGS = [["RUN", s => s.running && !s.wait], ["WAIT", s => s.wait], ["CARRY", s => s.carry], ["OVFL", s => s.overflow], ["DISK", s => s.diskMounted]];

const lamps = {};
let printed = "";          // raw printer text received so far
let printNext = 0;         // position to ask the server for next
let typed = "";            // raw console printer text (with ribbon markers) received so far
let typeNext = 0;
let switches = 0;          // console entry switches as last shown
let consolePosition = false;
const driveLamps = [];     // [drive] -> lamp element (drives 1-4)
const RED = "\u000E", BLACK = "\u000F";

function lamp() {
	const el = document.createElement("span");
	el.className = "lamp";
	return el;
}

function indicator(label) {
	const wrap = document.createElement("span");
	wrap.className = "indicator";
	const l = lamp();
	wrap.append(l, document.createTextNode(label));
	return [wrap, l];
}

function buildPanel() {
	for (const [label, key] of REGISTERS) {
		const row = document.createElement("div");
		row.className = "register";
		const name = document.createElement("span");
		name.className = "name";
		name.textContent = label;
		const bits = document.createElement("span");
		bits.className = "lamps";
		const list = [];
		for (let i = 0; i < 16; i++) { const l = lamp(); bits.append(l); list.push(l); }
		const hex = document.createElement("span");
		hex.className = "hex";
		row.append(name, bits, hex);
		$("registers").append(row);
		lamps[key] = { bits: list, hex };
	}
	lamps.levels = [];
	for (let i = 0; i < 6; i++) {
		const [el, l] = indicator(`L${i}`);
		$("levels").append(el);
		lamps.levels.push(l);
	}
	lamps.flags = FLAGS.map(([label, test]) => {
		const [el, l] = indicator(label);
		$("flags").append(el);
		return { l, test };
	});
	lamps.switches = [];
	for (let i = 0; i < 16; i++) {
		const b = document.createElement("button");
		b.className = "lamp switch";
		b.title = `Entry switch ${i}`;
		b.setAttribute("aria-label", `Entry switch ${i}`);
		b.addEventListener("click", () => setSwitches(switches ^ (0x8000 >> i)));
		$("switches").append(b);
		lamps.switches.push(b);
	}
}

function showSnapshot(s) {
	for (const [, key] of REGISTERS) {
		const value = s[key];
		const { bits, hex } = lamps[key];
		for (let i = 0; i < 16; i++) bits[i].classList.toggle("on", (value & (0x8000 >> i)) !== 0);
		hex.textContent = value.toString(16).toUpperCase().padStart(4, "0");
	}
	lamps.levels.forEach((l, i) => l.classList.toggle("on", s.activeLevels.includes(i)));
	lamps.flags.forEach(({ l, test }) => l.classList.toggle("on", !!test(s)));

	$("status").textContent = !s.poweredOn ? "Powered off" : s.running ? (s.wait ? "Waiting" : "Running") : "Stopped";
	$("hopper").textContent = s.hopperCount;
	$("count").textContent = s.instructionCount.toLocaleString();
	$("start").disabled = !s.poweredOn;
	$("stop").disabled = !s.poweredOn;
	$("reset").disabled = !s.poweredOn;
	$("error").hidden = !s.error;
	$("error").textContent = s.error || "";
	showConsole(s);
}

function showConsole(s) {
	switches = s.consoleSwitches ?? 0;
	lamps.switches.forEach((b, i) => {
		const on = (switches & (0x8000 >> i)) !== 0;
		b.classList.toggle("on", on);
		b.setAttribute("aria-pressed", on);
		b.disabled = !s.poweredOn;
	});
	$("switches-hex").textContent = switches.toString(16).toUpperCase().padStart(4, "0");
	const mode = $("console-mode");
	mode.textContent = s.consolePosition ? "Console" : "Keyboard";
	mode.setAttribute("aria-pressed", !!s.consolePosition);
	mode.disabled = !s.poweredOn;
	$("switches-clear").disabled = !s.poweredOn;
	consolePosition = !!s.consolePosition;
	$("kb-select").classList.toggle("on", !!s.keyboardSelected);
	$("typeahead").textContent = s.typeAhead ? `${s.typeAhead} key${s.typeAhead === 1 ? "" : "s"} waiting.` : "";
	for (const id of ["kb-eof", "kb-backspace", "kb-erase", "kb-intreq"]) $(id).disabled = !s.poweredOn;
	if (s.drivesMounted) driveLamps.forEach((l, i) => l?.classList.toggle("on", !!s.drivesMounted[i]));
}

// 1403 text uses LF between lines, FF for a new page and CR between overprinted rows.
function renderPaper(text) {
	const paper = $("paper");
	const atBottom = paper.scrollTop + paper.clientHeight >= paper.scrollHeight - 4;
	paper.replaceChildren();
	text.split("\f").forEach((page, i) => {
		if (i > 0) {
			const rule = document.createElement("span");
			rule.className = "page";
			paper.append(rule);
		}
		paper.append(document.createTextNode(page.split("\n").map(overprint).join("\n")));
	});
	if (atBottom) paper.scrollTop = paper.scrollHeight;
}

function overprint(line) {
	if (!line.includes("\r")) return line;
	const out = [];
	for (const row of line.split("\r")) {
		[...row].forEach((c, i) => { if (c !== " " || out[i] === undefined) out[i] = c; });
	}
	return out.join("");
}

async function call(method, url, body) {
	const json = body !== undefined && typeof body !== "string";
	const response = await fetch(url, {
		method,
		body: json ? JSON.stringify(body) : body,
		headers: body === undefined ? {} : { "Content-Type": json ? "application/json" : "text/plain" }
	});
	if (!response.ok) {
		const problem = await response.json().catch(() => ({}));
		throw new Error(problem.detail || problem.title || `${response.status} ${response.statusText}`);
	}
	return response.status === 204 ? null : response.json();
}

// Console printer text: LF ends a line, BS backs the carrier up one column (the next character
// overstrikes), and the RED/BLACK markers shift the ribbon.
function renderTypewriter(text) {
	const paper = $("typewriter");
	const atBottom = paper.scrollTop + paper.clientHeight >= paper.scrollHeight - 4;
	const lines = [[]];
	let line = lines[0], col = 0, red = false;
	for (const c of text) {
		if (c === RED) red = true;
		else if (c === BLACK) red = false;
		else if (c === "\n") { line = []; lines.push(line); col = 0; }
		else if (c === "\b") col = Math.max(0, col - 1);
		else if (c === "\t") col = (Math.floor(col / 5) + 1) * 5;
		else {
			while (line.length < col) line.push({ c: " ", red: false });
			if (c !== " " || !line[col]) line[col] = { c, red };
			col++;
		}
	}
	paper.replaceChildren();
	lines.forEach((cells, i) => {
		if (i > 0) paper.append("\n");
		let run = "", runRed = false;
		const flush = () => {
			if (!run) return;
			if (runRed) {
				const span = document.createElement("span");
				span.className = "red";
				span.textContent = run;
				paper.append(span);
			} else paper.append(run);
			run = "";
		};
		for (const cell of cells) {
			const cellRed = cell?.red ?? false;
			if (cellRed !== runRed) { flush(); runRed = cellRed; }
			run += cell?.c ?? " ";
		}
		flush();
	});
	if (atBottom) paper.scrollTop = paper.scrollHeight;
}

// Keys are sent in order, one request at a time, batching whatever is typed meanwhile.
let keyBuffer = "";
let keySending = false;
async function sendKeys(text) {
	keyBuffer += text;
	if (keySending) return;
	keySending = true;
	try {
		while (keyBuffer) {
			const batch = keyBuffer;
			keyBuffer = "";
			await call("POST", "/api/machine/keyboard", batch);
		}
	} catch (e) { keyBuffer = ""; report(e); }
	finally { keySending = false; }
}

async function pressKey(name) {
	await sendKeys("");                           // typed keys go first
	try { showSnapshot(await call("POST", `/api/machine/keyboard/${name}`)); } catch (e) { report(e); }
}

async function setSwitches(value, position) {
	try {
		showSnapshot(await call("POST", "/api/machine/switches", { value: value & 0xFFFF, consolePosition: position ?? null }));
	} catch (e) { report(e); }
}

function selectTab(id) {
	for (const tab of document.querySelectorAll(".tab")) {
		const selected = tab.id === id;
		tab.setAttribute("aria-selected", selected);
		$(tab.getAttribute("aria-controls")).hidden = !selected;
	}
	if (id === "tab-disks") loadDrives();
}

async function loadDrives() {
	try {
		const status = await call("GET", "/api/machine/drives");
		const body = $("drives");
		body.replaceChildren();
		for (const d of status.drives) {
			const row = document.createElement("tr");
			const ready = lamp();
			ready.classList.toggle("on", d.mounted);
			driveLamps[d.drive] = ready;
			const select = document.createElement("select");
			select.setAttribute("aria-label", `Cartridge for drive ${d.drive}`);
			const options = [["saved", "This session's cartridge"], ["blank", "New blank cartridge"],
				...status.library.map(name => [`library:${name}`, `Library: ${name}`])];
			for (const [value, label] of options) {
				if (value === "saved" && !d.saved) continue;
				select.append(new Option(label, value));
			}
			select.disabled = d.mounted;
			const mount = document.createElement("button");
			mount.className = "key";
			mount.textContent = d.mounted ? "Unmount" : "Mount";
			mount.addEventListener("click", async () => {
				try {
					if (d.mounted) await call("DELETE", `/api/machine/drives/${d.drive}`);
					else {
						const [source, disk] = select.value.split(/:(.*)/);
						if (source === "blank" && d.saved && !confirm(`Replace drive ${d.drive}'s saved cartridge with a blank one?`)) return;
						await call("POST", `/api/machine/drives/${d.drive}`, { source, disk: disk || null });
					}
				} catch (e) { report(e); }
				loadDrives();
			});
			const cells = [document.createTextNode(d.drive), ready, select, mount].map(content => {
				const td = document.createElement("td");
				td.append(content);
				return td;
			});
			row.append(...cells);
			body.append(row);
		}
	} catch (e) { report(e); }
}

function report(error) {
	$("error").hidden = false;
	$("error").textContent = error.message;
}

async function pollMachine() {
	try { showSnapshot(await call("GET", "/api/machine")); } catch { /* server unreachable: try again */ }
	setTimeout(pollMachine, 200);
}

async function pollPrinter() {
	try {
		const chunk = await call("GET", `/api/machine/printout?since=${printNext}`);
		if (chunk.start !== printNext) printed = "";   // torn off elsewhere
		if (chunk.text || chunk.start !== printNext) {
			printed += chunk.text;
			renderPaper(printed);
		}
		printNext = chunk.next;
	} catch { /* try again */ }
	setTimeout(pollPrinter, 500);
}

async function pollTypewriter() {
	try {
		const chunk = await call("GET", `/api/machine/typewriter?since=${typeNext}`);
		if (chunk.start !== typeNext) typed = "";
		if (chunk.text || chunk.start !== typeNext) {
			typed += chunk.text;
			renderTypewriter(typed);
		}
		typeNext = chunk.next;
	} catch { /* try again */ }
	setTimeout(pollTypewriter, 200);
}

function key(id, method, url, body) {
	$(id).addEventListener("click", async () => {
		try {
			const result = await call(method, url, typeof body === "function" ? body() : body);
			if (result && "poweredOn" in result) showSnapshot(result);
		} catch (e) { report(e); }
	});
}

buildPanel();
call("GET", "/api/machine/config").then(config => {
	$("printer-title").textContent = config.printerName;
	$("pane-printer").setAttribute("aria-label", config.printerName);
}).catch(report);
key("boot", "POST", "/api/machine/boot");
key("start", "POST", "/api/machine/start");
key("stop", "POST", "/api/machine/stop");
key("reset", "POST", "/api/machine/reset");
key("load", "POST", "/api/machine/deck", () => $("deck").value);

$("deckfile").addEventListener("change", async e => {
	const file = e.target.files[0];
	if (file) $("deck").value = await file.text();
	e.target.value = "";
});

$("tearoff").addEventListener("click", async () => {
	try {
		await call("DELETE", "/api/machine/printout");
		printed = "";
		renderPaper("");
	} catch (e) { report(e); }
});

$("download").addEventListener("click", () => {
	const link = document.createElement("a");
	link.href = URL.createObjectURL(new Blob([printed], { type: "text/plain" }));
	link.download = "printout.txt";
	link.click();
	URL.revokeObjectURL(link.href);
});

pollMachine();
pollPrinter();
pollTypewriter();

for (const tab of document.querySelectorAll(".tab")) tab.addEventListener("click", () => selectTab(tab.id));
$("kb-eof").addEventListener("click", () => pressKey("eof"));
$("kb-backspace").addEventListener("click", () => pressKey("backspace"));
$("kb-erase").addEventListener("click", () => pressKey("erase"));
$("kb-intreq").addEventListener("click", () => pressKey("intreq"));
$("console-mode").addEventListener("click", () => setSwitches(switches, !consolePosition));
$("switches-clear").addEventListener("click", () => setSwitches(0));

$("typewriter").addEventListener("keydown", e => {
	if (e.altKey || e.metaKey) return;
	if (e.ctrlKey) {
		const name = { u: "erase", q: "intreq" }[e.key.toLowerCase()];
		if (!name) return;
		e.preventDefault();
		pressKey(name);
		return;
	}
	if (e.key === "Enter") sendKeys("\n");
	else if (e.key === "Backspace") sendKeys("\b");
	else if (e.key.length === 1) sendKeys(e.key);
	else return;
	e.preventDefault();
});

$("typewriter").addEventListener("paste", e => {
	e.preventDefault();
	sendKeys(e.clipboardData.getData("text"));
});

$("tw-tearoff").addEventListener("click", async () => {
	try {
		await call("DELETE", "/api/machine/typewriter");
		typed = "";
		renderTypewriter("");
	} catch (e) { report(e); }
});
