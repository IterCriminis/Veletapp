// Une Stream Deck con Veletapp: recibe el estado cada segundo y lo pinta en las teclas.
"use strict";
let deck, app, state = null;
const EN = { "Sin Veletapp": "No Veletapp", "No existe": "Missing", "Sonido": "Sound", "Sin OBS": "No OBS", "Grabando": "Recording", "Grabar": "Record", "En directo": "Live", "Emitir": "Stream", "Repetición": "Replay", "Ratón": "Mouse",
  "Auriculares": "Headset", "Apagado": "Off", "cargando": "charging", "apagado": "off", "Gráfica": "Graphics", "Memoria": "Memory", "Temp. gráfica": "GPU temp.", "Suena": "Playing", "Nada": "Nothing" };
let english = true; const T = s => english && EN[s] || s;
const keys = new Map();                       // context -> { action, settings, shown }

function connectElgatoStreamDeckSocket(port, uuid, event, about) {
  try { english = JSON.parse(about).application.language !== "es"; } catch { }
  deck = new WebSocket("ws://127.0.0.1:" + port);
  deck.onopen = () => { deck.send(JSON.stringify({ event, uuid })); openApp(); };
  deck.onmessage = m => {
    const e = JSON.parse(m.data), k = keys.get(e.context);
    if (e.event === "willAppear") { keys.set(e.context, { action: e.action.split(".").pop(), settings: e.payload.settings || {}, shown: "" }); paint(e.context); }
    else if (e.event === "willDisappear") keys.delete(e.context);
    else if (e.event === "didReceiveSettings" && k) { k.settings = e.payload.settings || {}; k.shown = ""; paint(e.context); }
    else if (e.event === "keyDown" && k) press(e.context, k);
    else if (e.event === "propertyInspectorDidAppear" || e.event === "sendToPlugin") tell(e.action, e.context);
  };
}
window.connectElgatoStreamDeckSocket = connectElgatoStreamDeckSocket;

function tell(action, context) {
  send({ event: "sendToPropertyInspector", action, context, payload: state ? { devices: state.devices, sounds: state.sounds, scenes: state.obs ? state.obs.scenes : [], effects: state.effects, profiles: state.profiles, connected: true } : { connected: false } });
}
function openApp() {
  app = new WebSocket(`ws://127.0.0.1:${VELETAPP.port}/?clave=${VELETAPP.key}`);
  app.onmessage = m => { state = JSON.parse(m.data); for (const c of keys.keys()) paint(c); };
  app.onclose = () => { state = null; for (const c of keys.keys()) paint(c); setTimeout(openApp, 3000); };
}
const send = o => { if (deck && deck.readyState === 1) deck.send(JSON.stringify(o)); };

function press(context, k) {
  if (!state) return send({ event: "showAlert", context });
  const s = k.settings, order = {
    efecto: ["efecto", s.effect || "Ambilight"], perfil: ["perfil", s.profile || state.profiles[0]],
    brillo: ["brillo", s.dir || "+"], sonido: ["sonido", s.sound || ""], obs: ["obs", s.obs || "ToggleRecord"], bateria: ["abrir", "dispositivos"], pc: s.what === "cancion" ? ["spotify", "play"] : ["abrir", "inicio"] }[k.action];
  if (order) app.send(JSON.stringify({ orden: order[0], valor: order[1] }));
}

