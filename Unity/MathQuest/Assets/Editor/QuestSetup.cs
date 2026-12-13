using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class QuestSetup
{
    [MenuItem("MathQuest/Préparer la scène")]
    public static void Prepare()
    {
        const string path = "Assets/Adventure.unity";
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (!System.IO.File.Exists(path))
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("MathQuest", typeof(Camera), typeof(AudioListener));
            EditorSceneManager.SaveScene(scene, path);
        }
        else EditorSceneManager.OpenScene(path);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(path, true) };
        PlayerSettings.productName = "MathQuest";
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.insecureHttpOption = InsecureHttpOption.DevelopmentOnly;
    }
}