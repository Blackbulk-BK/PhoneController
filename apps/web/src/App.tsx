import { useCallback, useEffect, useRef, useState } from "react";

type Mode = "Keyboard" | "Mouse" | "Gamepad";
type KeySpec = { label: string; key?: string; weight?: number; modifier?: boolean; character?: string; shifted?: string; symbols?: boolean };
type PadState = {
  leftX: number; leftY: number; rightX: number; rightY: number;
  leftTrigger: number; rightTrigger: number; buttons: string[];
};

const rows: KeySpec[][] = [
  [..."1234567890"].map((key) => ({ label: key })),
  [..."qwertyuiop"].map((key) => ({ label: key })),
  [..."asdfghjkl"].map((key) => ({ label: key })),
  [
    { label: "⇧", key: "Shift", weight: 1.3, modifier: true },
    ...[..."zxcvbnm"].map((key) => ({ label: key })),
    { label: "⌫", key: "Backspace", weight: 1.4 },
  ],
  [
    { label: "Tab", key: "Tab" },
    { label: "Ctrl", key: "Ctrl", modifier: true },
    { label: "Alt", key: "Alt", modifier: true },
    { label: "Space", key: "Space", weight: 3.4 },
    { label: "Enter", key: "Enter", weight: 1.4 },
  ],
  [
    { label: "Esc", key: "Escape" }, { label: "←", key: "ArrowLeft" },
    { label: "↓", key: "ArrowDown" }, { label: "↑", key: "ArrowUp" }, { label: "→", key: "ArrowRight" },
  ],
];

const moreKeys = ["CapsLock", "Home", "End", "PageUp", "PageDown", "Insert", "Delete"];

const shiftedDigits = [..."!@#$%^&*()"];
const shiftedKeyByCharacter: Record<string, string> = {
  "~": "`", "!": "1", "@": "2", "#": "3", "$": "4", "%": "5", "^": "6", "&": "7", "*": "8", "(": "9", ")": "0",
  "_": "-", "+": "=", "{": "[", "}": "]", "|": "\\", ":": ";", "\"": "'", "<": ",", ">": ".", "?": "/",
};
function physicalKeyForCharacter(character: string): { key: string; shift: boolean } | null {
  if (character === " ") return { key: "Space", shift: false };
  if (shiftedKeyByCharacter[character]) return { key: shiftedKeyByCharacter[character], shift: true };
  if (/^[a-z]$/i.test(character)) return { key: character.toUpperCase(), shift: character !== character.toLowerCase() };
  if (/^[0-9]$/.test(character) || "-=[]\\;',./`".includes(character)) return { key: character, shift: false };
  return null;
}

function keyboardRows(symbols: boolean): KeySpec[][] {
  const digits = [..."1234567890"].map((key, index) => ({ label: key, key, character: key, shifted: shiftedDigits[index] }));
  const letters = (value: string) => [...value].map((character) => ({ label: character, key: character.toUpperCase(), character, shifted: character.toUpperCase() }));
  if (symbols) return [
    digits,
    [..."~!@#$%^&*()"].map((character) => ({ label: character, key: character, character })),
    [..."`-_ =+[]{}\\|".replace(" ", "")].map((character) => ({ label: character, key: character, character })),
    [...";:'\"<>,.?/"].map((character) => ({ label: character, key: character, character })),
    [
      { label: "ABC", key: "Symbols", weight: 1.2, symbols: true },
      { label: "Ctrl", key: "Ctrl", modifier: true }, { label: "Alt", key: "Alt", modifier: true },
      { label: "Space", key: "Space", weight: 2.8, character: " " },
      { label: "⌫", key: "Backspace" }, { label: "Enter", key: "Enter", weight: 1.2 },
    ],
  ];
  return [
    digits, letters("qwertyuiop"), letters("asdfghjkl"),
    [{ label: "⇧", key: "Shift", weight: 1.3, modifier: true }, ...letters("zxcvbnm"), { label: "⌫", key: "Backspace", weight: 1.4 }],
    [
      { label: "?123", key: "Symbols", weight: 1.2, symbols: true },
      { label: "Ctrl", key: "Ctrl", modifier: true }, { label: "Alt", key: "Alt", modifier: true },
      { label: "Space", key: "Space", weight: 2.8, character: " " },
      { label: ".", key: ".", character: ".", shifted: ">" }, { label: "Enter", key: "Enter", weight: 1.2 },
    ],
    [{ label: "Tab", key: "Tab" }, { label: "Esc", key: "Escape" }, { label: "←", key: "ArrowLeft" }, { label: "↓", key: "ArrowDown" }, { label: "↑", key: "ArrowUp" }, { label: "→", key: "ArrowRight" }],
  ];
}

