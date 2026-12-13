"use strict";

// Prototype web du parcours en stages. Toute la logique (questions, essais, étoiles, verrous) est décidée par le serveur.
// Les jetons sont gardés en sessionStorage : ils disparaissent à la fermeture de l'onglet.
const api = "/api/v1";
const $ = (id) => document.getElementById(id);
const views = ["view-auth", "view-children", "view-map", "view-play", "view-result"];
const avatars = { renard: "🦊", hibou: "🦉", tortue: "🐢", dragon: "🐉" };
const documentsVersion = "2026-12";

let tokens = JSON.parse(sessionStorage.getItem("mq-tokens") || "null");
let child = null;      // profil enfant choisi
let run = null;        // partie en cours
let index = 0;         // question affichée
let hintUsed = false;
let lastStageCode = null;
let lastCompletion = null; // bilan de la dernière partie : fait sauter l'avatar au retour sur la carte

// La partie et le bilan s'ouvrent en popup par-dessus la carte, qui reste visible derrière (et inerte).
const popups = ["view-play", "view-result"];

function show(view) {
  const popup = popups.includes(view);
  for (const v of views) $(v).hidden = !(v === view || (popup && v === "view-map"));
  $("view-map").inert = popup;
  document.body.classList.toggle("has-popup", popup);
  document.body.classList.toggle("on-auth", view === "view-auth"); // page de connexion aux couleurs de l'île
  // Les popups prennent le style du décor de l'aventure jouée (île, océan…).
  if (popup) document.body.dataset.decor = currentDecor; else delete document.body.dataset.decor;
  $("hud").hidden = !tokens;
}

function setMessage(id, text, isError = false) {
  $(id).textContent = text;
  $(id).classList.toggle("error", isError);
}

