// Copie la page du jeu (seule source : src/MathQuiz.WebApi/wwwroot) dans www/, avec l'adresse du serveur.
// MATHQUIZ_SERVER_URL : https://… pour une version distribuée ; par défaut l'API de développement de l'ordinateur,
// que le téléphone atteint par « adb reverse tcp:5080 tcp:5080 ».
import { cpSync, mkdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { fileURLToPath } from "node:url";

const server = (process.env.MATHQUIZ_SERVER_URL ?? "http://localhost:5080").replace(/\/+$/, "");
const url = new URL(server);
if (url.origin !== server) throw new Error("MATHQUIZ_SERVER_URL : adresse sans chemin attendue (https://exemple.fr).");
if (url.protocol !== "https:" && url.hostname !== "localhost") throw new Error("MATHQUIZ_SERVER_URL doit être en https.");

const source = fileURLToPath(new URL("../../src/MathQuiz.WebApi/wwwroot/", import.meta.url));
const target = fileURLToPath(new URL("../www/", import.meta.url));
rmSync(target, { recursive: true, force: true });
mkdirSync(target, { recursive: true });
for (const file of ["jeu.css", "jeu.js", "img"]) cpSync(source + file, target + file, { recursive: true });

// Mêmes protections que l'en-tête du serveur (SecurityHeadersMiddleware), avec le seul serveur MathQuiz autorisé en plus.
const policy = `default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self' ${server}; base-uri 'none'; form-action 'self'`;
const marker = '<meta name="mathquiz-server" content="">';
const page = readFileSync(source + "jeu.html", "utf8");
if (!page.includes(marker)) throw new Error("jeu.html : balise mathquiz-server introuvable.");
writeFileSync(target + "index.html", page.replace(marker,
  `<meta http-equiv="Content-Security-Policy" content="${policy}">\n  <meta name="mathquiz-server" content="${server}">`));
console.log(`Page du jeu copiée, serveur : ${server}`);
