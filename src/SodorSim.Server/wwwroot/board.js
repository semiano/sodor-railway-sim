"use strict";
const $ = id => document.getElementById(id);
const canvas = document.querySelector("canvas"), ctx = canvas.getContext("2d");
const clock = seconds => new Date((28800 + seconds) * 1000).toISOString().slice(11, 19);
let world, state, previous, received, period, tickRate = 20, backoff = 500;
let busy = false;
async function pause(paused, token) {
  busy = $("pause").disabled = true;
  try {
    const headers = {"Content-Type":"application/json"};
    if (token) headers.Authorization = `Bearer ${token}`;
    const result = await fetch("/api/pause", {
      method:"POST", headers, redirect:"error", body:JSON.stringify({paused})
    });
    if (result.status === 401 && !token && ["localhost","127.0.0.1","[::1]"].includes(location.hostname)) {
      const dialog = $("auth");
      dialog.returnValue = "";
      dialog.showModal();
      dialog.onclose = () => {
        const value = $("credential").value;
        $("credential").value = "";
        if (dialog.returnValue === "apply") pause(paused, value);
      };
    } else if (!result.ok) throw new Error();
  } catch {
    alert("Pause control unavailable. Check server access.");
  } finally {
    busy = false;
  }
}
$("pause").onclick = () => pause(!state.paused);

function log(seconds, text) {
  const item = document.createElement("li"), time = document.createElement("time");
  time.textContent = clock(seconds);
  item.append(time, text);
  $("log").prepend(item);
  if ($("log").children.length > 100) $("log").lastChild.remove();
}

function row(title, value, detail) {
  const line = document.createElement("article");
  const tag = document.createElement("b"), info = document.createElement("span");
  tag.textContent = title;
  info.textContent = detail;
  line.append(tag, value, info);
  return line;
}

function update(frame) {
  const now = performance.now();
  previous = state;
  period = Math.max(1, Math.min(1000, now - received || 100));
  received = now;
  state = frame.data;
  $("status").textContent = state.paused ? "PAUSED" : "Connected";
  $("status").className = state.paused ? "" : "live";
  $("pause").textContent = state.paused ? "Resume" : "Pause";
  $("pause").disabled = busy;
  $("clock").textContent = clock(state.simTime);
  $("tick").textContent = `${state.timeScale}×   /   TICK ${frame.tick.toLocaleString()}`;
  const engines = state.vehicles.filter(v => v.id === v.consist);
  $("count").textContent = `${engines.length} ON LINE`;
  $("engines").replaceChildren(...engines.map(v => row(v.name,
    v.duty ? `${v.duty.name} → ${v.duty.target}` : "Changing jobs",
    v.speed > .01 ? `${(v.speed * 3.6).toFixed(1)} km/h` : `${v.idle.toFixed(0)} s stopped`)));
  $("queue").textContent = ["open","assigned","done"].map(s =>
    `${state.jobs.filter(j => j.status === s).length} ${s}`).join(" · ").toUpperCase();
  $("jobs").replaceChildren(...state.jobs.map(j => {
    const line = row(j.status, `${j.type} · ${j.from} → ${j.to}`, engines.find(v => v.id === j.engine)?.name || `P${j.priority}`);
    line.dataset.status = j.status;
    return line;
  }));
  $("stock").replaceChildren(...state.industries.map(s => row(s.id, "", `${s.stock} / ${s.capacity}`)));
  $("gates").textContent = state.crossings.map(c => `${c.id}: ${c.closed ? "closed" : "open"}`).join("   ·   ");
  if (!previous) for (const e of state.events) log(e.tick / tickRate, e.text);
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
  const t = Math.min(1,(now-received)/period);
  const node = id => world.route.nodes.find(n => n.id === id);
  const x = p => w * (.27 + .57 * p.x/14100);
  ctx.font = "600 13px Segoe UI, sans-serif";
  ctx.textAlign = "center";
  function line(a,b,y,color,width=3) {
    ctx.beginPath(); ctx.moveTo(a,y); ctx.lineTo(b,y);
    ctx.strokeStyle = color; ctx.lineWidth = width; ctx.stroke();
  }
  // Expand short freight districts into independent lanes at each terminus.
  const lanes = {
    main:[.27,.84,55], road:[.27,x(node("Toryreck"))/w,156],
    exchange:[.04,.215,45], yard:[.04,.215,105], wharf:[.04,.215,165], tramway:[.77,.96,165]
  };
  for (const d of world.schedule.districts) {
    const [a,b,y] = lanes[d.path], road = d.path === "road";
    const [left,right] = [node(d.stops[0]).x,node(d.stops.at(-1)).x].sort((m,n) => m-n);
    const project = u => w*(a+(b-a)*(u-left)/(right-left));
    line(w*a,w*b,y,road ? "#8cd5ff" : "#95b9b2");
    const path = world.schedule.paths[d.path];
    for (let i = 1; i < path.length; i++) {
      if (state.occupied.includes(`${path[i-1]}:${path[i]}`))
        line(project(node(path[i-1]).x),project(node(path[i]).x),y,"#ff946d",5);
    }
    for (const id of d.stops) {
      const px = project(node(id).x);
      ctx.fillStyle = "#fff9e9";
      ctx.fillRect(px-3,y-4,6,8);
      ctx.fillText(id.replace(/Bus$/, ""),px,y+20);
    }
    for (const v of state.vehicles.filter(v => d.wagons.includes(v.id) || v.id === d.engine)) {
      const start = previous?.vehicles.find(u => u.id === v.id)?.position.x ?? v.position.x;
      const px = project(start + (v.position.x - start)*t);
      const engine = v.id === d.engine;
      ctx.fillStyle = road ? "#8cd5ff" : engine ? "#ffcb65" : v.kind === "coach" ? "#6ee0c5" : "#c3affb";
      if (engine) ctx.fillText(v.name,Math.max(30,Math.min(w-30,px)),y-18);
      ctx.fillRect(px-5,engine ? y-13 : y-5,10,10);
    }
  }
  for (const c of state.crossings) {
    const px = x(node(c.id));
    ctx.fillStyle = c.closed ? "#ff946d" : "#6ee0c5";
    ctx.fillRect(px-1,81,2,51);
    ctx.fillText("×",px,148);
  }
}

