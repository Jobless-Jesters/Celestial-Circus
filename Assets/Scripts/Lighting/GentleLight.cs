using UnityEngine;
using UnityEngine.Rendering.Universal;

// Slow breathing for a light and, optionally, its bloom sprite. Smooth noise, unlike Flickering.
public class GentleLight : MonoBehaviour
{
    [SerializeField] private Light2D target;
    [SerializeField] private SpriteRenderer bloom;
    [SerializeField, Range(0f, 0.4f)] private float amount = 0.1f;
    [SerializeField] private float speed = 0.35f;

    private float baseIntensity, baseAlpha, seed;

    private void Awake()
    {
        if (target != null) baseIntensity = target.intensity;
        if (bloom != null) baseAlpha = bloom.color.a;
        seed = transform.position.x * 0.37f + transform.position.y * 0.71f; // neighbours drift out of step
    }

    private void Update()
    {
        float k = 1f + (Mathf.PerlinNoise(seed, Time.time * speed) - 0.5f) * 2f * amount;
        if (target != null) target.intensity = baseIntensity * k;
        if (bloom != null) { Color c = bloom.color; c.a = baseAlpha * k; bloom.color = c; }
    }
}
