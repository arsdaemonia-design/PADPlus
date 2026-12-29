const quieto = matchMedia("(prefers-reduced-motion: reduce)");
const $ = (s) => document.querySelector(s), $$ = (s) => [...document.querySelectorAll(s)];

// Same rules as PAD+: MapToXbox360Input, CenterSticks and ProcessGenericDirectInput in PADPlus/Joycon.cs.
const RANGO = 1920; // 0x780, the range the app uses to show the dead zone as a percentage
const barra = $("#v"), dedo = new Set(), fisico = new Set(), palancas = [[0, 0], [0, 0]];
let ab = false, xy = false, drift = true, tocado = false, conMando = false, ultimo = "", tipo = "switch";
const NOMBRE = { SHOULDER_2: "ZL", SHOULDER_1: "L", SHOULDER2_1: "R", SHOULDER2_2: "ZR", MINUS: "−", PLUS: "+", CAPTURE: "Capture", HOME: "Home", DPAD_UP: "▲", DPAD_DOWN: "▼", DPAD_LEFT: "◄", DPAD_RIGHT: "►" };
// PAD+ reads DirectInput buttons 1 to 4 as Y, B, A and X.
const NOMBRE_DI = { ...NOMBRE, Y: "1", B: "2", A: "3", X: "4", SHOULDER_1: "L1", SHOULDER2_1: "R1", SHOULDER_2: "L2", SHOULDER2_2: "R2", MINUS: "Select", PLUS: "Start" };
const salidaDe = () => ({
  a: ab ? "A" : "B", b: ab ? "B" : "A", y: xy ? "Y" : "X", x: xy ? "X" : "Y",
  up: "DPAD_UP", down: "DPAD_DOWN", left: "DPAD_LEFT", right: "DPAD_RIGHT",
  back: "MINUS", start: "PLUS", guide: "HOME", lb: "SHOULDER_1", rb: "SHOULDER2_1", lt: "SHOULDER_2", rt: "SHOULDER2_2",
});
const XBOX = { up: "▲", down: "▼", left: "◄", right: "►", back: "Back", start: "Start", guide: "Home" };
const es = () => document.documentElement.lang === "es";

function centra([x, y], dz) { return Math.hypot(x, y) * RANGO < dz ? [0, 0] : [x, y]; }
const signo = (n) => (n > 0 ? "+" : n < 0 ? "-" : "") + Math.abs(n).toFixed(2);

