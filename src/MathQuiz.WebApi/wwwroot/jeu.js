"use strict";

// Prototype web du parcours en stages. Toute la logique (questions, essais, étoiles, verrous) est décidée par le serveur.
// Les jetons sont gardés en sessionStorage : ils disparaissent à la fermeture de l'onglet.
const api = `${document.querySelector('meta[name="mathquiz-server"]')?.content ?? ""}/api/v1`;
// Application Android (Capacitor, ADR-0026) : pas de vente ici tant que l'achat Google Play n'est pas branché.
const inApp = Boolean(window.Capacitor?.isNativePlatform?.());
document.documentElement.classList.toggle("in-app", inApp);
const $ = (id) => document.getElementById(id);
const views = ["view-auth", "view-children", "view-map", "view-stage", "view-play", "view-result", "view-ad", "view-parent"];
const avatars = { renard: "🦊", hibou: "🦉", tortue: "🐢", dragon: "🐉", invite: "🐧" };
const documentsVersion = "2026-12";

let tokens = JSON.parse(sessionStorage.getItem("mq-tokens") || "null");
// Mode invité : jeton secret de la session (gardé le temps de l'onglet) et classe choisie. Aucune donnée personnelle.
let guest = JSON.parse(sessionStorage.getItem("mq-guest") || "null");
// Sauvegarde de la progression invité, gardée sur l'appareil entre deux visites (ADR-0019). Elle est chiffrée et signée
// par le serveur : la page la garde et la renvoie telle quelle, sans pouvoir la lire ni la modifier.
const guestSaveKey = "mq-guest-save";
let child = null;      // profil enfant choisi (ou profil affiché pour l'invité)
let run = null;        // partie en cours
let index = 0;         // question affichée
let hintUsed = false;
let lastStageCode = null;
let lastCompletion = null; // bilan de la dernière partie : fait sauter l'avatar au retour sur la carte

// La fenêtre d'étape, la partie et le bilan s'ouvrent en popup par-dessus la carte, qui reste visible derrière (et inerte).
const popups = ["view-stage", "view-play", "view-result", "view-ad", "view-parent"];

function show(view) {
  const popup = popups.includes(view);
  for (const v of views) $(v).hidden = !(v === view || (popup && v === "view-map"));
  $("view-map").inert = popup;
  document.body.classList.toggle("has-popup", popup);
  document.body.classList.toggle("on-auth", view === "view-auth"); // page de connexion aux couleurs de l'île
  document.body.classList.toggle("on-map", view === "view-map" || popup); // sur téléphone : carte en plein écran
  // Les popups prennent le style du décor de l'aventure jouée (île, océan…).
  if (popup) document.body.dataset.decor = currentDecor; else delete document.body.dataset.decor;
  $("hud").hidden = !tokens && !guest;
  $("logout").textContent = guest ? "Quitter" : "Se déconnecter";
  $("change-child").hidden = Boolean(guest);
}

function setMessage(id, text, isError = false) {
  $(id).textContent = text;
  $(id).classList.toggle("error", isError);
}

async function call(path, { method = "GET", body, auth = true, retry = true } = {}) {
  const headers = {};
  if (body !== undefined) headers["Content-Type"] = "application/json";
  if (auth && tokens) headers.Authorization = `Bearer ${tokens.accessToken}`;
  if (auth && guest) headers["X-Guest-Session"] = guest.token;
  const response = await fetch(`${api}${path}`, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) })
    .catch(() => { throw new Error("Connexion impossible. Vérifie Internet."); });
  if (response.status === 401 && auth && guest) {
    // Session invité effacée (inactivité, redémarrage du serveur) : retour à l'accueil, où la sauvegarde permet de reprendre.
    endGuest(false);
    setMessage("auth-message", readGuestSave() ? "" : "La partie a expiré.", true);
  }
  if (response.status === 401 && auth && retry && tokens && await refresh()) return call(path, { method, body, auth, retry: false });
  if (!response.ok) {
    let detail = response.statusText;
    try { const p = await response.json(); detail = p.detail || p.title || detail; } catch { /* corps non JSON */ }
    if (response.status === 429) detail = "Attends une minute, puis réessaie.";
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
    guest = null; // un parent qui se connecte quitte le mode invité de cet onglet
    child = null;
    updateHud(); // la barre du joueur ne garde pas l'invité
    sessionStorage.removeItem("mq-guest");
    $("password").value = "";
    await openChildren();
  } catch (e) {
    setMessage("auth-message", e.status === 401
      ? "E-mail ou mot de passe incorrect, ou e-mail pas encore confirmé."
      : e.message, true);
  }
}

async function register() {
  if ($("consents").hidden) {
    $("consents").hidden = false;
    $("password-rule").hidden = false;
    return;
  }

  if (!$("c-all").checked) {
    setMessage("auth-message", "Cochez la case pour créer le compte.", true);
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
    setMessage("auth-message", "Ouvrez le lien de confirmation reçu par e-mail, puis connectez-vous.");
  } catch (e) {
    setMessage("auth-message", e.message, true);
  }
}

function logout() {
  if (guest) { endGuest(true); return; }
  saveTokens(null);
  child = null;
  sessionStorage.removeItem("mq-child");
  show("view-auth");
}

// ----- Mode invité -----

/** Chemin des routes de jeu du joueur courant : session invité ou profil enfant. */
function playerPath() {
  return guest ? "/guest" : `/children/${child.id}`;
}

function guestProfile(g) {
  // Avatar propre au mode invité (manchot à bonnet), différent des quatre compagnons qu'un enfant peut choisir.
  return { id: null, displayName: "Invité", avatarCode: "invite", schoolLevel: g.schoolLevel, totalExperience: g.totalExperience };
}

function readGuestSave() {
  try {
    const saved = JSON.parse(localStorage.getItem(guestSaveKey) || "null");
    return saved && typeof saved.save === "string" && typeof saved.schoolLevel === "string" ? saved : null;
  } catch {
    return null;
  }
}

/** Demande au serveur la sauvegarde à jour de la session invité et la garde sur l'appareil. */
async function storeGuestSave() {
  if (!guest) return;
  try {
    const saved = await call("/guest/save");
    localStorage.setItem(guestSaveKey, JSON.stringify(saved));
    updateGuestBox();
  } catch { /* sauvegarde facultative : la partie continue */ }
}

function forgetGuestSave() {
  localStorage.removeItem(guestSaveKey);
  updateGuestBox();
}

/** Accueil : avec une sauvegarde, la classe sauvegardée est proposée et le bouton devient « Reprendre ma partie ». */
function updateGuestBox() {
  const saved = readGuestSave();
  const resume = Boolean(saved) && $("guest-level").value === saved.schoolLevel;
  $("guest-button").textContent = resume ? "Reprendre ma partie" : "Jouer en invité";
  $("guest-forget").hidden = !saved;
}

async function startGuest() {
  try {
    const schoolLevel = $("guest-level").value;
    const saved = readGuestSave();
    const body = { schoolLevel, save: saved?.schoolLevel === schoolLevel ? saved.save : null };
    const session = await call("/guest/sessions", { method: "POST", auth: false, body });
    saveTokens(null);
    guest = session;
    sessionStorage.setItem("mq-guest", JSON.stringify(session));
    child = guestProfile(session);
    setMessage("auth-message", "");
    await openMap(null, { whole: true });
    storeGuestSave(); // nouvelle sauvegarde (la précédente a été reprise, ou une autre classe a été choisie)
  } catch (e) {
    setMessage("auth-message", e.message, true);
  }
}

/** Quitte le mode invité ; avec notifyServer, la session est aussi effacée tout de suite côté serveur. */
function endGuest(notifyServer) {
  const ending = guest;
  guest = null;
  child = null;
  sessionStorage.removeItem("mq-guest");
  updateHud();
  if (notifyServer && ending) {
    fetch(`${api}/guest/session`, { method: "DELETE", headers: { "X-Guest-Session": ending.token } }).catch(() => { /* expirée de toute façon */ });
  }
  show("view-auth");
}

let levelsRetry = 0;

async function loadGuestLevels() {
  try {
    const levels = await call("/school-levels", { auth: false });
    $("guest-level").replaceChildren(...levels.map((l) => new Option(l.name, l.code)));
    const saved = readGuestSave();
    if (saved && levels.some((l) => l.code === saved.schoolLevel)) $("guest-level").value = saved.schoolLevel;
    $("guest-button").disabled = false;
    if (levelsRetry) setMessage("auth-message", "");
    levelsRetry = 0;
    updateGuestBox();
  } catch (e) {
    // Serveur injoignable (téléphone sans Internet…) : on le dit, et on réessaie tout seul.
    $("guest-button").disabled = true;
    setMessage("auth-message", e.message, true);
    clearTimeout(levelsRetry);
    levelsRetry = setTimeout(loadGuestLevels, 5000);
  }
}

