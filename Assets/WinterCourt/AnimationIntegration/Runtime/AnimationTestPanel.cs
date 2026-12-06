using System;
using UnityEngine;

namespace WinterCourtAnimation
{
    
    public sealed class AnimationTestPanel : MonoBehaviour
    {
        public static readonly string[] Directions = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        public static readonly string[] Characters =
        {
            "Orbi", "Nutcracker_Infantry", "Nutcracker_Guard",
            "Nutcracker_Shooter", "Robot_Snowman", "Nutcracker_King"
        };

        static readonly string[] CharacterNames =
        {
            "Орби", "Пехотинец", "Гвардеец", "Стрелок", "Снеговик", "Король"
        };

        [SerializeField] Camera viewCamera;
        [SerializeField] DirectionalActor[] actors = Array.Empty<DirectionalActor>();
        [SerializeField] OrbiAnimationDriver orbi;

        DirectionalActor previewActor;
        DirectionalActor orbiActor;
        Vector3 orbiOrigin;
        int actorIndex;
        int actionIndex;
        int directionIndex = 4;
        bool selectionChanged;
        bool controlMode;
        bool controlSwitchRequested;
        bool running = true;
        bool loop;
        bool previewAnimatorWasEnabled;
        bool previewAnimatorFiredEvents;
        bool showPivots = true;
        bool focusSelected;
        bool preparingWithMouse;
        float speed = 1f;
        float elapsed;
        float panelWidth;
        Vector2 scroll;
        GUIStyle titleStyle;
        GUIStyle actorLabel;
        GUIStyle helpStyle;
        GUIStyle actionButton;
        AnimationEvent[] previewEvents = Array.Empty<AnimationEvent>();
        AnimationEvent lastPreviewEvent;

        public AnimationClip CurrentClip { get; private set; }
        public int FrameCount { get; private set; }
        public int CurrentFrame => FrameCount == 0 ? 0 : Mathf.Clamp(
            Mathf.FloorToInt(elapsed * CurrentClip.frameRate + 0.00001f) + 1, 1, FrameCount);
        public string LastPreviewSignal => lastPreviewEvent == null ? "" : EventName(lastPreviewEvent);

        public void Bind(Camera camera, DirectionalActor[] sceneActors, OrbiAnimationDriver driver)
        {
            viewCamera = camera;
            actors = sceneActors;
            orbi = driver;
        }

        void Start()
        {
            if (actors.Length == 0 || !actors[0])
                return;

            orbiActor = actors[0];
            orbiOrigin = orbiActor.transform.position;
            UpdateCamera();
            SelectClip(0, "Idle", "S");
        }

        void Update()
        {
            UpdateCamera();
            if (controlSwitchRequested)
            {
                controlSwitchRequested = false;
                SetControlMode(!controlMode);
            }
            if (controlMode)
            {
                DriveOrbi();
                return;
            }

            if (selectionChanged)
            {
                selectionChanged = false;
                string[] actions = ActionsFor(actorIndex);
                if (actions.Length > 0)
                    SelectClip(actorIndex, actions[actionIndex], Directions[directionIndex]);
            }

            if (running && CurrentClip)
                Advance(Time.unscaledDeltaTime * speed);
        }

        public bool SelectClip(int index, string action, string direction)
        {
            if (index < 0 || index >= actors.Length || !actors[index] || !actors[index].animator)
                return false;

            int nextAction = Array.IndexOf(ActionsFor(index), action);
            int nextDirection = Array.IndexOf(Directions, direction);
            if (nextAction < 0 || nextDirection < 0)
                return false;

            DirectionalActor next = actors[index];
            RuntimeAnimatorController controller = next.animator.runtimeAnimatorController;
            if (!controller)
                return false;

            string state = action + "_" + direction;
            AnimationClip[] clips = controller.animationClips;
            AnimationClip nextClip = Array.Find(clips, candidate => candidate && candidate.name == state)
                ?? Array.Find(clips, candidate => candidate && candidate.name == next.character + "_" + state);
            if (!nextClip)
                return false;

            if (controlMode)
                LeaveControl();
            if (previewActor != next)
            {
                RestoreAnimator();
                previewActor = next;
                previewAnimatorWasEnabled = next.animator.enabled;
                previewAnimatorFiredEvents = next.animator.fireEvents;
            }

            actorIndex = index;
            actionIndex = nextAction;
            directionIndex = nextDirection;
            previewActor.animator.fireEvents = false;
            previewActor.animator.enabled = false;
            previewActor.artwork.flipX = false;
            CurrentClip = nextClip;
            FrameCount = Mathf.Max(1, Mathf.RoundToInt(nextClip.length * nextClip.frameRate));
            loop = nextClip.isLooping;
            elapsed = 0f;
            previewEvents = nextClip.events;
            lastPreviewEvent = null;
            Sample();
            return true;
        }

