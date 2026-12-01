using System.Collections.Generic;
using UnityEngine;

public enum ItemRarity
{
    Common,   // Đồ phổ biến
    Rare,     // Đồ hiếm
    Epic      // Đồ cực hiếm
}

[System.Serializable]
public class RewardItem
{
    public string itemName;
    public GameObject itemPrefab;
    public ItemRarity rarity;

    [Range(0f, 100f)]
    public float dropRate = 50f;
}

public class ChestOpen : MonoBehaviour
{
    [Header("Cấu hình tương tác")]
    public float interactDistance = 3.5f;
    public bool isOpen = false;

    [Header("Animator của Rương")]
    private Animator anim;

    [Header("Điểm gắn vật phẩm (Nắp rương)")]
    [Tooltip("Kéo đối tượng nắp rương vào đây để vật phẩm bay lên cùng nắp")]
    public Transform lidTransform;
    [Tooltip("Nếu bật, vật phẩm sẽ tách khỏi nắp rương sau khi sinh để không mất khi rương ẩn/thu hồi")]
    public bool detachRewardAfterSpawn = true;

    [Header("Danh sách phần thưởng")]
    public RewardItem[] possibleRewards;

    private readonly List<GameObject> spawnedRewards = new List<GameObject>();
    private Transform cachedPlayer;

    private void Awake()
    {
        anim = GetComponentInChildren<Animator>();
        if (anim == null)
        {
            anim = GetComponent<Animator>();
        }
    }

    private void OnEnable()
    {
        ResetChestState();
    }

    public void ResetChestState()
    {
        isOpen = false;

        if (anim != null)
        {
            anim.Rebind();
            anim.Update(0f);
        }
    }

    private Transform GetPlayerTransform()
    {
        if (cachedPlayer != null && cachedPlayer.gameObject.activeInHierarchy)
        {
            return cachedPlayer;
        }

        GameObject found = GameObject.FindGameObjectWithTag("Player");
        if (found != null)
        {
            cachedPlayer = found.transform;
            return cachedPlayer;
        }

        return null;
    }

    private void Update()
    {
        if (isOpen) return;

        if (Input.GetKeyDown(KeyCode.E))
        {
            Transform player = GetPlayerTransform();
            if (player != null && Vector3.Distance(transform.position, player.position) <= interactDistance)
            {
                OpenChest();
            }
        }
    }

    private void OpenChest()
    {
        isOpen = true;
        Debug.Log("Rương đã mở bằng phím E!");

        // 1. Chạy Animator mở rương
        if (anim != null)
        {
            anim.SetTrigger("Use");
        }

        // 2. Random và sinh ra ĐÚNG 1 phần thưởng duy nhất
        GameObject rewardToSpawn = GetRandomReward();
        if (rewardToSpawn != null)
        {
            GameObject spawnedItem;
            if (lidTransform != null)
            {
                spawnedItem = Instantiate(rewardToSpawn, lidTransform);
                spawnedItem.transform.localPosition = new Vector3(0f, 0.5f, 0f);
                spawnedItem.transform.localRotation = Quaternion.identity;

                if (detachRewardAfterSpawn)
                {
                    spawnedItem.transform.SetParent(null, true);
                }
            }
            else
            {
                Vector3 spawnPos = transform.position + new Vector3(0f, 1.5f, 0f);
                spawnedItem = Instantiate(rewardToSpawn, spawnPos, Quaternion.identity);
            }

            if (spawnedItem != null)
            {
                spawnedRewards.Add(spawnedItem);
            }

            Debug.Log("✨ Đã rơi ra đúng 1 vật phẩm từ rương!");
        }
    }

    private GameObject GetRandomReward()
    {
        if (possibleRewards == null || possibleRewards.Length == 0) return null;

        float totalWeight = 0f;
        foreach (var reward in possibleRewards)
        {
            totalWeight += Mathf.Max(0f, reward.dropRate);
        }

        if (totalWeight <= 0f)
        {
            return possibleRewards[0].itemPrefab;
        }

        float randomValue = Random.Range(0f, totalWeight);
        float currentSum = 0f;

        foreach (var reward in possibleRewards)
        {
            currentSum += Mathf.Max(0f, reward.dropRate);
            if (randomValue <= currentSum)
            {
                Debug.Log($"🎉 Random trúng đồ loại [{reward.rarity}]: {reward.itemName}");
                return reward.itemPrefab;
            }
        }

        return possibleRewards[0].itemPrefab;
    }
}