async function call(path, { method = "GET", body, auth = true, retry = true } = {}) {
  const headers = {};
  if (body !== undefined) headers["Content-Type"] = "application/json";
  if (auth && tokens) headers.Authorization = `Bearer ${tokens.accessToken}`;
  const response = await fetch(`${api}${path}`, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
  if (response.status === 401 && auth && retry && tokens && await refresh()) return call(path, { method, body, auth, retry: false });
  if (!response.ok) {
    let detail = response.statusText;
    try { const p = await response.json(); detail = p.detail || p.title || detail; } catch { /* corps non JSON */ }
    const error = new Error(detail);
    error.status = response.status;
    throw error;
  }
  return response.status === 204 ? null : response.json();
}

function saveTokens(value) {
  tokens = value;
  if (value) sessionStorage.setItem("mq-tokens", JSON.stringify(value));
  else sessionStorage.removeItem("mq-tokens");
}

async function refresh() {
  try {
    saveTokens(await call("/account/refresh", { method: "POST", body: { refreshToken: tokens.refreshToken }, auth: false }));
    return true;
  } catch {
    saveTokens(null);
    show("view-auth");
    return false;
  }
}

// ----- Connexion / inscription -----

async function login(event) {
  event.preventDefault();
  try {
    saveTokens(await call("/account/login", { method: "POST", auth: false, body: { email: $("email").value, password: $("password").value } }));
    $("password").value = "";
    await openChildren();
  } catch (e) {
    setMessage("auth-message", e.status === 401
      ? "Connexion impossible : identifiants incorrects, e-mail pas encore confirmé, ou compte bloqué quelques minutes."
      : e.message, true);
  }
}

async function register() {
  if ($("consents").hidden) {
    $("consents").hidden = false;
    setMessage("auth-message", "Coche la case ci-dessus puis clique de nouveau sur « Créer un compte ».");
    return;
  }

  if (!$("c-all").checked) {
    setMessage("auth-message", "La case doit être cochée pour créer le compte.", true);
    return;
  }

  try {
    await call("/account/register", {
      method: "POST", auth: false,
      body: {
        email: $("email").value, password: $("password").value,
        acceptTermsOfService: true, acceptPrivacyPolicy: true, consentChildDataProcessing: true, confirmParentalAuthority: true,
        documentsVersion,
      },
    });
    setMessage("auth-message", "Compte demandé. Ouvre le lien de confirmation reçu par e-mail (en développement : dossier dev-mail), puis connecte-toi. "
      + "Avec le profil « sans confirmation d'e-mail », tu peux te connecter tout de suite.");
  } catch (e) {
    setMessage("auth-message", e.message, true);
  }
}

function logout() {
  saveTokens(null);
  child = null;
  sessionStorage.removeItem("mq-child");
  show("view-auth");
}

// ----- Profils enfants -----

async function openChildren() {
  show("view-children");
  setMessage("children-message", "");
  const [children, account, levels] = await Promise.all([call("/children"), call("/account"), call("/school-levels", { auth: false })]);
  $("child-level").replaceChildren(...levels.map((l) => new Option(l.name, l.code)));
  $("children").replaceChildren(...children.map((c) => {
    const b = document.createElement("button");
    b.type = "button";
    b.className = "child";
    b.innerHTML = `<span class="avatar" aria-hidden="true"></span><strong></strong><br><small></small>`;
    b.querySelector(".avatar").textContent = avatars[c.avatarCode] || "⭐";
    b.querySelector("strong").textContent = c.displayName;
    b.querySelector("small").textContent = `${c.schoolLevel} · ${c.totalExperience} XP`;
    b.addEventListener("click", () => chooseChild(c));
    return b;
  }));
  $("new-child").open = children.length === 0;
  $("plan").textContent = `Offre ${account.plan === "Premium" ? "Premium : tous les stages sont ouverts" : "gratuite : les premiers stages de chaque monde sont ouverts"} · ${account.childProfileCount}/${account.maxChildProfiles} profils.`;
  $("simulate-purchase").hidden = account.plan === "Premium";
}

async function createChild(event) {
  event.preventDefault();
  try {
    const c = await call("/children", {
      method: "POST",
      body: { displayName: $("child-name").value.trim(), schoolLevel: $("child-level").value, avatarCode: $("child-avatar").value },
    });
    $("child-name").value = "";
    await chooseChild(c);
  } catch (e) {
    setMessage("children-message", e.message, true);
  }
}

async function simulatePurchase() {
  try {
    const tx = `web-${Date.now()}`;
    await call("/subscription/purchases", { method: "POST", body: { store: "GooglePlay", productId: "mathquest.premium.monthly", purchaseToken: `sim:${tx}:30` } });
    await openChildren();
    setMessage("children-message", "Abonnement simulé actif pour 30 jours (environnement de développement uniquement).");
  } catch (e) {
    setMessage("children-message", `Simulation indisponible : ${e.message}`, true);
  }
}

async function chooseChild(c) {
  child = c;
  sessionStorage.setItem("mq-child", c.id);
  await openMap();
}

function updateHud() {
  $("hud-child").textContent = child ? `${avatars[child.avatarCode] || "⭐"} ${child.displayName}` : "";
  $("hud-xp").textContent = child ? `${child.totalExperience} XP` : "";
}

// ----- Carte des mondes -----

function starText(count, max = 5) {
  const span = document.createElement("span");
  span.className = "stars";
  span.setAttribute("aria-label", `${count} étoile${count > 1 ? "s" : ""} sur ${max}`);
  span.innerHTML = "★".repeat(count) + `<span class="off">${"★".repeat(max - count)}</span>`;
  return span;
}

/**
 * Ouvre la carte. Avec le bilan d'une partie (result), l'avatar part de l'étape jouée et saute vers l'étape suivante
 * si elle vient de s'ouvrir.
 */
async function openMap(result = null) {
  show("view-map");
  updateHud();
  setMessage("map-message", "");
  $("worlds").replaceChildren();
  const profile = child;
  const worlds = await call(`/children/${profile.id}/worlds`);
  if (child !== profile) return;
  const own = worlds.filter(w => w.schoolLevel === profile.schoolLevel);
  if (!own.length) setMessage("map-message", "Aucun parcours disponible pour cette classe. Recharge le profil.");
  const current = currentAdventure(own);
  $("worlds").replaceChildren(...own.map((w, i) => renderWorld(w, result, i, w.code === current)));
  centerMaps();
  // Au retour d'une partie, on montre l'aventure où l'avatar va se poser (utile quand il passe à l'aventure suivante).
  if (result) document.querySelector(".island.current")?.scrollIntoView({ block: "center", behavior: reducedMotion.matches ? "auto" : "smooth" });
}

/**
 * Sur un écran étroit (téléphone en portrait), la carte défile au doigt : on la centre sur l'étape où l'avatar
 * va se poser, sans animation pour ne pas faire glisser la page à l'ouverture.
 */
function centerMaps() {
  for (const frame of document.querySelectorAll(".island-scroll")) {
    const island = frame.firstElementChild;
    const focus = Number(island.dataset.focus);
    if (!Number.isFinite(focus) || island.clientWidth <= frame.clientWidth) continue;
    frame.style.scrollBehavior = "auto";
    frame.scrollLeft = (focus / 100) * island.clientWidth - frame.clientWidth / 2;
    frame.style.scrollBehavior = "";
  }
}

function renderWorld(w, result, adventure = 0, isCurrent = false) {
  const article = document.createElement("article");
  article.className = `world theme-${w.theme}${w.isRecommended ? " recommended" : ""}`;
  const header = document.createElement("header");
  const title = document.createElement("h3");
  title.textContent = w.title;
  const badge = document.createElement("span");
  badge.className = "badge";
  badge.textContent = `${w.schoolLevel} · ★ ${w.earnedStars}/${w.maxStars}${w.isRecommended ? " · ta classe" : ""}`;
  header.append(title, badge);
  const description = document.createElement("p");
  description.textContent = w.description || "";
  const path = document.createElement("div");
  path.className = "path";
  path.append(...w.stages.map(renderStage));
  const frame = document.createElement("div");
  frame.className = "island-scroll";
  frame.append(renderIsland(w, result, adventure, isCurrent));
  article.append(header, description, frame, path);
  return article;
}

// ----- Île et compagnon (repris du client Unity) -----

// Position des repères d'étape sur l'image de l'île, en % de sa largeur et de sa hauteur.
const pinX = [23, 34, 45, 55, 65, 54, 72, 82];
const pinY = [73, 68, 64, 59, 52, 40, 37, 27];
// Planche 2 × 2 des compagnons : renard, hibou / tortue, dragon.
const avatarTiles = { renard: "0% 0%", hibou: "100% 0%", tortue: "0% 100%", dragon: "100% 100%" };
const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)");

