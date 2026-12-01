using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class SoundManager : MonoBehaviour
{
    public enum Context { Menu, Lobby, Battle }
    public enum Cue { Click, Roll, Result, Hit, Miss }

    private static SoundManager instance;
    private readonly AudioSource[] music = new AudioSource[2];
    private AudioSource effects;
    private Context? context;
    private Coroutine fade;
    private int current;
    private const float MusicVolume = 0.38f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        if (instance != null) return;
        var root = new GameObject(nameof(SoundManager));
        DontDestroyOnLoad(root);
        instance = root.AddComponent<SoundManager>();
    }

    private void Awake()
    {
        for (int i = 0; i < music.Length; i++)
        {
            music[i] = gameObject.AddComponent<AudioSource>();
            music[i].playOnAwake = false;
            music[i].loop = true;
            music[i].volume = 0f;
        }
        effects = gameObject.AddComponent<AudioSource>();
        effects.playOnAwake = false;
        effects.volume = 0.42f;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "Gameplay_MBOPS")
        {
            SetContext(Context.Menu);
            return;
        }
        SetContext(Gamesettings.HasSelection && Gamesettings.Mode == GameMode.Online
            ? Context.Lobby : Context.Battle);
    }

    public static void SetContext(Context next)
    {
        if (instance != null) instance.ChangeMusic(next);
    }

    public static void Play(Cue cue)
    {
        if (instance == null) return;
        var clip = Resources.Load<AudioClip>("MicrobeAudio/" + cue);
        if (clip != null) instance.effects.PlayOneShot(clip);
    }

    private void ChangeMusic(Context next)
    {
        if (context == next) return;
        var clip = Resources.Load<AudioClip>("MicrobeAudio/" + next);
        if (clip == null) return;
        context = next;
        if (fade != null) StopCoroutine(fade);

        int nextIndex = music[current].volume >= music[1 - current].volume ? 1 - current : current;
        var incoming = music[nextIndex];
        var outgoing = music[1 - nextIndex];
        incoming.clip = clip;
        incoming.volume = 0f;
        incoming.Play();
        current = nextIndex;
        fade = StartCoroutine(Crossfade(outgoing, incoming));
    }

    private static IEnumerator Crossfade(AudioSource outgoing, AudioSource incoming)
    {
        const float duration = 0.65f;
        float startVolume = outgoing.volume;
        for (float time = 0f; time < duration; time += Time.unscaledDeltaTime)
        {
            float progress = Mathf.SmoothStep(0f, 1f, time / duration);
            outgoing.volume = Mathf.Lerp(startVolume, 0f, progress);
            incoming.volume = Mathf.Lerp(0f, MusicVolume, progress);
            yield return null;
        }
        outgoing.Stop();
        outgoing.volume = 0f;
        incoming.volume = MusicVolume;
    }
}
