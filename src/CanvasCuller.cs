using UI.Map;
using UnityEngine;

public sealed class CanvasCuller : MonoBehaviour
{
	private static readonly Plane[] Planes = new Plane[6];

	private static Camera? cachedCamera;

	private static int cachedFrame = -1;

	private Canvas canvas;

	public float radius = 30f;

	private void Awake()
	{
		canvas = GetComponent<Canvas>();
	}

	private void LateUpdate()
	{
		if (canvas == null)
		{
			return;
		}
		Camera camera = MapBuilder.Shared?.mapCamera;
		if (camera == null)
		{
			canvas.enabled = true;
			return;
		}
		if (cachedFrame != Time.frameCount || cachedCamera != camera)
		{
			System.Array.Copy(GeometryUtility.CalculateFrustumPlanes(camera), Planes, Planes.Length);
			cachedFrame = Time.frameCount;
			cachedCamera = camera;
		}
		canvas.enabled = InsideFrustum(transform.position, Mathf.Max(0f, radius));
	}

	private void OnDisable()
	{
		if (canvas != null)
		{
			canvas.enabled = true;
		}
		cachedCamera = null;
		cachedFrame = -1;
	}

	public void RequestUpdateCullingPosition()
	{
		cachedFrame = -1;
	}

	// GeometryUtility.TestPlanesAABB for a cube of half-size `half`, written out because the
	// game's Unity only offers it with an overload the build's reference libraries can't resolve.
	private static bool InsideFrustum(Vector3 center, float half)
	{
		foreach (Plane plane in Planes)
		{
			Vector3 n = plane.normal;
			float reach = half * (Mathf.Abs(n.x) + Mathf.Abs(n.y) + Mathf.Abs(n.z));
			if (plane.GetDistanceToPoint(center) < -reach)
			{
				return false;
			}
		}
		return true;
	}
}