/**
 * Prochaine étape jouable d'une aventure : la première étape ouverte encore sans étoile ; si toutes les étapes
 * ouvertes ont des étoiles, la dernière ouverte. -1 si aucune n'est ouverte.
 */
function nextPlayable(stages) {
  const open = stages.findIndex((s) => !s.locked && s.bestStars === 0);
  return open >= 0 ? open : stages.findLastIndex((s) => !s.locked);
}

/**
 * Aventure en cours : la première aventure ouverte dont le défi final (dernière étape) n'a pas encore d'étoile ;
 * si toutes sont finies, la dernière ouverte. L'avatar ne se pose que sur celle-ci.
 */
function currentAdventure(worlds) {
  const open = worlds.filter((w) => !w.locked);
  const unfinished = open.find((w) => !(w.stages.at(-1)?.bestStars > 0));
  return (unfinished ?? open.at(-1))?.code ?? null;
}

/**
 * Trajet de l'avatar : il va toujours se poser tout seul sur la prochaine étape jouable.
 * Au retour d'une partie de cette aventure, il saute depuis l'étape jouée ; s'il arrive d'une aventure
 * qui vient d'être terminée, il fait un bond sur place pour se montrer.
 */
function journey(stages, result) {
  const to = nextPlayable(stages);
  if (to < 0) return null;
  if (!result) return { from: to, to, jump: false };
  const from = stages.findIndex((s) => s.code === lastStageCode);
  if (from < 0) return { from: to, to, jump: true };
  return { from, to, jump: from !== to || result.stars > 0 };
}

/** Héros au pied de l'île, à la place du renard du décor : le compagnon choisi par l'enfant et son pseudo. */
function renderHero() {
  const hero = document.createElement("div");
  hero.className = "hero";
  hero.setAttribute("aria-hidden", "true");
  const glow = document.createElement("div");
  glow.className = "hero-glow";
  const sprite = document.createElement("div");
  sprite.className = "hero-sprite";
  sprite.style.backgroundPosition = avatarTiles[child?.avatarCode] || avatarTiles.renard;
  const name = document.createElement("div");
  name.className = "hero-name";
  name.textContent = child?.displayName || "";
  hero.append(glow, sprite, name);
  return hero;
}