function connect() {
  const socket = new WebSocket(`${location.protocol === "https:" ? "wss" : "ws"}://${location.host}/ws`);
  socket.onclose = () => {
    $("pause").disabled = true;
    $("status").className = "";
    $("status").textContent = "Reconnecting";
    setTimeout(connect, backoff);
    backoff = Math.min(15000, backoff*2);
  };
  socket.onmessage = ({data}) => {
    const frame = JSON.parse(data);
    if (frame.v !== 3) return socket.close();
    switch(frame.type) {
      case "hello": tickRate = frame.data.tickRate; break;
      case "world": world = frame.data; state = previous = null; $("log").replaceChildren(); break;
      case "event": if (state) log(frame.tick/tickRate, frame.data.text); break;
      case "snapshot": backoff = 500; update(frame); break;
    }
  };
}
connect();
requestAnimationFrame(draw);

async function control() {
  try {
    const desk = await (await fetch("/api/broadcast", {cache:"no-store"})).json();
    const layout = d => d.layout === "split" ? "SPLIT2" : d.layout.toUpperCase();
    $("plan").textContent = `${layout(desk.plan)}   /   ${desk.viewers} watching`;
    $("energy").value = desk.energy;
    $("budget").textContent = `$${desk.budget.spent.toFixed(4)} / $${desk.limit.toFixed(2)}`;
    $("director-cost").textContent = `$${desk.budget.director.toFixed(5)}`;
    $("writing-cost").textContent = `${desk.exchanges} / ${desk.spoken}`;
    $("pipeline").textContent = `${Math.round(100*desk.pipeline)}% ready · ${desk.rejects} repeats dropped`;
    $("speech-cost").textContent = `$${desk.budget.tts.toFixed(5)}`;
    $("focus").textContent = `On air: ${desk.plan.slots[0].target} · ${desk.plan.slots[0].reason}`;
    $("mode").textContent = desk.budget.reached ? "Voice budget reached" :
      !desk.configured ? "Captions only" : desk.viewers ? "AI voices" : "Voice standby";
    if ($("decisions").dataset.sequence === String(desk.plan.sequence)) return;
    $("decisions").dataset.sequence = desk.plan.sequence;
    $("decisions").replaceChildren(...desk.decisions.map(d => {
      const line = document.createElement("li");
      const tag = document.createElement("time");
      const badge = document.createElement("b");
      badge.className = d.source;
      badge.textContent = d.source === "ai" ? "AI" : d.source === "rules-repair" ? "RULES · REPAIR" : "RULES";
      tag.textContent = `#${d.sequence}  ${layout(d)}  ·  ${d.latencyMs} ms  ·  $${d.costUsd.toFixed(5)}`;
      const shots = document.createElement("p");
      shots.textContent = d.slots.map(s => `${s.target} · ${s.shot}`).join("  /  ");
      line.append(badge, tag, shots, `${d.tone} — ${d.rationale}`);
      return line;
    }));
  } catch { $("mode").textContent = "Desk offline"; }
  finally { setTimeout(control, 1500); }
}
control();
