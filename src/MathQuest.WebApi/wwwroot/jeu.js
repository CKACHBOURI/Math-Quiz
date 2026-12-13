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
const companionStage = {}; // par aventure (code du monde) : étape où l'avatar est posé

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
  for (const key of Object.keys(companionStage)) delete companionStage[key];
  sessionStorage.setItem("mq-child", c.id);
  await openMap();
}

function updateHud() {
  $("hud-child").textContent = child ? `${avatars[child.avatarCode] || "⭐"} ${child.displayName}` : "";
  $("hud-xp").textContent = child ? `${child.totalExperience} XP` : "";
}

// ----- Carte des mondes -----

function starText(count, max = 3) {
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
  $("worlds").replaceChildren(...own.map((w, i) => renderWorld(w, result, i)));
  centerMaps();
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

function renderWorld(w, result, adventure = 0) {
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
  frame.append(renderIsland(w, result, adventure));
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
 * Trajet de l'avatar, d'après les codes d'étape du serveur (l'ordre affiché peut différer des numéros).
 * Sans étape d'origine jouable : première étape ouverte sans étoile, sinon la dernière ouverte.
 */
function journey(stages, origin, result) {
  let from = stages.findIndex((s) => s.code === origin && !s.locked);
  if (from < 0) {
    from = stages.findIndex((s) => !s.locked && s.bestStars === 0);
    if (from < 0) from = stages.findLastIndex((s) => !s.locked);
    return { from, to: from, jump: false };
  }
  if (!result || result.stars < 1) return { from, to: from, jump: false };
  const next = result.nextStageUnlocked && result.nextStageCode
    ? stages.findIndex((s) => s.code === result.nextStageCode && !s.locked)
    : -1;
  return { from, to: next < 0 ? from : next, jump: true };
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

// Décor de chaque aventure de la classe, dans l'ordre : l'île, puis l'archipel dans l'océan.
const decors = ["island", "ocean"];
const stageDecor = {}; // code d'étape → décor de son aventure
let currentDecor = "island"; // décor de la partie en cours

function renderIsland(w, result, adventure = 0) {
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
    badge.textContent = s.locked ? (s.lockReason === "premium" ? "Premium" : "Verrouillé") : `${s.bestStars} / 3`;
    badge.style.left = pin.style.left;
    badge.style.top = pin.style.top;
    island.append(pin, badge);
  });

  const { from, to, jump } = journey(stages, result ? lastStageCode : companionStage[w.code], result);
  if (from >= 0) {
    companionStage[w.code] = stages[to].code;
    island.dataset.focus = String(pinX[to]); // centrage de la carte sur téléphone
    island.append(companion(from, to, jump && !reducedMotion.matches));
  }
  return island;
}

/** Avatar posé sur l'étape « from » ; s'il saute, vol en parabole vers « to » puis petit rebond (comme dans Unity). */
function companion(from, to, jump) {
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
    hero.style.transform = `translateY(${-height}cqw)`;
    shadow.style.opacity = String(0.44 - Math.min(1, height / 7.3) * 0.32);
  }

  if (!jump) { pose(1, 0); return anchor; }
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
      if (bounce >= 1) { chime(); return; }
    }
    requestAnimationFrame(frame);
  }
  requestAnimationFrame(frame);
  return anchor;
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
    index = 0;
    show("view-play");
    $("stage-title").textContent = run.stageTitle;
    renderQuestion();
  } catch (e) {
    setMessage("map-message", e.message, true);
  }
}

function renderQuestion() {
  const q = run.questions[index];
  hintUsed = false;
  $("progress-bar").style.width = `${(index / run.questionCount) * 100}%`;
  $("progress-text").textContent = `Question ${index + 1} sur ${run.questionCount} · 2 essais par question`;
  $("question").textContent = q.question + (q.unit ? ` (en ${q.unit})` : "");
  $("feedback").hidden = true;
  $("next").hidden = true;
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
    const a = r.result.answer;
    const box = $("feedback");
    box.hidden = false;
    box.className = `feedback ${a.isCorrect ? "ok" : "ko"}`;
    const lines = [a.feedback];
    if (a.isCorrect && a.experienceEarned > 0) lines.push(`+${a.experienceEarned} XP`);
    if (!a.isCorrect && !r.questionFinished) lines.push("Tu as encore un essai !");
    if (a.correctAnswer && !a.isCorrect) lines.push(`La bonne réponse était : ${a.correctAnswer}`);
    if (a.explanation && r.questionFinished) lines.push(a.explanation);
    box.replaceChildren(...lines.map((t) => { const p = document.createElement("p"); p.textContent = t; return p; }));

    if (r.completion) {
      $("next").textContent = "Voir mon résultat";
      $("next").hidden = false;
      $("next").onclick = () => showResult(r.completion);
    } else if (r.questionFinished) {
      $("next").textContent = "Question suivante";
      $("next").hidden = false;
      $("next").onclick = () => { index += 1; renderQuestion(); };
    } else {
      setAnswering(true);
      $("answer").value = "";
      if (!$("answer-form").hidden) $("answer").focus();
    }
    if (!$("next").hidden) $("next").focus();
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
  const titles = ["Bien essayé !", "Stage réussi !", "Très beau parcours !", "Parfait !"];
  $("result-title").textContent = titles[c.stars];
  $("result-stars").replaceChildren(starText(c.stars));
  const parts = [`Score : ${c.scorePercent} %.`, `+${c.experienceEarned} XP gagnés pendant ce stage.`];
  if (c.newStars > 0) parts.push(`${c.newStars} nouvelle${c.newStars > 1 ? "s" : ""} étoile${c.newStars > 1 ? "s" : ""} : +${c.bonusExperience} XP de bonus !`);
  if (c.stars === 0) parts.push("Il faut 1 étoile (la moitié des points) pour ouvrir le stage suivant. Tu peux rejouer autant que tu veux.");
  else if (c.nextStageCode && !c.nextStageUnlocked) parts.push("Le stage suivant fait partie de l'abonnement Premium.");
  $("result-text").textContent = parts.join(" ");
  // Retour à la carte : l'avatar saute vers l'étape suivante si elle vient de s'ouvrir.
  $("next-stage").hidden = !c.nextStageUnlocked;
  $("next-stage").onclick = () => openMap(c);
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