// Décor de chaque aventure de la classe, dans l'ordre : l'île, l'océan, la montagne (vers le sommet), le désert (vers le puits).
const decors = ["island", "ocean", "mountain", "desert"];
const stageDecor = {}; // code d'étape → décor de son aventure
let currentDecor = "island"; // décor de la partie en cours

function renderIsland(w, result, adventure = 0, isCurrent = false) {
  const island = document.createElement("div");
  const decor = decors[Math.min(adventure, decors.length - 1)];
  for (const s of w.stages) stageDecor[s.code] = decor;
  island.className = `island decor-${decor}${w.locked ? " locked" : ""}`;
  island.append(renderHero());
  if (w.locked) {
    const veil = document.createElement("p");
    veil.className = "island-veil";
    veil.textContent = "🔒 Termine le défi de l'aventure précédente pour ouvrir celle-ci.";
    island.append(veil);
  }
  const stages = w.stages.slice(0, pinX.length);
  const firstOpen = stages.findIndex((s) => !s.locked && s.bestStars === 0);
  stages.forEach((s, i) => {
    const pin = document.createElement("button");
    pin.type = "button";
    pin.className = `pin ${s.locked ? "locked" : s.bestStars > 0 ? "done" : "open"}${i === firstOpen ? " next" : ""}`;
    pin.textContent = String(i + 1);
    pin.title = s.title;
    pin.setAttribute("aria-label", `Étape ${i + 1} : ${s.title}`);
    pin.style.left = `${pinX[i]}%`;
    pin.style.top = `${pinY[i]}%`;
    pin.disabled = s.locked;
    if (!s.locked) pin.addEventListener("click", () => startStage(s.code));
    const badge = document.createElement("span");
    badge.className = "pin-badge";
    badge.textContent = s.locked ? (s.lockReason === "premium" ? "Premium" : "Verrouillé") : `${s.bestStars} / 5`;
    badge.style.left = pin.style.left;
    badge.style.top = pin.style.top;
    island.append(pin, badge);
  });

  const trip = isCurrent ? journey(stages, result) : null;
  if (trip) {
    island.dataset.focus = String(pinX[trip.to]); // centrage de la carte sur téléphone
    island.classList.add("current");
    island.append(companion(trip.from, trip.to, trip.jump && !reducedMotion.matches, result ? moodOf(result) : null));
  }
  return island;
}

/** Avatar posé sur l'étape « from » ; s'il saute, vol en parabole vers « to » puis petit rebond (comme dans Unity). */
/**
 * Réaction de l'avatar au résultat de la partie qui vient de se terminer, d'après les étoiles obtenues :
 * pirouette et feu d'étoiles pour un sans-faute, saut joyeux, saut simple, ou encouragement sans saut.
 */
function moodOf(result) {
  const max = result.maxStars || 5;
  const stars = result.stars ?? 0;
  if (stars >= max) return { level: "perfect", text: "Parfait !", sparks: 16, spin: true };
  if (stars >= Math.ceil(max * 0.6)) return { level: "great", text: "Super !", sparks: 9, spin: false };
  if (stars >= 1) return { level: "ok", text: "Bien joué !", sparks: 4, spin: false };
  return { level: "retry", text: "Courage, on réessaie ?", sparks: 0, spin: false };
}