// ----- Profils enfants -----

const planNames = { Free: "Gratuit", Solo: "Solo", Family: "Famille" };

async function openChildren() {
  show("view-children");
  setMessage("children-message", "");
  const [children, account, levels] = await Promise.all([call("/children"), call("/account"), call("/school-levels", { auth: false })]);
  $("child-level").replaceChildren(...levels.map((l) => new Option(l.name, l.code)));
  // Partie invité sauvegardée sur cet appareil : sa classe est proposée pour le nouveau profil, qui la reprendra.
  const saved = readGuestSave();
  if (saved && levels.some((l) => l.code === saved.schoolLevel)) $("child-level").value = saved.schoolLevel;
  $("child-import").checked = false; // un nouveau profil commence au début, sauf si le parent choisit de reprendre
  updateImportBox();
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
  $("new-child").open = children.length === 0 || (Boolean(saved) && account.childProfileCount < account.maxChildProfiles);
  $("plan").textContent = `${planNames[account.plan]} · ${account.childProfileCount}/${account.maxChildProfiles} profil${account.maxChildProfiles > 1 ? "s" : ""}`;
  $("simulate-purchase").hidden = account.plan !== "Free";
  // Compte gratuit : les deux formules. Solo pris sur le site : passage à Famille (une formule de boutique se change là-bas).
  const canUpgrade = account.plan === "Solo" && account.subscription?.store === "Web";
  $("plan-offer").hidden = inApp || (account.plan !== "Free" && !canUpgrade);
  if (!$("plan-offer").hidden) renderWebPlans("children", canUpgrade ? account.maxChildProfiles : 0);
}

/** Case « Reprendre la partie invité » : visible avec une sauvegarde, utilisable seulement pour la même classe. */
// Résumé de la partie invité sauvegardée (lu par le serveur, la sauvegarde étant chiffrée) : clé = sauvegarde.
const guestPreviews = new Map();

/**
 * Case « Reprendre la partie invité » (ADR-0020) : visible avec une sauvegarde, décochée par défaut (le profil commence à
 * l'étape 1 de la première aventure), avec le détail de ce qui serait repris. Utilisable seulement pour la même classe.
 */
async function updateImportBox() {
  const saved = readGuestSave();
  $("child-import-box").hidden = !saved;
  if (!saved) return;
  if (!guestPreviews.has(saved.save)) {
    guestPreviews.set(saved.save, await call("/guest/save/preview", { method: "POST", auth: false, body: { save: saved.save } }).catch(() => null));
  }

  const preview = guestPreviews.get(saved.save);
  if (!preview || readGuestSave()?.save !== saved.save) {
    $("child-import-box").hidden = true;
    $("child-import").checked = false;
    return;
  }

  const level = [...$("child-level").options].find((o) => o.value === preview.schoolLevel)?.text || preview.schoolLevel;
  const sameLevel = $("child-level").value === preview.schoolLevel;
  $("child-import").disabled = !sameLevel;
  if (!sameLevel) $("child-import").checked = false;
  const plural = (n, word) => `${n} ${word}${n > 1 ? "s" : ""}`;
  const summary = `${plural(preview.stages, "étape")}, ${plural(preview.stars, "étoile")}, ${preview.totalExperience} XP`;
  $("child-import-text").textContent = sameLevel
    ? `Reprendre la partie invité (${summary})`
    : `Partie invité à reprendre en ${level} (${summary})`;
}

async function createChild(event) {
  event.preventDefault();
  try {
    const c = await call("/children", {
      method: "POST",
      body: { displayName: $("child-name").value.trim(), schoolLevel: $("child-level").value, avatarCode: $("child-avatar").value },
    });
    $("child-name").value = "";
    const saved = readGuestSave();
    if (saved && saved.schoolLevel === c.schoolLevel && $("child-import").checked) {
      try {
        const imported = await call(`/children/${c.id}/guest-progress`, { method: "POST", body: { save: saved.save } });
        c.totalExperience = imported.totalExperience;
        forgetGuestSave(); // reprise faite une fois pour toutes : la sauvegarde invité n'est plus utile
        alertAfterMap = `Partie reprise : ${imported.starsImported} étoile${imported.starsImported > 1 ? "s" : ""}.`;
      } catch (e) {
        alertAfterMap = `La partie invité n'a pas pu être reprise : ${e.message}`;
      }
    }
    await chooseChild(c);
  } catch (e) {
    setMessage("children-message", e.message, true);
  }
}

// Message affiché sur la carte juste après la création d'un profil (reprise de la partie invité).
let alertAfterMap = null;

async function simulatePurchase() {
  try {
    const tx = `web-${Date.now()}`;
    await call("/subscription/purchases", { method: "POST", body: { store: "GooglePlay", productId: "mathquiz.family.monthly", purchaseToken: `sim:${tx}:30` } });
    await openChildren();
    setMessage("children-message", "Abonnement simulé actif.");
  } catch (e) {
    setMessage("children-message", `Simulation indisponible : ${e.message}`, true);
  }
}

