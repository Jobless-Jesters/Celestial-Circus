using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Cinemachine;
using Unity.VisualScripting;

public class CameraManager : MonoBehaviour
{
    //Singleton pattern
    private static CameraManager _instance;
    public static CameraManager Instance { get { return _instance; } }

    [Header("Damping Controls During Jump/Fall")]
    [SerializeField] private float fallPanAmount = 0.25f;
    [SerializeField] private float fallYPanTime = 0.35f;
    public float fallSpeedYDampingChangeThreshold = -15f;
    public bool isLerpingYDamping { get; private set; }
    public bool lerpedFromPlayerFalling { get; set; }

    // Coroutines are saved to prevent interference
    private Coroutine lerpYPanCoroutine;
    private Coroutine panCameraCoroutine;
    private Coroutine followTransitionCoroutine;

    // Camera and camera body
    public CinemachineVirtualCamera currentCamera;
    private CinemachineFramingTransposer framingTransposer;

    // For hugging the camera to the player when they start falling
    private float normYPanAmount;
    private Vector2 startingTrackedObjectOffset;

    [SerializeField] Transform cameraLevelTransform; // the lock on transform
    [SerializeField] private float ogLensOrthoSize = 15.76f;  // Our original ortho size

    void Awake()
    {
        // Simple singleton pattern
        if (_instance == null)
        {
            _instance = this;
        }

        framingTransposer = currentCamera.GetCinemachineComponent<CinemachineFramingTransposer>();
        normYPanAmount = framingTransposer.m_YDamping;
        startingTrackedObjectOffset = framingTransposer.m_TrackedObjectOffset;
    }

    public void setFollowPlayer(Transform followTarget)
    {
        TransitionFollow(followTarget, followTarget.position);
    }

    public void setFollowLockOn(Vector3 newPos)
    {
        TransitionFollow(cameraLevelTransform, newPos);
    }

    private void TransitionFollow(Transform followTarget, Vector3 targetPosition)
    {
        // Smooths out transitions between lock on and player following
        if (followTransitionCoroutine != null) StopCoroutine(followTransitionCoroutine);
        cameraLevelTransform.position = currentCamera.Follow.position;
        currentCamera.Follow = cameraLevelTransform;
        followTransitionCoroutine = StartCoroutine(FollowTransition(followTarget, targetPosition));
    }

    private IEnumerator FollowTransition(Transform followTarget, Vector3 targetPosition)
    {
        // Smoothly move the camera to the target position
        Vector3 startPosition = cameraLevelTransform.position;
        float elapsedTime = 0f;
        while (elapsedTime < 0.25f)
        {
            elapsedTime += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsedTime / 0.25f);
            cameraLevelTransform.position = Vector3.Lerp(startPosition, followTarget == cameraLevelTransform ? targetPosition : followTarget.position, t);
            yield return null;
        }
        if (followTarget != cameraLevelTransform) currentCamera.Follow = followTarget;
        followTransitionCoroutine = null;
    }

    public void LerpYDamping(bool isPlayerFalling)
    {
        if (lerpYPanCoroutine != null)
        {
            StopCoroutine(lerpYPanCoroutine);
        }

        isLerpingYDamping = false;
        lerpYPanCoroutine = StartCoroutine(LerpYAction(isPlayerFalling));
    }

    private IEnumerator LerpYAction(bool isPlayerFalling)
    {
        isLerpingYDamping = true;

        float startDampAmount = framingTransposer.m_YDamping;
        float endDampAmount = 0f;

        if (isPlayerFalling)
        {
            endDampAmount = fallPanAmount;
            lerpedFromPlayerFalling = true;
        }
        else
        {
            endDampAmount = normYPanAmount;
        }

        float elapsedTime = 0f;
        while (elapsedTime < fallYPanTime)
        {
            elapsedTime += Time.deltaTime;

            float t = Mathf.SmoothStep(0f, 1f, elapsedTime / fallYPanTime);
            float lerpedPanAmount = Mathf.Lerp(startDampAmount, endDampAmount, t);
            framingTransposer.m_YDamping = lerpedPanAmount;

            yield return null;
        }

        framingTransposer.m_YDamping = endDampAmount;
        isLerpingYDamping = false;
        lerpYPanCoroutine = null;
    }

    public void PanCameraOnContact(float panDistance, float panTime, float zoomTime, PanDirection panDirection, float zoom, bool panToStartingPos)
    {
        if (panCameraCoroutine != null)
        {
            StopCoroutine(panCameraCoroutine);
        }

        panCameraCoroutine = StartCoroutine(CameraPanCoroutine(panDistance, panTime, zoomTime, panDirection, zoom, panToStartingPos));
    }

    private IEnumerator CameraPanCoroutine(float panDistance, float panTime, float zoomTime, PanDirection panDirection, float zoom, bool panToStartingPos)
    {
        // init start and end points
        Vector2 endPos = Vector2.zero;
        Vector2 startPos = Vector2.zero;
        float startLensOrthoSize = 0f;
        float endLensOrthoSize = 0f;

        // handle pan from trigger (pan/zoom out)
        if (!panToStartingPos)
        {
            switch (panDirection)
            {
                case PanDirection.Up:
                    endPos = Vector2.up;
                    break;
                case PanDirection.Down:
                    endPos = Vector2.down;
                    break;
                case PanDirection.Left:
                    endPos = Vector2.left;
                    break;
                case PanDirection.Right:
                    endPos = Vector2.right;
                    break;
            }

            endPos *= panDistance;
            startPos = framingTransposer.m_TrackedObjectOffset;
            endPos += startingTrackedObjectOffset;

            // Always start on the current camera size to avoid jarring switches between sizes
            startLensOrthoSize = currentCamera.m_Lens.OrthographicSize;
            endLensOrthoSize = zoom;
        }
        else // pan/zoom back to original position
        {
            startPos = framingTransposer.m_TrackedObjectOffset;
            endPos = startingTrackedObjectOffset;

            // Always start on the current camera size to avoid jarring switches between sizes
            startLensOrthoSize = currentCamera.m_Lens.OrthographicSize;
            endLensOrthoSize = ogLensOrthoSize;
        }

        float elapsedTime = 0f;
        // Allow for the coroutine to run as long as the larger of the the two times
        while (elapsedTime < panTime || elapsedTime < zoomTime)
        {
            elapsedTime += Time.deltaTime;

            // Calculate pan and zoom transformations
            float panT = panTime <= 0f
                ? 1f
                : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsedTime / panTime));
            float zoomT = zoomTime <= 0f
                ? 1f
                : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsedTime / zoomTime));

            // Lerp between the two positions/lens sizes
            framingTransposer.m_TrackedObjectOffset = Vector2.Lerp(startPos, endPos, panT);
            currentCamera.m_Lens.OrthographicSize = Mathf.Lerp(startLensOrthoSize, endLensOrthoSize, zoomT);
            yield return null;
        }

        framingTransposer.m_TrackedObjectOffset = endPos;
        currentCamera.m_Lens.OrthographicSize = endLensOrthoSize;
    }
}