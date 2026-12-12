"use strict";

// Banc d'essai : toute la correction est faite côté serveur (/api/v1/exercises/validate).
const api = "/api/v1";
const $ = (id) => document.getElementById(id);
let current = null; // { code, seed, attempt, hintUsed }

async function getJson(url, options) {
  const response = await fetch(url, options);
  if (!response.ok) {
    let detail = response.statusText;
    try { const problem = await response.json(); detail = problem.detail || problem.title || detail; } catch { /* corps non JSON */ }
    throw new Error(detail);
  }
  return response.json();
}

function option(value, text) {
  const o = document.createElement("option");
  o.value = value;
  o.textContent = text;
  return o;
}

async function loadLevels() {
  const levels = await getJson(`${api}/school-levels`);
  $("level").replaceChildren(...levels.map((l) => option(l.code, `${l.name} (${l.cycleCode})`)));
  await loadExercises();
}

async function loadExercises() {
  const level = $("level").value;
  const page = await getJson(`${api}/exercises?schoolLevel=${encodeURIComponent(level)}&pageSize=100`);
  // La page de test est anonyme : les contenus Premium apparaissent verrouillés (🔒), comme dans l'application gratuite.
  $("exercise").replaceChildren(...page.items.map((e) => {
    const o = option(`${e.kind}|${e.code}`, `${e.locked ? "🔒" : e.kind === "Template" ? "🎲" : "📄"} ${e.code} – ${e.title}${e.locked ? " (Premium)" : ""}`);
    o.disabled = e.locked;
    return o;
  }));
}

function showError(message) {
  const box = $("feedback");
  box.hidden = false;
  box.className = "feedback error";
  box.textContent = message;
}

async function play() {
  const [kind, code] = $("exercise").value.split("|");
  if (!code) return;
  const seedText = $("seed").value.trim();
  try {
    let exercise;
    if (kind === "Template") {
      const body = { templateCode: code, count: 1 };
      if (seedText !== "") body.seed = Number(seedText);
      [exercise] = await getJson(`${api}/exercises/generate`, {
        method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body),
      });
    } else {
      exercise = await getJson(`${api}/exercises/${encodeURIComponent(code)}`);
    }
    render(exercise);
  } catch (e) {
    showError(e.message);
  }
}

function render(exercise) {
  current = { code: exercise.code, seed: exercise.seed, attempt: 1, hintUsed: false };
  $("meta").textContent = `${exercise.code} · compétence ${exercise.skillCode} · difficulté ${exercise.difficulty}/5 · ${exercise.experiencePoints} XP`
    + (exercise.seed !== null ? ` · seed ${exercise.seed}` : "");
  $("question").textContent = exercise.question;
  $("feedback").hidden = true;
  $("hint").hidden = true;
  $("hint").textContent = exercise.hint || "";
  $("hint-button").hidden = !exercise.hint;

  const isChoice = exercise.presentation !== "Input" && exercise.choices.length > 0;
  $("answer-form").hidden = isChoice;
  $("choices").replaceChildren(...(isChoice ? exercise.choices.map((c) => {
    const b = document.createElement("button");
    b.type = "button";
    b.textContent = c;
    b.addEventListener("click", () => submit(c));
    return b;
  }) : []));
  $("answer").value = "";
  if (!isChoice) $("answer").focus();
}

async function submit(answer) {
  if (!current) return;
  try {
    const result = await getJson(`${api}/exercises/validate`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        exerciseCode: current.code, answer, seed: current.seed, attemptNumber: current.attempt, hintUsed: current.hintUsed,
      }),
    });
    const box = $("feedback");
    box.hidden = false;
    box.className = `feedback ${result.isCorrect ? "ok" : "ko"}`;
    const lines = [result.feedback];
    if (result.isCorrect) lines.push(`+${result.experienceEarned} XP`);
    if (result.correctAnswer && !result.isCorrect) lines.push(`Réponse attendue : ${result.correctAnswer}`);
    if (result.explanation) lines.push(result.explanation);
    if (result.errorCode) lines.push(`(erreur détectée : ${result.errorCode})`);
    box.replaceChildren(...lines.map((t) => { const p = document.createElement("p"); p.textContent = t; return p; }));
    if (!result.isCorrect) current.attempt += 1;
  } catch (e) {
    showError(e.message);
  }
}

$("level").addEventListener("change", () => loadExercises().catch((e) => showError(e.message)));
$("play").addEventListener("click", play);
$("hint-button").addEventListener("click", () => { $("hint").hidden = false; if (current) current.hintUsed = true; });
$("answer-form").addEventListener("submit", (event) => { event.preventDefault(); submit($("answer").value); });

loadLevels().catch((e) => showError(`Impossible de charger le référentiel : ${e.message}`));