function pinta(ms) {
  const pulsados = new Set([...dedo, ...fisico]), mapa = salidaDe(), dz = +barra.value;
  $$(".z").forEach((z) => z.classList.toggle("on", pulsados.has(z.dataset.b)));
  $$(".p").forEach((p) => p.classList.toggle("on", pulsados.has(mapa[p.dataset.o])));
  $$(".g").forEach((g) => g.setAttribute("width", pulsados.has(mapa[g.dataset.g]) ? 178 : 0));
  let quietos = true;
  palancas.forEach((p, i) => {
    let crudo = p;
    // Simulated wear: the left stick rests off-centre and trembles.
    if (drift && i === 0) crudo = [p[0] + .135 + Math.sin(ms / 310) * .012, p[1] + .1 + Math.cos(ms / 230) * .012];
    crudo = crudo.map((n) => Math.max(-1, Math.min(1, n)));
    const fuera = centra(crudo, dz), cx = i ? 295 : 105;
    if (i === 0 && (fuera[0] || fuera[1])) quietos = false;
    const pon = (s, [x, y]) => { const e = $(`[data-${s}="${i}"]`); e.setAttribute("cx", cx + x * 70); e.setAttribute("cy", 82 - y * 70); };
    pon("c", crudo); pon("u", fuera);
    $(`[data-n="${i}"]`).textContent = `Out: ${signo(fuera[0])}, ${signo(fuera[1])}`;
    $$(`[data-s="${i}"]`).forEach((s) => s.setAttribute("transform", `translate(${p[0] * 34} ${-p[1] * 34})`));
  });
  $$(".zm").forEach((z) => z.setAttribute("r", Math.min(.5, dz / RANGO) * 70));
  $(".vida").classList.toggle("baja-vida", drift && !quietos);
  barra.style.setProperty("--v", dz / 7 + "%");
  $("#zm").textContent = `${dz} (${Math.floor(dz * 100 / RANGO)}%)`;
  const pista = conMando ? (es() ? "Tu mando está conectado: suelta los sticks y mira si se mueven solos" : "Your controller is connected: let go of the sticks and see if they move on their own")
    : !drift ? (es() ? "Zona muerta de los sticks" : "Stick dead zone")
    : quietos ? (es() ? "Drift frenado: el juego ya no lo nota" : "Drift stopped: the game no longer notices it")
    : (es() ? "El stick se mueve solo. Sube la zona muerta para frenarlo" : "The stick moves on its own. Raise the dead zone to stop it");
  if ($("#pista").textContent !== pista) $("#pista").textContent = pista;
}
function explica(b) {
  const x = Object.entries(salidaDe()).find(([, s]) => s === b)?.[0], di = tipo === "directinput", n = `${di ? "DirectInput" : "Switch"} ${(di ? NOMBRE_DI : NOMBRE)[b] ?? b}`;
  ultimo = b;
  $("#lee").textContent = x ? `${n}  →  Xbox ${XBOX[x] ?? x.toUpperCase()}`
    : es() ? `${n}  →  sin botón en Xbox` : `${n}  →  no Xbox button`;
}
const alCambiarIdioma = () => ultimo ? explica(ultimo) : $("#lee").textContent = es() ? "Pulsa el mando" : "Press the controller";
const toca = () => { if (!tocado) { tocado = true; dedo.clear(); } };

$$(".z").forEach((z) => {
  const b = z.dataset.b, baja = () => { toca(); dedo.add(b); explica(b); }, suelta = () => dedo.delete(b);
  z.addEventListener("pointerdown", (e) => { e.preventDefault(); z.setPointerCapture(e.pointerId); baja(); });
  for (const f of ["pointerup", "pointercancel", "blur"]) z.addEventListener(f, suelta);
  z.addEventListener("keydown", (e) => { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); baja(); } });
  z.addEventListener("keyup", suelta);
});
$$(".s").forEach((s) => {
  const i = +s.dataset.s, lienzo = s.ownerSVGElement;
  const mueve = (e) => {
    const p = new DOMPoint(e.clientX, e.clientY).matrixTransform(lienzo.getScreenCTM().inverse());
    let x = (p.x - s.dataset.x) / 110, y = (s.dataset.y - p.y) / 110; const r = Math.max(1, Math.hypot(x, y));
    palancas[i] = [x / r, y / r];
    const f = centra(palancas[i], +barra.value);
    ultimo = ""; $("#lee").textContent = `Stick ${i ? "R" : "L"}  →  ${signo(f[0])}, ${signo(f[1])}`;
  };
  s.addEventListener("pointerdown", (e) => { e.preventDefault(); toca(); s.setPointerCapture(e.pointerId); s.classList.add("on"); mueve(e); });
  s.addEventListener("pointermove", (e) => { if (s.classList.contains("on")) mueve(e); });
  for (const f of ["pointerup", "pointercancel"]) s.addEventListener(f, () => { s.classList.remove("on"); palancas[i] = [0, 0]; });
});
function cambiaTipo(t) {
  tipo = t;
  $$("[data-mando]").forEach((m) => m.toggleAttribute("hidden", m.dataset.mando !== t));
  $$("[data-tipo]").forEach((b) => b.setAttribute("aria-pressed", b.dataset.tipo === t));
}
$$("[data-tipo]").forEach((b) => b.addEventListener("click", () => { toca(); cambiaTipo(b.dataset.tipo); explica(ultimo || "B"); }));
const alterna = (id, f) => $(id).addEventListener("click", (e) => { e.currentTarget.setAttribute("aria-pressed", f()); if (ultimo) explica(ultimo); });
alterna("#ab", () => (ab = !ab)); alterna("#xy", () => (xy = !xy)); alterna("#drift", () => (drift = !drift));

