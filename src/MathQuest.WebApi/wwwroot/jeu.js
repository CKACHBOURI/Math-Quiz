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

function show(view) {
  for (const v of views) $(v).hidden = v !== view;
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

function starText(count, max = 3) {
  const span = document.createElement("span");
  span.className = "stars";
  span.setAttribute("aria-label", `${count} étoile${count > 1 ? "s" : ""} sur ${max}`);
  span.innerHTML = "★".repeat(count) + `<span class="off">${"★".repeat(max - count)}</span>`;
  return span;
}

async function openMap() {
  show("view-map");
  updateHud();
  setMessage("map-message", "");
  const worlds = await call(`/children/${child.id}/worlds`);
  $("worlds").replaceChildren(...worlds.map(renderWorld));
  const recommended = document.querySelector(".world.recommended");
  if (recommended) recommended.scrollIntoView({ block: "nearest" });
}

function renderWorld(w) {
  const article = document.createElement("article");
  article.className = `world theme-${w.theme}${w.isRecommended ? " recommended" : ""}`;
  const header = document.createElement("header");
  const title = document.createElement("h3");
  title.textContent = `${w.order}. ${w.title}`;
  const badge = document.createElement("span");
  badge.className = "badge";
  badge.textContent = `${w.schoolLevel} · ★ ${w.earnedStars}/${w.maxStars}${w.isRecommended ? " · ta classe" : ""}`;
  header.append(title, badge);
  const description = document.createElement("p");
  description.textContent = w.description || "";
  const path = document.createElement("div");
  path.className = "path";
  path.append(...w.stages.map(renderStage));
  article.append(header, description, path);
  return article;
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
  $("next-stage").hidden = !c.nextStageUnlocked;
  $("next-stage").onclick = () => startStage(c.nextStageCode);
}

// ----- Démarrage -----

$("login-form").addEventListener("submit", login);
$("register-button").addEventListener("click", register);
$("logout").addEventListener("click", logout);
$("child-form").addEventListener("submit", createChild);
$("simulate-purchase").addEventListener("click", simulatePurchase);
$("change-child").addEventListener("click", () => openChildren().catch((e) => setMessage("children-message", e.message, true)));
$("quit").addEventListener("click", () => openMap());
$("back-map").addEventListener("click", () => openMap());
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