export default function App() {
  const [mode, setMode] = useState<Mode>("Keyboard");
  const [code, setCode] = useState("");
  const [status, setStatus] = useState("Ready to pair");
  const [gamepadAvailable, setGamepadAvailable] = useState(false);
  const [showMoreKeys, setShowMoreKeys] = useState(false);
  const [showSymbols, setShowSymbols] = useState(false);
  const [activeModifiers, setActiveModifiers] = useState<string[]>([]);
  const socket = useRef<WebSocket | null>(null);
  const heldModifiers = useRef(new Set<string>());
  const connectionTimer = useRef<number | null>(null);
  const connected = status === "Connected";
  const busy = status === "Connecting" || status === "Waiting for desktop approval";
  const currentRows = keyboardRows(showSymbols);

  const send = useCallback((message: object) => {
    if (socket.current?.readyState === WebSocket.OPEN) socket.current.send(JSON.stringify(message));
  }, []);

  useEffect(() => () => {
    if (connectionTimer.current) window.clearTimeout(connectionTimer.current);
    heldModifiers.current.forEach((key) => {
      if (socket.current?.readyState === WebSocket.OPEN) socket.current.send(JSON.stringify({ type: "key", action: "up", key }));
    });
    socket.current?.close(1000, "Page closed");
  }, []);

  function connect() {
    if (code.length !== 6 || busy) return;
    if (socket.current && socket.current.readyState < WebSocket.CLOSING) socket.current.close();
    const scheme = window.location.protocol === "https:" ? "wss:" : "ws:";
    let ws: WebSocket;
    try {
      ws = new WebSocket(`${scheme}//${window.location.host}/ws`);
    } catch {
      setStatus("Connection could not start. Reload and try again.");
      return;
    }
    socket.current = ws;
    setStatus("Connecting");
    ws.onopen = () => {
      if (socket.current !== ws) return;
      ws.send(JSON.stringify({ type: "pair", code, deviceName: "Phone Controller web app", deviceModel: navigator.userAgent.slice(0, 72) }));
      setStatus("Waiting for desktop approval");
      connectionTimer.current = window.setTimeout(() => {
        if (socket.current === ws && ws.readyState !== WebSocket.OPEN) return;
        if (socket.current === ws && status !== "Connected") {
          ws.close();
          setStatus("No desktop approval yet. Check the PC and retry.");
        }
      }, 50_000);
    };
    ws.onmessage = (event) => {
      if (socket.current !== ws) return;
      try {
        const message = JSON.parse(String(event.data));
        if (message.type === "paired") {
          if (connectionTimer.current) window.clearTimeout(connectionTimer.current);
          setStatus("Connected");
          setGamepadAvailable(message.gamepad === true);
        } else if (message.type === "error") {
          if (connectionTimer.current) window.clearTimeout(connectionTimer.current);
          setStatus(message.message || "Connection declined");
          ws.close(1008, "Pairing rejected");
        }
      } catch {
        setStatus("The desktop sent an unreadable response. Reopen both apps and retry.");
        ws.close();
      }
    };
    ws.onerror = () => {
      if (socket.current === ws) setStatus("Could not connect. Check the PC app and local Wi-Fi.");
    };
    ws.onclose = () => {
      if (socket.current !== ws) return;
      if (connectionTimer.current) window.clearTimeout(connectionTimer.current);
      setStatus((current) => current === "Connected" ? "Disconnected" : current === "Connecting" || current === "Waiting for desktop approval" ? "Connection closed. Check the PC and tap connect to retry." : current);
      heldModifiers.current.clear();
      setActiveModifiers([]);
    };
  }

  function toggleModifier(key: string) {
    if (heldModifiers.current.has(key)) {
      send({ type: "key", action: "up", key });
      heldModifiers.current.delete(key);
    } else {
      send({ type: "key", action: "down", key });
      heldModifiers.current.add(key);
    }
    setActiveModifiers(Array.from(heldModifiers.current));
  }

  function pulseKey(key: string) {
    send({ type: "key", action: "down", key });
    send({ type: "key", action: "up", key });
  }

  function pressKeySpec(item: KeySpec) {
    if (item.symbols) {
      setShowSymbols((shown) => !shown);
      return;
    }
    if (item.modifier) {
      toggleModifier(item.key || item.label);
      return;
    }
    if (item.character !== undefined) {
      const physical = physicalKeyForCharacter(item.character);
      if (!physical) {
        send({ type: "text", value: item.character });
        return;
      }
      const addShift = physical.shift && !heldModifiers.current.has("Shift");
      if (addShift) send({ type: "key", action: "down", key: "Shift" });
      pulseKey(physical.key);
      if (addShift) send({ type: "key", action: "up", key: "Shift" });
      return;
    }
    pulseKey(item.key || item.label);
  }

  function disconnect() {
    heldModifiers.current.forEach((key) => send({ type: "key", action: "up", key }));
    heldModifiers.current.clear();
    setActiveModifiers([]);
    socket.current?.close(1000, "User disconnected");
    socket.current = null;
    setStatus("Disconnected");
    setGamepadAvailable(false);
  }

  return <main className="shell">
    <header className="topbar">
      <div className="brand">
        <img className="brand-mark" src="/phone-controller-logo.png" alt="Phone Controller logo" />
        <div><small>LOCAL PC CONTROL</small><h1>Phone Controller</h1></div>
      </div>
      <span className={`pill ${connected ? "online" : status.includes("could not") || status.startsWith("No ") ? "warning" : ""}`}>
        <i />{connected ? "ONLINE" : busy ? "LINKING" : "READY"}
      </span>
    </header>

    {!connected ? <section className="pair-layout">
      <div className="intro"><small>PRIVATE WI-FI · DESKTOP APPROVAL REQUIRED</small><h2>Connect to your PC</h2><p>Keep this page open on the PC, then enter the six-digit PIN from the desktop app.</p></div>
      <section className="pair card">
        <div className="section-kicker">PAIRING</div>
        <h3>Enter your PIN</h3>
        <p>The PC will ask before allowing control.</p>
        <input aria-label="Six-digit pairing PIN" value={code} onChange={e => setCode(e.target.value.replace(/\D/g, "").slice(0, 6))} placeholder="000000" inputMode="numeric" maxLength={6} />
        <button className="primary" onClick={connect} disabled={code.length !== 6 || busy}>{busy ? "Connecting…" : "Connect to this PC"}</button>
        <div className={`status-line ${status.toLowerCase().includes("could") || status.startsWith("No ") ? "error" : ""}`}>{status}</div>
      </section>
      <div className="mini-note"><span>✓</span><p>Direct connection on your local network. No cloud account or relay.</p></div>
    </section> : <>
      <section className="connected-banner card">
        <div><div className="section-kicker">CONNECTION ACTIVE</div><strong>Desktop approved this device</strong><p>Switch between controls below. Disconnect to stop input.</p></div>
        <span className="connected-dot"><i /> Connected</span>
      </section>
      <nav className="mode-tabs">{(["Keyboard", "Mouse", "Gamepad"] as Mode[]).map(item =>
        <button className={mode === item ? "selected" : ""} key={item} onClick={() => setMode(item)}>{item}</button>
      )}</nav>
      {mode === "Keyboard" && <section className="card control-card">
        <div className="control-heading"><div><div className="section-kicker">KEYBOARD</div><h3>PC key layout</h3></div><span>Modifiers {activeModifiers.length ? `· ${activeModifiers.join(" + ")}` : "· released"}</span></div>
        <div className="keyboard">{currentRows.map((row, index) => <div className="key-row" key={index}>{row.map((item) => {
          const key = item.key || item.label;
          return <button className={`keycap ${item.modifier && heldModifiers.current.has(key) ? "held" : ""}`} style={{ flex: item.weight || 1 }} key={`${key}-${index}`} onClick={() => pressKeySpec(item)}>{item.shifted && <small>{item.shifted}</small>}<span>{item.label}</span></button>;
        })}</div>)}</div>
        <button className="text-button" onClick={() => setShowMoreKeys(!showMoreKeys)}>{showMoreKeys ? "Fewer keys" : "More keys · navigation and F1–F12"}</button>
        {showMoreKeys && <div className="extra-keys">{moreKeys.map((key) => <button className="keycap" key={key} onClick={() => pulseKey(key)}>{key.replace("Lock", "")}</button>)}{Array.from({ length: 12 }, (_, i) => `F${i + 1}`).map((key) => <button className="keycap" key={key} onClick={() => pulseKey(key)}>{key}</button>)}</div>}
        <p className="hint">Tap Shift, Ctrl, or Alt to hold it for shortcuts. Tap again to release.</p>
      </section>}
      {mode === "Mouse" && <MousePad send={send} />}
      {mode === "Gamepad" && <section className="gamepad-layout"><p className={`driver-note ${gamepadAvailable ? "ready" : ""}`}>{gamepadAvailable ? "Virtual Xbox controller ready" : "Install ViGEmBus on Windows to enable gamepad output."}</p><PadControls send={send} /></section>}
      <button className="disconnect" onClick={disconnect}>Disconnect from PC</button>
    </>}
    <footer>Same private Wi-Fi <span>·</span> Desktop approval required</footer>
  </main>;
}

