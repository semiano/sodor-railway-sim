"use strict";
const $ = id => document.getElementById(id);
const canvas = document.querySelector("canvas"), ctx = canvas.getContext("2d");
const clock = seconds => new Date((28800 + seconds) * 1000).toISOString().slice(11, 19);
let world, state, previous, received, period, tickRate = 20, backoff = 500;

function log(seconds, text) {
  const item = document.createElement("li"), time = document.createElement("time");
  time.textContent = clock(seconds);
  item.append(time, text);
  $("log").prepend(item);
  if ($("log").children.length > 100) $("log").lastChild.remove();
}

function update(frame) {
  const now = performance.now();
  previous = state;
  period = Math.max(1, Math.min(1000, now - received || 100));
  received = now;
  state = frame.data;
  $("status").textContent = "Connected";
  $("status").className = "live";
  $("clock").textContent = clock(state.simTime);
  $("tick").textContent = `${state.timeScale}×   /   TICK ${frame.tick.toLocaleString()}`;
  const engines = state.vehicles.filter(v => v.steam);
  $("count").textContent = `${engines.length} ON LINE`;
  $("engines").replaceChildren(...engines.map(v => {
    const article = document.createElement("article");
    const duty = v.duty;
    article.innerHTML = `<h3></h3><p></p><dl><dt>Speed</dt><dd></dd><dt>Pressure</dt><dd></dd><dt>Lateness</dt><dd></dd></dl>`;
    article.querySelector("h3").textContent = v.name;
    article.querySelector("p").textContent = duty ? `${duty.name} · ${duty.action} → ${duty.target}` : "Stabled";
    const fields = article.querySelectorAll("dd");
    fields[0].textContent = `${(v.speed * 3.6).toFixed(1)} km/h`;
    fields[1].textContent = `${Math.round(v.steam.pressure / 1000)} kPa`;
    fields[2].textContent = `${Math.round(duty?.lateness || 0)} s`;
    return article;
  }));
  if (!previous) {
    if (state.lastMessage) log(state.simTime, state.lastMessage);
    log(state.simTime, state.thought);
  }
}

function draw(now) {
  requestAnimationFrame(draw);
  if (!world || !state) return;
  const w = canvas.clientWidth, h = canvas.clientHeight, ratio = devicePixelRatio;
  if (canvas.width !== Math.round(w*ratio) || canvas.height !== Math.round(h*ratio)) {
    canvas.width = Math.round(w*ratio);
    canvas.height = Math.round(h*ratio);
  }
  ctx.setTransform(ratio,0,0,ratio,0,0);
  ctx.clearRect(0,0,w,h);
  const nodes = world.route.nodes;
  const xs = nodes.map(p => p.x), zs = nodes.map(p => p.z);
  const x = p => 66 + (w-132)*(p.x-Math.min(...xs))/(Math.max(...xs)-Math.min(...xs) || 1);
  const y = p => 85 + (h-155)*(p.z-Math.min(...zs))/(Math.max(...zs)-Math.min(...zs) || 1);
  ctx.lineWidth = 1;
  ctx.strokeStyle = "#ffffff0d";
  ctx.beginPath();
  for(let i=0;i<w;i+=32) { ctx.moveTo(i,0); ctx.lineTo(i,h); }
  for(let i=0;i<h;i+=32) { ctx.moveTo(0,i); ctx.lineTo(w,i); }
  ctx.stroke();
  ctx.lineCap = "round";
  for (const occupied of [false,true]) for (const block of world.blocks) {
    if (state.occupied.includes(block.id) !== occupied) continue;
    ctx.beginPath();
    for (const p of block.points) ctx.lineTo(x(p),y(p));
    ctx.strokeStyle = occupied ? "#ff946d" : "#95b9b2";
    ctx.lineWidth = occupied ? 7 : 4;
    ctx.stroke();
  }
  ctx.textAlign = "center";
  ctx.font = "600 15px Segoe UI, sans-serif";
  for (const p of nodes.filter(n => n.station)) {
    ctx.beginPath();
    ctx.arc(x(p),y(p),7,0,Math.PI*2);
    ctx.fillStyle = "#153b3d"; ctx.fill();
    ctx.strokeStyle = "#fff9e9"; ctx.lineWidth = 3; ctx.stroke();
    ctx.fillStyle = "#fff9e9";
    ctx.fillText(p.id,x(p),y(p)+32);
  }
  const t = Math.min(1,(now-received)/period);
  const vehicles = state.vehicles.map(v => {
    const a = previous?.vehicles.find(u => u.id === v.id)?.position || v.position;
    return { v, x:x(a)+(x(v.position)-x(a))*t, y:y(a)+(y(v.position)-y(a))*t };
  }).sort((a,b) => a.x-b.x);
  // Keep adjacent vehicles legible even when a coach spans only one map pixel.
  let last = -Infinity;
  for (const p of vehicles) {
    const dx = Math.max(last+14,p.x-14);
    last = dx;
    ctx.beginPath(); ctx.moveTo(p.x,p.y-9); ctx.lineTo(dx,p.y-26);
    ctx.strokeStyle = "#c1d8cf"; ctx.lineWidth = 1; ctx.stroke();
    ctx.fillStyle = p.v.steam ? "#ffcb65" : world.schedule.coaches.includes(p.v.id) ? "#6ee0c5" : "#c3affb";
    ctx.fillRect(dx-6,p.y-38,12,12);
    if (p.v.steam) ctx.fillText(p.v.name,dx,p.y-47);
  }
}

async function connect() {
  function retry() {
    $("status").className = "";
    $("status").textContent = "Reconnecting";
    setTimeout(connect, backoff);
    backoff = Math.min(15000, backoff*2);
  }
  try {
    const response = await fetch("/api/world", {cache:"no-store"});
    const map = await response.json();
    if (map.v !== 1) throw new Error("Unsupported protocol");
    world = map.data;
    state = previous = null;
    const socket = new WebSocket(`${location.protocol === "https:" ? "wss" : "ws"}://${location.host}/ws`);
    socket.onclose = retry;
    socket.onmessage = ({data}) => {
      const frame = JSON.parse(data);
      if (frame.v !== 1) return socket.close();
      switch(frame.type) {
        case "hello": tickRate = frame.data.tickRate; break;
        case "world": world = frame.data; break;
        case "event": log(frame.tick/tickRate, frame.data.text); break;
        case "snapshot": backoff = 500; update(frame); break;
      }
    };
  } catch { retry(); }
}
connect();
requestAnimationFrame(draw);
