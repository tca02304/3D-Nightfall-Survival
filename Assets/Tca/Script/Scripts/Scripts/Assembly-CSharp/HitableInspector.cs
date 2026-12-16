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
		base.transform.localScale = Vector3.one * 0.0105f;
		if (maxBar != null)
		{
			maxBar.rectTransform.sizeDelta = new Vector2(132f, 18f);
			maxBar.color = new Color(0.38f, 0.04f, 0.04f, 0.95f);
			maxBar.CrossFadeAlpha(0f, 0f, ignoreTimeScale: true);
		}
		if (hpBar != null)
		{
			hpBar.color = new Color(0.28f, 0.78f, 0.14f, 1f);
			hpBar.CrossFadeAlpha(0f, 0f, ignoreTimeScale: true);
		}
		if (overlay != null)
		{
			if (maxBar != null && overlay.transform.parent == maxBar.transform && maxBar.transform.parent != null)
			{
				overlay.transform.SetParent(maxBar.transform.parent, false);
			}
			overlay.rectTransform.SetAsFirstSibling();
			overlay.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
			overlay.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
			overlay.rectTransform.pivot = new Vector2(0.5f, 0.5f);
			overlay.rectTransform.anchoredPosition = new Vector2(0f, 11f);
			overlay.rectTransform.sizeDelta = new Vector2(166f, 58f);
			overlay.color = new Color(0f, 0f, 0f, 0.58f);
			overlay.CrossFadeAlpha(0f, 0f, ignoreTimeScale: true);
		}
		if (info != null)
		{
			info.color = Color.white;
			info.fontSize = 20f;
			info.rectTransform.anchoredPosition = new Vector2(0f, 24f);
			info.CrossFadeAlpha(0f, 0f, ignoreTimeScale: true);
		}
		if (hp != null)
		{
			hp.CrossFadeAlpha(0f, 0f, ignoreTimeScale: true);
			hp.gameObject.SetActive(false);
		}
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

	private void LateUpdate()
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
					|| component.CompareTag("NoHpBar")
					|| hitInfo.collider.CompareTag("NoHpBar")
					|| component.GetComponentInParent<Interactable>() != null
					|| component.GetComponentInParent<BuildDestruction>() != null
					|| component.GetComponentInParent<SpawnChestsInLocations>() != null
					|| component.transform.root.name.Contains("House")
					|| component.transform.root.name.Contains("Cart")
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
				if (hp != null) hp.CrossFadeAlpha(0f, 0f, ignoreTimeScale: true);
				if (overlay != null) overlay.CrossFadeAlpha(1f, 0.25f, ignoreTimeScale: true);
				if (hpBar != null)
				{
					hpBar.transform.localScale = new Vector3(Mathf.Clamp01((float)currentResource.hp / Mathf.Max(1, currentResource.maxHp)), 1f, 1f);
				}

				Vector3 objCenter = hitInfo.collider != null ? hitInfo.collider.bounds.center : currentResource.transform.position;
				Vector3 toCam = playerCam.position - objCenter;
				toCam.y = 0f;
				toCam = toCam.sqrMagnitude > 0.0001f ? toCam.normalized : -playerCam.forward;
				float baseY = currentResource.transform.position.y;
				float desiredY = Mathf.Clamp(objCenter.y + 0.2f, baseY + 1.15f, baseY + 2.0f);
				float halfExtent = hitInfo.collider != null ? Mathf.Min(1.6f, Mathf.Max(hitInfo.collider.bounds.extents.x, hitInfo.collider.bounds.extents.z)) : 0.5f;
				base.transform.position = new Vector3(objCenter.x, desiredY, objCenter.z) + toCam * (halfExtent + 0.35f);
			}
			if ((bool)currentResource)
			{
				ratio = Mathf.Clamp01((float)currentResource.hp / Mathf.Max(1, currentResource.maxHp));
				base.transform.rotation = playerCam.rotation;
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