function MousePad({ send }: { send: (message: object) => void }) {
  const last = useRef<{ x: number; y: number; moved: boolean } | null>(null);
  const [holding, setHolding] = useState(false);
  useEffect(() => () => { send({ type: "mouse", action: "button", button: "left", down: false }); }, [send]);
  return <section className="card control-card">
    <div className="control-heading"><div><div className="section-kicker">MOUSE</div><h3>Precision touchpad</h3></div><span>Drag to move · wheel to scroll</span></div>
    <div className="mouse-surface" onPointerDown={e => { e.currentTarget.setPointerCapture(e.pointerId); last.current = { x: e.clientX, y: e.clientY, moved: false }; }} onPointerMove={e => {
      if (!last.current || (e.buttons === 0 && e.pointerType !== "touch")) return;
      const dx = e.clientX - last.current.x, dy = e.clientY - last.current.y;
      if (Math.hypot(dx, dy) > 3) last.current.moved = true;
      last.current.x = e.clientX;
      last.current.y = e.clientY;
      send({ type: "mouse", action: "move", dx, dy });
    }} onPointerUp={() => { if (last.current && !last.current.moved) send({ type: "mouse", action: "click", button: "left" }); last.current = null; }} onPointerCancel={() => { last.current = null; }} onContextMenu={e => { e.preventDefault(); send({ type: "mouse", action: "click", button: "right" }); }} onWheel={e => { e.preventDefault(); send({ type: "mouse", action: "scroll", dx: Math.round(e.deltaX), dy: Math.round(e.deltaY) }); }}>
      <div className="mouse-halo">⌖</div><strong>MOVE POINTER</strong><span>Tap for left click · right click button below</span>
    </div>
    <div className="mouse-actions">
      <button onClick={() => send({ type: "mouse", action: "click", button: "left" })}>Left click</button>
      <button onClick={() => send({ type: "mouse", action: "click", button: "right" })}>Right click</button>
      <button onClick={() => send({ type: "mouse", action: "click", button: "middle" })}>Middle click</button>
    </div>
    <div className="mouse-actions secondary-actions">
      <button className={holding ? "held" : ""} onClick={() => { const next = !holding; setHolding(next); send({ type: "mouse", action: "button", button: "left", down: next }); }}>{holding ? "Release drag" : "Hold left to drag"}</button>
      <button onClick={() => send({ type: "mouse", action: "scroll", dx: 0, dy: -120 })}>Scroll up</button>
      <button onClick={() => send({ type: "mouse", action: "scroll", dx: 0, dy: 120 })}>Scroll down</button>
    </div>
  </section>;
}

