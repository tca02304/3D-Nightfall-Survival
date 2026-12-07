using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class HitableInspector : MonoBehaviour
{
	public LayerMask whatIsObject;

	private GameObject child;

	public TextMeshProUGUI hp;

	public TextMeshProUGUI info;

	public Image hpBar;

	public Image maxBar;

	public Image overlay;

	private Vector3 desiredPosition;

	private float speed = 2f;

	private Hitable currentResource;

	private bool show;

	private Vector3 offsetPos = Vector3.zero;

	private float maxResourceDistance = 15f;

	private float maxMobDistance = 100f;

	private float ratio;

	private void Awake()
	{
		if (base.transform.childCount > 0)
		{
			child = base.transform.GetChild(0).gameObject;
		}
		ApplyAlwaysOnTopMaterial(maxBar);
		ApplyAlwaysOnTopMaterial(hpBar);
		ApplyAlwaysOnTopMaterial(overlay);
		if (info != null && info.fontMaterial != null)
		{
			info.fontMaterial.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
		}
		if (hp != null && hp.fontMaterial != null)
		{
			hp.fontMaterial.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
		}
		if (maxBar != null) maxBar.CrossFadeAlpha(0f, 0f, ignoreTimeScale: true);
		if (hpBar != null) hpBar.CrossFadeAlpha(0f, 0f, ignoreTimeScale: true);
		if (overlay != null) overlay.CrossFadeAlpha(0f, 0f, ignoreTimeScale: true);
		if (info != null) info.CrossFadeAlpha(0f, 0f, ignoreTimeScale: true);
		if (hp != null) hp.CrossFadeAlpha(0f, 0f, ignoreTimeScale: true);
	}

	private void ApplyAlwaysOnTopMaterial(Image img)
	{
		if (img == null)
		{
			return;
		}
		Shader uiShader = Shader.Find("UI/Default");
		if (uiShader != null)
		{
			Material mat = new Material(uiShader);
			mat.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
			img.material = mat;
		}
	}

	private void Update()
	{
		if (!PlayerMovement.Instance)
		{
			return;
		}
		Transform playerCam = PlayerMovement.Instance.playerCam;
		if (Physics.Raycast(playerCam.position, playerCam.forward, out var hitInfo, maxMobDistance, whatIsObject))
		{
			Hitable component = hitInfo.collider.GetComponentInParent<Hitable>();
			if (component != null)
			{
				bool isEnemy = component.gameObject.layer == LayerMask.NameToLayer("Enemy");
				bool isBuiltObject = component.CompareTag("Build")
					|| hitInfo.collider.CompareTag("Build")
					|| component.GetComponentInParent<Interactable>() != null
					|| (ResourceManager.Instance != null && ResourceManager.Instance.builds != null && ResourceManager.Instance.builds.ContainsKey(component.GetId()));
				if (isEnemy || isBuiltObject)
				{
					component = null;
				}
			}
			bool flag = true;
			if (component != null && component.gameObject.layer != LayerMask.NameToLayer("Enemy") && hitInfo.distance > maxResourceDistance)
			{
				flag = false;
				currentResource = null;
			}
			if ((currentResource != component && component != null) & flag)
			{
				currentResource = component;
				show = true;
				if (maxBar != null) maxBar.CrossFadeAlpha(1f, 0.25f, ignoreTimeScale: true);
				if (hpBar != null) hpBar.CrossFadeAlpha(1f, 0.25f, ignoreTimeScale: true);
				if (info != null)
				{
					info.CrossFadeAlpha(1f, 0.25f, ignoreTimeScale: true);
					info.text = component.entityName;
				}
				if (hp != null) hp.CrossFadeAlpha(1f, 0.25f, ignoreTimeScale: true);
				if (overlay != null) overlay.CrossFadeAlpha(1f, 0.25f, ignoreTimeScale: true);
				if (hpBar != null)
				{
					hpBar.transform.localScale = new Vector3(Mathf.Clamp01((float)currentResource.hp / Mathf.Max(1, currentResource.maxHp)), 1f, 1f);
				}
			}
			if ((bool)currentResource)
			{
				Vector3 targetPos = hitInfo.point;
				Vector3 toCam = playerCam.position - targetPos;
				toCam.y = 0f;
				if (toCam.sqrMagnitude > 0.0001f)
				{
					toCam.Normalize();
				}
				else
				{
					toCam = -playerCam.forward;
					toCam.y = 0f;
					toCam.Normalize();
				}

				float desiredY = hitInfo.point.y + 0.4f;
				if (currentResource.gameObject.layer == LayerMask.NameToLayer("Enemy"))
				{
					float topY = hitInfo.collider.ClosestPoint(hitInfo.collider.transform.position + Vector3.up * 10f).y;
					desiredY = topY + 0.45f;
				}
				else
				{
					float minY = currentResource.transform.position.y + 1.1f;
					float maxY = playerCam.position.y + 0.8f;
					desiredY = Mathf.Clamp(desiredY, minY, Mathf.Max(minY, maxY));
				}

				ratio = Mathf.Clamp01((float)currentResource.hp / Mathf.Max(1, currentResource.maxHp));
				if (hp != null)
				{
					hp.text = $"{currentResource.hp}/{currentResource.maxHp}";
				}
				float pushDist = Mathf.Min(0.65f, hitInfo.distance * 0.45f);
				Vector3 position = new Vector3(targetPos.x, desiredY, targetPos.z) + toCam * pushDist;
				base.transform.position = position;
			}
			else
			{
				show = false;
				if (maxBar != null) maxBar.CrossFadeAlpha(0f, 0.25f, ignoreTimeScale: true);
				if (hpBar != null) hpBar.CrossFadeAlpha(0f, 0.25f, ignoreTimeScale: true);
				if (overlay != null) overlay.CrossFadeAlpha(0f, 0.25f, ignoreTimeScale: true);
				if (info != null) info.CrossFadeAlpha(0f, 0.25f, ignoreTimeScale: true);
				if (hp != null) hp.CrossFadeAlpha(0f, 0.25f, ignoreTimeScale: true);
			}
		}
		else
		{
			if ((bool)currentResource || show)
			{
				show = false;
				if (maxBar != null) maxBar.CrossFadeAlpha(0f, 0.25f, ignoreTimeScale: true);
				if (hpBar != null) hpBar.CrossFadeAlpha(0f, 0.25f, ignoreTimeScale: true);
				if (info != null) info.CrossFadeAlpha(0f, 0.25f, ignoreTimeScale: true);
				if (hp != null) hp.CrossFadeAlpha(0f, 0.25f, ignoreTimeScale: true);
				if (overlay != null) overlay.CrossFadeAlpha(0f, 0.25f, ignoreTimeScale: true);
			}
			currentResource = null;
		}
		if (hpBar != null)
		{
			hpBar.transform.localScale = Vector3.Lerp(hpBar.transform.localScale, new Vector3(ratio, 1f, 1f), Time.deltaTime * 4f);
		}
	}
}
