using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRPrototype;

public class CubeSequence : MonoBehaviour
{
    [Header("Cubes (2 and 3 start hidden)")]
    public GameObject cube1;
    public GameObject cube2;
    public CubeFistGrab cube3;          // the one that cuts the arm

    [Header("After the third cube")]
    public float fadeDelay = 2f;        // seconds after pickup before the fade starts
    public float fadeDuration = 3f;     // how long the fade to black takes
    public string nextSceneName;        // must be added to File > Build Profiles > Scenes
    public bool fadeAudio = true;

    int step;                           // 0 = waiting for cube 1, 1 = waiting for cube 2, 2 = cube 3 is out
    bool fading;
    Renderer fadeRenderer;
    Material fadeMaterial;

    void Start()
    {
        if (cube1 != null) cube1.SetActive(true);
        if (cube2 != null) cube2.SetActive(false);
        if (cube3 != null)
        {
            cube3.gameObject.SetActive(false);
            cube3.onPickedUp.AddListener(OnCube3PickedUp);
        }
    }

    void OnDestroy()
    {
        if (cube3 != null) cube3.onPickedUp.RemoveListener(OnCube3PickedUp);
        if (fadeMaterial != null) Destroy(fadeMaterial);
    }

    // this object needs a Collider with "Is Trigger" on (the box)
    void OnTriggerEnter(Collider other)
    {
        if (step == 0 && cube1 != null && other.transform.IsChildOf(cube1.transform))
        {
            step = 1;
            if (cube2 != null) cube2.SetActive(true);
        }
        else if (step == 1 && cube2 != null && other.transform.IsChildOf(cube2.transform))
        {
            step = 2;
            if (cube3 != null) cube3.gameObject.SetActive(true);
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
            t += Time.unscaledDeltaTime / Mathf.Max(fadeDuration, 0.01f);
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

    // a black quad in front of the camera (a normal UI canvas doesn't show in VR)
    void CreateFadeQuad()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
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