// The visitor's own controller, by position: the browser numbers the bottom button 0.
const ORDEN = ["B", "A", "Y", "X", "SHOULDER_1", "SHOULDER2_1", "SHOULDER_2", "SHOULDER2_2", "MINUS", "PLUS", , , "DPAD_UP", "DPAD_DOWN", "DPAD_LEFT", "DPAD_RIGHT", "HOME", "CAPTURE"];
function leeMando() {
  const m = [...(navigator.getGamepads?.() ?? [])].find((g) => g?.connected);
  if (!m) { if (conMando) { conMando = false; fisico.clear(); palancas[0] = [0, 0]; palancas[1] = [0, 0]; } return; }
  if (!conMando) { conMando = true; toca(); if (drift) $("#drift").click(); }
  ORDEN.forEach((b, i) => {
    if (!m.buttons[i]?.pressed) fisico.delete(b);
    else if (!fisico.has(b)) { fisico.add(b); explica(b); }
  });
  [0, 1].forEach((i) => { if (!$(`.s.on[data-s="${i}"]`)) palancas[i] = [m.axes[i * 2] ?? 0, -(m.axes[i * 2 + 1] ?? 0)]; });
}
// It plays on its own until someone touches it.
const MUESTRA = ["B", "A", "X", "Y", "DPAD_UP", "SHOULDER2_2", "PLUS", "SHOULDER_1"];
let turno = 0;
setInterval(() => {
  if (tocado || quieto.matches || document.hidden) return;
  dedo.clear();
  const b = MUESTRA[turno % MUESTRA.length];
  if (turno && turno % MUESTRA.length === 0) cambiaTipo(tipo === "switch" ? "directinput" : "switch");
  turno++;
  dedo.add(b); explica(b);
  setTimeout(() => { if (!tocado) dedo.delete(b); }, 800);
}, 1400);
(function ciclo(ms = 0) { leeMando(); pinta(quieto.matches ? 0 : ms); requestAnimationFrame(ciclo); })();

// Language: Spanish or English, remembered between visits.
const raiz = document.documentElement;
function idioma(x) {
  raiz.lang = x;
  document.title = document.body.dataset[x];
  try { localStorage.setItem("idioma", x); } catch {}
  alCambiarIdioma();
}
let guardado; try { guardado = localStorage.getItem("idioma"); } catch {}
idioma(guardado || (navigator.language.startsWith("es") ? "es" : "en"));
document.querySelector(".idioma").addEventListener("click", () => idioma(raiz.lang === "es" ? "en" : "es"));

// Floating pixels.
const lienzo = document.getElementById("pixeles"), c = lienzo.getContext("2d");
const puntos = Array.from({ length: innerWidth < 821 ? 16 : 46 }, (_, i) => ({ x: Math.random(), y: Math.random(), t: 2 + Math.random() * 5, v: .004 + Math.random() * .012, a: .15 + Math.random() * .4, k: ["#5ce1e5", "#d847ee", "#dfe7ee"][i % 3] }));
function dibuja(ms) {
  c.clearRect(0, 0, lienzo.width, lienzo.height);
  for (const p of puntos) {
    c.globalAlpha = p.a; c.fillStyle = p.k;
    c.fillRect(p.x * lienzo.width, (((p.y - ms / 1000 * p.v) % 1) + 1) % 1 * lienzo.height, p.t, p.t);
  }
}
function mide() { lienzo.width = innerWidth; lienzo.height = innerHeight; dibuja(performance.now()); }
addEventListener("resize", mide); mide();
(function cuadro(ms) { if (!quieto.matches && ms) dibuja(ms); requestAnimationFrame(cuadro); })();
