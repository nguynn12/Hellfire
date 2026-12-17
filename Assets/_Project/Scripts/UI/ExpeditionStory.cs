using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Hellfire.UI
{
    internal sealed class ExpeditionStory : MonoBehaviour
    {
        private static ExpeditionStory _active;
        private RenderTexture _picture;
        private VideoPlayer _video;
        private Action _finished;
        private float _timeout;
        private bool _prepared;

        internal static bool IsOpen => _active;
        internal static void Play(int chapter, Action finished)
        {
            Close();
            var canvas = FindAnyObjectByType<Canvas>();
            if (!canvas)
            {
                finished?.Invoke();
                return;
            }

            var panel = InfernalTheme.Modal(canvas.rootCanvas.transform, "ExpeditionStory", 1190, 720);
            _active = panel.gameObject.AddComponent<ExpeditionStory>();
            _active._finished = finished;
            _active.Begin(chapter);
        }

        private void Begin(int chapter)
        {
            var title = chapter switch
            {
                1 => "CHAPTER I  ·  INFECTED EXCAVATION",
                2 => "CHAPTER II  ·  INFERNAL DUNGEON",
                _ => "CHAPTER III  ·  CITADEL"
            };
            InfernalTheme.Label(transform, "ChapterTitle", title, 0, 311, 1080, 48, 33);
            var picture = new GameObject("ChapterVideo", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            picture.transform.SetParent(transform, false);
            InfernalTheme.Place(picture.transform, new Vector2(.5f, .5f), 0, 6, 960, 540);
            picture.raycastTarget = false;
            _picture = new RenderTexture(960, 540, 0);
            picture.texture = _picture;
            var skip = InfernalTheme.ActionButton(transform, "ChapterContinue", "CONTINUE / SKIP", 0, -309, 340, 52, true);
            skip.onClick.AddListener(Finish);
            InfernalTheme.Focus(skip);

            // The source films have burned-in Vietnamese captions. Preserve them under StreamingAssets.
            // An English edition can use the same synchronized player and chapter mapping.
            string clip = chapter == 1 ? "HellfireIntro.en.mp4" : $"HellfireChapter{chapter:00}.en.mp4";
            string path = Path.Combine(Application.streamingAssetsPath, clip);
            if (!File.Exists(path))
            {
                picture.enabled = false;
                string story = chapter switch
                {
                    1 => "Seven years after the collapse, something is knocking from inside the mine.\n\nTake the elevator down, clear the excavation and find a way out.",
                    2 => "Beyond the mine lie the volcanic halls and frozen passages of the Infernal Dungeon.\n\nGather supplies, survive the descent and uncover the Ultimate Relic.",
                    _ => "The approach ends at the ancient Citadel.\n\nFight through its guarded halls and face the Hellfire Lord."
                };
                var caption = InfernalTheme.Label(transform, "ChapterStory", story, 0, 10, 960, 370, 34);
                caption.lineSpacing = 14f;
                _timeout = Time.realtimeSinceStartup + 10f;
                return;
            }

            _video = gameObject.AddComponent<VideoPlayer>();
            _video.playOnAwake = false;
            _video.renderMode = VideoRenderMode.RenderTexture;
            _video.targetTexture = _picture;
            _video.audioOutputMode = VideoAudioOutputMode.AudioSource;
            var audio = gameObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0f;
            _video.controlledAudioTrackCount = 1;
            _video.SetTargetAudioSource(0, audio);
            _video.source = VideoSource.Url;
            _video.url = path;
            _video.prepareCompleted += OnPrepared;
            _video.loopPointReached += OnEnded;
            _video.errorReceived += OnError;
            _timeout = Time.realtimeSinceStartup + 12f;
            _video.Prepare();
        }

        private void Update()
        {
            if (!_prepared && Time.realtimeSinceStartup > _timeout) Finish();
        }

        private void OnPrepared(VideoPlayer source)
        {
            _prepared = true;
            source.Play();
        }

        private void OnEnded(VideoPlayer _) => Finish();

        private void OnError(VideoPlayer _, string reason)
        {
            Debug.LogWarning($"[Expedition] Chapter video unavailable: {reason}");
            Finish();
        }

        private void Finish()
        {
            var callback = _finished;
            _finished = null;
            Close();
            callback?.Invoke();
        }

        internal static void Close()
        {
            if (!_active) return;
            _active.gameObject.SetActive(false);
            Destroy(_active.gameObject);
            _active = null;
        }

        private void OnDestroy()
        {
            if (_video)
            {
                _video.prepareCompleted -= OnPrepared;
                _video.loopPointReached -= OnEnded;
                _video.errorReceived -= OnError;
                _video.Stop();
            }
            if (_picture)
            {
                _picture.Release();
                Destroy(_picture);
            }
        }
    }
}
