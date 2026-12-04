using UnityEngine;

// Keeps the haze, beams, vignette and dust framed by the game camera. Only reads the camera,
// so Cinemachine, zoom triggers and camera locks behave exactly as before.
[DefaultExecutionOrder(1000)]
public class StageAtmosphere : MonoBehaviour
{
    [System.Serializable]
    private struct Beam { public Transform pivot; public float swayDegrees; public float period; }

    [SerializeField] private Transform frame;           // authored for a 16:9 view of half-height 1
    [SerializeField] private Transform stage;           // follows height only, so beams and wings stay put on the stage
    [SerializeField] private Transform wings;           // masks the empty space either side of the set
    [SerializeField] private ParticleSystem dust;
    [SerializeField] private Beam[] beams;

    private Camera cam;
    private Vector3[] restAngles;

    private void Start()
    {
        restAngles = new Vector3[beams.Length];
        for (int i = 0; i < beams.Length; i++) restAngles[i] = beams[i].pivot.localEulerAngles;
        FollowCamera();
        if (dust != null) { dust.Clear(); dust.Simulate(dust.main.duration, true, true); dust.Play(); }
    }

    private void LateUpdate()
    {
        FollowCamera();
        for (int i = 0; i < beams.Length; i++)
        {
            float a = Mathf.Sin(Time.time * Mathf.PI * 2f / beams[i].period + i * 1.7f) * beams[i].swayDegrees;
            beams[i].pivot.localEulerAngles = restAngles[i] + new Vector3(0f, 0f, a);
        }
    }

    private void FollowCamera()
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        Vector3 p = cam.transform.position;
        frame.position = new Vector3(p.x, p.y, 0f);
        float s = cam.orthographicSize;
        frame.localScale = new Vector3(s, s, 1f);
        stage.position = new Vector3(0f, p.y, 0f);
        stage.localScale = new Vector3(s, s, 1f);
        wings.position = new Vector3(0f, p.y, 0f);
        wings.localScale = new Vector3(1f, s, 1f);
        if (dust != null) dust.transform.position = frame.position;
    }
}