/** Bulle au-dessus de l'avatar et, sauf si l'appareil demande moins d'animations, étincelles et hochement de tête. */
function celebrate(anchor, hero, mood) {
  const bubble = document.createElement("div");
  bubble.className = `mood-bubble mood-${mood.level}`;
  bubble.textContent = mood.text;
  anchor.append(bubble);
  setTimeout(() => bubble.classList.add("leaving"), 2600);
  setTimeout(() => bubble.remove(), 3100);
  if (reducedMotion.matches) return;
  if (mood.level === "retry") {
    hero.classList.add("shake");
    setTimeout(() => hero.classList.remove("shake"), 900);
    return;
  }
  const colors = mood.level === "perfect" ? ["#ffd54a", "#ff6b5a", "#4fc3f7", "#7bd389", "#ffffff"] : ["#ffd54a", "#fff3b0"];
  for (let i = 0; i < mood.sparks; i++) {
    const spark = document.createElement("span");
    spark.className = "spark-burst";
    spark.textContent = i % 3 === 0 || mood.level !== "perfect" ? "★" : "●";
    const angle = (i / mood.sparks) * Math.PI * 2 + Math.random() * 0.4;
    const distance = 4 + Math.random() * (mood.level === "perfect" ? 6 : 3.5);
    spark.style.setProperty("--dx", `${Math.cos(angle) * distance}cqw`);
    spark.style.setProperty("--dy", `${Math.sin(angle) * distance - 3}cqw`);
    spark.style.color = colors[i % colors.length];
    spark.style.animationDelay = `${Math.random() * 120}ms`;
    anchor.append(spark);
    setTimeout(() => spark.remove(), 1600);
  }
  if (mood.level === "perfect") fanfare();
}

function companion(from, to, jump, mood = null) {
  const anchor = document.createElement("div");
  anchor.className = "companion-anchor";
  anchor.setAttribute("aria-hidden", "true");
  const shadow = document.createElement("div");
  shadow.className = "landing-shadow";
  const hero = document.createElement("div");
  hero.className = "companion";
  hero.style.backgroundPosition = avatarTiles[child?.avatarCode] || avatarTiles.renard;
  anchor.append(shadow, hero);

  const lerp = (a, b, t) => a + (b - a) * t;
  // Décalages en cqw (largeur de l'île) : l'avatar se place à côté du repère pour laisser voir son numéro et son score.
  function pose(t, height) {
    anchor.style.left = `${lerp(pinX[from], pinX[to], t)}%`;
    anchor.style.top = `${lerp(pinY[from], pinY[to], t)}%`;
    const dx = lerp(from === 3 ? 4 : -4, to === 3 ? 4 : -4, t);
    const rise = lerp(from === 7 ? 0 : -1, to === 7 ? 0 : -1, t);
    anchor.style.transform = `translate(${dx}cqw, ${rise}cqw)`;
    // Sans-faute : une pirouette complète pendant le vol.
    const spin = mood?.spin && t > 0 && t < 1 ? ` rotate(${t * 360}deg)` : "";
    hero.style.transform = `translateY(${-height}cqw)${spin}`;
    shadow.style.opacity = String(0.44 - Math.min(1, height / 7.3) * 0.32);
  }

  if (!jump) {
    pose(1, 0);
    if (mood) setTimeout(() => { if (anchor.isConnected) celebrate(anchor, hero, mood); }, 450);
    return anchor;
  }
  pose(0, 0);
  const launch = performance.now() + 470;
  const duration = from === to ? 520 : 760;
  const peak = from === to ? 4.2 : 7.6;
  function frame(now) {
    if (!anchor.isConnected && now > launch) return; // carte quittée entre-temps
    const elapsed = now - launch;
    if (elapsed >= 0) {
      const t = Math.min(1, elapsed / duration);
      const bounce = Math.min(1, Math.max(0, (elapsed - duration) / 190));
      pose(t, 4 * peak * t * (1 - t) + 2.9 * bounce * (1 - bounce));
      if (bounce >= 1) {
        chime();
        if (mood) celebrate(anchor, hero, mood);
        return;
      }
    }
    requestAnimationFrame(frame);
  }
  requestAnimationFrame(frame);
  return anchor;
}

/** Petite mélodie montante pour un sans-faute (synthétisée, aucun fichier audio). */
function fanfare() {
  try {
    const AudioContext = window.AudioContext || window.webkitAudioContext;
    chime.context ??= new AudioContext();
    const ctx = chime.context;
    [523, 659, 784, 1047].forEach((frequency, i) => {
      const start = ctx.currentTime + 0.12 + i * 0.11;
      const osc = ctx.createOscillator();
      const gain = ctx.createGain();
      osc.frequency.value = frequency;
      gain.gain.setValueAtTime(0.1, start);
      gain.gain.exponentialRampToValueAtTime(0.001, start + 0.3);
      osc.connect(gain).connect(ctx.destination);
      osc.start(start);
      osc.stop(start + 0.3);
    });
  } catch { /* son facultatif */ }
}