async function chooseChild(c) {
  child = c;
  sessionStorage.setItem("mq-child", c.id);
  await openMap(null, { whole: true });
  if (alertAfterMap) {
    setMessage("map-message", alertAfterMap);
    alertAfterMap = null;
  }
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
async function openMap(result = null, { openNext = false, whole = false } = {}) {
  show("view-map");
  updateHud();
  setMessage("map-message", "");
  $("worlds").replaceChildren();
  const profile = child;
  const worlds = await call(`${playerPath()}/worlds`);
  if (child !== profile) return;
  const own = worlds.filter(w => w.schoolLevel === profile.schoolLevel);
  if (!own.length) setMessage("map-message", "Aucune aventure pour cette classe.");
  mapWorlds = own;
  const current = currentAdventure(own);
  const currentIndex = Math.max(0, own.findIndex((w) => w.code === current));
  // Au retour d'une partie qui vient d'ouvrir l'aventure suivante : on revoit un instant l'aventure jouée, puis on
  // passe à la nouvelle, où l'avatar fait son saut (il est d'abord posé sans animation, puis rejoué après le passage).
  const playedIndex = result ? own.findIndex((w) => w.stages.some((s) => s.code === lastStageCode)) : -1;
  const moving = playedIndex >= 0 && playedIndex !== currentIndex;
  $("worlds").replaceChildren(...own.map((w, i) => renderWorld(w, moving && i === currentIndex ? null : result, i, w.code === current)));
  renderWorldNav(own);
  heroIntro.delay = 0;
  showWorld(moving ? playedIndex : currentIndex, { instant: true });
  // Au retour d'une partie : toute la carte d'abord, puis zoom sur l'étape actuelle (l'avatar saute ensuite).
  // À l'arrivée sur la carte (avant la première étape) : la carte entière, puis zoom sur l'étape à jouer.
  if ((result || whole) && !moving) mapIntro($("worlds").children[currentIndex]?.querySelector(".island-scroll"), { whole });
  const switchDelay = moving ? (reducedMotion.matches ? 300 : 1300) : 0;
  if (moving) {
    setTimeout(() => {
      if (child !== profile || $("view-map").hidden) return;
      showWorld(currentIndex);
      const frame = $("worlds").children[currentIndex]?.querySelector(".island-scroll");
      frame?.replaceChildren(renderIsland(own[currentIndex], result, currentIndex, true));
      mapIntro(frame);
    }, switchDelay);
  }
  // « Continuer » après une étape réussie : une fois l'avatar posé sur l'étape suivante, sa fenêtre s'ouvre toute seule
  // (après les feux d'artifice d'un sans-faute, pour ne pas les cacher).
  if (openNext && result?.nextStageUnlocked && result.nextStageCode) {
    const fireworksTime = moodOf(result).level === "perfect" && !reducedMotion.matches ? 3800 : 0;
    setTimeout(() => setTimeout(() => {
      if (child !== profile || $("view-map").hidden || document.body.classList.contains("has-popup")) return;
      openStage(result.nextStageCode);
    }, heroIntro.delay + (reducedMotion.matches ? 400 : 1800) + fireworksTime), switchDelay + 20);
  }
}

// Vue d'ensemble puis zoom : durée de la carte entière, puis du zoom. Le saut de l'avatar attend la fin (heroIntro).
const overviewHold = 1000;
const zoomDuration = 1100;
const heroIntro = { delay: 0 };

/**
 * Vue de départ dézoomée, puis zoom jusqu'à la vue habituelle, centrée sur l'étape actuelle. « whole » : la carte
 * entière (à l'arrivée sur la carte) ; sinon deux fois plus grande (entre deux étapes). Seulement quand la carte est
 * plus large que l'écran (téléphone) : ailleurs, elle est déjà entière.
 */
function mapIntro(frame, { whole = false } = {}) {
  const island = frame?.firstElementChild;
  if (!island || reducedMotion.matches) return;
  centerMaps(); // position finale : la carte défilée jusqu'à l'étape actuelle
  const width = frame.clientWidth;
  if (island.offsetWidth <= width + 4) return;
  // Vue de départ : la carte entière, ou deux fois plus grande (une bonne partie de la carte, sans être trop loin).
  const scale = Math.min(1, ((whole ? 1 : 2) * width) / island.offsetWidth);
  const top = (island.offsetHeight * (1 - scale)) / 2;
  // Centrée sur l'étape actuelle, sans laisser de vide sur les côtés ; le décalage du défilement est compensé.
  const focus = (Number(island.dataset.focus) / 100 || 0.5) * island.offsetWidth;
  const left = Math.min(0, Math.max(width - scale * island.offsetWidth, width / 2 - scale * focus));
  frame.classList.add("map-intro");
  island.style.transition = "none";
  island.style.setProperty("--intro-fade", "8%"); // bords fondus dans le décor tant que la carte est réduite
  island.style.transformOrigin = "0 0";
  island.style.transform = `translate(${frame.scrollLeft + left}px, ${top}px) scale(${scale})`;
  void island.offsetWidth;
  heroIntro.delay = overviewHold + zoomDuration;
  if (whole) launchMusic(); // arrivée sur la carte : petite musique de lancement, calée sur la vue d'ensemble et le zoom
  setTimeout(() => {
    island.style.transition = `transform ${zoomDuration}ms cubic-bezier(0.45, 0, 0.2, 1), --intro-fade ${zoomDuration}ms ease-in`;
    island.style.setProperty("--intro-fade", "0%");
    island.style.transform = "";
  }, overviewHold);
  setTimeout(() => {
    island.style.transition = "";
    island.style.transformOrigin = "";
    island.style.removeProperty("--intro-fade");
    frame.classList.remove("map-intro");
  }, overviewHold + zoomDuration + 50);
}

// ----- Aventures empilées -----

let mapIndex = 0; // aventure visible sur la carte
let mapWorlds = []; // aventures de la carte (pour connaître l'étape qui suit celle en cours)

/** Points de navigation : un par aventure (cadenas pour une aventure encore fermée). */
function renderWorldNav(worlds) {
  $("world-nav").hidden = worlds.length < 2;
  $("world-dots").replaceChildren(...worlds.map((w, i) => {
    const dot = document.createElement("button");
    dot.type = "button";
    dot.className = `world-dot${w.locked ? " locked" : ""}`;
    dot.setAttribute("aria-label", `Aventure ${i + 1} : ${w.title}${w.locked ? " (fermée)" : ""}`);
    dot.addEventListener("click", () => showWorld(i));
    return dot;
  }));
}

/** Affiche une seule aventure ; les autres restent cachées derrière. Petite animation de carte qui glisse. */
function showWorld(index, { instant = false } = {}) {
  const cards = [...$("worlds").children];
  if (!cards.length) return;
  index = Math.max(0, Math.min(cards.length - 1, index));
  const direction = index >= mapIndex ? "next" : "prev";
  cards.forEach((card, i) => {
    card.hidden = i !== index;
    card.classList.remove("enter-next", "enter-prev");
  });
  if (!instant && index !== mapIndex && !reducedMotion.matches) {
    void cards[index].offsetWidth; // relance l'animation même si la même classe vient d'être retirée
    cards[index].classList.add(`enter-${direction}`);
  }
  for (const frame of document.querySelectorAll(".island-scroll")) setMapZoom(frame, 1);
  mapIndex = index;
  $("worlds").classList.toggle("deck", cards.length > 1);
  $("worlds").dataset.behind = String(Math.min(2, cards.length - 1));
  [...$("world-dots").children].forEach((dot, i) => {
    dot.classList.toggle("active", i === index);
    if (i === index) dot.setAttribute("aria-current", "true"); else dot.removeAttribute("aria-current");
  });
  $("world-prev").disabled = index === 0;
  $("world-next").disabled = index === cards.length - 1;
  requestAnimationFrame(centerMaps);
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
    // L'étape visée est placée un peu à droite du centre : on voit le chemin parcouru et le héros au départ.
    frame.scrollLeft = (focus / 100) * island.clientWidth - frame.clientWidth * 0.6;
    frame.style.scrollBehavior = "";
  }
}

// ----- Zoom de la carte à deux doigts -----

/** Taille de la carte : 1 = vue habituelle. La carte est vraiment redimensionnée, elle défile donc toujours au doigt. */
function setMapZoom(frame, zoom) {
  const island = frame.firstElementChild;
  frame.classList.toggle("zoomed", zoom !== 1);
  frame.classList.toggle("zoomed-out", zoom < 1);
  if (zoom === 1) {
    island.style.removeProperty("--zoom");
    island.style.removeProperty("--pins");
    frame.style.height = "";
    return;
  }
  // Ordinateur et tablette : le cadre suit la hauteur de la carte, il garde donc sa hauteur de départ.
  if (!frame.style.height) frame.style.height = `${frame.clientHeight}px`;
  island.style.setProperty("--zoom", String(zoom));
  island.style.setProperty("--pins", String(Math.min(1.7, Math.max(0.52, zoom)))); // repères toujours lisibles
}

/** Écarter ou rapprocher deux doigts : de la carte entière à deux fois la vue habituelle, autour du point visé. */
function enablePinch(frame) {
  let pinch = null;
  const measure = ([a, b]) => ({
    distance: Math.hypot(a.clientX - b.clientX, a.clientY - b.clientY),
    x: (a.clientX + b.clientX) / 2,
    y: (a.clientY + b.clientY) / 2,
  });
  const zoomOf = () => Number(frame.firstElementChild.style.getPropertyValue("--zoom")) || 1;

  const draw = () => {
    if (!pinch) return;
    pinch.waiting = false;
    setMapZoom(frame, Math.min(pinch.max, Math.max(pinch.min, (pinch.zoom * pinch.now.distance) / pinch.distance)));
    // Le point de la carte saisi au départ reste sous les doigts.
    const box = frame.firstElementChild.getBoundingClientRect();
    frame.scrollLeft += box.left + pinch.u * box.width - pinch.now.x;
    frame.scrollTop += box.top + pinch.v * box.height - pinch.now.y;
  };

  frame.addEventListener("touchstart", (event) => {
    if (event.touches.length !== 2) return;
    event.preventDefault(); // ni clic sur une étape, ni zoom de toute la page
    const start = measure(event.touches);
    const box = frame.firstElementChild.getBoundingClientRect();
    const zoom = zoomOf();
    pinch = {
      zoom, distance: Math.max(1, start.distance), now: start, waiting: false,
      u: (start.x - box.left) / box.width, v: (start.y - box.top) / box.height,
      min: Math.min(1, (frame.clientWidth * zoom) / box.width),
      max: Math.max(2, (2 * frame.clientHeight * zoom) / box.height),
    };
    frame.style.scrollBehavior = "auto";
    frame.style.overflow = "hidden"; // arrête un défilement à un doigt déjà commencé
  }, { passive: false });

  frame.addEventListener("touchmove", (event) => {
    if (!pinch || event.touches.length !== 2) return;
    if (event.cancelable) event.preventDefault();
    pinch.now = measure(event.touches);
    if (!pinch.waiting) {
      pinch.waiting = true;
      requestAnimationFrame(draw);
    }
  }, { passive: false });

  const end = (event) => {
    if (!pinch || event.touches.length >= 2) return;
    draw();
    pinch = null;
    frame.style.overflow = "";
    frame.style.scrollBehavior = "";
    if (Math.abs(zoomOf() - 1) < 0.04) setMapZoom(frame, 1); // presque la vue habituelle : on y revient
  };
  frame.addEventListener("touchend", end);
  frame.addEventListener("touchcancel", end);
}

