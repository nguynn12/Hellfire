using System;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;


namespace Hellfire.UI
{
    public sealed class StoryIntro : MonoBehaviour
    {
        static StoryIntro active;
        VideoPlayer player;
        RenderTexture surface;
        Text status;
        static Font font;

        static Text Caption(Transform parent, string text, int size)
        {
            if(!font) font=Font.CreateDynamicFontFromOSFont(new[]{"Segoe UI","Noto Sans","Arial","DejaVu Sans"},24);
            var label=new GameObject("Caption",typeof(RectTransform),typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(parent,false);
            label.rectTransform.anchorMin=Vector2.zero;
            label.rectTransform.anchorMax=Vector2.one;
            label.rectTransform.sizeDelta=Vector2.zero;
            label.font=font;
            label.fontSize=size;
            label.fontStyle=FontStyle.Bold;
            label.alignment=TextAnchor.MiddleCenter;
            label.raycastTarget=false;
            label.color=new Color(1,.81f,.56f);
            label.text=text;
            return label;
        }
        Button skip;
        Action finished;
        GameObject oldFocus;
        float deadline;
        long previousFrame = -1;
        bool multiplayer;
        int openedFrame;

        public static bool IsOpen => active != null;

        public static void Play(Action onFinish, bool coop = false, int chapter = 1)
        {
            if (active) return;
            active = new GameObject("Hellfire intro",typeof(RectTransform),typeof(Canvas),
                typeof(CanvasScaler),typeof(GraphicRaycaster)).AddComponent<StoryIntro>();
            active.Begin(onFinish,coop,chapter);
        }

        public static void Close()
        {
            if (active) Destroy(active.gameObject);
        }

        void Begin(Action callback, bool coop, int chapter)
        {
            finished = callback;
            multiplayer = coop;
            openedFrame = Time.frameCount;
            var canvas=GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder=32000;
            var scaler=GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1280,720);
            scaler.matchWidthOrHeight=.5f;
            OperatorDesk.Box(transform,"Black",0,0,12000,12000,Color.black);
            var image=new GameObject("Movie",typeof(RectTransform),typeof(RawImage),typeof(AspectRatioFitter));
            image.transform.SetParent(transform,false);
            var fit=image.GetComponent<AspectRatioFitter>();
            fit.aspectRatio=16f/9f;
            fit.aspectMode=AspectRatioFitter.AspectMode.FitInParent;
            surface=new RenderTexture(1280,720,0,RenderTextureFormat.ARGB32);
            surface.Create();
            var raw=image.GetComponent<RawImage>();
            raw.texture=surface;
            raw.enabled=false;
            status=Caption(transform,"HELLFIRE",32);
            var box=OperatorDesk.Box(transform,"SkipIntro",-118,-35,198,43,new Color(.065f,.067f,.073f,.94f));
            box.anchorMin=box.anchorMax=Vector2.one;
            skip=box.gameObject.AddComponent<Button>();
            skip.targetGraphic=box.GetComponent<Image>();
            skip.navigation=new Navigation{mode=Navigation.Mode.None};
            Caption(box,"SKIP   /   SPACE",17);
            skip.onClick.AddListener(Complete);
            if(EventSystem.current)
            {
                oldFocus=EventSystem.current.currentSelectedGameObject;
                EventSystem.current.SetSelectedGameObject(skip.gameObject);
            }

            player=gameObject.AddComponent<VideoPlayer>();
            player.playOnAwake=false;
            player.isLooping=false;
            player.waitForFirstFrame=true;
            player.renderMode=VideoRenderMode.RenderTexture;
            player.targetTexture=surface;
            player.audioOutputMode=VideoAudioOutputMode.AudioSource;
            var audioSource=gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake=false;
            audioSource.spatialBlend=0;
            player.controlledAudioTrackCount=1;
            player.SetTargetAudioSource(0,audioSource);
            player.source=VideoSource.Url;
            string movie = chapter switch {
                2 => "HellfireChapter02.mp4",
                3 => "HellfireChapter03.mp4",
                _ => "HellfireIntro.mp4"
            };
            player.url=Path.Combine(Application.streamingAssetsPath,movie);
            Debug.Log($"[Story] Chapter {chapter} / {movie}");
            player.prepareCompleted+=Prepared;
            player.loopPointReached+=Ended;
            player.errorReceived+=Failed;
            deadline=Time.realtimeSinceStartup+12;
            player.Prepare();
        }

        void Prepared(VideoPlayer video)
        {
            if(finished!=null) video.Play();
        }
        void Ended(VideoPlayer video) => Complete();
        void Failed(VideoPlayer video,string message)
        {
            Debug.LogWarning("Intro unavailable: "+message);
            Complete();
        }

        void Update()
        {
            if (finished==null || Time.frameCount==openedFrame) return;
            var kb=Keyboard.current;
            if ((kb!=null && (kb.spaceKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame)) ||
                (Gamepad.current!=null && Gamepad.current.buttonEast.wasPressedThisFrame))
            {
                Complete();
                return;
            }
            if (player.isPlaying && player.frame>=0 && player.frame!=previousFrame)
            {
                if(previousFrame<0)
                {
                    GetComponentInChildren<RawImage>().enabled=true;
                    status.text="";
                }
                previousFrame=player.frame;
                deadline=Time.realtimeSinceStartup+10;
            }
            if (Time.realtimeSinceStartup>deadline) Failed(player,"Playback timed out.");
        }

        void Complete()
        {
            var callback=finished;
            if(callback==null) return;
            finished=null;
            player.Stop();
            GetComponentInChildren<RawImage>().enabled=false;
            skip.gameObject.SetActive(false);
            status.text=multiplayer?"Waiting for the party...":"Entering the dungeon...";
            callback();
        }

        void OnDestroy()
        {
            if(active==this) active=null;
            if(player)
            {
                player.prepareCompleted-=Prepared;
                player.loopPointReached-=Ended;
                player.errorReceived-=Failed;
                player.targetTexture=null;
                player.Stop();
            }
            if(surface){surface.Release();Destroy(surface);}
            if(EventSystem.current && oldFocus && oldFocus.activeInHierarchy)
                EventSystem.current.SetSelectedGameObject(oldFocus);
        }
    }
}
