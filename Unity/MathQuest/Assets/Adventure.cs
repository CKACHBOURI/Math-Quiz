using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace MathQuest
{
    public sealed partial class Adventure : MonoBehaviour
    {
        private readonly QuestApi api = new QuestApi();
        [NonSerialized] private VisualElement root, map, pulse;
        private UIDocument document;
        private Child child;
        private World world;
        private int index;
        private Run run;
        private bool busy, hintUsed, sound = true;
        private AudioSource speaker;
        private AudioClip chime;
        private PanelSettings panel;
        private static readonly float[] X = { 23, 34, 45, 55, 65, 54, 72, 82 };
        private static readonly float[] Y = { 73, 68, 64, 59, 52, 40, 37, 27 };
        private bool motion = true;
        private string ChildPath => "/children/" + child.id;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Launch()
        {
            new GameObject("MathQuest UI").AddComponent<Adventure>();
        }

        private void Start()
        {
            if (!Camera.main && !FindFirstObjectByType<Camera>())
                gameObject.AddComponent<Camera>();
            if (!FindFirstObjectByType<AudioListener>()) gameObject.AddComponent<AudioListener>();
            speaker = gameObject.AddComponent<AudioSource>();
            chime = AudioClip.Create("Bell", 11025, 1, 44100, false);
            var samples = new float[chime.samples];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = Mathf.Sin(i * 0.094f) * Mathf.Exp(-i / 2300f) * 0.19f;
            chime.SetData(samples, 0);
            panel = Instantiate(Resources.Load<PanelSettings>("QuestPanel"));

            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1366, 768);
            panel.screenMatchMode = PanelScreenMatchMode.Expand;
            document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = panel;
            BuildInterface();
        }

        private void BuildInterface()
        {
            busy = false;
            root = document.rootVisualElement;
            root.Clear();
            root.name = "screen";
            root.style.flexGrow = 1;
            root.styleSheets.Add(Resources.Load<StyleSheet>("Adventure"));
            map = Box(root, "map");
            map.style.backgroundImage = new StyleBackground(Resources.Load<Texture2D>("Island"));
            SignIn();
        }

        private void OnDestroy()
        {
            if (panel) Destroy(panel);
            if (chime) Destroy(chime);
        }

        private void Update()
        {
            // Unity can recreate the visual tree during a script reload without calling Start again.
            if (!document) document = GetComponent<UIDocument>();
            if (!document || document.rootVisualElement == null) return;
            if (root != document.rootVisualElement || map == null || map.parent != root)
                BuildInterface();
            if (motion && pulse != null)
                pulse.transform.position = new Vector3(0, 5 * Mathf.Sin(Time.unscaledTime * 3), 0);
        }

        private static T Add<T>(VisualElement host, T item, string classes) where T : VisualElement
        {
            foreach (var name in classes.Split(' ')) if (name.Length > 0) item.AddToClassList(name);
            host.Add(item);
            return item;
        }

        private static VisualElement Box(VisualElement host, string classes) =>
            Add(host, new VisualElement(), classes);

        private static Label Say(VisualElement host, string text, string classes = "") =>
            Add(host, new Label(text) { enableRichText = false }, classes);

        private Button Act(VisualElement host, string text, Action action, string classes = "")
        {
            var button = new Button(() =>
            {
                if (busy) return;
                if (sound) speaker.PlayOneShot(chime);
                action();
            }) { text = text, enableRichText = false };
            return Add(host, button, classes);
        }

        private VisualElement Card(string kicker, string title)
        {
            var shade = Box(root, "map shade");
            var card = Box(shade, "card");
            Reveal(card, 0);
            var scroll = Add(card, new ScrollView(ScrollViewMode.Vertical), "");
            scroll.style.flexShrink = 1;
            var body = scroll.contentContainer;
            Say(body, kicker, "small");
            Say(body, title, "title");
            return body;
        }

        private void Clear()
        {
            pulse = null;
            while (root.childCount > 1) root.RemoveAt(root.childCount - 1);
            map.Clear();
        }


        private void Reveal(VisualElement item, int delay)
        {
            if (!motion) return;
            float start = Time.unscaledTime + delay * 0.045f;
            item.style.opacity = 0;
            IVisualElementScheduledItem tween = null;
            tween = item.schedule.Execute(() =>
            {
                float t = Mathf.Clamp01((Time.unscaledTime - start) / 0.22f);
                item.style.opacity = t;
                item.style.translate = new Translate(0, 14 * (1 - t) * (1 - t));
                if (t >= 1) tween.Pause();
            }).Every(16);
        }

        private void LightTrail(int count)
        {
            if (!motion || count < 2) return;
            var sky = Box(map, "map");
            sky.pickingMode = PickingMode.Ignore;
            var lights = new VisualElement[14];
            for (int i = 0; i < lights.Length; i++)
            {
                var dot = lights[i] = Box(sky, "spark");
                dot.pickingMode = PickingMode.Ignore;
                dot.style.backgroundColor = new Color(1f, 1f, 0.73f);
                dot.style.width = dot.style.height = i % 3 == 0 ? 9 : 6;
            }
            sky.schedule.Execute(() =>
            {
                float time = Time.unscaledTime;
                for (int i = 0; i < lights.Length; i++)
                {
                    float distance = Mathf.Repeat(time * 0.42f + i * (count - 1f) / lights.Length, count - 1);
                    int k = Mathf.Min(count - 2, (int)distance);
                    float f = distance - k;
                    float x = Mathf.Lerp(X[k], X[k + 1], f);
                    float y = Mathf.Lerp(Y[k], Y[k + 1], f);
                    float wave = Mathf.Sin(3 * time + i * 2.4f);
                    lights[i].transform.position = new Vector3(sky.layout.width * x / 100f,
                        sky.layout.height * y / 100f - 18 + wave * 13, 0);
                    lights[i].style.opacity = Mathf.Sin(f * Mathf.PI) * (0.72f + wave * 0.27f);
                }
            }).Every(32);
        }

        private void Map() => DrawMap(null);

        private void DrawMap(Summary result)
        {
            Clear();
            LightTrail(Mathf.Min(X.Length, world.stages.Length));
            var top = Box(map, "row top");
            var heading = Box(top, "bar");
            Say(heading, "MathQuest   /   " + world.schoolLevel);
            Say(heading, world.title);
            var tools = Box(top, "row bar");
            Say(tools, $"{child.displayName}   ·   {child.totalExperience} XP   ·   {world.earnedStars}/{world.maxStars} étoiles");
            Act(tools, motion ? "Animations +" : "Animations −", () => { motion = !motion; Map(); }, "dim");
            Act(tools, sound ? "Son +" : "Son −", () => { sound = !sound; Map(); }, "dim");
            Act(tools, "Profils", Profiles);
            for (int i = 0; i < world.stages.Length && i < X.Length; i++)
            {
                var stage = world.stages[i];
                var pin = Act(map, (i + 1).ToString(), () => Details(stage),
                    "pin " + (stage.locked ? "dim" : stage.bestStars > 0 ? "" : "gold"));
                pin.style.left = Length.Percent(X[i]);
                pin.style.top = Length.Percent(Y[i]);
                pin.tooltip = stage.title;
                Reveal(pin, i);
                if (!stage.locked && stage.bestStars == 0 && pulse == null) pulse = pin;
                string status = stage.locked ? (stage.lockReason == "premium" ? "Premium" : "Verrouillé")
                    : stage.bestStars + " / 3";
                var badge = Say(map, status, "bar");
                Reveal(badge, i);
                badge.style.position = Position.Absolute;
                badge.style.left = Length.Percent(X[i]);
                badge.style.top = Length.Percent(Y[i]);
                badge.style.width = 148;
                badge.style.marginLeft = -74;
                badge.style.marginTop = 42;
                badge.RegisterCallback<ClickEvent>(_ => { if (!busy) Details(stage); });
            }
            PlaceCompanion(result);
        }

        private void Details(Stage stage)
        {
            var card = Card(stage.isChallenge ? "DÉFI" : world.title, stage.title);
            Say(card, stage.description, "copy");
            Say(card, stage.questionCount + " questions   ·   2 essais par question");
            if (stage.locked) Say(card, stage.lockReason == "premium" ?
                "Cette étape est réservée aux profils Premium." : "Gagne une étoile à l’étape précédente.", "warn");
            var row = Box(card, "row");
            Act(row, "Retour", Map, "dim");
            if (!stage.locked)
                Act(row, "Jouer", () => Send(ChildPath + "/stages/" + Uri.EscapeDataString(stage.code) + "/runs",
                    new Empty(), json =>
                    {
                        run = JsonUtility.FromJson<Run>(json);
                        index = 0;
                        QuestionScreen();
                    }), "gold");
        }

        [Serializable] private class Empty { }

        private void SignIn()
        {
            Clear();
            api.Token = null;
            child = null;
            world = null;
            run = null;
            var card = Card("ESPACE PARENT", "Bienvenue sur MathQuest");
            var email = Add(card, new TextField("E-mail"), "field");
            var password = Add(card, new TextField("Mot de passe") { isPasswordField = true }, "field");
            var row = Box(card, "row");
            Act(row, "Connexion", () =>
            {
                if (string.IsNullOrWhiteSpace(email.value) || string.IsNullOrEmpty(password.value)) return;
                var login = new Login { email = email.value.Trim(), password = password.value };
                password.value = "";
                Send("/account/login", login, json =>
                {
                    api.Token = JsonUtility.FromJson<Session>(json).accessToken;
                    Profiles();
                });
            }, "gold");
            Act(card, "Créer un compte ou un profil dans le navigateur",
                () => Application.OpenURL("http://localhost:5080/jeu.html"));
        }

        private void Profiles() => Send("/children", null, json =>
        {
            Clear();
            child = null;
            var card = Card("MATHQUEST", "Qui joue ?");
            foreach (var c in JsonUtility.FromJson<Profiles>(Wrap(json)).items)
                Act(card, $"{c.displayName}   ·   {c.schoolLevel}   ·   {c.totalExperience} XP",
                    () => { child = c; companionStage = null; LoadMap(); });
            Act(card, "Gérer les profils", () => Application.OpenURL("http://localhost:5080/jeu.html"), "dim");
            Act(card, "Déconnexion", SignIn, "dim");
        });

        private static string Wrap(string json) => "{\"items\":" + json + "}";

        private void LoadMap(Summary result = null) => Send(ChildPath + "/worlds", null, json =>
        {
            var available = JsonUtility.FromJson<Atlas>(Wrap(json)).items;
            world = Array.Find(available, item => item.schoolLevel == child.schoolLevel);
            if (world == null)
            {
                Clear();
                var message = Card("MA CLASSE", "Aucun parcours disponible pour ce profil.");
                Act(message, "Recharger les profils", Profiles);
                return;
            }
            DrawMap(result);
        });

        /// <summary>Première question : la carte des étapes reste visible derrière, l'avatar posé sur l'étape jouée.</summary>
        private void QuestionScreen()
        {
            companionStage = run.stageCode;
            DrawMap(null);
            QuestionCard();
        }

        /// <summary>Ferme la fenêtre de la question terminée et ouvre la suivante, sur la même carte.</summary>
        private void NextQuestion()
        {
            index++;
            while (root.childCount > 1) root.RemoveAt(root.childCount - 1);
            QuestionCard();
        }

        private void QuestionCard()
        {
            hintUsed = false;
            var q = run.questions[index];
            var card = Card($"{run.stageTitle}   ·   {index + 1} / {run.questions.Length}",
                q.question + (string.IsNullOrEmpty(q.unit) ? "" : " (en " + q.unit + ")"));
            Box(Box(card, "track"), "fill").style.width = Length.Percent(100f * index / run.questions.Length);
            var hints = Box(card, "");
            if (!string.IsNullOrEmpty(q.hint))
                Act(hints, "Un indice ?", () =>
                {
                    hintUsed = true;
                    hints.Clear();
                    Say(hints, q.hint, "note");
                }, "dim");
            var feedback = Box(card, "");
            var controls = Box(card, "");
            void Submit(string value)
            {
                if (busy || string.IsNullOrWhiteSpace(value)) return;
                Send(ChildPath + "/stage-runs/" + run.runId + "/answers",
                    new Attempt { questionIndex = index, answer = value.Trim(), hintUsed = hintUsed },
                    json =>
                    {
                        var reply = JsonUtility.FromJson<Reply>(json);
                        var a = reply.result.answer;
                        child.totalExperience = reply.result.totalExperience;
                        feedback.Clear();
                        Say(feedback, a.feedback, a.isCorrect ? "note" : "warn");
                        if (!reply.questionFinished)
                        {
                            Say(feedback, "Encore un essai, prends ton temps.");
                            return;
                        }
                        hints.Clear();
                        controls.Clear();
                        if (!a.isCorrect && !string.IsNullOrEmpty(a.correctAnswer))
                            Say(feedback, "Réponse attendue : " + a.correctAnswer);
                        if (!string.IsNullOrEmpty(a.explanation)) Say(feedback, a.explanation, "copy");
                        if (index + 1 == run.questions.Length)
                            Act(controls, "Voir le bilan", () => Finish(reply.completion), "gold");
                        else Act(controls, "Question suivante", NextQuestion, "gold");
                    });
            }
            if (q.presentation != "Input" && q.choices != null && q.choices.Length > 0)
            {
                var choices = Box(controls, "row");
                foreach (string choice in q.choices) Act(choices, choice, () => Submit(choice));
            }
            else
            {
                var input = Add(controls, new TextField("Ta réponse"), "field");
                input.RegisterCallback<KeyDownEvent>(e =>
                {
                    if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                    {
                        e.StopPropagation();
                        Submit(input.value);
                    }
                }, TrickleDown.TrickleDown);
                Act(controls, "Valider", () => Submit(input.value), "gold");
                input.schedule.Execute(() => input.Focus());
            }
            Act(card, "Quitter la partie", () =>
            {
                var confirm = Card("PAUSE", "Retourner à la carte ?");
                Say(confirm, "La partie en cours ne pourra pas être reprise.", "copy");
                var overlay = root[root.childCount - 1];
                Act(confirm, "Continuer à jouer", () => overlay.RemoveFromHierarchy());
                Act(confirm, "Retour à la carte", () => LoadMap(), "dim");
            }, "dim");
        }

        private void Finish(Summary score)
        {
            // Le bilan s'affiche sur la carte ; en le fermant, l'avatar saute vers l'étape suivante (LoadMap → DrawMap).
            while (root.childCount > 1) root.RemoveAt(root.childCount - 1);
            child.totalExperience = score.totalExperience;
            var card = Card("BILAN   /   " + run.stageTitle, score.stars > 0 ? "Bravo pour ton parcours !" : "Chaque essai te fait progresser !");
            Say(card, $"{score.stars} / 3 étoiles   ·   {score.scorePercent} %   ·   +{score.experienceEarned} XP", "note");
            Say(card, $"Ton total   ·   {score.totalExperience} XP");
            if (score.nextStageUnlocked) Say(card, "La prochaine étape est accessible !");
            Act(card, score.nextStageUnlocked ? "Vers la prochaine étape" : "Retour à la carte", () => LoadMap(score), "gold");
            for (int i = 0; motion && i < score.stars * 10; i++)
            {
                var spark = Box(root, "spark");
                spark.pickingMode = PickingMode.Ignore;
                spark.style.left = Length.Percent((i * 37) % 100);
                float start = Time.unscaledTime + i * 0.045f;
                spark.style.top = -12;
                spark.schedule.Execute(() =>
                {
                    float t = Time.unscaledTime - start;
                    if (t > 1.5f) spark.RemoveFromHierarchy();
                    else spark.style.top = Length.Percent(t * 70);
                }).Every(20);
            }
        }

        private void Send(string path, object payload, Action<string> done)
        {
            if (busy) return;
            busy = true;
            var veil = Box(root, "map shade");
            Say(veil, "Chargement…", "bar");
            void Release()
            {
                busy = false;
                veil.RemoveFromHierarchy();
            }
            void Failure(long code)
            {
                Release();
                // 401 hors de l'écran de connexion (jeton expiré, ou carte affichée sans session) : retour à la connexion.
                bool hadToken = api.Token != null;
                bool expired = code == 401 && (hadToken || child != null);
                if (expired) SignIn();
                var error = Card("MATHQUEST", expired ? (hadToken ? "Session expirée" : "Connexion requise") :
                    code == 401 ? "Vérifie ton e-mail et ton mot de passe" :
                    code == 0 ? "Serveur inaccessible" : "Action indisponible");
                Say(error, code == 0 ? "Vérifie que MathQuest est lancé sur le port 5080." :
                    "Tu peux réessayer ou revenir à la carte.", "copy");
                var layer = root[root.childCount - 1];
                Act(error, "Fermer", () => layer.RemoveFromHierarchy(), "dim");
                if (api.Token != null) Act(error, "Déconnexion", SignIn);
            }
            StartCoroutine(api.Send(path, payload, json =>
            {
                Release();
                done(json);
            }, Failure));
        }
    }
}