/**
 * Deux médailles en fraction, comptées en étoiles (chaque étape vaut 5, meilleur résultat de l'étape) :
 *  - parcours : étoiles des étapes déjà jouées jusqu'à l'étape actuelle / 5 × nombre de ces étapes ;
 *  - aventure : étoiles de toute l'aventure / 5 × 8 étapes.
 */
function renderScores(w) {
  const box = document.createElement("div");
  box.className = "scores";
  const perStage = w.stages.length ? Math.round(w.maxStars / w.stages.length) : 5;
  const at = nextPlayable(w.stages);
  const played = (w.locked || at < 0 ? [] : w.stages.slice(0, at + 1)).filter((s) => s.completedCount > 0);
  const stars = (list) => list.reduce((total, s) => total + (s.bestStars || 0), 0);
  const macaron = (kind, earned, max, label) => {
    const el = document.createElement("span");
    el.className = `macaron ${kind}`;
    el.dataset.label = kind === "trail" ? "Parcours" : "Aventure";
    el.title = `${label} : ${earned} étoile${earned > 1 ? "s" : ""} sur ${max}`;
    el.setAttribute("aria-label", el.title);
    const top = document.createElement("span");
    top.className = "num";
    top.textContent = String(earned);
    const bottom = document.createElement("span");
    bottom.className = "den";
    bottom.textContent = String(max);
    el.append(top, bottom);
    return el;
  };
  if (played.length) box.append(macaron("trail", stars(played), played.length * perStage, "Étapes jouées jusqu'ici"));
  box.append(macaron("total", w.earnedStars, w.maxStars, "Toute l'aventure"));
  return box;
}

function renderWorld(w, result, adventure = 0, isCurrent = false) {
  const article = document.createElement("article");
  article.className = `world theme-${w.theme}${w.isRecommended ? " recommended" : ""}`;
  const header = document.createElement("header");
  const title = document.createElement("h3");
  title.textContent = w.title;
  const badge = document.createElement("span");
  badge.className = "badge";
  badge.textContent = w.schoolLevel; // la classe seulement : les étoiles sont déjà dans les médailles
  header.append(title, renderHero(), renderScores(w), badge);
  const frame = document.createElement("div");
  frame.className = `island-scroll${w.locked ? " whole" : ""}`; // aventure fermée : la carte entière, sans défilement
  frame.append(renderIsland(w, result, adventure, isCurrent));
  enablePinch(frame);
  // Téléphone : le même décor, agrandi et flou, remplit l'écran autour de la carte quand elle est réduite.
  const backdrop = document.createElement("div");
  backdrop.className = `map-backdrop decor-${decors[Math.min(adventure, decors.length - 1)]}${w.locked ? " locked" : ""}`;
  backdrop.setAttribute("aria-hidden", "true");
  article.append(header, backdrop, frame);
  return article;
}

// ----- Île et compagnon (repris du client Unity) -----

// Position des repères d'étape sur l'image de l'île, en % de sa largeur et de sa hauteur.
const defaultPins = { x: [23, 34, 45, 55, 65, 54, 72, 82], y: [73, 68, 64, 59, 52, 40, 37, 27] };
// Positions propres à un décor, quand le chemin de son image peinte ne passe pas par les positions communes
// (docs/Specifications/Decors-aventures.md). Exemple : ocean: { x: [8 valeurs], y: [8 valeurs] }.
const decorPins = {
  island: { x: [17.3, 28.7, 40, 50.8, 71.2, 59.2, 73.6, 87.9], y: [73.9, 69.9, 66.1, 61.8, 52.1, 39.3, 35.6, 29.2] },
  ocean: { x: [19.9, 31.4, 42.9, 53.8, 64.9, 55.9, 73.4, 82.8], y: [72.7, 65.9, 60.7, 54.4, 49.2, 38, 37.2, 28.1] },
  mountain: { x: [17.9, 28.8, 38.2, 64.2, 46.9, 59.4, 70.3, 83], y: [85.9, 69.7, 59.5, 51.6, 41.7, 33.7, 25.4, 15.2] },
  desert: { x: [17.8, 33.6, 50.7, 69.2, 56.2, 67, 76.9, 85.9], y: [81.2, 67.8, 59.7, 51, 42.9, 34.9, 28.3, 21.8] },
  glacier: { x: [27.2, 59.6, 76.3, 56.1, 39.2, 55, 71.1, 85.3], y: [78.9, 72.3, 60, 51.9, 42.9, 33.2, 27.6, 22.8] },
  // Monuments : repères sur le chemin, à côté des panneaux, pour laisser lire le nom des villes.
  monuments: { x: [37.4, 60.7, 92, 68.9, 31.4, 53, 72.9, 94], y: [81.6, 73.1, 57.2, 48.4, 46.5, 30.6, 25.8, 18.7] },
};
const pinsOf = (decor) => decorPins[decor] ?? defaultPins;
// Planche 2 × 2 des compagnons : renard, hibou / tortue, dragon.
const avatarTiles = { renard: "0% 0%", hibou: "100% 0%", tortue: "0% 100%", dragon: "100% 100%" };

/** Image de l'avatar du joueur : une case de la planche des compagnons, ou l'image à part du mode invité. */
function paintAvatar(element, code) {
  if (code === "invite") {
    element.style.backgroundImage = 'url("img/guest.svg?v=1")';
    element.style.backgroundSize = "contain";
    element.style.backgroundPosition = "center bottom";
  } else {
    element.style.backgroundPosition = avatarTiles[code] || avatarTiles.renard;
  }
}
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
 * Trajet de l'avatar : il est toujours posé sur la prochaine étape jouable. Au retour d'une partie de cette aventure
 * qui a ouvert l'étape suivante, il fait un seul saut de l'étape jouée jusqu'à elle ; sinon il ne bouge pas.
 */
function journey(stages, result) {
  const to = nextPlayable(stages);
  if (to < 0) return null;
  const from = result ? stages.findIndex((s) => s.code === lastStageCode) : -1;
  return from >= 0 && from !== to ? { from, to, jump: true } : { from: to, to, jump: false };
}

/** Médaillon du joueur en haut au milieu de l'aventure : le compagnon choisi par l'enfant et son pseudo. */
function renderHero() {
  const hero = document.createElement("div");
  hero.className = "hero";
  hero.setAttribute("aria-hidden", "true");
  const sprite = document.createElement("div");
  sprite.className = "hero-sprite";
  paintAvatar(sprite, child?.avatarCode);
  hero.append(sprite);
  return hero;
}

// Décor de chaque aventure de la classe, dans l'ordre : l'île, l'océan, la montagne (vers le sommet), le désert (vers le puits),
// le glacier (vers la grotte), les monuments du monde (vers la porte de lumière).
const decors = ["island", "ocean", "mountain", "desert", "glacier", "monuments"];
const stageDecor = {}; // code d'étape → décor de son aventure
let currentDecor = "island"; // décor de la partie en cours

function renderIsland(w, result, adventure = 0, isCurrent = false) {
  const island = document.createElement("div");
  const decor = decors[Math.min(adventure, decors.length - 1)];
  for (const s of w.stages) stageDecor[s.code] = decor;
  island.className = `island decor-${decor}${w.locked ? " locked" : ""}`;
  if (w.locked) {
    const veil = document.createElement("p");
    veil.className = "island-veil";
    veil.textContent = "🔒 Termine l'aventure précédente";
    island.append(veil);
  }
  const pins = pinsOf(decor);
  const stages = w.stages.slice(0, pins.x.length);
  const firstOpen = stages.findIndex((s) => !s.locked && s.bestStars === 0);
  stages.forEach((s, i) => {
    const pin = document.createElement("button");
    pin.type = "button";
    pin.className = `pin ${s.locked ? "locked" : s.bestStars > 0 ? "done" : "open"}${i === firstOpen ? " next" : ""}`;
    pin.textContent = String(i + 1);
    pin.title = s.title;
    pin.setAttribute("aria-label", `Étape ${i + 1} : ${s.title}`);
    pin.style.left = `${pins.x[i]}%`;
    pin.style.top = `${pins.y[i]}%`;
    pin.disabled = s.locked;
    if (!s.locked) pin.addEventListener("click", () => openStage(s.code));
    const badge = document.createElement("span");
    badge.className = "pin-badge";
    badge.textContent = s.locked ? (s.lockReason === "premium" ? "Premium" : "🔒") : `${s.bestStars} / 5`;
    badge.style.left = pin.style.left;
    badge.style.top = pin.style.top;
    island.append(pin, badge);
  });

  const trip = isCurrent ? journey(stages, result) : null;
  if (trip) {
    island.dataset.focus = String(pins.x[trip.to]); // centrage de la carte sur téléphone
    island.classList.add("current");
    island.append(companion(pins, trip.from, trip.to, trip.jump && !reducedMotion.matches, result ? moodOf(result) : null));
  }
  return island;
}