        public void SetRunning(bool value)
        {
            if (value && CurrentClip && !loop && elapsed >= CurrentClip.length)
            {
                elapsed = 0f;
                lastPreviewEvent = null;
                Sample();
            }
            running = value;
        }

        public void SetLooping(bool value)
        {
            loop = value;
        }

        public void SetSpeed(float value)
        {
            speed = Mathf.Clamp(value, 0.1f, 3f);
        }

        public void StepFrame(int delta)
        {
            if (controlMode || !CurrentClip)
                return;
            int frame = CurrentFrame - 1 + delta;
            if (loop)
                frame = (frame % FrameCount + FrameCount) % FrameCount;
            SeekFrame(Mathf.Clamp(frame, 0, FrameCount - 1));
        }

        public void SeekFrame(int index)
        {
            if (controlMode || !CurrentClip)
                return;
            index = Mathf.Clamp(index, 0, FrameCount - 1);
            running = false;
            elapsed = index / CurrentClip.frameRate;
            lastPreviewEvent = null;
            foreach (AnimationEvent marker in previewEvents)
                if (FrameAt(marker.time) == index + 1)
                    lastPreviewEvent = marker;
            Sample();
        }

        void Advance(float delta)
        {
            float nextTime = elapsed + delta;
            float end = CurrentClip.length;
            if (loop && nextTime >= end)
            {
                ScanEvents(elapsed, end);
                nextTime = Mathf.Repeat(nextTime, end);
                ScanEvents(-0.0001f, nextTime);
            }
            else
            {
                nextTime = Mathf.Min(nextTime, end);
                ScanEvents(elapsed <= 0f ? -0.0001f : elapsed, nextTime);
                if (nextTime >= end)
                    running = false;
            }
            elapsed = nextTime;
            Sample();
        }

        void ScanEvents(float from, float to)
        {
            foreach (AnimationEvent marker in previewEvents)
                if (marker.time > from && marker.time <= to)
                    lastPreviewEvent = marker;
        }

        void Sample()
        {
            if (!CurrentClip || !previewActor)
                return;

            // Sample the imported frame keys without interpolation.
            // Preview markers do not fire gameplay events.
            float sample = (CurrentFrame - 1 + 0.1f) / CurrentClip.frameRate;
            CurrentClip.SampleAnimation(previewActor.animator.gameObject, sample);
        }

        int FrameAt(float timestamp)
        {
            return Mathf.Clamp(Mathf.RoundToInt(timestamp * CurrentClip.frameRate) + 1, 1, FrameCount);
        }

        public void SetControlMode(bool value)
        {
            if (!orbi || !orbiActor || controlMode == value)
                return;

            if (value)
            {
                RestoreAnimator();
                controlMode = true;
                orbiActor.SetPlaybackSpeed(1f);
                orbi.ResetToLocomotion();
            }
            else
            {
                LeaveControl();
                SelectClip(0, "Idle", "S");
            }
        }

        void LeaveControl()
        {
            controlMode = false;
            preparingWithMouse = false;
            if (!orbi || !orbiActor)
                return;
            orbiActor.transform.position = orbiOrigin;
            orbi.ClearAim();
            orbi.SetMotion(Vector2.zero, false);
            orbi.ResetToLocomotion();
        }

