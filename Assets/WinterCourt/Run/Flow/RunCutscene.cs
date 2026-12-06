using UnityEngine;
using UnityEngine.SceneManagement;
using WinterCourtAnimation;
using WinterCourtCombat;

namespace WinterCourtRun
{
    public enum RunCutscene { None, Intro, KingArrival, Epilogue, Defeat }

    internal sealed class RunCutsceneShot
    {
        public const float KingRevealAt = .4f;
        public const float TopMatteHeight = 81f;
        public const float CaptionHeight = 226f;
        const float ReferenceHeight = 1080f;
        const float VisibleAboveCenter = 1f - 2f * TopMatteHeight / ReferenceHeight;
        const float VisibleBelowCenter = 1f - 2f * CaptionHeight / ReferenceHeight;
        static readonly Vector2 InfantryMark = new Vector2(0.4f, -0.8f);
        static readonly Vector2 ActorOffset = new Vector2(0f, .32f);

        readonly Camera view;
        readonly CourtCamera court;
        readonly Vector3 cameraPosition;
        readonly float viewSize;
        readonly float halfWidth;
        readonly float halfHeight;
        readonly RunCutscene sequence;
        readonly Vector2 playerPosition;
        readonly Vector2 kingPosition;
        readonly Vector2 kingFocus;
        readonly float kingScale;
        readonly Animator subjectAnimator;
        readonly AnimatorUpdateMode subjectUpdateMode;
        readonly GameObject infantryPrefab;
        GameObject infantryActor;
        AnimationClip infantryActivation;
        Vector2 infantryFocus;
        float infantryScale;

        public static int ShotCount(RunCutscene type) => type switch
        {
            RunCutscene.Intro => 5,
            RunCutscene.Epilogue => 3,
            _ => 1
        };

        public static int ShotIndex(RunCutscene type, float progress)
        {
            int count = ShotCount(type);
            return Mathf.Min(count - 1, (int)(progress * count));
        }

        public RunCutsceneShot(Camera camera, RunCutscene type, OrbiWalker player, KingBrain king, GameObject infantry)
        {
            view = camera;
            sequence = type;
            playerPosition = player.transform.position;
            kingPosition = king != null ? (Vector2)king.transform.position : playerPosition;
            infantryPrefab = infantry;

            if (view != null)
            {
                court = view.GetComponent<CourtCamera>();
                cameraPosition = view.transform.position;
                viewSize = view.orthographicSize;
                halfHeight = court != null ? court.halfHeight : viewSize;
                halfWidth = court != null ? court.halfWidth : viewSize * view.aspect;
                if (court != null) court.Cinematic = true;
            }

            var subject = type == RunCutscene.KingArrival ? king?.Actor : player.GetComponentInChildren<DirectionalActor>();
            if (type == RunCutscene.KingArrival && view != null && subject != null && subject.artwork != null)
                (kingFocus, kingScale) = FitArtwork(subject.artwork.bounds);
            else
            {
                kingFocus = kingPosition + Vector2.up * 2.6f;
                kingScale = .66f;
            }

            subjectAnimator = subject != null ? subject.animator : null;
            if (subjectAnimator != null)
            {
                subjectUpdateMode = subjectAnimator.updateMode;
                subjectAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
            }
        }

        public void Render(float progress)
        {
            if (view == null || !view.orthographic) return;

            switch (sequence)
            {
                case RunCutscene.Intro:
                    if (ShotIndex(sequence, progress) == 2)
                    {
                        float advance = progress * 5f - 2f;
                        StageInfantry(advance);
                        if (infantryActor != null) Frame(infantryFocus, infantryScale + .05f * (1f - advance));
                        else Frame(InfantryMark + Vector2.up, .48f);
                    }
                    else
                    {
                        if (infantryActor != null && infantryActor.activeSelf) infantryActor.SetActive(false);
                        float advance = Mathf.InverseLerp(.8f, 1f, progress);
                        Frame(playerPosition + ActorOffset, Mathf.Lerp(.43f, .34f, advance), Ease(advance, .72f, 1f));
                    }
                    break;
                case RunCutscene.KingArrival:
                    float pan = Ease(progress, .12f, KingRevealAt);
                    Vector2 focus = Vector2.Lerp(playerPosition + ActorOffset, kingFocus, pan);
                    Frame(focus, Mathf.Lerp(.58f, kingScale, pan), Ease(progress, .8f, 1f));
                    break;
                case RunCutscene.Epilogue:
                    Vector2 victory = Vector2.Lerp(playerPosition, kingPosition, .2f) + ActorOffset;
                    Frame(victory, Mathf.Lerp(.45f, .54f, Mathf.Clamp01(3f * progress)));
                    break;
                case RunCutscene.Defeat:
                    Frame(playerPosition + ActorOffset, Mathf.Lerp(.7f, .48f, progress));
                    break;
            }
        }