function PadControls({ send }: { send: (message: object) => void }) {
  const state = useRef<PadState>({ leftX: 0, leftY: 0, rightX: 0, rightY: 0, leftTrigger: 0, rightTrigger: 0, buttons: [] });
  useEffect(() => () => send({ type: "gamepad", leftX: 0, leftY: 0, rightX: 0, rightY: 0, leftTrigger: 0, rightTrigger: 0, buttons: [] }), [send]);
  function update(change: Partial<PadState>) {
    state.current = { ...state.current, ...change };
    send({ type: "gamepad", ...state.current });
  }
  function button(name: string, down: boolean) {
    const buttons = new Set(state.current.buttons);
    if (down) buttons.add(name); else buttons.delete(name);
    update({ buttons: Array.from(buttons) });
  }
  return <>
    <div className="stick-row"><Joystick side="left" update={update} /><Joystick side="right" update={update} /></div>
    <div className="pad-middle">
      <div><small>D-PAD</small><div className="dpad"><span /><PadButton label="▲" name="Up" button={button} /><span /><PadButton label="◀" name="Left" button={button} /><span className="dpad-center" /><PadButton label="▶" name="Right" button={button} /><span /><PadButton label="▼" name="Down" button={button} /><span /></div></div>
      <div><small>FACE BUTTONS</small><div className="faces"><PadButton label="Y" name="Y" button={button} /><PadButton label="X" name="X" button={button} /><PadButton label="B" name="B" button={button} /><PadButton label="A" name="A" button={button} /></div></div>
    </div>
    <div className="trigger-row"><Trigger label="LT" value={state.current.leftTrigger} onChange={value => update({ leftTrigger: value })} /><Trigger label="RT" value={state.current.rightTrigger} onChange={value => update({ rightTrigger: value })} /></div>
    <div className="pad-actions">
      {["LB", "RB", "LeftStick", "RightStick", "Back", "Start", "Guide"].map((name) => <PadButton key={name} label={{ LeftStick: "L3", RightStick: "R3", Back: "View", Start: "Menu", Guide: "Guide" }[name] || name} name={name} button={button} />)}
    </div>
  </>;
}