        void DriveOrbi()
        {
            Vector2 movement = new Vector2(
                (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f),
                (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f));
            Vector3 target = ApplyMovement(movement, Time.deltaTime);

            Vector3 pointer = Input.mousePosition;
            if (viewCamera && viewCamera.pixelRect.Contains(pointer))
            {
                pointer.z = Mathf.Abs(viewCamera.transform.position.z - target.z);
                Vector2 aim = (Vector2)viewCamera.ScreenToWorldPoint(pointer) - (Vector2)target;
                orbi.SetAim(aim, movement.sqrMagnitude < 0.01f);
                if (Input.GetMouseButtonDown(0))
                    preparingWithMouse = orbi.BeginPrepare() || orbi.HasSnowball;
            }
            else if (!preparingWithMouse)
            {
                orbi.ClearAim();
            }

            if (preparingWithMouse && !Input.GetMouseButton(0))
            {
                orbi.RequestThrow();
                preparingWithMouse = false;
            }
        }

        public Vector3 ApplyMovement(Vector2 movement, float step)
        {
            Vector3 current = orbiActor.transform.position;
            Vector3 target = current + (Vector3)(OrbiWalker.NormalizedMovement(movement) * (2f * step));
            target.x = Mathf.Clamp(target.x, orbiOrigin.x - 2.9f, orbiOrigin.x + 2.9f);
            target.y = Mathf.Clamp(target.y, orbiOrigin.y - 1.7f, orbiOrigin.y + 1.4f);
            orbiActor.transform.position = target;
            orbi.SetMotion(movement, (target - current).sqrMagnitude > 0.0000001f);
            return target;
        }

        void RestoreAnimator()
        {
            if (previewActor && previewActor.animator)
            {
                previewActor.animator.fireEvents = previewAnimatorFiredEvents;
                previewActor.animator.enabled = previewAnimatorWasEnabled;
            }
            previewActor = null;
        }

        void OnDisable()
        {
            RestoreAnimator();
        }

        void UpdateCamera()
        {
            panelWidth = Mathf.Min(310f, Screen.width * 0.46f);
            if (!viewCamera || Screen.width < 1 || Screen.height < 1)
                return;

            float split = panelWidth / Screen.width;
            viewCamera.rect = new Rect(split, 0, 1 - split, 1);
            Vector3 position = viewCamera.transform.position;
            if (focusSelected && actorIndex < actors.Length && actors[actorIndex])
            {
                Bounds bounds = actors[actorIndex].artwork.bounds;
                position.x = bounds.center.x;
                position.y = bounds.center.y - 0.15f;
                float widthToHeight = Screen.height / (Screen.width - panelWidth);
                float fitHeight = Mathf.Max(bounds.extents.y + .55f, (bounds.extents.x + .55f) * widthToHeight);
                viewCamera.orthographicSize = Mathf.Max(2.25f, fitHeight);
            }
            else
            {
                position.x = 0;
                position.y = -0.35f;
                viewCamera.orthographicSize = Mathf.Max(8.93023f, 10.6f * Screen.height / (Screen.width - panelWidth));
            }
            viewCamera.transform.position = position;
        }

        string[] ActionsFor(int index)
        {
            return index >= 0 && index < actors.Length && actors[index] && actors[index].actions != null
                ? actors[index].actions : Array.Empty<string>();
        }

        void OnGUI()
        {
            if (actors.Length != Characters.Length || !viewCamera || panelWidth < 32f)
                return;

            if (titleStyle == null)
            {
                titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 19, fontStyle = FontStyle.Bold };
                actorLabel = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter };
                helpStyle = new GUIStyle(GUI.skin.label) { wordWrap = true };
                actionButton = new GUIStyle(GUI.skin.button) { fontSize = 10 };
            }

            using (new GUILayout.AreaScope(new Rect(8, 8, panelWidth - 16, Screen.height - 16), GUIContent.none, GUI.skin.box))
            {
                GUILayout.Label("Проверка анимаций", titleStyle);
                using (var area = new GUILayout.ScrollViewScope(scroll))
                {
                    scroll = area.scrollPosition;
                    if (GUILayout.Button(controlMode ? "К просмотру клипов" : "Управлять Орби"))
                        controlSwitchRequested = true;
                    if (controlMode)
                        DrawControls();
                    else
                        DrawPlayback();
                    focusSelected = GUILayout.Toggle(focusSelected, "Приблизить выбранного");
                    showPivots = GUILayout.Toggle(showPivots, "Точки опоры");
                }
            }

