import { useEffect, useRef, useState } from "react";

type Mode = "Keyboard" | "Mouse" | "Gamepad";
const keys = ["1","2","3","4","5","6","7","8","9","0","q","w","e","r","t","y","u","i","o","p","a","s","d","f","g","h","j","k","l","Shift","z","x","c","v","b","n","m","Backspace","Ctrl","Alt","Space","Enter","ArrowLeft","ArrowDown","ArrowUp","ArrowRight"];

export default function App() {
  const [mode, setMode] = useState<Mode>("Keyboard");
  const [code, setCode] = useState("");
  const [status, setStatus] = useState("Not connected");
  const [gamepadAvailable, setGamepadAvailable] = useState(false);
  const socket = useRef<WebSocket | null>(null);
  const connected = status === "Connected";
  const send = (message: object) => { if (socket.current?.readyState === WebSocket.OPEN) socket.current.send(JSON.stringify(message)); };

  useEffect(() => () => socket.current?.close(), []);
  function connect() {
    const scheme = location.protocol === "https:" ? "wss:" : "ws:";
    const ws = new WebSocket(scheme + "//" + location.host + "/ws");
    socket.current = ws;
    setStatus("Connecting…");
    ws.onopen = () => ws.send(JSON.stringify({ type: "pair", code }));
    ws.onmessage = (event) => {
      const result = JSON.parse(event.data);
      if (result.type === "paired") { setStatus("Connected"); setGamepadAvailable(result.gamepad === true); }
      if (result.type === "error") setStatus(result.message || "Connection denied");
    };
    ws.onclose = () => setStatus("Disconnected");
    ws.onerror = () => setStatus("Connection failed");
  }
  function pulseKey(key: string) {
    send({ type: "key", action: "down", key });
    window.setTimeout(() => send({ type: "key", action: "up", key }), 90);
  }

  return <main className="shell">
    <header><div><small>LOCAL CONTROL</small><h1>PhoneController</h1></div><span className={connected ? "pill online" : "pill"}>{status}</span></header>
    {!connected && <section className="pair card"><h2>Pair this device</h2><p>Enter the code from the desktop host. Approve the request on the PC.</p><input value={code} onChange={e => setCode(e.target.value.replace(/\D/g, "").slice(0,6))} placeholder="Six-digit code" inputMode="numeric"/><button className="primary" onClick={connect} disabled={code.length !== 6}>Connect</button></section>}
    {connected && <>
      <nav>{(["Keyboard","Mouse","Gamepad"] as Mode[]).map(item => <button className={mode === item ? "selected" : ""} key={item} onClick={() => setMode(item)}>{item}</button>)}</nav>
      {mode === "Keyboard" && <section className="keyboard">{keys.map(key => <button key={key} onClick={() => pulseKey(key)}>{key === "Space" ? "Space" : key.replace("Arrow", "")}</button>)}</section>}
      {mode === "Mouse" && <MousePad send={send} />}
      {mode === "Gamepad" && <section><p className="driver-note">{gamepadAvailable ? "Virtual controller ready" : "Install ViGEmBus on the desktop to enable gamepad output."}</p><PadControls send={send} /></section>}
      <button className="disconnect" onClick={() => socket.current?.close()}>Disconnect</button>
    </>}
    <footer>Same Wi-Fi only · Keep the desktop host running</footer>
  </main>;
}

function MousePad({ send }: { send: (message: object) => void }) {
  const last = useRef<{x:number;y:number}|null>(null);
  return <section><div className="mouse" onPointerDown={e => { e.currentTarget.setPointerCapture(e.pointerId); last.current={x:e.clientX,y:e.clientY}; }} onPointerMove={e => { if (!last.current) return; const dx=e.clientX-last.current.x,dy=e.clientY-last.current.y; last.current={x:e.clientX,y:e.clientY}; send({type:"mouse",action:"move",dx,dy}); }} onPointerUp={() => {last.current=null;}} /><div className="clicks"><button onClick={() => send({type:"mouse",action:"click",button:"left"})}>Left click</button><button onClick={() => send({type:"mouse",action:"click",button:"right"})}>Right click</button></div></section>;
}

type PadState = { leftX: number; leftY: number; rightX: number; rightY: number; buttons: string[] };
function PadControls({ send }: { send: (message: object) => void }) {
  const state = useRef<PadState>({ leftX: 0, leftY: 0, rightX: 0, rightY: 0, buttons: [] });
  function update(change: Partial<PadState>) { state.current = { ...state.current, ...change }; send({ type: "gamepad", ...state.current }); }
  function button(name: string, down: boolean) {
    const buttons = new Set(state.current.buttons);
    if (down) buttons.add(name); else buttons.delete(name);
    update({ buttons: Array.from(buttons) });
  }
  return <div className="pad"><Joystick side="left" update={update} /><div className="faces">{["Y","X","B","A","LB","RB","Back","Start"].map(name => <button key={name} onPointerDown={e => { e.currentTarget.setPointerCapture(e.pointerId); button(name,true); }} onPointerUp={() => button(name,false)} onPointerCancel={() => button(name,false)}>{name}</button>)}</div><Joystick side="right" update={update} /></div>;
}

function Joystick({ side, update }: { side: "left" | "right"; update: (change: Partial<PadState>) => void }) {
  const [axis, setAxis] = useState({ x: 0, y: 0 });
  function move(event: React.PointerEvent<HTMLDivElement>) {
    const rect = event.currentTarget.getBoundingClientRect();
    const radius = rect.width * 0.38;
    let x = (event.clientX - rect.left - rect.width / 2) / radius;
    let y = (rect.top + rect.height / 2 - event.clientY) / radius;
    const length = Math.hypot(x,y); if (length > 1) { x /= length; y /= length; }
    setAxis({x,y}); update(side === "left" ? {leftX:x,leftY:y} : {rightX:x,rightY:y});
  }
  function reset() { setAxis({x:0,y:0}); update(side === "left" ? {leftX:0,leftY:0} : {rightX:0,rightY:0}); }
  const transform = "translate(calc(-50% + " + (axis.x * 36) + "px), calc(-50% - " + (axis.y * 36) + "px))";
  return <div className="stick" onPointerDown={e => { e.currentTarget.setPointerCapture(e.pointerId); move(e); }} onPointerMove={e => { if (e.buttons) move(e); }} onPointerUp={reset} onPointerCancel={reset}><span className="knob" style={{transform}} /></div>;
}
