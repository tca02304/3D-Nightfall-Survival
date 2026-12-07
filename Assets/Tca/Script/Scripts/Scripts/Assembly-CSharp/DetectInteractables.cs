using TMPro;
using UnityEngine;

public class DetectInteractables : MonoBehaviour
{
	public LayerMask whatIsInteractable;

	public GameObject interactUiPrefab;

	private Transform interactUi;

	private TextMeshProUGUI interactText;

	private Transform playerCam;

	public static DetectInteractables Instance;

	private Collider currentCollider;

	public Interactable currentInteractable { get; private set; }

	private void Awake()
	{
		Instance = this;
		if (interactUiPrefab != null)
		{
			interactUi = Object.Instantiate(interactUiPrefab).transform;
			interactText = interactUi.GetComponentInChildren<TextMeshProUGUI>();
			if (interactText != null && interactText.fontMaterial != null)
			{
				interactText.fontMaterial.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
			}
			interactUi.gameObject.SetActive(value: false);
		}
	}

	private void Start()
	{
		if (PlayerMovement.Instance != null)
		{
			playerCam = PlayerMovement.Instance.playerCam;
		}
	}

	private void Update()
	{
		if (playerCam == null)
		{
			if (PlayerMovement.Instance == null)
			{
				return;
			}
			playerCam = PlayerMovement.Instance.playerCam;
			if (playerCam == null)
			{
				return;
			}
		}
		if (OtherInput.Instance != null && OtherInput.lockCamera)
		{
			if (interactUi != null && interactUi.gameObject.activeSelf)
			{
				interactUi.gameObject.SetActive(value: false);
			}
			currentCollider = null;
			currentInteractable = null;
			return;
		}
		RaycastHit[] hits = Physics.SphereCastAll(playerCam.position, 1.5f, playerCam.forward, 4f, ~LayerMask.GetMask("Player", "ViewModel"));
		System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
		Collider bestCollider = null;
		Interactable bestInteractable = null;
		for (int i = 0; i < hits.Length; i++)
		{
			Collider col = hits[i].collider;
			Interactable interactable = col.GetComponent<Interactable>() ?? col.GetComponentInParent<Interactable>();
			if (interactable == null)
			{
				continue;
			}
			if (col.isTrigger)
			{
				bestCollider = col;
				bestInteractable = interactable;
				break;
			}
			if (bestCollider == null)
			{
				bestCollider = col;
				bestInteractable = interactable;
			}
		}

		if (bestCollider != null && bestInteractable != null)
		{
			if (currentCollider == bestCollider)
			{
				if (interactText != null && currentInteractable != null)
				{
					interactText.text = currentInteractable.GetName() ?? "";
				}
			}
			else
			{
				currentInteractable = bestInteractable;
				currentCollider = bestCollider;
				if (interactUi != null)
				{
					interactUi.gameObject.SetActive(value: true);
					Bounds b = bestCollider.bounds;
					Vector3 topPos = b.center + Vector3.up * (b.extents.y + 0.35f);
					if (topPos.y > playerCam.position.y + 1.4f)
					{
						topPos.y = playerCam.position.y + 1.0f;
						Vector3 toCam = (playerCam.position - b.center);
						toCam.y = 0f;
						if (toCam.sqrMagnitude > 0.001f)
						{
							topPos += toCam.normalized * (Mathf.Max(b.extents.x, b.extents.z) + 0.4f);
						}
					}
					interactUi.transform.position = topPos;
				}
				if (interactText != null)
				{
					interactText.text = currentInteractable.GetName() ?? "";
					interactText.CrossFadeAlpha(1f, 0.25f, ignoreTimeScale: false);
				}
			}
		}
		else
		{
			currentCollider = null;
			currentInteractable = null;
			if (interactText != null)
			{
				interactText.CrossFadeAlpha(0f, 0.15f, ignoreTimeScale: false);
			}
		}
	}
}
