using System.Collections;
using UnityEngine;

// Mueve la cámara de un tablero a otro con una transición suave.
// Ponlo en la Main Camera.
public class CameraController : MonoBehaviour
{
    [SerializeField] private float moveDuration = 0.6f; // 0 = salto instantáneo
    [SerializeField] private AnimationCurve ease = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    private Coroutine moving;
    private Camera boardCamera;
    private float boardZoom;
    private Vector3 destination;
    private float minimumHalfWidth;

    public bool IsMoving => moving != null;

    private void Awake()
    {
        boardCamera = GetComponent<Camera>();
        if (boardCamera != null) boardZoom = boardCamera.orthographicSize;
    }

    public void MoveTo(Gridmanager grid, bool instant = false)
    {
        Vector3 worldPos = grid.transform.position;
        var target = new Vector3(worldPos.x, worldPos.y, transform.position.z); // conserva la Z
        minimumHalfWidth = (grid.cols + 0.8f) * grid.cellSize / 2f;

        if (!instant && moving != null && destination == target) return;
        if (moving != null) StopCoroutine(moving);
        destination = target;

        if (instant || moveDuration <= 0f || (transform.position - target).sqrMagnitude < 0.0001f)
        {
            transform.position = target;
            FitBoard();
            moving = null;
            return;
        }

        moving = StartCoroutine(MoveRoutine(target));
    }

    private IEnumerator MoveRoutine(Vector3 target)
    {
        Vector3 start = transform.position;
        float startingZoom = boardCamera != null ? boardCamera.orthographicSize : boardZoom;
        float t = 0f;

        while (t < moveDuration)
        {
            t += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(t / moveDuration);
            float k = ease.Evaluate(progress);
            transform.position = Vector3.LerpUnclamped(start, target, k);
            if (boardCamera != null && boardCamera.orthographic)
                boardCamera.orthographicSize = Mathf.Lerp(startingZoom, FittedZoom, k)
                    + FittedZoom * 0.045f * Mathf.Sin(Mathf.PI * k);
            yield return null;
        }

        transform.position = target;
        FitBoard();
        moving = null;
    }

    private float FittedZoom => Mathf.Max(boardZoom, minimumHalfWidth / Mathf.Max(0.01f, boardCamera.aspect));

    private void LateUpdate()
    {
        if (!IsMoving && minimumHalfWidth > 0f) FitBoard();
    }

    private void FitBoard()
    {
        if (boardCamera != null && boardCamera.orthographic) boardCamera.orthographicSize = FittedZoom;
    }
}