/** Petit son d'atterrissage synthétisé (aucun fichier audio). */
function chime() {
  try {
    const AudioContext = window.AudioContext || window.webkitAudioContext;
    chime.context ??= new AudioContext();
    const ctx = chime.context;
    const osc = ctx.createOscillator();
    const gain = ctx.createGain();
    osc.frequency.value = 660;
    gain.gain.setValueAtTime(0.12, ctx.currentTime);
    gain.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + 0.25);
    osc.connect(gain).connect(ctx.destination);
    osc.start();
    osc.stop(ctx.currentTime + 0.25);
  } catch { /* son facultatif */ }
}

function renderStage(s) {
  const b = document.createElement("button");
  b.type = "button";
  b.className = `stage${s.isChallenge ? " challenge" : ""}`;
  const name = document.createElement("span");
  name.className = "name";
  name.textContent = `${s.locked ? "🔒" : s.isChallenge ? "🏆" : "▶"} ${s.title}`;
  const info = document.createElement("span");
  info.className = "info";
  info.textContent = s.lockReason === "premium" ? "Avec l'abonnement Premium"
    : s.lockReason === "previous-world" ? "Termine d'abord l'aventure précédente"
    : s.lockReason === "previous-stage" ? "Gagne une étoile au stage précédent"
    : `${s.questionCount} questions${s.completedCount ? ` · joué ${s.completedCount} fois` : ""}`;
  b.append(name, starText(s.bestStars), info);
  b.disabled = s.locked;
  b.setAttribute("aria-label", `${s.title}, ${info.textContent}, ${s.bestStars} étoiles sur 3`);
  if (!s.locked) b.addEventListener("click", () => startStage(s.code));
  return b;
}

// ----- Partie -----

async function startStage(code) {
  currentDecor = stageDecor[code] || "island";
  try {
    run = await call(`/children/${child.id}/stages/${encodeURIComponent(code)}/runs`, { method: "POST" });
    lastStageCode = code;
    given = [];
    index = 0;
    show("view-play");
    $("stage-title").textContent = run.stageTitle;
    renderQuestion();
  } catch (e) {
    setMessage("map-message", e.message, true);
  }
}

// Mode évaluation (ADR-0017) : une seule réponse par question, aucune correction pendant la partie.
// Les réponses données sont gardées ici (dans la page seulement) pour les montrer dans le bilan final.
let given = [];

function questionText(q) {
  return q.question + (q.unit ? ` (en ${q.unit})` : "");
}

function renderQuestion() {
  const q = run.questions[index];
  hintUsed = false;
  $("progress-bar").style.width = `${(index / run.questionCount) * 100}%`;
  $("progress-text").textContent = `Question ${index + 1} sur ${run.questionCount} · une seule réponse, la correction est à la fin`;
  $("question").textContent = questionText(q);
  $("feedback").hidden = true;
  $("hint").hidden = true;
  $("hint").textContent = q.hint || "";
  $("hint-button").hidden = !q.hint;
  const isChoice = q.presentation !== "Input" && q.choices.length > 0;
  $("answer-form").hidden = isChoice;
  $("choices").replaceChildren(...(isChoice ? q.choices.map((c) => {
    const b = document.createElement("button");
    b.type = "button";
    b.textContent = c;
    b.addEventListener("click", () => answer(c));
    return b;
  }) : []));
  setAnswering(true);
  $("answer").value = "";
  if (!isChoice) $("answer").focus();
}

function setAnswering(enabled) {
  for (const b of $("choices").querySelectorAll("button")) b.disabled = !enabled;
  $("answer-form").querySelectorAll("input, button").forEach((e) => { e.disabled = !enabled; });
}

async function answer(value) {
  if (!value.trim()) return;
  setAnswering(false);
  try {
    const r = await call(`/children/${child.id}/stage-runs/${run.runId}/answers`, {
      method: "POST", body: { questionIndex: index, answer: value, hintUsed },
    });
    child.totalExperience = r.result.totalExperience;
    updateHud();
    given[index] = value.trim();
    // Pas de « Bravo » ni de correction ici : on passe directement à la question suivante, ou au bilan.
    if (r.completion) {
      showResult(r.completion);
    } else {
      index += 1;
      renderQuestion();
    }
  } catch (e) {
    setAnswering(true);
    showPlayError(e.message);
  }
}

