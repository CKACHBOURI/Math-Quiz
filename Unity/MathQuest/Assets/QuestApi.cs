using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace MathQuest
{
    // JsonUtility reads public fields. Names match the camelCase server contracts.
    #pragma warning disable CS0649
    [Serializable] internal class Login { public string email, password; }
    [Serializable] internal class Session { public string accessToken; }
    [Serializable] internal class Profiles { public Child[] items; }
    [Serializable] internal class Child { public string id, displayName, schoolLevel, avatarCode; public int totalExperience; }
    [Serializable] internal class Atlas { public World[] items; }
    [Serializable] internal class World
    {
        public string title, schoolLevel;
        public bool isRecommended;
        public int earnedStars, maxStars;
        public Stage[] stages;
    }
    [Serializable] internal class Stage
    {
        public string title, description, code, lockReason;
        public bool locked, isChallenge;
        public int bestStars, questionCount;
    }
    [Serializable] internal class Run { public string runId, stageTitle, stageCode; public Question[] questions; }
    [Serializable] internal class Question { public string question, unit, hint, presentation; public string[] choices; }
    [Serializable] internal class Attempt { public int questionIndex; public string answer; public bool hintUsed; }
    [Serializable] internal class Reply { public bool questionFinished; public Outcome result; public Summary completion; }
    [Serializable] internal class Outcome { public Feedback answer; public int totalExperience; }
    [Serializable] internal class Feedback { public bool isCorrect; public string feedback, correctAnswer, explanation; }
    [Serializable] internal class Summary { public int stars, scorePercent, experienceEarned, totalExperience; public bool nextStageUnlocked; public string nextStageCode; }
    #pragma warning restore CS0649

    internal sealed class QuestApi
    {
        private const string BaseUrl = "http://localhost:5080/api/v1";
        internal string Token;

        internal IEnumerator Send(string path, object payload, Action<string> success, Action<long> error)
        {
            using var request = new UnityWebRequest(BaseUrl + path, payload == null ? "GET" : "POST");
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = 15;
            request.redirectLimit = 0;
            if (Token != null) request.SetRequestHeader("Authorization", "Bearer " + Token);
            if (payload != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload)));
                request.SetRequestHeader("Content-Type", "application/json");
            }
            yield return request.SendWebRequest();
            if (request.result == UnityWebRequest.Result.Success) success(request.downloadHandler.text);
            else error(request.responseCode);
        }
    }
}