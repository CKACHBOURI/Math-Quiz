using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace MathQuest
{
    public sealed partial class Adventure
    {
        private string companionStage;

        private static Rect AvatarTile(string code) => code?.ToLowerInvariant() switch
        {
            "hibou" or "owl" or "owl-2" => new Rect(.5f, .5f, .5f, .5f),
            "tortue" or "turtle" => new Rect(0, 0, .5f, .5f),
            "dragon" => new Rect(.5f, 0, .5f, .5f),
            _ => new Rect(0, .5f, .5f, .5f)
        };

        // Resolve by server codes: stage numbers and display order can differ.
        internal static (int from, int to, bool jump) Journey(Stage[] stages, string origin, Summary result)
        {
            int from = Array.FindIndex(stages, s => s.code == origin && !s.locked);
            if (from < 0)
            {
                from = Array.FindIndex(stages, s => !s.locked && s.bestStars == 0);
                if (from < 0) from = Array.FindLastIndex(stages, s => !s.locked);
                return (from, from, false);
            }
            if (result == null || result.stars < 1) return (from, from, false);
            int next = result.nextStageUnlocked && !string.IsNullOrEmpty(result.nextStageCode)
                ? Array.FindIndex(stages, s => s.code == result.nextStageCode && !s.locked)
                : -1;
            return (from, next < 0 ? from : next, true);
        }

        private void PlaceCompanion(Summary result)
        {
            var (from, to, jump) = Journey(world.stages, result == null ? companionStage : run.stageCode, result);
            if (from < 0 || from >= X.Length || to >= X.Length) return;
            companionStage = world.stages[to].code;
            var sheet = Resources.Load<Texture2D>("Companions");
            if (!sheet) return;
            var anchor = Box(map, "");
            anchor.pickingMode = PickingMode.Ignore;
            anchor.style.position = Position.Absolute;
            anchor.style.width = anchor.style.height = 0;
            var shadow = Box(anchor, "landing-shadow");
            shadow.pickingMode = PickingMode.Ignore;
            var hero = Add(anchor, new Image
            {
                image = sheet, uv = AvatarTile(child.avatarCode),
                pickingMode = PickingMode.Ignore, scaleMode = ScaleMode.ScaleToFit
            }, "companion");

            void Pose(float t, float height)
            {
                anchor.style.left = Length.Percent(Mathf.Lerp(X[from], X[to], t));
                anchor.style.top = Length.Percent(Mathf.Lerp(Y[from], Y[to], t));
                // Leave both the stage number and its score visible.
                float dx = Mathf.Lerp(from == 3 ? 54 : -54, to == 3 ? 54 : -54, t);
                float rise = Mathf.Lerp(from == 7 ? 0 : -14, to == 7 ? 0 : -14, t);
                anchor.transform.position = new Vector3(dx, rise, 0);
                hero.transform.position = new Vector3(0, -height, 0);
                shadow.style.opacity = .44f - Mathf.Clamp01(height / 100) * .32f;
            }

            if (!motion || !jump) { Pose(1, 0); return; }
            Pose(0, 0);
            float launch = Time.unscaledTime + .47f;
            float duration = from == to ? .52f : .76f;
            IVisualElementScheduledItem flight = null;
            flight = anchor.schedule.Execute(() =>
            {
                float elapsed = Time.unscaledTime - launch;
                if (elapsed < 0) return;
                float t = Mathf.Clamp01(elapsed / duration);
                float h = from == to ? 58 : 104;
                // Parabolic flight followed by a short landing bounce.
                float bounce = Mathf.Clamp01((elapsed - duration) / .19f);
                Pose(t, 4 * h * t * (1 - t) + 40 * bounce * (1 - bounce));
                if (bounce < 1) return;
                flight.Pause();
                if (sound && speaker && chime) speaker.PlayOneShot(chime, .65f);
            }).Every(16);
        }
    }
}