// ---- dibujo ------------------------------------------------------------------------------
const GREEN = "#2EBE6E", RED = "#E83A34", INK = "#F2F5F7", DIM = "#7E8B97", BG = "#11161C";
function paint(context) {
  const k = keys.get(context); if (!k) return;
  const c = document.createElement("canvas"); c.width = c.height = 144; const g = c.getContext("2d");
  g.fillStyle = BG; g.fillRect(0, 0, 144, 144); g.textAlign = "center";
  draw(g, k);
  const image = c.toDataURL("image/png");
  if (image !== k.shown) { k.shown = image; send({ event: "setImage", context, payload: { image, target: 0 } }); }
}
function text(g, t, y, size, color, weight = 600) {
  g.fillStyle = color; g.font = `${weight} ${size}px "Segoe UI"`;
  while (g.measureText(t).width > 132 && size > 14) g.font = `${weight} ${--size}px "Segoe UI"`;
  g.fillText(t, 72, y);
}
function peak(g, on) {                        // el icono de la aplicación en pequeño
  const shape = (color, pts) => { g.fillStyle = color; g.beginPath(); pts.forEach(p => g.lineTo(...p)); g.fill(); };
  g.save(); g.beginPath(); g.roundRect(38, 12, 68, 68, 15); g.clip();
  g.fillStyle = on ? RED : "#56616B"; g.fillRect(38, 12, 68, 68);
  shape(on ? "#0A422A" : "#20282F", [[38,52],[50,49],[60,41],[72,26],[100,40],[100,70],[38,76]]);
  g.fillStyle = on ? "#3FD080" : DIM; g.beginPath(); g.moveTo(71, 25); g.quadraticCurveTo(92, 28, 106, 36); g.lineTo(106, 80); g.lineTo(38, 80); g.lineTo(38, 76);
  g.quadraticCurveTo(90, 70, 89, 48); g.quadraticCurveTo(84, 34, 71, 25); g.fill(); g.restore();
}
function bar(g, v, color) {
  g.fillStyle = "#26303A"; g.fillRect(16, 118, 112, 10);
  g.fillStyle = color; g.fillRect(16, 118, 112 * Math.max(0, Math.min(1, v)), 10);
}
function draw(g, k) {
  const s = k.settings;
  if (!state) { peak(g, false); return text(g, T("Sin Veletapp"), 118, 20, DIM); }
  if (k.action === "efecto" || k.action === "perfil") {
    const list = k.action === "efecto" ? state.effects : state.profiles.map(p => ({ id: p, name: p }));
    const want = (k.action === "efecto" ? s.effect : s.profile) || list[0].id, it = list.find(x => x.id === want);
    const on = want === (k.action === "efecto" ? state.effect : state.profile);
    peak(g, on); text(g, it ? it.name : T("No existe"), 114, 24, on ? INK : DIM);
    if (on) { g.fillStyle = GREEN; g.fillRect(52, 126, 40, 6); }
  } else if (k.action === "sonido") {
    const want = s.sound || "", it = state.sounds.find(x => x.id === want), on = want === "" ? state.soundAuto : !state.soundAuto && state.sound === want, now = state.sounds.find(x => x.id === state.sound);
    text(g, T("Sonido"), 36, 22, DIM); text(g, it ? it.name : T("No existe"), 78, 26, on ? INK : DIM); if (want === "" && now) text(g, now.name, 106, 18, DIM); if (on) { g.fillStyle = GREEN; g.fillRect(52, 122, 40, 6); }
  } else if (k.action === "obs") {
    const o = s.obs || "ToggleRecord", rec = o === "ToggleRecord", live = o === "ToggleStream", on = state.obs && (rec ? state.obs.recording : live && state.obs.streaming);
    g.fillStyle = on ? RED : state.obs ? DIM : "#26303A"; g.beginPath(); g.arc(72, 58, 30, 0, 7); g.fill();
    text(g, !state.obs ? T("Sin OBS") : rec ? (on ? T("Grabando") : T("Grabar")) : live ? (on ? T("En directo") : T("Emitir")) : o.startsWith("escena:") ? o.slice(7) : T("Repetición"), 118, 22, state.obs ? INK : DIM);
  } else if (k.action === "brillo") {
    text(g, s.dir === "-" ? "–" : "+", 62, 72, INK, 400); text(g, state.brightness + " %", 102, 28, DIM); bar(g, state.brightness / 100, GREEN);
  } else if (k.action === "bateria") {
    const kind = s.device || "Raton", d = state.devices.find(x => x.id === kind);
    text(g, kind === "Raton" ? T("Ratón") : kind === "Auriculares" ? T("Auriculares") : d ? d.name : T("Apagado"), 36, 22, DIM);
    if (!d) return text(g, "—", 92, 48, DIM);
    text(g, d.text, 88, 44, d.online ? INK : DIM); bar(g, d.percent / 100, d.percent <= 20 ? RED : GREEN);
    if (d.charging) text(g, T("cargando"), 110, 16, GREEN); else if (!d.online) text(g, T("apagado"), 110, 16, DIM);
  } else if (s.what === "cancion") {
    const [who, ...song] = (state.song || "").split(" - "); text(g, state.song ? who : T("Suena"), 36, 20, DIM);
    if (!state.song) return text(g, T("Nada"), 86, 28, DIM);
    // El título en hasta tres líneas.
    g.font = '600 22px "Segoe UI"'; const lines = [""]; for (const w of song.join(" - ").split(" ")) { const l = lines[lines.length - 1], n = l ? l + " " + w : w; if (l && g.measureText(n).width > 130) lines.push(w); else lines[lines.length - 1] = n; }
    lines.slice(0, 3).forEach((l, i) => text(g, i === 2 && lines.length > 3 ? l + "…" : l, 68 + i * 28, 22, INK));
  } else {
    const [name, v, unit, top] = { gpu: [T("Gráfica"), state.pc.gpu, " %", 100], ram: [T("Memoria"), state.pc.ram, " %", 100], temp: [T("Temp. gráfica"), state.pc.temp, " °C", 100] }[s.what] || ["CPU", state.pc.cpu, " %", 100];
    text(g, name, 36, 22, DIM); text(g, v == null ? "—" : Math.round(v) + unit, 88, 42, INK); bar(g, (v || 0) / top, v > 80 ? RED : GREEN);
  }
}