        void StageInfantry(float advance)
        {
            if (infantryActor == null)
            {
                var model = infantryPrefab != null ? infantryPrefab.GetComponentInChildren<DirectionalActor>() : null;
                if (model == null || model.artwork == null || model.animator == null ||
                    model.animator.runtimeAnimatorController == null) return;

                foreach (AnimationClip clip in model.animator.runtimeAnimatorController.animationClips)
                    if (clip.name == "Activate_S")
                    {
                        infantryActivation = clip;
                        break;
                    }

                
                infantryActor = new GameObject("Cinematic Nutcracker", typeof(SpriteRenderer));
                SceneManager.MoveGameObjectToScene(infantryActor, view.gameObject.scene);
                infantryActor.transform.position = InfantryMark;
                infantryActor.transform.localScale = model.artwork.transform.lossyScale;
                var art = infantryActor.GetComponent<SpriteRenderer>();
                art.sprite = model.artwork.sprite;
                art.sharedMaterial = model.artwork.sharedMaterial;
                art.sortingLayerID = model.artwork.sortingLayerID;
                art.sortingOrder = 400;
                (infantryFocus, infantryScale) = FitArtwork(art.bounds);
                RunFeedback.Play("enemy_activation", InfantryMark);
            }

            if (infantryActivation != null)
            {
                float time = Mathf.Min(advance * 2f, infantryActivation.length - .001f);
                infantryActivation.SampleAnimation(infantryActor, time);
            }
        }

        (Vector2 position, float scale) FitArtwork(Bounds artwork)
        {
            float pictureHalfHeight = .5f * (VisibleAboveCenter + VisibleBelowCenter) * halfHeight;
            float horizontal = (artwork.extents.x + .5f) / halfWidth;
            float vertical = (artwork.extents.y + .28f) / pictureHalfHeight;
            float scale = Mathf.Clamp(Mathf.Max(horizontal, vertical), .25f, .94f);
            float pictureCenter = .5f * (VisibleAboveCenter - VisibleBelowCenter) * halfHeight * scale;
            return ((Vector2)artwork.center - Vector2.up * pictureCenter, scale);
        }

        void Frame(Vector2 focus, float scale, float returnToWide = 0f)
        {
            Vector2 center = cameraPosition;
            float roomX = halfWidth * (1f - scale);
            float shotHalfHeight = halfHeight * scale;
            float minY = center.y - halfHeight + shotHalfHeight * VisibleBelowCenter;
            float maxY = center.y + halfHeight - shotHalfHeight * VisibleAboveCenter;
            Vector2 cropped = new Vector2(Mathf.Clamp(focus.x, center.x - roomX, center.x + roomX),
                Mathf.Clamp(focus.y, minY, maxY));
            Vector2 position = Vector2.Lerp(cropped, center, returnToWide);
            view.transform.position = new Vector3(position.x, position.y, cameraPosition.z);
            ApplyScale(Mathf.Lerp(scale, 1f, returnToWide));
        }

        void ApplyScale(float scale)
        {
            view.orthographicSize = viewSize * scale;
            if (court == null) return;
            court.halfHeight = halfHeight * scale;
            court.halfWidth = halfWidth * scale;
        }

        public void Restore()
        {
            if (infantryActor != null)
            {
                infantryActor.SetActive(false);
                Object.Destroy(infantryActor);
            }
            if (subjectAnimator != null) subjectAnimator.updateMode = subjectUpdateMode;
            if (view == null) return;
            view.transform.position = cameraPosition;
            ApplyScale(1f);
            if (court != null)
            {
                court.Cinematic = false;
                court.ResetFollow();
            }
        }

        static float Ease(float value, float from, float to)
            => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));
    }
}
