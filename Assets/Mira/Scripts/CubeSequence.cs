
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRPrototype;

public class CubeSequence : MonoBehaviour
{
    [Header("Cubes")]
    public GameObject cube1;
    public GameObject cube2;
    public CubeFistGrab cube3;

    [Header("Spawn Sound")]
    public AudioSource audioSource;
    public AudioClip energySpawnSound;

    [Header("After the third cube")]
    public float fadeDelay = 2f;
    public float fadeDuration = 3f;
    public string nextSceneName;
    public bool fadeAudio = true;

    int step;
    bool fading;

    Renderer fadeRenderer;
    Material fadeMaterial;

    void Start()
    {
        if (cube1 != null)
            cube1.SetActive(true);

        if (cube2 != null)
            cube2.SetActive(false);

        if (cube3 != null)
        {
            cube3.gameObject.SetActive(false);
            cube3.onPickedUp.AddListener(OnCube3PickedUp);
        }
    }

    void OnDestroy()
    {
        if (cube3 != null)
            cube3.onPickedUp.RemoveListener(OnCube3PickedUp);

        if (fadeMaterial != null)
            Destroy(fadeMaterial);
    }

    void OnTriggerEnter(Collider other)
    {
        if (step == 0 && cube1 != null &&
            (other.gameObject == cube1 ||
             other.transform.IsChildOf(cube1.transform)))
        {
            cube1.SetActive(false);

            step = 1;

            SpawnCube2();
        }

        else if (step == 1 && cube2 != null &&
            (other.gameObject == cube2 ||
             other.transform.IsChildOf(cube2.transform)))
        {
            cube2.SetActive(false);

            step = 2;

            SpawnCube3();
        }
    }

    void SpawnCube2()
    {
        if (cube2 != null)
            cube2.SetActive(true);

        PlaySpawnSound();
    }

    void SpawnCube3()
    {
        if (cube3 != null)
            cube3.gameObject.SetActive(true);

        PlaySpawnSound();
    }

    void PlaySpawnSound()
    {
        if (audioSource != null && energySpawnSound != null)
        {
            audioSource.PlayOneShot(energySpawnSound);
        }
    }

    void OnCube3PickedUp()
    {
        if (fading) return;

        fading = true;
        StartCoroutine(FadeAndLoad());
    }

    IEnumerator FadeAndLoad()
    {
        yield return new WaitForSeconds(fadeDelay);

        CreateFadeQuad();

        float t = 0f;

        while (t < 1f)
        {
            t += Time.unscaledDeltaTime /
                 Mathf.Max(fadeDuration, 0.01f);

            float a = Mathf.Clamp01(t);

            if (fadeMaterial != null)
                fadeMaterial.color = new Color(0f, 0f, 0f, a);

            if (fadeAudio)
                AudioListener.volume = 1f - a;

            yield return null;
        }

        AudioListener.volume = 1f;

        if (!string.IsNullOrEmpty(nextSceneName))
            SceneManager.LoadScene(nextSceneName);
        else
            Debug.LogWarning("CubeSequence: nextSceneName is empty");
    }

    void CreateFadeQuad()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        GameObject quad = GameObject.CreatePrimitive(
            PrimitiveType.Quad);

        quad.name = "FadeQuad";

        Destroy(quad.GetComponent<Collider>());

        quad.transform.SetParent(cam.transform, false);
        quad.transform.localPosition = new Vector3(0f, 0f, 0.2f);
        quad.transform.localScale = new Vector3(3f, 3f, 1f);

        Shader shader = Shader.Find("Sprites/Default");

        fadeMaterial = new Material(shader);
        fadeMaterial.color = new Color(0f, 0f, 0f, 0f);
        fadeMaterial.renderQueue = 5000;

        fadeRenderer = quad.GetComponent<Renderer>();
        fadeRenderer.material = fadeMaterial;
    }
}