/**
 * Réaction au résultat de la partie qui vient de se terminer, d'après les étoiles obtenues : bulle de texte et
 * étincelles autour de l'avatar (il ne fait ni pirouette ni bond en plus de son saut).
 */
function moodOf(result) {
  const max = result.maxStars || 5;
  const stars = result.stars ?? 0;
  if (stars >= max) return { level: "perfect", text: "Parfait !", sparks: 16 };
  if (stars >= Math.ceil(max * 0.6)) return { level: "great", text: "Super !", sparks: 9 };
  if (stars >= 1) return { level: "ok", text: "Bien joué !", sparks: 4 };
  return { level: "retry", text: "Courage, on réessaie ?", sparks: 0 };
}

/** Bulle au-dessus de l'avatar et, sauf si l'appareil demande moins d'animations, étincelles. */
function celebrate(anchor, mood) {
  const bubble = document.createElement("div");
  bubble.className = `mood-bubble mood-${mood.level}`;
  bubble.textContent = mood.text;
  anchor.append(bubble);
  setTimeout(() => bubble.classList.add("leaving"), 2600);
  setTimeout(() => bubble.remove(), 3100);
  if (reducedMotion.matches) return;
  if (mood.level === "retry") return;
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

// ----- Effets du saut -----

const trailColors = { perfect: ["#ffd54a", "#ff6b5a", "#4fc3f7", "#7bd389", "#ffffff", "#c38bff"], other: ["#ffd54a", "#fff3b0", "#ffffff"] };

/** Étincelle laissée derrière l'avatar pendant son saut (position en % de l'île, hauteur du saut en cqw). */
function jumpTrail(island, left, top, height, perfect) {
  const colors = perfect ? trailColors.perfect : trailColors.other;
  const spark = document.createElement("span");
  spark.className = "jump-trail";
  spark.textContent = Math.random() < 0.5 ? "✦" : "★";
  spark.style.left = `${left}%`;
  spark.style.top = `${top}%`;
  spark.style.setProperty("--h", `${height}cqw`);
  spark.style.setProperty("--jx", `${(Math.random() - 0.5) * 2.4}cqw`);
  spark.style.color = colors[Math.floor(Math.random() * colors.length)];
  island.append(spark);
  setTimeout(() => spark.remove(), 800);
}

/**
 * Feux d'artifice d'un sans-faute, simulés dans un canvas posé sur la carte : chaque fusée monte en laissant des
 * braises, ralentit, puis éclate en gerbe (pivoine, anneau, saule doré, crépitante) dont les étoiles freinent dans
 * l'air, retombent et s'éteignent en scintillant. Les tirs se font dans la partie de la carte visible à l'écran.
 */
function fireworks(island, left, top) {
  if (!island?.isConnected || reducedMotion.matches) return;
  const w = island.clientWidth, h = island.clientHeight;
  if (!w || !h) return;
  const frame = island.parentElement;
  const viewLeft = frame && island.offsetWidth > frame.clientWidth ? frame.scrollLeft : 0;
  const viewWidth = frame && island.offsetWidth > frame.clientWidth ? frame.clientWidth : w;
  const dpr = Math.min(1.5, window.devicePixelRatio || 1);
  const canvas = document.createElement("canvas");
  canvas.className = "fireworks-canvas";
  canvas.width = Math.round(w * dpr);
  canvas.height = Math.round(h * dpr);
  island.append(canvas);
  const ctx = canvas.getContext("2d");
  ctx.scale(dpr, dpr);

  const rand = (a, b) => a + Math.random() * (b - a);
  const radius = Math.min(w * 0.13, viewWidth * 0.3, h * 0.24); // rayon d'une gerbe
  const drag = 1.9; // freinage de l'air (par seconde)
  const speed = radius * drag; // vitesse d'éjection pour atteindre ce rayon
  const fall = radius * 0.55; // gravité des étoiles
  const pinY = (top / 100) * h;
  const yMin = Math.max(radius * 1.05, h * 0.06);
  const yMax = Math.max(yMin + 1, Math.min(h * 0.55, pinY - radius * 0.7));
  const hues = [0, 28, 48, 120, 188, 215, 275, 320];
  const types = ["peony", "ring", "willow", "crackle", "peony", "ring", "peony", "willow"];
  const schedule = [0, 380, 720, 1050, 1350, 1700, 2050, 2080].map((at, i) => ({
    at, type: types[i],
    x: viewLeft + viewWidth * rand(0.14, 0.86),
    y: rand(yMin, yMax),
    hue: hues[(i * 3) % hues.length],
  }));
  const rockets = [], stars = [], flashes = [];

  function launch(shell) {
    const y0 = Math.min(h + 10, shell.y + Math.max(radius * 2.6, h * 0.45));
    const time = 0.9;
    const g = (2 * (y0 - shell.y)) / (time * time);
    rockets.push({ ...shell, px: shell.x + rand(-0.06, 0.06) * radius, py: y0, vx: rand(-0.15, 0.15) * radius, vy: -g * time, g });
  }

  function star(x, y, angle, v, o) {
    stars.push({ x, y, vx: Math.cos(angle) * v, vy: Math.sin(angle) * v, life: o.life, max: o.life, hue: o.hue, light: o.light ?? 62,
      width: o.width ?? Math.max(2.2, radius * 0.03), drag: o.drag ?? drag, fall: o.fall ?? fall, streak: o.streak ?? 0.06,
      flicker: o.flicker ?? true, crackle: o.crackle ?? false });
  }

  function burst(r) {
    flashes.push({ x: r.px, y: r.py, life: 0.28, max: 0.28, hue: r.hue });
    if (r.type === "ring") {
      const n = 72, tilt = rand(0.55, 1);
      for (let i = 0; i < n; i++) {
        const a = (i / n) * Math.PI * 2;
        const v = speed * 0.95;
        stars.push({ x: r.px, y: r.py, vx: Math.cos(a) * v, vy: Math.sin(a) * v * tilt, life: rand(1.2, 1.5), max: 1.5, hue: r.hue, light: 64,
          width: Math.max(2.4, radius * 0.032), drag, fall, streak: 0.07, flicker: true, crackle: false });
      }
      for (let i = 0; i < 24; i++) star(r.px, r.py, rand(0, Math.PI * 2), speed * rand(0.3, 0.45), { life: rand(0.9, 1.2), hue: (r.hue + 180) % 360 });
    } else if (r.type === "willow") {
      for (let i = 0; i < 110; i++) {
        star(r.px, r.py, rand(0, Math.PI * 2), speed * Math.pow(Math.random(), 0.35) * 0.8,
          { life: rand(2.2, 2.9), hue: 42, light: 58, drag: 2.6, fall: fall * 1.5, streak: 0.18, width: Math.max(1.8, radius * 0.022), flicker: true });
      }
    } else {
      const crackle = r.type === "crackle";
      for (let i = 0; i < 140; i++) {
        const white = Math.random() < 0.1;
        star(r.px, r.py, rand(0, Math.PI * 2), speed * Math.pow(Math.random(), 0.3),
          { life: rand(1.3, 1.9), hue: white ? r.hue : r.hue + rand(-12, 12), light: white ? 92 : 62, crackle: crackle && Math.random() < 0.6 });
      }
    }
  }

  const start = performance.now();
  let last = start;
  function tick(now) {
    if (!canvas.isConnected) return;
    const dt = Math.min(0.05, (now - last) / 1000);
    last = now;
    while (schedule.length && schedule[0].at <= now - start) launch(schedule.shift());

    for (let i = rockets.length - 1; i >= 0; i--) {
      const r = rockets[i];
      r.vy += r.g * dt;
      r.px += r.vx * dt;
      r.py += r.vy * dt;
      // Braises de la fusée.
      for (let k = 0; k < 2; k++) {
        stars.push({ x: r.px, y: r.py, vx: rand(-0.1, 0.1) * radius, vy: rand(0.05, 0.3) * radius, life: rand(0.25, 0.45), max: 0.45,
          hue: 38, light: 70, width: Math.max(1.2, radius * 0.015), drag: 3, fall: fall * 0.5, streak: 0.04, flicker: true, crackle: false });
      }
      if (r.vy >= -radius * 0.08) {
        rockets.splice(i, 1);
        burst(r);
      }
    }

    for (let i = stars.length - 1; i >= 0; i--) {
      const p = stars[i];
      const k = Math.exp(-p.drag * dt);
      p.vx *= k;
      p.vy = p.vy * k + p.fall * dt;
      p.x += p.vx * dt;
      p.y += p.vy * dt;
      p.life -= dt;
      if (p.life <= 0) {
        stars.splice(i, 1);
        if (p.crackle) {
          for (let c = 0; c < 3; c++) {
            stars.push({ x: p.x, y: p.y, vx: rand(-1, 1) * radius * 0.35, vy: rand(-1, 1) * radius * 0.35, life: rand(0.12, 0.25), max: 0.25,
              hue: 50, light: 95, width: Math.max(1.2, radius * 0.016), drag: 4, fall: 0, streak: 0.02, flicker: true, crackle: false });
          }
        }
      }
    }
    for (let i = flashes.length - 1; i >= 0; i--) if ((flashes[i].life -= dt) <= 0) flashes.splice(i, 1);

    ctx.clearRect(0, 0, w, h);
    // Ciel de jour : couleurs franches (pas de mélange additif qui blanchit tout), avec un halo doux autour de chaque étoile.
    ctx.globalCompositeOperation = "source-over";
    for (const f of flashes) {
      const a = f.life / f.max;
      const g = ctx.createRadialGradient(f.x, f.y, 0, f.x, f.y, radius * 1.2);
      g.addColorStop(0, `hsla(${f.hue}, 100%, 92%, ${0.6 * a})`);
      g.addColorStop(1, "hsla(0, 0%, 100%, 0)");
      ctx.fillStyle = g;
      ctx.fillRect(f.x - radius * 1.2, f.y - radius * 1.2, radius * 2.4, radius * 2.4);
    }
    ctx.lineCap = "round";
    for (const p of stars) {
      const ratio = Math.max(0, p.life / p.max);
      let alpha = Math.min(1, ratio * 1.6);
      if (p.flicker && ratio < 0.45) alpha *= Math.random() < 0.55 ? 1 : 0.15; // scintillement en s'éteignant
      const light = Math.min(95, p.light - 8 + (1 - ratio) * 12);
      const width = p.width * (0.6 + 0.4 * ratio);
      ctx.beginPath();
      ctx.moveTo(p.x - p.vx * p.streak, p.y - p.vy * p.streak);
      ctx.lineTo(p.x, p.y);
      ctx.strokeStyle = `hsla(${p.hue}, 100%, ${light}%, ${alpha * 0.22})`; // halo
      ctx.lineWidth = width * 3.2;
      ctx.stroke();
      ctx.strokeStyle = `hsla(${p.hue}, 100%, ${light}%, ${alpha})`; // coeur
      ctx.lineWidth = width;
      ctx.stroke();
    }
    for (const r of rockets) {
      ctx.fillStyle = "hsla(45, 100%, 85%, 0.95)";
      ctx.beginPath();
      ctx.arc(r.px, r.py, Math.max(1.8, radius * 0.025), 0, Math.PI * 2);
      ctx.fill();
    }

    if (!schedule.length && !rockets.length && !stars.length && !flashes.length) {
      canvas.remove();
      return;
    }
    requestAnimationFrame(tick);
  }
  requestAnimationFrame(tick);
}

function companion(pins, from, to, jump, mood = null) {
  const anchor = document.createElement("div");
  // Étape tout en haut du décor : la bulle se place à côté de l'avatar, sinon elle sortirait de la carte.
  anchor.className = `companion-anchor${pins.y[to] < 24 ? " high" : ""}`;
  anchor.setAttribute("aria-hidden", "true");
  const shadow = document.createElement("div");
  shadow.className = "landing-shadow";
  const hero = document.createElement("div");
  hero.className = "companion";
  paintAvatar(hero, child?.avatarCode);
  anchor.append(shadow, hero);

  const lerp = (a, b, t) => a + (b - a) * t;
  // L'avatar se pose exactement sur le repère de l'étape, debout sur son bord haut (le numéro reste visible) :
  // le décalage vertical (--lift, moitié de la taille du repère) est réglé dans jeu.css.
  function pose(t, height) {
    anchor.style.left = `${lerp(pins.x[from], pins.x[to], t)}%`;
    anchor.style.top = `${lerp(pins.y[from], pins.y[to], t)}%`;
    hero.style.transform = `translateY(${-height}cqw)`;
    shadow.style.opacity = String(0.44 - Math.min(1, height / 7.3) * 0.32);
  }

  const isPerfect = mood?.level === "perfect";
  const perfect = isPerfect && !reducedMotion.matches;
  // Sans-faute : feux d'artifice (seulement si l'appareil accepte les animations).
  const party = () => fireworks(anchor.parentElement, pins.x[to], pins.y[to]);
  if (!jump) {
    pose(1, 0);
    if (mood) setTimeout(() => setTimeout(() => {
      if (!anchor.isConnected) return;
      celebrate(anchor, mood);
      if (isPerfect) party();
    }, heroIntro.delay), 450);
    return anchor;
  }
  // Un seul saut en arc, de l'étape jouée jusqu'à la suivante, sans rebond à l'arrivée.
  pose(0, 0);
  const created = performance.now();
  const duration = 760;
  const peak = 7.6;
  let lastTrail = 0;
  let launched = false;
  function frame(now) {
    const launch = created + 470 + heroIntro.delay; // lu à chaque image : la vue d'ensemble est décidée juste après le rendu
    if (!anchor.isConnected && now > launch) return; // carte quittée entre-temps
    const t = Math.min(1, Math.max(0, (now - launch) / duration));
    const height = 4 * peak * t * (1 - t);
    pose(t, height);
    // Effets du saut : traînée d'étincelles derrière l'avatar ; feux d'artifice pour un sans-faute, dès le décollage.
    if (t > 0 && t < 1 && anchor.isConnected) {
      if (!launched) {
        launched = true;
        if (isPerfect) party();
      }
      if (now - lastTrail > 40 && !reducedMotion.matches) {
        lastTrail = now;
        jumpTrail(anchor.parentElement, lerp(pins.x[from], pins.x[to], t), lerp(pins.y[from], pins.y[to], t), height, perfect);
      }
    }
    if (t >= 1) {
      chime();
      if (mood) celebrate(anchor, mood);
      return;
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

/**
 * Musique de lancement de la carte (environ 2,5 s), calée sur l'introduction : un accord doux qui s'ouvre pendant la
 * vue d'ensemble, un arpège qui monte pendant le zoom, puis un accord clair quand la carte arrive sur l'étape.
 * Synthétisée, aucun fichier audio.
 */
function launchMusic() {
  try {
    const AudioContext = window.AudioContext || window.webkitAudioContext;
    chime.context ??= new AudioContext();
    const ctx = chime.context;
    if (ctx.state === "suspended") ctx.resume().catch(() => { /* pas encore de geste de l'utilisateur */ });
    const out = ctx.createGain();
    out.gain.value = 0.5;
    out.connect(ctx.destination);
    const hz = (midi) => 440 * Math.pow(2, (midi - 69) / 12);
    const t0 = ctx.currentTime + 0.05;
    const zoomStart = t0 + overviewHold / 1000;
    const zoomEnd = zoomStart + zoomDuration / 1000;

    // Accord doux (do majeur) qui s'éclaircit : filtre qui s'ouvre jusqu'à la fin du zoom.
    const pad = ctx.createBiquadFilter();
    pad.type = "lowpass";
    pad.frequency.setValueAtTime(500, t0);
    pad.frequency.exponentialRampToValueAtTime(3200, zoomEnd);
    const padGain = ctx.createGain();
    padGain.gain.setValueAtTime(0.0001, t0);
    padGain.gain.exponentialRampToValueAtTime(0.06, zoomStart);
    padGain.gain.setValueAtTime(0.06, zoomEnd - 0.1);
    padGain.gain.exponentialRampToValueAtTime(0.0001, zoomEnd + 0.5);
    pad.connect(padGain).connect(out);
    for (const midi of [48, 60, 64, 67]) {
      const osc = ctx.createOscillator();
      osc.type = "triangle";
      osc.frequency.value = hz(midi);
      osc.connect(pad);
      osc.start(t0);
      osc.stop(zoomEnd + 0.6);
    }

    function bell(midi, at, length, volume) {
      const osc = ctx.createOscillator();
      osc.type = "sine";
      osc.frequency.value = hz(midi);
      const env = ctx.createGain();
      env.gain.setValueAtTime(0.0001, at);
      env.gain.exponentialRampToValueAtTime(volume, at + 0.015);
      env.gain.exponentialRampToValueAtTime(0.0001, at + length);
      osc.connect(env).connect(out);
      osc.start(at);
      osc.stop(at + length + 0.05);
    }
    // Arpège qui monte pendant le zoom.
    const arpeggio = [72, 76, 79, 84, 88, 91];
    const step = (zoomDuration / 1000) / arpeggio.length;
    arpeggio.forEach((midi, i) => bell(midi, zoomStart + i * step, 0.45, 0.11));
    // Accord clair à l'arrivée sur l'étape.
    for (const midi of [72, 76, 79, 84]) bell(midi, zoomEnd, 0.9, 0.07);
    bell(48, zoomEnd, 0.9, 0.12);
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

// ----- Partie -----

/** Étape de la carte et sa place dans son aventure. */
function findStage(code) {
  for (const w of mapWorlds) {
    const i = w.stages.findIndex((s) => s.code === code);
    if (i >= 0) return { stage: w.stages[i], number: i + 1, last: i === w.stages.length - 1 };
  }
  return null;
}

/** Fenêtre d'une étape, avant de jouer (comme un niveau sur une carte de jeu) : numéro, titre, étoiles, « Jouer ». */
function openStage(code) {
  const found = findStage(code);
  if (!found) return;
  const { stage, number, last } = found;
  currentDecor = stageDecor[code] || "island";
  $("stage-number").textContent = last || stage.isChallenge ? "🏆 Défi final" : `Étape ${number}`;
  $("stage-name").textContent = stage.title;
  $("stage-stars").replaceChildren(starText(stage.bestStars));
  $("stage-info").textContent = `${stage.questionCount} questions`;
  setMessage("stage-message", "");
  $("stage-play").disabled = false;
  $("stage-play").onclick = () => startStage(code);
  show("view-stage");
  $("stage-play").focus();
}

async function startStage(code) {
  currentDecor = stageDecor[code] || "island";
  $("stage-play").disabled = true;
  try {
    run = await call(`${playerPath()}/stages/${encodeURIComponent(code)}/runs`, { method: "POST" });
    lastStageCode = code;
    given = [];
    index = 0;
    $("stage-title").textContent = run.stageTitle;
    show("view-play");
    renderQuestion();
  } catch (e) {
    openStage(code); // fenêtre de l'étape, avec le message (aussi depuis « Rejouer »)
    setMessage("stage-message", e.message, true);
  } finally {
    $("stage-play").disabled = false;
  }
}

// Mode évaluation (ADR-0017) : une seule réponse par question, aucune correction pendant la partie.
// Les réponses données sont gardées ici (dans la page seulement) pour les montrer dans le bilan final.
let given = [];

/** Écriture des nombres pour l'enfant : 29037000 → 29 037 000, -5 → −5. Affichage seul : la réponse envoyée ne change pas. */
function readable(text) {
  return String(text ?? "")
    .replace(/(^|[^\d,.])(\d{4,})/g, (_, before, digits) => before + digits.replace(/\B(?=(\d{3})+$)/g, "\u202f"))
    .replace(/(^|[\s(])-(?=\d)/g, "$1−");
}

function questionText(q) {
  return readable(q.question + (q.unit ? ` (en ${q.unit})` : ""));
}

function renderQuestion() {
  const q = run.questions[index];
  hintUsed = false;
  $("progress-bar").style.width = `${(index / run.questionCount) * 100}%`;
  $("progress-text").textContent = `Question ${index + 1} sur ${run.questionCount}`;
  $("question").textContent = questionText(q);
  $("feedback").hidden = true;
  $("hint").hidden = true;
  $("hint").textContent = readable(q.hint);
  $("hint-button").hidden = !q.hint;
  const isChoice = q.presentation !== "Input" && q.choices.length > 0;
  $("answer-form").hidden = isChoice;
  $("choices").replaceChildren(...(isChoice ? q.choices.map((c) => {
    const b = document.createElement("button");
    b.type = "button";
    b.textContent = readable(c);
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
    const r = await call(`${playerPath()}/stage-runs/${run.runId}/answers`, {
      method: "POST", body: { questionIndex: index, answer: value, hintUsed },
    });
    child.totalExperience = r.result.totalExperience;
    if (guest) {
      guest.totalExperience = r.result.totalExperience;
      sessionStorage.setItem("mq-guest", JSON.stringify(guest));
    }
    updateHud();
    given[index] = value.trim();
    // Pas de « Bravo » ni de correction ici : on passe directement à la question suivante, ou au bilan.
    if (r.completion) {
      showResult(r.completion);
      if (guest) storeGuestSave(); // l'étape jouée est gardée sur l'appareil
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

/** Bilan de l'étape : étoiles, XP, puis la correction de chaque question. */
function showResult(completion) {
  lastCompletion = completion;
  show("view-result");
  $("progress-bar").style.width = "100%";
  const max = completion.maxStars || 5;
  const titles = ["Continue de t'entraîner !", "C'est un bon début !", "Pas mal du tout !", "Bien joué !", "Très beau parcours !", "Parfait !"];
  $("result-title").textContent = titles[Math.min(completion.stars, titles.length - 1)];
  $("result-stars").replaceChildren(starText(completion.stars, max));
  const parts = [`${completion.correctCount} / ${run.questions.length}`, `+${completion.experienceEarned} XP`];
  if (completion.stars === 0) parts.push("1 étoile ouvre l'étape suivante");
  $("result-text").textContent = parts.join(" · ");
  $("result-review").replaceChildren(...(completion.review || []).map((item) => reviewItem(item, run.questions, given)));
  // « Continuer » : retour à la carte, l'avatar saute vers l'étape suivante, puis la fenêtre de celle-ci s'ouvre.
  $("next-stage").hidden = !completion.nextStageUnlocked;
  $("next-stage").onclick = () => leaveResult(() => openMap(completion, { openNext: true }));
}

// ----- Publicité entre deux étapes (ADR-0025) -----

let afterAd = null; // suite du jeu une fois la publicité fermée
let adTimer = 0;

/** Sortie du bilan : la publicité décidée par le serveur est montrée une seule fois, puis le jeu continue. */
function leaveResult(next) {
  const ad = lastCompletion?.ad;
  if (!ad) { next(); return; }
  lastCompletion.ad = null;
  afterAd = next;
  $("ad-image").src = ad.imageUrl;
  $("ad-title").textContent = ad.title;
  $("ad-text").textContent = ad.text;
  $("ad-advertiser").textContent = `Annonceur : ${ad.advertiser}`;
  show("view-ad");
  let left = ad.closeAfterSeconds;
  const tick = () => {
    $("ad-close").disabled = left > 0;
    $("ad-close").textContent = left > 0 ? `Continuer (${left})` : "Continuer ▶";
    if (left-- <= 0) clearInterval(adTimer);
  };
  clearInterval(adTimer);
  adTimer = setInterval(tick, 1000);
  tick();
}

// ----- Espace parent : contrôle parental et offre d'abonnement -----

/** « Parents : jouer sans publicité » : invité → création d'un compte ; parent connecté → mot de passe du compte, puis l'offre. */
function openParentSpace() {
  $("parent-gate").hidden = Boolean(guest);
  $("parent-offer").hidden = true;
  $("guest-offer").hidden = !guest;
  $("gate-password").value = "";
  setMessage("gate-message", "");
  setMessage("offer-message", "");
  show("view-parent");
  if (!guest) $("gate-password").focus();
}

/** Contrôle parental : le mot de passe du compte parent est vérifié par le serveur (connexion). */
async function checkParentGate(event) {
  event.preventDefault();
  try {
    const account = await call("/account");
    saveTokens(await call("/account/login", { method: "POST", auth: false, body: { email: account.email, password: $("gate-password").value } }));
    $("gate-password").value = "";
    $("parent-gate").hidden = true;
    $("parent-offer").hidden = false;
    await renderWebPlans("offer");
  } catch (e) {
    setMessage("gate-message", e.status === 401 ? "Mot de passe incorrect." : e.message, true);
  }
}

// ----- Paiement sur le site (ADR-0023) -----

let webPlans = null; // formules proposées sur le site (vide si le paiement web n'est pas disponible)

/**
 * Boutons des formules (« Famille : 4,99 € / mois »…) dans un bloc d'offre ; « prefix » désigne le bloc (children, offer).
 * Seules les formules à plus de « moreThan » profils sont proposées (changement de formule).
 */
async function renderWebPlans(prefix, moreThan = 0) {
  try {
    webPlans ??= await call("/billing/web/plans", { auth: false });
  } catch {
    webPlans = [];
  }
  $(`${prefix}-plans`).replaceChildren(...webPlans.filter((plan) => plan.maxChildProfiles > moreThan).map((plan) => {
    const b = document.createElement("button");
    b.type = "button";
    const profiles = document.createElement("small");
    profiles.textContent = plan.maxChildProfiles > 1 ? `Jusqu'à ${plan.maxChildProfiles} enfants` : "1 enfant";
    b.append(`${plan.label} : ${plan.price}`, profiles);
    b.addEventListener("click", () => startWebCheckout(prefix, plan.code));
    return b;
  }));
  $(`${prefix}-waiver`).closest("label").hidden = webPlans.length === 0;
  if (!webPlans.length) setMessage(`${prefix === "offer" ? "offer" : "children-plan"}-message`, "Abonnement bientôt disponible.");
}

/** Paiement d'une formule : la renonciation au délai de rétractation est exigée, puis le parent part chez le prestataire. */
async function startWebCheckout(prefix, plan) {
  const messageId = prefix === "offer" ? "offer-message" : "children-plan-message";
  if (!$(`${prefix}-waiver`).checked) {
    setMessage(messageId, "Cochez la case pour continuer.", true);
    return;
  }

  try {
    const checkout = await call("/billing/web/checkout", { method: "POST", body: { plan, acceptImmediateAccess: true } });
    sessionStorage.setItem("mq-plan", plan); // formule attendue au retour
    location.href = checkout.url; // page de paiement du prestataire (la carte ne passe jamais par MathQuiz)
  } catch (e) {
    setMessage(messageId, e.message, true);
  }
}

/**
 * Retour du prestataire (?abonnement=ok ou annule). L'abonnement n'est activé que par la notification signée du
 * prestataire : la page attend que le serveur le confirme, sans jamais se fier à l'adresse de retour.
 */
async function handleCheckoutReturn() {
  const params = new URLSearchParams(location.search);
  const outcome = params.get("abonnement");
  if (!outcome) return;
  history.replaceState(null, "", location.pathname);
  const messageId = $("view-map").hidden ? "children-message" : "map-message";
  if (outcome !== "ok") {
    setMessage(messageId, "Paiement annulé : rien n'a été prélevé.");
    return;
  }

  const expected = sessionStorage.getItem("mq-plan");
  sessionStorage.removeItem("mq-plan");
  const active = "Abonnement actif : plus de publicité.";
  setMessage(messageId, "Activation de l'abonnement…");
  for (let i = 0; i < 8; i++) {
    const account = await call("/account").catch(() => null);
    if (account && account.plan !== "Free" && (!expected || account.plan.toLowerCase() === expected)) {
      setMessage(messageId, active);
      if (!$("view-map").hidden && child) await openMap();
      else if (!$("view-children").hidden) await openChildren().then(() => setMessage("children-message", active));
      return;
    }
    await new Promise((resolve) => setTimeout(resolve, 1500));
  }

  setMessage(messageId, "Paiement en cours de confirmation : activation dans quelques minutes.", true);
}

/** Invité : l'adulte va créer son compte ; la partie reste sauvegardée sur l'appareil et sera reprise (ADR-0020). */
function guestToAccount() {
  endGuest(true);
  setMessage("auth-message", "");
  $("password-rule").hidden = false;
  if ($("consents").hidden) $("consents").hidden = false;
  $("email").focus();
}

function reviewItem(item, questions, answers) {
  const li = document.createElement("li");
  li.className = item.isCorrect ? "ok" : "ko";
  const q = questions[item.questionIndex];
  const lines = [
    ["review-question", `${item.isCorrect ? "✔" : "✘"} ${q ? questionText(q) : `Question ${item.questionIndex + 1}`}`],
    // Bonne réponse : la question et la réponse suffisent ; la correction n'est montrée qu'après une erreur.
    ["review-answer", `Ta réponse : ${readable(answers[item.questionIndex] ?? "—")}`],
    ["review-feedback", item.isCorrect ? "" : readable(item.feedback)],
  ];
  if (!item.isCorrect) lines.push(["review-correct", `Bonne réponse : ${readable(item.correctAnswer)}`]);
  if (!item.isCorrect && item.explanation) lines.push(["review-explanation", readable(item.explanation)]);
  li.append(...lines.filter(([, text]) => text).map(([cls, text]) => {
    const p = document.createElement("p");
    p.className = cls;
    p.textContent = text;
    return p;
  }));
  return li;
}

// ----- Démarrage -----

// Téléphone tourné : la carte change de taille, on la recentre sur l'étape en cours.
window.matchMedia("(orientation: portrait)").addEventListener("change", () => {
  for (const frame of document.querySelectorAll(".island-scroll")) setMapZoom(frame, 1);
  requestAnimationFrame(centerMaps);
});
$("login-form").addEventListener("submit", login);
$("register-button").addEventListener("click", register);
$("logout").addEventListener("click", logout);
$("child-form").addEventListener("submit", createChild);
$("simulate-purchase").addEventListener("click", simulatePurchase);
$("change-child").addEventListener("click", () => openChildren().catch((e) => setMessage("children-message", e.message, true)));
// Quitter en cours de série : le bilan des étapes déjà terminées est montré avant la carte.
$("quit").addEventListener("click", () => openMap());
$("back-map").addEventListener("click", () => leaveResult(() => openMap(lastCompletion)));
$("replay").addEventListener("click", () => leaveResult(() => startStage(lastStageCode)));
$("ad-close").addEventListener("click", () => afterAd?.());
$("ad-adult").addEventListener("click", openParentSpace);
$("gate-form").addEventListener("submit", checkParentGate);
$("gate-cancel").addEventListener("click", () => show("view-ad"));
$("offer-later").addEventListener("click", () => show("view-ad"));
$("guest-offer-later").addEventListener("click", () => show("view-ad"));
$("guest-offer-account").addEventListener("click", guestToAccount);
$("stage-later").addEventListener("click", () => show("view-map"));
$("hint-button").addEventListener("click", () => { $("hint").hidden = false; hintUsed = true; });
$("answer-form").addEventListener("submit", (event) => { event.preventDefault(); answer($("answer").value); });
$("guest-button").addEventListener("click", startGuest);
$("guest-level").addEventListener("change", updateGuestBox);
$("child-level").addEventListener("change", updateImportBox);
$("guest-forget").addEventListener("click", forgetGuestSave);
$("world-prev").addEventListener("click", () => showWorld(mapIndex - 1));
$("world-next").addEventListener("click", () => showWorld(mapIndex + 1));
loadGuestLevels();

/** Bouton Retour du téléphone : même effet que le bouton de sortie de la fenêtre ouverte ; sur l'accueil, quitte le jeu. */
function goBack() {
  const exits = {
    "view-stage": "stage-later", "view-play": "quit", "view-result": "back-map", "view-ad": "ad-close",
    "view-parent": guest ? "guest-offer-later" : "gate-cancel",
  };
  const open = popups.find((v) => !$(v).hidden);
  if (open) $(exits[open]).click(); // sans effet tant que le bouton est désactivé (publicité, réponse en cours)
  else if (!$("view-map").hidden && !guest) $("change-child").click();
  else window.Capacitor.Plugins.App.minimizeApp();
}
if (inApp) window.Capacitor.Plugins.App.addListener("backButton", goBack);

/** Outils de développement (achat simulé, banc d'essai, mention « prototype ») : seulement si le serveur les active. */
async function loadClientConfig() {
  const config = await call("/client-config", { auth: false }).catch(() => ({ devTools: false }));
  document.body.classList.toggle("dev-tools", Boolean(config.devTools));
}

(async () => {
  await loadClientConfig();
  if (guest) {
    // Onglet rechargé pendant une partie invité : la session est retrouvée si elle n'a pas expiré.
    try {
      guest = { ...guest, ...await call("/guest/session") };
      child = guestProfile(guest);
      await openMap(null, { whole: true });
    } catch {
      if (guest) endGuest(false);
    }
    return;
  }
  if (!tokens) { show("view-auth"); return; }
  try {
    const savedChild = sessionStorage.getItem("mq-child");
    if (savedChild) {
      child = await call(`/children/${savedChild}`);
      await openMap(null, { whole: true });
    } else {
      await openChildren();
    }
  } catch {
    logout();
  }
  await handleCheckoutReturn();
})();