function PadButton({ label, name, button }: { label: string; name: string; button: (name: string, down: boolean) => void }) {
  return <button className="pad-button" onPointerDown={e => { e.currentTarget.setPointerCapture(e.pointerId); button(name, true); }} onPointerUp={() => button(name, false)} onPointerCancel={() => button(name, false)}>{label}</button>;
}

function Trigger({ label, value, onChange }: { label: string; value: number; onChange: (value: number) => void }) {
  return <label className="trigger"><span>{label}<b>{Math.round(value * 100)}%</b></span><input type="range" min="0" max="1" step="0.01" value={value} onChange={e => onChange(Number(e.target.value))} /></label>;
}

function Joystick({ side, update }: { side: "left" | "right"; update: (change: Partial<PadState>) => void }) {
  const [axis, setAxis] = useState({ x: 0, y: 0 });
  function move(event: React.PointerEvent<HTMLDivElement>) {
    const rect = event.currentTarget.getBoundingClientRect();
    const radius = rect.width * 0.38;
    let x = (event.clientX - rect.left - rect.width / 2) / radius;
    let y = (rect.top + rect.height / 2 - event.clientY) / radius;
    const length = Math.hypot(x, y);
    if (length > 1) { x /= length; y /= length; }
    setAxis({ x, y });
    update(side === "left" ? { leftX: x, leftY: y } : { rightX: x, rightY: y });
  }
  function reset() { setAxis({ x: 0, y: 0 }); update(side === "left" ? { leftX: 0, leftY: 0 } : { rightX: 0, rightY: 0 }); }
  const transform = `translate(calc(-50% + ${axis.x * 36}px), calc(-50% - ${axis.y * 36}px))`;
  return <div className="stick-wrap"><small>{side === "left" ? "LEFT STICK" : "RIGHT STICK"}</small><div className="stick" onPointerDown={e => { e.currentTarget.setPointerCapture(e.pointerId); move(e); }} onPointerMove={e => { if (e.buttons) move(e); }} onPointerUp={reset} onPointerCancel={reset}><span className="knob" style={{ transform }} /></div></div>;
}