function showPlayError(message) {
  const box = $("feedback");
  box.hidden = false;
  box.className = "feedback error";
  box.textContent = message;
}

function showResult(c) {
  lastCompletion = c;
  show("view-result");
  $("progress-bar").style.width = "100%";
  const max = c.maxStars || 5;
  const titles = ["Continue de t'entraîner !", "C'est un bon début !", "Pas mal du tout !", "Bien joué !", "Très beau parcours !", "Parfait !"];
  $("result-title").textContent = titles[Math.min(c.stars, titles.length - 1)];
  $("result-stars").replaceChildren(starText(c.stars, max));
  const count = run?.questionCount ?? c.review?.length ?? 0;
  const parts = [`${c.correctCount} bonne${c.correctCount > 1 ? "s" : ""} réponse${c.correctCount > 1 ? "s" : ""} sur ${count} (${c.scorePercent} %).`,
    `+${c.experienceEarned} XP gagnés pendant ce stage.`];
  if (c.newStars > 0) parts.push(`${c.newStars} nouvelle${c.newStars > 1 ? "s" : ""} étoile${c.newStars > 1 ? "s" : ""} : +${c.bonusExperience} XP de bonus !`);
  if (c.stars === 0) parts.push("Il faut au moins 1 étoile pour ouvrir le stage suivant. Tu peux rejouer autant que tu veux.");
  else if (c.nextStageCode && !c.nextStageUnlocked) parts.push("Le stage suivant fait partie de l'abonnement Premium.");
  $("result-text").textContent = parts.join(" ");
  renderReview(c.review || []);
  // Retour à la carte : l'avatar saute vers l'étape suivante si elle vient de s'ouvrir.
  $("next-stage").hidden = !c.nextStageUnlocked;
  $("next-stage").onclick = () => openMap(c);
}

/** Bilan question par question : la réponse de l'enfant, juste ou fausse, le message et la correction. */
function renderReview(items) {
  $("result-review").replaceChildren(...items.map((item) => {
    const li = document.createElement("li");
    li.className = item.isCorrect ? "ok" : "ko";
    const q = run?.questions[item.questionIndex];
    const lines = [
      ["review-question", `${item.isCorrect ? "✔" : "✘"} ${q ? questionText(q) : `Question ${item.questionIndex + 1}`}`],
      ["review-answer", `Ta réponse : ${given[item.questionIndex] ?? "—"}`],
      ["review-feedback", item.feedback],
    ];
    if (!item.isCorrect) lines.push(["review-correct", `Bonne réponse : ${item.correctAnswer}`]);
    if (item.explanation) lines.push(["review-explanation", item.explanation]);
    li.append(...lines.filter(([, text]) => text).map(([cls, text]) => {
      const p = document.createElement("p");
      p.className = cls;
      p.textContent = text;
      return p;
    }));
    return li;
  }));
}

// ----- Démarrage -----

// Téléphone tourné : la carte change de taille, on la recentre sur l'étape en cours.
window.matchMedia("(orientation: portrait)").addEventListener("change", () => requestAnimationFrame(centerMaps));
$("login-form").addEventListener("submit", login);
$("register-button").addEventListener("click", register);
$("logout").addEventListener("click", logout);
$("child-form").addEventListener("submit", createChild);
$("simulate-purchase").addEventListener("click", simulatePurchase);
$("change-child").addEventListener("click", () => openChildren().catch((e) => setMessage("children-message", e.message, true)));
$("quit").addEventListener("click", () => openMap());
$("back-map").addEventListener("click", () => openMap(lastCompletion));
$("replay").addEventListener("click", () => startStage(lastStageCode));
$("hint-button").addEventListener("click", () => { $("hint").hidden = false; hintUsed = true; });
$("answer-form").addEventListener("submit", (event) => { event.preventDefault(); answer($("answer").value); });

(async () => {
  if (!tokens) { show("view-auth"); return; }
  try {
    const savedChild = sessionStorage.getItem("mq-child");
    if (savedChild) {
      child = await call(`/children/${savedChild}`);
      await openMap();
    } else {
      await openChildren();
    }
  } catch {
    logout();
  }
})();
