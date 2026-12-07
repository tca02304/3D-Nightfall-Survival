using System.Collections.Generic;
using UnityEngine;

public class Item : MonoBehaviour
{
	public float pickupDelay = 0.85f;

	public int objectID;

	private bool pickedUp;

	private bool readyToPickUp;

	private Material outlineMat;

	public GameObject powerupParticles;

	public InventoryItem item { get; set; }

	public Powerup powerup { get; set; }

	private static readonly Dictionary<Mesh, Mesh> smoothMeshCache = new Dictionary<Mesh, Mesh>();

	private void Awake()
	{
		outlineMat = GetComponent<MeshRenderer>().material;
		Invoke("ReadyToPickup", pickupDelay);
		if (LocalClient.serverOwner)
		{
			Invoke("DespawnItem", 300f);
		}
	}

	private void Start()
	{
		if ((bool)item && item.tag == InventoryItem.ItemTag.Gem)
		{
			Map.Instance.AddMarker(base.transform, Map.MarkerType.Gem, item.sprite.texture, Color.white);
		}
	}

	public void UpdateMesh()
	{
		Mesh assignedMesh = null;
		if ((bool)powerup)
		{
			ApplySourceMaterial(powerup.material);
			if (powerup.mesh != null)
			{
				assignedMesh = GetSmoothedMesh(powerup.mesh);
				GetComponent<MeshFilter>().mesh = assignedMesh;
			}
			if (powerupParticles != null)
			{
				Renderer component = Object.Instantiate(powerupParticles, base.transform).GetComponent<ParticleSystem>().GetComponent<Renderer>();
				Material material = component.material;
				material.color = powerup.GetOutlineColor();
				material.SetColor("_EmissionColor", powerup.GetOutlineColor() * 3f);
				component.material = material;
			}
			base.gameObject.AddComponent<FloatItem>();
			GetComponent<Rigidbody>().isKinematic = true;
		}
		if ((bool)item)
		{
			ApplySourceMaterial(item.material);
			if (item.mesh != null)
			{
				assignedMesh = GetSmoothedMesh(item.mesh);
				GetComponent<MeshFilter>().mesh = assignedMesh;
			}
		}
		float outlineWidth = 0.06f;
		if (assignedMesh != null)
		{
			outlineWidth = Mathf.Clamp(assignedMesh.bounds.extents.magnitude * 0.06f, 0.035f, 0.09f);
		}
		outlineMat.SetFloat("_OutlineWidth", outlineWidth);
		FindOutlineColor();
	}

	private void ApplySourceMaterial(Material srcMat)
	{
		if (srcMat == null || outlineMat == null)
		{
			return;
		}
		Texture mainTex = srcMat.HasProperty("_BaseMap") ? srcMat.GetTexture("_BaseMap") : null;
		if (mainTex == null)
		{
			mainTex = srcMat.mainTexture;
		}
		outlineMat.mainTexture = mainTex;
		if (outlineMat.HasProperty("_BaseMap"))
		{
			outlineMat.SetTexture("_BaseMap", mainTex);
		}
		Color c = Color.white;
		if (srcMat.HasProperty("_BaseColor"))
		{
			c = srcMat.GetColor("_BaseColor");
		}
		else if (srcMat.HasProperty("_Color"))
		{
			c = srcMat.color;
		}
		outlineMat.SetColor("_Color", c);
		if (outlineMat.HasProperty("_BaseColor"))
		{
			outlineMat.SetColor("_BaseColor", c);
		}
	}

	private static Mesh GetSmoothedMesh(Mesh sourceMesh)
	{
		if (sourceMesh == null || !sourceMesh.isReadable)
		{
			return sourceMesh;
		}
		if (smoothMeshCache.TryGetValue(sourceMesh, out Mesh cached) && cached != null)
		{
			return cached;
		}
		Mesh cloned = Object.Instantiate(sourceMesh);
		cloned.name = sourceMesh.name + "_SmoothOutline";
		Vector3[] vertices = cloned.vertices;
		Vector3[] normals = cloned.normals;
		if (vertices != null && normals != null && vertices.Length == normals.Length)
		{
			Dictionary<Vector3, Vector3> avgMap = new Dictionary<Vector3, Vector3>(vertices.Length);
			for (int i = 0; i < vertices.Length; i++)
			{
				if (avgMap.TryGetValue(vertices[i], out Vector3 sum))
				{
					avgMap[vertices[i]] = sum + normals[i];
				}
				else
				{
					avgMap[vertices[i]] = normals[i];
				}
			}
			List<Vector3> smoothNormals = new List<Vector3>(vertices.Length);
			for (int i = 0; i < vertices.Length; i++)
			{
				Vector3 n = avgMap[vertices[i]];
				smoothNormals.Add(n.sqrMagnitude > 1e-6f ? n.normalized : normals[i]);
			}
			cloned.SetUVs(3, smoothNormals);
		}
		smoothMeshCache[sourceMesh] = cloned;
		return cloned;
	}

	private void FindOutlineColor()
	{
		if ((bool)powerup)
		{
			outlineMat.SetColor("_OutlineColor", powerup.GetOutlineColor());
		}
		else if ((bool)item)
		{
			outlineMat.SetColor("_OutlineColor", item.GetOutlineColor());
		}
	}

	private void OnTriggerStay(Collider other)
	{
		if (other == null || InventoryUI.Instance == null)
		{
			return;
		}
		if (!pickedUp && readyToPickUp && !InventoryUI.Instance.pickupCooldown && other.gameObject.layer == LayerMask.NameToLayer("Player") && other.gameObject.CompareTag("Local") && (!item || InventoryUI.Instance.CanPickup(item)))
		{
			pickedUp = true;
			ClientSend.PickupItem(objectID);
			InventoryUI.Instance.CheckInventoryAlmostFull();
		}
	}

	private void ReadyToPickup()
	{
		readyToPickUp = true;
	}

	private void DespawnItem()
	{
		if (!(item != null) || !item.important)
		{
			ItemManager.Instance.PickupItem(objectID);
			ServerSend.PickupItem(-1, objectID);
		}
	}
}
