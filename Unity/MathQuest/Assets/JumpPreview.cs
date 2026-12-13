#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.UIElements;
using System.Collections;
namespace MathQuest
{
    public sealed partial class Adventure
    {
        // Test manuel du saut du compagnon, lancé depuis le menu pendant Play. Il ne démarre plus tout seul :
        // il remplaçait l'écran de connexion par un profil fictif sans session, d'où l'on ne pouvait plus se déconnecter.
        [UnityEditor.MenuItem("MathQuest/Tester le saut du compagnon")]
        static void CheckJump()
        {
            var game = FindFirstObjectByType<Adventure>();
            if (game) game.StartCoroutine(game.SimulateJump());
        }

        [UnityEditor.MenuItem("MathQuest/Tester le saut du compagnon", true)]
        static bool CanCheckJump() => Application.isPlaying;

        // Partie fictive (sans serveur) : l'avatar reste sur l'étape jouée pendant les questions, puis saute
        // vers l'étape suivante quand on ferme le bilan.
        [UnityEditor.MenuItem("MathQuest/Tester le parcours d'une partie")]
        static void CheckRunPath()
        {
            var game = FindFirstObjectByType<Adventure>();
            if (game) game.StartCoroutine(game.SimulateRunPath());
        }

        [UnityEditor.MenuItem("MathQuest/Tester le parcours d'une partie", true)]
        static bool CanCheckRunPath() => Application.isPlaying;

        IEnumerator SimulateRunPath()
        {
            yield return null;
            world = JsonUtility.FromJson<Atlas>(Resources.Load<TextAsset>("Atlas").text).items[5];
            child = new Child { displayName = "Simulation", schoolLevel = world.schoolLevel, avatarCode = "renard" };
            const int played = 2;
            run = new Run { stageCode = world.stages[played].code, stageTitle = world.stages[played].title, questions = new Question[3] };
            for (int i = 0; i < run.questions.Length; i++)
                run.questions[i] = new Question { question = $"Question fictive {i + 1}", presentation = "Input" };
            index = 0;
            QuestionScreen();
            for (int step = 0; step < run.questions.Length; step++)
            {
                if (step > 0) NextQuestion();
                yield return new WaitForSecondsRealtime(1.2f);
                var hero = map.Q<Image>(className: "companion");
                Debug.Log($"RUN_TEST question={index + 1} target={hero.parent.style.left.value.value} expected={X[played]} cards={root.childCount - 1}");
                Debug.Assert(hero.parent.style.left.value.value == X[played], "L'avatar doit rester sur l'étape jouée.");
                Debug.Assert(root.childCount == 2, "Une seule fenêtre de question à la fois.");
            }
            Finish(new Summary { stars = 2, scorePercent = 67, nextStageUnlocked = true, nextStageCode = world.stages[played + 1].code });
            yield return new WaitForSecondsRealtime(1.5f);
            world.stages[played + 1].locked = false;
            DrawMap(new Summary { stars = 2, nextStageUnlocked = true, nextStageCode = world.stages[played + 1].code });
            yield return new WaitForSecondsRealtime(2);
            var landed = map.Q<Image>(className: "companion").parent.style.left.value.value;
            Debug.Log($"RUN_TEST bilan fermé target={landed} expected={X[played + 1]}");
            Debug.Assert(landed == X[played + 1], "L'avatar doit sauter vers l'étape suivante.");
            Debug.Log("RUN_TEST end");
            yield return new WaitForSecondsRealtime(1);
            SignIn();
        }
        IEnumerator SimulateJump()
        {
            yield return null;
            world = JsonUtility.FromJson<Atlas>(Resources.Load<TextAsset>("Atlas").text).items[5];
            child = new Child { displayName="Simulation", schoolLevel=world.schoolLevel };
            var stages = world.stages;
            for (int i=0; i<4; i++)
            {
                child.avatarCode = new[]{"renard","hibou","tortue","dragon"}[i];
                int n = new[]{0,2,4,6}[i];
                run = new Run {stageCode=stages[n].code};
                var summary = new Summary {stars=2,nextStageUnlocked=true,nextStageCode=stages[n+1].code};
                stages[n+1].locked=true;
                Debug.Assert(Journey(stages,run.stageCode,summary)==(n,n,true));
                stages[n+1].locked=false;
                Debug.Assert(Journey(stages,run.stageCode,new Summary())==(n,n,false));
                Debug.Assert(Journey(stages,run.stageCode,summary)==(n,n+1,true));
                DrawMap(summary);
                var hero=map.Q<Image>(className:"companion");
                float min=0,start=Time.unscaledTime;
                while (Time.unscaledTime-start < 2) { min=Mathf.Min(min,hero.transform.position.y);yield return null; }
                Debug.Log($"JUMP_TEST {child.avatarCode} peak={min} landed={hero.transform.position.y} target={hero.parent.style.left.value.value} expected={X[n+1]}");
            }
            Debug.Assert(Journey(stages,stages[7].code,new Summary{stars=3})==(7,7,true));
            motion=false;
            DrawMap(new Summary{stars=2,nextStageUnlocked=true,nextStageCode=stages[7].code});
            Debug.Assert(map.Q<Image>(className:"companion").parent.style.left.value.value==X[7]);
            Debug.Log("JUMP_TEST end");
            yield return new WaitForSecondsRealtime(1);
            motion = true;
            SignIn();
        }
    }
}
#endif