            DrawNames();
        }

        void DrawPlayback()
        {
            int nextActor = GUILayout.SelectionGrid(actorIndex, CharacterNames, 2);
            if (nextActor != actorIndex)
            {
                actorIndex = nextActor;
                actionIndex = 0;
                selectionChanged = true;
            }

            int direction = GUILayout.SelectionGrid(directionIndex, Directions, 4);
            if (direction != directionIndex)
            {
                directionIndex = direction;
                selectionChanged = true;
            }

            string[] actions = ActionsFor(actorIndex);
            if (actions.Length > 0)
            {
                int nextAction = GUILayout.SelectionGrid(actionIndex, actions, panelWidth >= 286f ? 2 : 1, actionButton);
                if (nextAction != actionIndex)
                {
                    actionIndex = nextAction;
                    selectionChanged = true;
                }
            }

            if (!CurrentClip)
                return;

            GUILayout.Space(8);
            GUILayout.Label($"Кадр {CurrentFrame}/{FrameCount}   ·   {CurrentClip.frameRate:0.##} FPS");
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button("−1")) StepFrame(-1);
                if (GUILayout.Button(running ? "Пауза" : "Пуск")) SetRunning(!running);
                if (GUILayout.Button("Сначала")) SeekFrame(0);
                if (GUILayout.Button("+1")) StepFrame(1);
            }

            int frame = Mathf.RoundToInt(GUILayout.HorizontalSlider(CurrentFrame - 1, 0, FrameCount - 1));
            if (frame != CurrentFrame - 1) SeekFrame(frame);
            loop = GUILayout.Toggle(loop, "Зациклить");
            GUILayout.Label($"Скорость {speed:0.00}×");
            SetSpeed(GUILayout.HorizontalSlider(speed, 0.1f, 3f));

            if (previewEvents.Length > 0)
            {
                GUILayout.Space(6);
                GUILayout.Label("События клипа");
                foreach (AnimationEvent marker in previewEvents)
                {
                    int targetFrame = FrameAt(marker.time);
                    if (GUILayout.Button($"{targetFrame:00}  {EventName(marker)}"))
                    {
                        SeekFrame(targetFrame - 1);
                        lastPreviewEvent = marker;
                    }
                }
                if (lastPreviewEvent != null)
                    GUILayout.Label($"Маркер {FrameAt(lastPreviewEvent.time):00}  {LastPreviewSignal}", helpStyle);
            }
        }

        void DrawControls()
        {
            GUILayout.Label("WASD - шаг. Мышь - прицел.", helpStyle);
            GUILayout.Label("Удерживай левую кнопку для подготовки снежка. Отпусти для броска.", helpStyle);
            GUILayout.Label($"{orbiActor.CurrentAction} · {orbiActor.CurrentDirection}");
            if (orbiActor.SignalCount > 0)
                GUILayout.Label($"{orbiActor.SignalCount} · {orbiActor.LastSignal}", helpStyle);
        }

        void DrawNames()
        {
            for (int i = 0; i < actors.Length; ++i)
            {
                if (!actors[i])
                    continue;
                Vector3 point = viewCamera.WorldToScreenPoint(actors[i].transform.position);
                if (!viewCamera.pixelRect.Contains(point))
                    continue;

                float y = Screen.height - point.y;
                Color old = GUI.color;
                GUI.color = i == (controlMode ? 0 : actorIndex)
                    ? new Color(0.67f, 0.90f, 1f) : new Color(0.74f, 0.78f, 0.82f);
                if (showPivots)
                    GUI.DrawTexture(new Rect(point.x - 9, y - 0.5f, 18, 1), Texture2D.whiteTexture);
                GUI.Label(new Rect(point.x - 60, y + 3, 120, 20), CharacterNames[i], actorLabel);
                GUI.color = old;
            }
        }

        static string EventName(AnimationEvent marker)
        {
            return string.IsNullOrEmpty(marker.stringParameter) ? marker.functionName : marker.stringParameter;
        }
    }
}
